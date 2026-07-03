using ITStockM.Application.Common.Interfaces;
using ITStockM.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.ML;
using Microsoft.ML.Data;

namespace ITStockM.Infrastructure.Services;

public class TechnicianRecommenderService : ITechnicianRecommenderService
{
    private readonly IApplicationDbContext _context;
    private readonly ILogger<TechnicianRecommenderService> _logger;
    private readonly MLContext _mlContext;
    private ITransformer _model;
    private PredictionEngine<TechnicianInput, TechnicianPrediction> _predictionEngine;
    private bool _isTrained;
    private static readonly string ModelPath = Path.Combine(AppContext.BaseDirectory, "technician_recommender_model.zip");
    private List<Employee> _technicians = [];

    public bool IsModelTrained => _isTrained;

    public TechnicianRecommenderService(
        IApplicationDbContext context,
        ILogger<TechnicianRecommenderService> logger)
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
                _predictionEngine = _mlContext.Model.CreatePredictionEngine<TechnicianInput, TechnicianPrediction>(_model);
                _isTrained = true;
                _logger.LogInformation("Technician recommender model loaded from disk");
                return;
            }

            _technicians = await _context.Employees
                .Where(e => !e.IsDeleted && (e.Post == "Technicien" || e.Role == "IT" || e.Role == "Infrastructure"))
                .ToListAsync();

            if (_technicians.Count == 0)
            {
                _logger.LogWarning("No technicians found in database");
                return;
            }

            var tickets = await _context.MaintenanceTickets
                .Include(t => t.Materiel)
                .Where(t => !t.IsDeleted)
                .ToListAsync();

            var trainingData = BuildTrainingData(tickets);

            if (trainingData.Count < 10)
            {
                _logger.LogWarning("Not enough training data ({Count}), using synthetic seed data", trainingData.Count);
                trainingData.AddRange(GenerateSyntheticData());
            }

            var dataView = _mlContext.Data.LoadFromEnumerable(trainingData);
            var trainTest = _mlContext.Data.TrainTestSplit(dataView, testFraction: 0.2);

            var pipeline = _mlContext.Transforms.Categorical.OneHotEncoding("MaterielTypeEncoded", nameof(TechnicianInput.MaterielType))
                .Append(_mlContext.Transforms.Categorical.OneHotEncoding("ServiceEncoded", nameof(TechnicianInput.TechnicianService)))
                .Append(_mlContext.Transforms.Categorical.OneHotEncoding("RoleEncoded", nameof(TechnicianInput.TechnicianRole)))
                .Append(_mlContext.Transforms.Concatenate("Features", "MaterielTypeEncoded", "ServiceEncoded", "RoleEncoded"))
                .Append(_mlContext.BinaryClassification.Trainers.SdcaLogisticRegression("Label", "Features"));

            _model = pipeline.Fit(trainTest.TrainSet);

            var predictions = _model.Transform(trainTest.TestSet);
            var metrics = _mlContext.BinaryClassification.Evaluate(predictions);
            _logger.LogInformation("Technician recommender trained. Accuracy: {Acc:P2}, AUC: {Auc:P2}",
                metrics.Accuracy, metrics.AreaUnderRocCurve);

            _mlContext.Model.Save(_model, trainTest.TrainSet.Schema, ModelPath);
            _predictionEngine = _mlContext.Model.CreatePredictionEngine<TechnicianInput, TechnicianPrediction>(_model);
            _isTrained = true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to train technician recommender model");
        }
    }

    public async Task<List<TechnicianRecommendation>> RecommendTechniciansForMaterielAsync(int materielId, int topN = 3)
    {
        if (!_isTrained)
        {
            await TrainModelAsync();
        }

        if (!_isTrained || _predictionEngine == null)
        {
            return await FallbackRecommendationForMaterielAsync(materielId, topN);
        }

        try
        {
            var materiel = await _context.Materiels
                .FirstOrDefaultAsync(m => m.Id == materielId);

            if (materiel == null)
                return new List<TechnicianRecommendation>();

            var materialType = materiel.Type ?? "Unknown";

            if (_technicians.Count == 0)
            {
                _technicians = await _context.Employees
                    .Where(e => !e.IsDeleted && (e.Post == "Technicien" || e.Role == "IT" || e.Role == "Infrastructure"))
                    .ToListAsync();
            }

            var predictions = new List<(Employee tech, float score)>();
            foreach (var tech in _technicians)
            {
                var input = new TechnicianInput
                {
                    MaterielType = materialType,
                    TechnicianService = tech.Service ?? "Unknown",
                    TechnicianRole = tech.Role ?? "Unknown",
                    Label = false
                };

                try
                {
                    var pred = _predictionEngine.Predict(input);
                    predictions.Add((tech, pred.Probability));
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to predict for technician {TechId}", tech.Id);
                }
            }

            var topTechs = predictions
                .OrderByDescending(p => p.score)
                .Take(topN)
                .ToList();

            return topTechs.Select(t => new TechnicianRecommendation
            {
                TechnicianId = t.tech.Id,
                TechnicianName = t.tech.FullName ?? $"Tech #{t.tech.Id}",
                Service = t.tech.Service ?? "Unknown",
                Score = t.score
            }).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to recommend technicians for materiel {MaterielId}", materielId);
            return await FallbackRecommendationForMaterielAsync(materielId, topN);
        }
    }

    public async Task<List<TechnicianRecommendation>> RecommendTechniciansAsync(int ticketId, int topN = 3)
    {
        if (!_isTrained)
        {
            await TrainModelAsync();
        }

        if (!_isTrained || _predictionEngine == null)
        {
            return await FallbackRecommendationAsync(ticketId, topN);
        }

        try
        {
            var ticket = await _context.MaintenanceTickets
                .Include(t => t.Materiel)
                .FirstOrDefaultAsync(t => t.Id == ticketId);

            if (ticket?.Materiel == null)
                return new List<TechnicianRecommendation>();

            var materialType = ticket.Materiel.Type ?? "Unknown";

            if (_technicians.Count == 0)
            {
                _technicians = await _context.Employees
                    .Where(e => !e.IsDeleted && (e.Post == "Technicien" || e.Role == "IT" || e.Role == "Infrastructure"))
                    .ToListAsync();
            }

            var predictions = new List<(Employee tech, float score)>();
            foreach (var tech in _technicians)
            {
                var input = new TechnicianInput
                {
                    MaterielType = materialType,
                    TechnicianService = tech.Service ?? "Unknown",
                    TechnicianRole = tech.Role ?? "Unknown",
                    Label = false
                };

                try
                {
                    var pred = _predictionEngine.Predict(input);
                    predictions.Add((tech, pred.Probability));
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to predict for technician {TechId}", tech.Id);
                }
            }

            var topTechs = predictions
                .OrderByDescending(p => p.score)
                .Take(topN)
                .ToList();

            return topTechs.Select(t => new TechnicianRecommendation
            {
                TechnicianId = t.tech.Id,
                TechnicianName = t.tech.FullName ?? $"Tech #{t.tech.Id}",
                Service = t.tech.Service ?? "Unknown",
                Score = t.score
            }).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to recommend technicians for ticket {TicketId}", ticketId);
            return await FallbackRecommendationAsync(ticketId, topN);
        }
    }

    private async Task<List<TechnicianRecommendation>> FallbackRecommendationForMaterielAsync(int materielId, int topN)
    {
        try
        {
            var materiel = await _context.Materiels
                .FirstOrDefaultAsync(m => m.Id == materielId);

            if (materiel == null)
                return new List<TechnicianRecommendation>();

            var technicians = await _context.Employees
                .Where(e => !e.IsDeleted && (e.Post == "Technicien" || e.Role == "IT" || e.Role == "Infrastructure"))
                .ToListAsync();

            var scored = new List<(Employee tech, double score)>();
            foreach (var tech in technicians)
            {
                double score = 0.5;
                if (tech.Service == "IT") score += 0.3;
                if (tech.Role == "IT" || tech.Role == "Infrastructure") score += 0.2;
                if (string.Equals(tech.Service, materiel.Type, StringComparison.OrdinalIgnoreCase)) score += 0.2;
                scored.Add((tech, score));
            }

            return scored
                .OrderByDescending(s => s.score)
                .Take(topN)
                .Select(s => new TechnicianRecommendation
                {
                    TechnicianId = s.tech.Id,
                    TechnicianName = s.tech.FullName ?? $"Tech #{s.tech.Id}",
                    Service = s.tech.Service ?? "Unknown",
                    Score = s.score
                })
                .ToList();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Fallback recommendation failed for materiel {MaterielId}", materielId);
            return new List<TechnicianRecommendation>();
        }
    }

    private async Task<List<TechnicianRecommendation>> FallbackRecommendationAsync(int ticketId, int topN)
    {
        try
        {
            var ticket = await _context.MaintenanceTickets
                .Include(t => t.Materiel)
                .FirstOrDefaultAsync(t => t.Id == ticketId);

            if (ticket?.Materiel == null)
                return new List<TechnicianRecommendation>();

            var technicians = await _context.Employees
                .Where(e => !e.IsDeleted && (e.Post == "Technicien" || e.Role == "IT" || e.Role == "Infrastructure"))
                .ToListAsync();

            var scored = new List<(Employee tech, double score)>();
            foreach (var tech in technicians)
            {
                double score = 0.5;
                if (tech.Service == "IT") score += 0.3;
                if (tech.Role == "IT" || tech.Role == "Infrastructure") score += 0.2;
                scored.Add((tech, score));
            }

            return scored
                .OrderByDescending(s => s.score)
                .Take(topN)
                .Select(s => new TechnicianRecommendation
                {
                    TechnicianId = s.tech.Id,
                    TechnicianName = s.tech.FullName ?? $"Tech #{s.tech.Id}",
                    Service = s.tech.Service ?? "Unknown",
                    Score = s.score
                })
                .ToList();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Fallback recommendation failed for ticket {TicketId}", ticketId);
            return new List<TechnicianRecommendation>();
        }
    }

    private List<TechnicianInput> BuildTrainingData(List<MaintenanceTicket> tickets)
    {
        var data = new List<TechnicianInput>();
        var rng = new Random(42);
        var materialTypes = tickets
            .Where(t => t.Materiel != null)
            .Select(t => t.Materiel!.Type ?? "Unknown")
            .Distinct()
            .ToList();

        foreach (var tech in _technicians)
        {
            foreach (var mt in materialTypes)
            {
                var relevantTickets = tickets.Where(t => t.Materiel?.Type == mt).ToList();
                var resolvedCount = relevantTickets.Count(t => t.Status == "Closed");
                var score = resolvedCount > 0 ? Math.Min(resolvedCount, 5) : 0;

                if (tech.Service == "IT" || tech.Role == "IT") score += 2;
                if (tech.Service == "Infrastructure" || tech.Role == "Infrastructure") score += 1;

                if (score > 0)
                {
                    data.Add(new TechnicianInput
                    {
                        MaterielType = mt,
                        TechnicianService = tech.Service ?? "Unknown",
                        TechnicianRole = tech.Role ?? "Unknown",
                        Label = score >= 3
                    });
                }

                if (rng.NextDouble() < 0.3)
                {
                    data.Add(new TechnicianInput
                    {
                        MaterielType = mt,
                        TechnicianService = tech.Service ?? "Unknown",
                        TechnicianRole = tech.Role ?? "Unknown",
                        Label = false
                    });
                }
            }
        }

        return data;
    }

    private List<TechnicianInput> GenerateSyntheticData()
    {
        var data = new List<TechnicianInput>();
        var types = new[] { "Ordinateur", "Écran", "Imprimante", "Réseau", "Serveur", "Clavier", "Souris", "Câble", "Logiciel", "Scanner" };

        foreach (var tech in _technicians)
        {
            foreach (var type in types)
            {
                bool label = (tech.Service == "IT" || tech.Role == "IT") &&
                             (type == "Ordinateur" || type == "Réseau" || type == "Serveur" || type == "Écran");
                if (label || new Random(type.GetHashCode() ^ tech.Id).NextDouble() < 0.3)
                {
                    data.Add(new TechnicianInput
                    {
                        MaterielType = type,
                        TechnicianService = tech.Service ?? "Unknown",
                        TechnicianRole = tech.Role ?? "Unknown",
                        Label = label
                    });
                }
            }
        }

        return data;
    }

    public class TechnicianInput
    {
        public string MaterielType { get; set; } = string.Empty;
        public string TechnicianService { get; set; } = string.Empty;
        public string TechnicianRole { get; set; } = string.Empty;
        public bool Label { get; set; }
    }

    public class TechnicianPrediction
    {
        public bool PredictedLabel { get; set; }
        public float Probability { get; set; }
        public float Score { get; set; }
    }
}
