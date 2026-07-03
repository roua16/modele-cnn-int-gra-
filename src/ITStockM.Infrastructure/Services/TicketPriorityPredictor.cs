using ITStockM.Application.Common.Interfaces;
using ITStockM.Domain.Entities;
using ITStockM.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.ML;
using Microsoft.ML.Data;

namespace ITStockM.Infrastructure.Services;

public class TicketPriorityPredictor : ITicketPriorityPredictor
{
    private readonly IApplicationDbContext _context;
    private readonly ILogger<TicketPriorityPredictor> _logger;
    private readonly MLContext _mlContext;
    private ITransformer _model;
    private PredictionEngine<TicketInput, TicketPriorityPrediction> _predictionEngine;
    private bool _isTrained;
    private string[] _classLabels = { "Low", "Medium", "High", "Critical" };
    private static readonly string ModelPath = Path.Combine(AppContext.BaseDirectory, "ticket_priority_model.zip");

    public bool IsModelTrained => _isTrained;

    public TicketPriorityPredictor(
        IApplicationDbContext context,
        ILogger<TicketPriorityPredictor> logger)
    {
        _context = context;
        _logger = logger;
        _mlContext = new MLContext(seed: 42);
    }

    public async Task TrainModelAsync()
    {
        try
        {
            if (File.Exists(ModelPath))
            {
                _model = _mlContext.Model.Load(ModelPath, out _);
                _predictionEngine = _mlContext.Model.CreatePredictionEngine<TicketInput, TicketPriorityPrediction>(_model);
                _isTrained = true;
                _logger.LogInformation("Ticket priority model loaded from disk");
                return;
            }

            var tickets = await _context.MaintenanceTickets
                .Include(t => t.Materiel)
                .Where(t => !t.IsDeleted)
                .ToListAsync();

            if (tickets.Count < 10)
            {
                _logger.LogWarning("Not enough tickets ({Count}) to train priority model, using synthetic data", tickets.Count);
                await TrainWithSyntheticAsync();
                return;
            }

            var data = tickets.Select(t => new TicketInput
            {
                ProblemDescription = (t.ProblemDescription ?? "").Length > 100 ? t.ProblemDescription[..100] : (t.ProblemDescription ?? ""),
                MaterielType = t.Materiel?.Type ?? "Unknown",
                Status = t.Status ?? MaintenanceTicketStatus.Open,
                DaysOpen = (float)(DateTime.UtcNow - t.ReportedAt).TotalDays,
                Label = t.Priority ?? HeuristicLabel(t)
            }).ToList();

            var dataView = _mlContext.Data.LoadFromEnumerable(data);
            var trainTest = _mlContext.Data.TrainTestSplit(dataView, testFraction: 0.2);

            var pipeline = _mlContext.Transforms.Text.FeaturizeText("ProblemDescriptionFeaturized", nameof(TicketInput.ProblemDescription))
                .Append(_mlContext.Transforms.Categorical.OneHotEncoding("MaterielTypeEncoded", nameof(TicketInput.MaterielType)))
                .Append(_mlContext.Transforms.Categorical.OneHotEncoding("StatusEncoded", nameof(TicketInput.Status)))
                .Append(_mlContext.Transforms.Concatenate("Features", "ProblemDescriptionFeaturized", "MaterielTypeEncoded", "StatusEncoded", nameof(TicketInput.DaysOpen)))
                .Append(_mlContext.Transforms.Conversion.MapValueToKey("Label"))
                .Append(_mlContext.MulticlassClassification.Trainers.SdcaMaximumEntropy("Label", "Features"))
                .Append(_mlContext.Transforms.Conversion.MapKeyToValue("PredictedLabel"));

            _model = pipeline.Fit(trainTest.TrainSet);

            _classLabels = data.Select(d => d.Label).Distinct().OrderBy(l => l).ToArray();

            var predictions = _model.Transform(trainTest.TestSet);
            var metrics = _mlContext.MulticlassClassification.Evaluate(predictions);
            _logger.LogInformation("Ticket priority model trained. Accuracy: {Accuracy:P2}, LogLoss: {LogLoss:F4}",
                metrics.MacroAccuracy, metrics.LogLoss);

            _mlContext.Model.Save(_model, trainTest.TrainSet.Schema, ModelPath);
            _predictionEngine = _mlContext.Model.CreatePredictionEngine<TicketInput, TicketPriorityPrediction>(_model);
            _isTrained = true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to train ticket priority model");
            await TrainWithSyntheticAsync();
        }
    }

    public async Task<TicketPredictionResult> PredictPriorityAsync(int materielId, string problemDescription, string status, int daysOpen)
    {
        if (!_isTrained)
        {
            await TrainModelAsync();
        }

        if (!_isTrained || _predictionEngine == null)
        {
            return new TicketPredictionResult { PredictedPriority = TicketPriority.Medium, Score = 0, Confidence = 0 };
        }

        try
        {
            var materiel = await _context.Materiels.FirstOrDefaultAsync(m => m.Id == materielId);
            var input = new TicketInput
            {
                ProblemDescription = (problemDescription ?? "").Length > 100 ? problemDescription[..100] : (problemDescription ?? ""),
                MaterielType = materiel?.Type ?? "Unknown",
                Status = status ?? MaintenanceTicketStatus.Open,
                DaysOpen = daysOpen
            };

            var prediction = _predictionEngine.Predict(input);

            var result = new TicketPredictionResult
            {
                PredictedPriority = prediction.PredictedLabel,
                AllScores = prediction.Score ?? Array.Empty<float>()
            };

            if (prediction.Score is { Length: > 0 })
            {
                result.Score = prediction.Score.Max();
                var expScores = prediction.Score.Select(s => (float)Math.Exp(s)).ToArray();
                var sumExp = expScores.Sum();
                result.Confidence = sumExp > 0 ? expScores.Max() / sumExp : 0;

                for (int i = 0; i < prediction.Score.Length && i < _classLabels.Length; i++)
                {
                    var prob = sumExp > 0 ? expScores[i] / sumExp : 0;
                    result.ClassProbabilities[_classLabels[i]] = prob;
                }
            }

            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to predict ticket priority");
            return new TicketPredictionResult { PredictedPriority = TicketPriority.Medium, Score = 0, Confidence = 0 };
        }
    }

    private async Task TrainWithSyntheticAsync()
    {
        var tickets = await _context.MaintenanceTickets
            .Include(t => t.Materiel)
            .Where(t => !t.IsDeleted)
            .ToListAsync();

        var synthetic = new List<TicketInput>();

        foreach (var t in tickets)
        {
            synthetic.Add(new TicketInput
            {
                ProblemDescription = (t.ProblemDescription ?? "").Length > 100 ? t.ProblemDescription[..100] : (t.ProblemDescription ?? ""),
                MaterielType = t.Materiel?.Type ?? "Unknown",
                Status = t.Status ?? MaintenanceTicketStatus.Open,
                DaysOpen = (float)(DateTime.UtcNow - t.ReportedAt).TotalDays,
                Label = HeuristicLabel(t)
            });
        }

        if (synthetic.Count < 10)
        {
            synthetic.AddRange(GenerateSyntheticSeedData());
        }

        var dataView = _mlContext.Data.LoadFromEnumerable(synthetic);
        var trainTest = _mlContext.Data.TrainTestSplit(dataView, testFraction: 0.2);

        var pipeline = _mlContext.Transforms.Text.FeaturizeText("ProblemDescriptionFeaturized", nameof(TicketInput.ProblemDescription))
            .Append(_mlContext.Transforms.Categorical.OneHotEncoding("MaterielTypeEncoded", nameof(TicketInput.MaterielType)))
            .Append(_mlContext.Transforms.Categorical.OneHotEncoding("StatusEncoded", nameof(TicketInput.Status)))
            .Append(_mlContext.Transforms.Concatenate("Features", "ProblemDescriptionFeaturized", "MaterielTypeEncoded", "StatusEncoded", nameof(TicketInput.DaysOpen)))
            .Append(_mlContext.Transforms.Conversion.MapValueToKey("Label"))
            .Append(_mlContext.MulticlassClassification.Trainers.SdcaMaximumEntropy("Label", "Features"))
            .Append(_mlContext.Transforms.Conversion.MapKeyToValue("PredictedLabel"));

        _model = pipeline.Fit(trainTest.TrainSet);
        _classLabels = synthetic.Select(d => d.Label).Distinct().OrderBy(l => l).ToArray();
        _mlContext.Model.Save(_model, trainTest.TrainSet.Schema, ModelPath);
        _predictionEngine = _mlContext.Model.CreatePredictionEngine<TicketInput, TicketPriorityPrediction>(_model);
        _isTrained = true;
        _logger.LogInformation("Ticket priority model trained with heuristic labels ({Count} samples)", synthetic.Count);
    }

    private static string HeuristicLabel(MaintenanceTicket t)
    {
        var daysOpen = (DateTime.UtcNow - t.ReportedAt).TotalDays;
        var desc = t.ProblemDescription ?? "";

        if (t.Status == MaintenanceTicketStatus.Closed)
            return TicketPriority.Low;

        if (daysOpen > 30 || desc.Contains("urgence", StringComparison.OrdinalIgnoreCase) || desc.Contains("critique", StringComparison.OrdinalIgnoreCase) || desc.Contains("bloqu", StringComparison.OrdinalIgnoreCase))
            return TicketPriority.Critical;

        if (daysOpen > 14 || desc.Contains("panne", StringComparison.OrdinalIgnoreCase) || desc.Contains("ne fonctionne", StringComparison.OrdinalIgnoreCase) || desc.Contains("cass", StringComparison.OrdinalIgnoreCase))
            return TicketPriority.High;

        if (daysOpen > 7 || desc.Contains("lent", StringComparison.OrdinalIgnoreCase) || desc.Contains("problème", StringComparison.OrdinalIgnoreCase) || desc.Contains("souci", StringComparison.OrdinalIgnoreCase))
            return TicketPriority.Medium;

        return TicketPriority.Low;
    }

    private static List<TicketInput> GenerateSyntheticSeedData()
    {
        return new List<TicketInput>
        {
            new() { ProblemDescription = "écran ne s'allume pas", MaterielType = "Écran", Status = MaintenanceTicketStatus.Open, DaysOpen = 20, Label = TicketPriority.High },
            new() { ProblemDescription = "lent au démarrage", MaterielType = "Ordinateur", Status = MaintenanceTicketStatus.Open, DaysOpen = 5, Label = TicketPriority.Medium },
            new() { ProblemDescription = "remplacement clavier", MaterielType = "Clavier", Status = MaintenanceTicketStatus.Open, DaysOpen = 2, Label = TicketPriority.Low },
            new() { ProblemDescription = "serveur hors ligne urgence", MaterielType = "Serveur", Status = MaintenanceTicketStatus.Open, DaysOpen = 1, Label = TicketPriority.Critical },
            new() { ProblemDescription = "souris ne fonctionne pas", MaterielType = "Souris", Status = MaintenanceTicketStatus.InProgress, DaysOpen = 3, Label = TicketPriority.Low },
            new() { ProblemDescription = "imprimante bloquée", MaterielType = "Imprimante", Status = MaintenanceTicketStatus.Open, DaysOpen = 10, Label = TicketPriority.Medium },
            new() { ProblemDescription = "carte réseau défectueuse", MaterielType = "Réseau", Status = MaintenanceTicketStatus.Open, DaysOpen = 15, Label = TicketPriority.High },
            new() { ProblemDescription = "disque dur défaillant", MaterielType = "Ordinateur", Status = MaintenanceTicketStatus.Open, DaysOpen = 25, Label = TicketPriority.Critical },
            new() { ProblemDescription = "mise à jour logicielle", MaterielType = "Logiciel", Status = MaintenanceTicketStatus.Open, DaysOpen = 4, Label = TicketPriority.Low },
            new() { ProblemDescription = "virus détecté urgence", MaterielType = "Ordinateur", Status = MaintenanceTicketStatus.Open, DaysOpen = 1, Label = TicketPriority.Critical },
            new() { ProblemDescription = "batterie ne tient plus", MaterielType = "Ordinateur", Status = MaintenanceTicketStatus.Open, DaysOpen = 8, Label = TicketPriority.Medium },
            new() { ProblemDescription = "ventilateur bruyant", MaterielType = "Ordinateur", Status = MaintenanceTicketStatus.Open, DaysOpen = 12, Label = TicketPriority.Medium },
            new() { ProblemDescription = "connexion wifi instable", MaterielType = "Réseau", Status = MaintenanceTicketStatus.Open, DaysOpen = 6, Label = TicketPriority.Medium },
            new() { ProblemDescription = "écran fissuré", MaterielType = "Écran", Status = MaintenanceTicketStatus.Open, DaysOpen = 3, Label = TicketPriority.High },
            new() { ProblemDescription = "remplacement toner", MaterielType = "Imprimante", Status = MaintenanceTicketStatus.Open, DaysOpen = 1, Label = TicketPriority.Low },
        };
    }

    public class TicketInput
    {
        public string ProblemDescription { get; set; }
        public string MaterielType { get; set; }
        public string Status { get; set; }
        public float DaysOpen { get; set; }
        public string Label { get; set; }
    }

    public class TicketPriorityPrediction
    {
        [ColumnName("PredictedLabel")]
        public string PredictedLabel { get; set; }

        public float[] Score { get; set; } = Array.Empty<float>();
    }
}
