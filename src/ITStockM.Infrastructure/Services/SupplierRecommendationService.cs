using ITStockM.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.ML;

namespace ITStockM.Infrastructure.Services;

public class SupplierRecommendationService : ISupplierRecommendationService
{
    private readonly IApplicationDbContext _context;
    private readonly ILogger<SupplierRecommendationService> _logger;
    private readonly MLContext _mlContext;
    private readonly List<SupplierFeedbackDto> _feedbackHistory = [];

    public SupplierRecommendationService(
        IApplicationDbContext context,
        ILogger<SupplierRecommendationService> logger)
    {
        _context = context;
        _logger = logger;
        _mlContext = new MLContext(seed: 42);
    }

    public async Task<List<SupplierRecommendationDto>> GetTopRecommendedSuppliersAsync(
        string materialName, string materialType, int topN = 3)
    {
        try
        {
            var suppliers = await _context.Suppliers
                .Include(s => s.Materiels)
                .Include(s => s.DeliveryOrders)
                .Include(s => s.Offers)
                .Where(s => !s.IsDeleted)
                .ToListAsync();

            if (suppliers.Count == 0)
                return [];

            var queryVector = FeaturizeText($"{materialName} {materialType}");
            if (queryVector == null)
                return [];

            var scored = new List<SupplierRecommendationDto>();
            foreach (var supplier in suppliers)
            {
                var supVector = FeaturizeText($"{supplier.SupplierName} {supplier.Adress} {supplier.Email}");
                double textSimilarity = supVector != null
                    ? CosineSimilarity(queryVector, supVector)
                    : 0;

                int materialCount = supplier.Materiels?.Count ?? 0;
                int deliveryOrderCount = supplier.DeliveryOrders?.Count ?? 0;
                int offerCount = supplier.Offers?.Count ?? 0;
                int selectedOffers = supplier.Offers?.Count(o => o.Selected == true) ?? 0;
                double selectionRate = offerCount > 0 ? (double)selectedOffers / offerCount : 0;

                double materialScore = 1.0 - (1.0 / (1 + materialCount));
                double deliveryScore = 1.0 - (1.0 / (1 + deliveryOrderCount));
                double offerScore = 1.0 - (1.0 / (1 + offerCount));

                double feedbackBoost = GetFeedbackBoost(supplier.Id);

                double finalScore = (textSimilarity * 0.30)
                                  + (materialScore * 0.20)
                                  + (deliveryScore * 0.20)
                                  + (offerScore * 0.10)
                                  + (selectionRate * 0.15)
                                  + (feedbackBoost * 0.05);

                string phrase = GenerateRecommendationPhrase(
                    finalScore, supplier.SupplierName ?? "",
                    materialCount, deliveryOrderCount, selectionRate,
                    textSimilarity);

                scored.Add(new SupplierRecommendationDto
                {
                    SupplierId = supplier.Id,
                    SupplierName = supplier.SupplierName ?? "",
                    Email = supplier.Email ?? "",
                    PhoneNumber = supplier.PhoneNumber ?? "",
                    Address = supplier.Adress ?? "",
                    Score = Math.Round(finalScore * 100, 1),
                    RecommendationPhrase = phrase
                });
            }

            return scored
                .OrderByDescending(r => r.Score)
                .Take(topN)
                .ToList();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to compute supplier recommendations");
            return [];
        }
    }

    public void RecordFeedback(SupplierFeedbackDto feedback)
    {
        _feedbackHistory.Add(feedback);
        _logger.LogInformation(
            "Feedback recorded for supplier {SupplierId}: {IsPositive} - {Text}",
            feedback.SupplierId, feedback.IsPositive, feedback.FeedbackText);
    }

    private double GetFeedbackBoost(int supplierId)
    {
        var recent = _feedbackHistory
            .Where(f => f.SupplierId == supplierId)
            .Take(10)
            .ToList();

        if (recent.Count == 0) return 0;

        double positiveRatio = (double)recent.Count(f => f.IsPositive) / recent.Count;
        return (positiveRatio - 0.5) * 0.2;
    }

    private static string GenerateRecommendationPhrase(
        double score, string supplierName,
        int materialCount, int deliveryCount,
        double selectionRate, double textSimilarity)
    {
        if (score >= 0.7)
        {
            return $"{supplierName} is a top-tier supplier with {materialCount} material(s) supplied, " +
                   $"{deliveryCount} delivery order(s), and a {selectionRate * 100:F0}% offer selection rate. " +
                   "Highly recommended for your needs.";
        }

        if (score >= 0.4)
        {
            return $"{supplierName} is a reliable supplier with {materialCount} material(s) and " +
                   $"{deliveryCount} delivery order(s). Good compatibility with your requirements.";
        }

        return $"{supplierName} supplies {materialCount} material(s) and has {deliveryCount} delivery(s). " +
               "Consider evaluating for better alignment with your needs.";
    }

    private float[]? FeaturizeText(string text)
    {
        try
        {
            var data = new List<TextInput> { new() { Text = text } };
            var dataView = _mlContext.Data.LoadFromEnumerable(data);

            var pipeline = _mlContext.Transforms.Text.FeaturizeText(
                "Features", nameof(TextInput.Text));

            var transformer = pipeline.Fit(dataView);
            var transformed = transformer.Transform(dataView);
            var features = _mlContext.Data
                .CreateEnumerable<FeatureOutput>(transformed, reuseRowObject: false)
                .First();

            return features.Features;
        }
        catch
        {
            return null;
        }
    }

    private static double CosineSimilarity(float[] vec1, float[] vec2)
    {
        if (vec1.Length != vec2.Length)
            return 0;

        double dotProduct = 0, mag1 = 0, mag2 = 0;
        for (int i = 0; i < vec1.Length; i++)
        {
            dotProduct += vec1[i] * vec2[i];
            mag1 += vec1[i] * vec1[i];
            mag2 += vec2[i] * vec2[i];
        }

        double magnitude = Math.Sqrt(mag1) * Math.Sqrt(mag2);
        return magnitude == 0 ? 0 : dotProduct / magnitude;
    }

    private sealed class TextInput
    {
        public string Text { get; set; } = string.Empty;
    }

    private sealed class FeatureOutput
    {
        public float[] Features { get; set; } = [];
    }
}
