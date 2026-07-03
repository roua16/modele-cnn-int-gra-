using ITStockM.Application.Common.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.ML;
using Microsoft.ML.Data;
using Microsoft.ML.Transforms.Text;

namespace ITStockM.Infrastructure.Services;

public class StockRecommendationService : IStockRecommendationService
{
    private readonly IApplicationDbContext _context;
    private readonly ILogger<StockRecommendationService> _logger;
    private readonly MLContext _mlContext;

    public StockRecommendationService(
        IApplicationDbContext context,
        ILogger<StockRecommendationService> logger)
    {
        _context = context;
        _logger = logger;
        _mlContext = new MLContext(seed: 42);
    }

    public async Task<List<StockRecommendation>> RecommendAsync(string searchQuery, int topN = 3)
    {
        if (string.IsNullOrWhiteSpace(searchQuery))
            return new List<StockRecommendation>();

        try
        {
            var availableMaterials = await _context.Materiels
                .Where(m => !m.IsDeleted && (m.QuantityPDRStock > 0 || m.QuantityITStock > 0))
                .ToListAsync();

            if (availableMaterials.Count == 0)
                return new List<StockRecommendation>();

            var candidates = availableMaterials.Select(m => new MaterialText
            {
                Id = m.Id,
                MaterielName = m.MaterielName,
                Type = m.Type,
                CombinedText = $"{m.MaterielName} {m.Type}",
                AvailableStock = m.QuantityPDRStock + m.QuantityITStock
            }).ToList();

            var queryVector = FeaturizeText(searchQuery);
            if (queryVector == null)
                return new List<StockRecommendation>();

            var candidateVectors = new List<(MaterialText text, float[] vector)>();
            foreach (var c in candidates)
            {
                var vec = FeaturizeText(c.CombinedText);
                if (vec != null)
                    candidateVectors.Add((c, vec));
            }

            var scored = candidateVectors
                .Select(cv => new StockRecommendation
                {
                    MaterielId = cv.text.Id,
                    MaterielName = cv.text.MaterielName,
                    Type = cv.text.Type,
                    AvailableStock = cv.text.AvailableStock,
                    Score = CosineSimilarity(queryVector, cv.vector)
                })
                .Where(r => r.Score > 0.01)
                .OrderByDescending(r => r.Score)
                .Take(topN)
                .ToList();

            return scored;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to compute stock recommendations for query: {Query}", searchQuery);
            return new List<StockRecommendation>();
        }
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
            var features = _mlContext.Data.CreateEnumerable<FeatureOutput>(transformed, reuseRowObject: false).First();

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

    private sealed class MaterialText
    {
        public int Id { get; set; }
        public string MaterielName { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty;
        public string CombinedText { get; set; } = string.Empty;
        public int AvailableStock { get; set; }
    }

    private sealed class FeatureOutput
    {
        public float[] Features { get; set; } = Array.Empty<float>();
    }
}
