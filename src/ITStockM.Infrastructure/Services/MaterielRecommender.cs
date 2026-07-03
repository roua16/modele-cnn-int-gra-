using ITStockM.Application.Common.Interfaces;
using ITStockM.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.ML;
using Microsoft.ML.Data;
using Microsoft.ML.Transforms;

namespace ITStockM.Infrastructure.Services;

public class MaterielRecommender : IMaterielRecommender
{
    private readonly IApplicationDbContext _context;
    private readonly ILogger<MaterielRecommender> _logger;
    private readonly MLContext _mlContext;
    private ITransformer _model;
    private PredictionEngine<RecoInput, RecoPrediction> _predictionEngine;
    private bool _isTrained;
    private static readonly string ModelPath = Path.Combine(AppContext.BaseDirectory, "materiel_recommender_model.zip");

    public bool IsModelTrained => _isTrained;

    public MaterielRecommender(
        IApplicationDbContext context,
        ILogger<MaterielRecommender> logger)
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
                _predictionEngine = _mlContext.Model.CreatePredictionEngine<RecoInput, RecoPrediction>(_model);
                _isTrained = true;
                _logger.LogInformation("Materiel recommender model loaded from disk");
                return;
            }

            var assignments = await _context.AssignmentMateriels
                .Include(am => am.Assignment)
                    .ThenInclude(a => a.AssignedEmployee)
                .Include(am => am.Materiel)
                .Where(am => !am.Assignment.IsDeleted && !am.Materiel.IsDeleted)
                .ToListAsync();

            var employees = await _context.Employees
                .Where(e => !e.IsDeleted)
                .ToListAsync();

            if (assignments.Count < 20)
            {
                _logger.LogWarning("Not enough assignment data ({Count}) to train recommender, using synthetic data", assignments.Count);
                await TrainWithSyntheticSeedAsync(assignments, employees);
                return;
            }

            var trainingData = new List<RecoInput>();
            var assignedPairs = new HashSet<(int empId, int matId)>();

            foreach (var am in assignments)
            {
                if (am.Assignment.AssignedEmployee == null) continue;
                assignedPairs.Add((am.Assignment.AssignedTo ?? 0, am.MaterielId));

                trainingData.Add(new RecoInput
                {
                    EmployeeService = am.Assignment.AssignedEmployee.Service ?? "Unknown",
                    EmployeePost = am.Assignment.AssignedEmployee.Post ?? "Unknown",
                    MaterielType = am.Materiel.Type ?? "Unknown",
                    Label = true
                });
            }

            var materielTypes = trainingData.Select(d => d.MaterielType).Distinct().ToList();
            var rng = new Random(42);

            foreach (var emp in employees)
            {
                var typesToExclude = trainingData
                    .Where(d => d.EmployeeService == (emp.Service ?? "Unknown") && d.EmployeePost == (emp.Post ?? "Unknown") && d.Label)
                    .Select(d => d.MaterielType)
                    .Distinct()
                    .ToList();

                foreach (var mt in materielTypes)
                {
                    if (!typesToExclude.Contains(mt) && rng.NextDouble() < 0.3)
                    {
                        trainingData.Add(new RecoInput
                        {
                            EmployeeService = emp.Service ?? "Unknown",
                            EmployeePost = emp.Post ?? "Unknown",
                            MaterielType = mt,
                            Label = false
                        });
                    }
                }
            }

            var dataView = _mlContext.Data.LoadFromEnumerable(trainingData);
            var trainTest = _mlContext.Data.TrainTestSplit(dataView, testFraction: 0.2);

            var pipeline = _mlContext.Transforms.Categorical.OneHotEncoding("ServiceEncoded", nameof(RecoInput.EmployeeService))
                .Append(_mlContext.Transforms.Categorical.OneHotEncoding("PostEncoded", nameof(RecoInput.EmployeePost)))
                .Append(_mlContext.Transforms.Categorical.OneHotEncoding("TypeEncoded", nameof(RecoInput.MaterielType)))
                .Append(_mlContext.Transforms.Concatenate("Features", "ServiceEncoded", "PostEncoded", "TypeEncoded"))
                .Append(_mlContext.BinaryClassification.Trainers.SdcaLogisticRegression("Label", "Features"));

            _model = pipeline.Fit(trainTest.TrainSet);

            var predictions = _model.Transform(trainTest.TestSet);
            var metrics = _mlContext.BinaryClassification.Evaluate(predictions);
            _logger.LogInformation("Materiel recommender model trained. Accuracy: {Acc:P2}, AUC: {Auc:P2}",
                metrics.Accuracy, metrics.AreaUnderRocCurve);

            _mlContext.Model.Save(_model, trainTest.TrainSet.Schema, ModelPath);
            _predictionEngine = _mlContext.Model.CreatePredictionEngine<RecoInput, RecoPrediction>(_model);
            _isTrained = true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to train materiel recommender model");
            _isTrained = false;
        }
    }

    public async Task<List<MaterielRecommendation>> RecommendForEmployeeAsync(int employeeId, int topN = 5)
    {
        if (!_isTrained)
        {
            await TrainModelAsync();
        }

        if (!_isTrained || _predictionEngine == null)
        {
            return await FallbackRecommendationAsync(employeeId, topN);
        }

        try
        {
            var employee = await _context.Employees.FirstOrDefaultAsync(e => e.Id == employeeId);
            if (employee == null) return new List<MaterielRecommendation>();

            var materielTypes = await _context.Materiels
                .Where(m => !m.IsDeleted)
                .Select(m => m.Type)
                .Distinct()
                .ToListAsync();

            var predictions = new List<(string type, float score)>();

            foreach (var mt in materielTypes)
            {
                var input = new RecoInput
                {
                    EmployeeService = employee.Service ?? "Unknown",
                    EmployeePost = employee.Post ?? "Unknown",
                    MaterielType = mt
                };

                var pred = _predictionEngine.Predict(input);
                predictions.Add((mt, pred.Probability));
            }

            var topTypes = predictions
                .OrderByDescending(p => p.score)
                .Take(topN)
                .ToList();

            var result = new List<MaterielRecommendation>();
            foreach (var tt in topTypes)
            {
                var materiels = await _context.Materiels
                    .Where(m => m.Type == tt.type && !m.IsDeleted)
                    .Take(2)
                    .ToListAsync();

                foreach (var m in materiels)
                {
                    result.Add(new MaterielRecommendation
                    {
                        MaterielId = m.Id,
                        MaterielName = m.MaterielName,
                        Score = tt.score
                    });
                }
            }

            return result.OrderByDescending(r => r.Score).Take(topN).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to recommend materiel for employee {EmployeeId}", employeeId);
            return await FallbackRecommendationAsync(employeeId, topN);
        }
    }

    private async Task<List<MaterielRecommendation>> FallbackRecommendationAsync(int employeeId, int topN)
    {
        var employee = await _context.Employees.FirstOrDefaultAsync(e => e.Id == employeeId);
        if (employee == null) return new List<MaterielRecommendation>();

        var service = employee.Service ?? "";
        var post = employee.Post ?? "";

        var similarEmployeeIds = await _context.Employees
            .Where(e => !e.IsDeleted && e.Id != employeeId &&
                        (e.Service == service || e.Post == post))
            .Select(e => e.Id)
            .ToListAsync();

        similarEmployeeIds.Add(employeeId);

        var materielIds = await _context.AssignmentMateriels
            .Include(am => am.Assignment)
            .Where(am => similarEmployeeIds.Contains(am.Assignment.AssignedTo ?? 0) && !am.Assignment.IsDeleted)
            .GroupBy(am => am.MaterielId)
            .OrderByDescending(g => g.Count())
            .Take(topN)
            .Select(g => g.Key)
            .ToListAsync();

        var result = new List<MaterielRecommendation>();
        foreach (var mid in materielIds)
        {
            var materiel = await _context.Materiels.FirstOrDefaultAsync(m => m.Id == mid);
            if (materiel != null)
            {
                result.Add(new MaterielRecommendation
                {
                    MaterielId = materiel.Id,
                    MaterielName = materiel.MaterielName,
                    Score = 1.0f
                });
            }
        }

        return result;
    }

    private async Task TrainWithSyntheticSeedAsync(List<AssignmentMateriel> existingAssignments, List<Employee> employees)
    {
        var trainingData = new List<RecoInput>();

        foreach (var am in existingAssignments)
        {
            if (am.Assignment?.AssignedEmployee == null) continue;
            trainingData.Add(new RecoInput
            {
                EmployeeService = am.Assignment.AssignedEmployee.Service ?? "Unknown",
                EmployeePost = am.Assignment.AssignedEmployee.Post ?? "Unknown",
                MaterielType = am.Materiel?.Type ?? "Unknown",
                Label = true
            });
        }

        trainingData.AddRange(GenerateSyntheticRecoData());

        var dataView = _mlContext.Data.LoadFromEnumerable(trainingData);
        var trainTest = _mlContext.Data.TrainTestSplit(dataView, testFraction: 0.2);

        var pipeline = _mlContext.Transforms.Categorical.OneHotEncoding("ServiceEncoded", nameof(RecoInput.EmployeeService))
            .Append(_mlContext.Transforms.Categorical.OneHotEncoding("PostEncoded", nameof(RecoInput.EmployeePost)))
            .Append(_mlContext.Transforms.Categorical.OneHotEncoding("TypeEncoded", nameof(RecoInput.MaterielType)))
            .Append(_mlContext.Transforms.Concatenate("Features", "ServiceEncoded", "PostEncoded", "TypeEncoded"))
            .Append(_mlContext.BinaryClassification.Trainers.SdcaLogisticRegression("Label", "Features"));

        _model = pipeline.Fit(trainTest.TrainSet);
        _mlContext.Model.Save(_model, trainTest.TrainSet.Schema, ModelPath);
        _predictionEngine = _mlContext.Model.CreatePredictionEngine<RecoInput, RecoPrediction>(_model);
        _isTrained = true;
        _logger.LogInformation("Materiel recommender model trained with heuristic data ({Count} samples)", trainingData.Count);
    }

    private static List<RecoInput> GenerateSyntheticRecoData()
    {
        return new List<RecoInput>
        {
            new() { EmployeeService = "IT", EmployeePost = "Technicien", MaterielType = "Ordinateur", Label = true },
            new() { EmployeeService = "IT", EmployeePost = "Technicien", MaterielType = "Écran", Label = true },
            new() { EmployeeService = "IT", EmployeePost = "Technicien", MaterielType = "Clavier", Label = true },
            new() { EmployeeService = "IT", EmployeePost = "Technicien", MaterielType = "Souris", Label = true },
            new() { EmployeeService = "IT", EmployeePost = "Technicien", MaterielType = "Réseau", Label = true },
            new() { EmployeeService = "IT", EmployeePost = "Technicien", MaterielType = "Câble", Label = true },
            new() { EmployeeService = "IT", EmployeePost = "Technicien", MaterielType = "Imprimante", Label = false },
            new() { EmployeeService = "IT", EmployeePost = "Technicien", MaterielType = "Logiciel", Label = false },
            new() { EmployeeService = "IT", EmployeePost = "Administrateur", MaterielType = "Serveur", Label = true },
            new() { EmployeeService = "IT", EmployeePost = "Administrateur", MaterielType = "Réseau", Label = true },
            new() { EmployeeService = "IT", EmployeePost = "Administrateur", MaterielType = "Ordinateur", Label = true },
            new() { EmployeeService = "IT", EmployeePost = "Administrateur", MaterielType = "Écran", Label = false },
            new() { EmployeeService = "IT", EmployeePost = "Administrateur", MaterielType = "Clavier", Label = false },
            new() { EmployeeService = "IT", EmployeePost = "Administrateur", MaterielType = "Souris", Label = false },
            new() { EmployeeService = "Production", EmployeePost = "Opérateur", MaterielType = "Ordinateur", Label = true },
            new() { EmployeeService = "Production", EmployeePost = "Opérateur", MaterielType = "Écran", Label = true },
            new() { EmployeeService = "Production", EmployeePost = "Opérateur", MaterielType = "Clavier", Label = true },
            new() { EmployeeService = "Production", EmployeePost = "Opérateur", MaterielType = "Souris", Label = true },
            new() { EmployeeService = "Production", EmployeePost = "Opérateur", MaterielType = "Serveur", Label = false },
            new() { EmployeeService = "Production", EmployeePost = "Opérateur", MaterielType = "Réseau", Label = false },
            new() { EmployeeService = "Production", EmployeePost = "Manager", MaterielType = "Ordinateur", Label = true },
            new() { EmployeeService = "Production", EmployeePost = "Manager", MaterielType = "Écran", Label = true },
            new() { EmployeeService = "Production", EmployeePost = "Manager", MaterielType = "Imprimante", Label = true },
            new() { EmployeeService = "Production", EmployeePost = "Manager", MaterielType = "Clavier", Label = false },
            new() { EmployeeService = "Production", EmployeePost = "Manager", MaterielType = "Souris", Label = false },
            new() { EmployeeService = "R&D", EmployeePost = "Ingénieur", MaterielType = "Ordinateur", Label = true },
            new() { EmployeeService = "R&D", EmployeePost = "Ingénieur", MaterielType = "Écran", Label = true },
            new() { EmployeeService = "R&D", EmployeePost = "Ingénieur", MaterielType = "Logiciel", Label = true },
            new() { EmployeeService = "R&D", EmployeePost = "Ingénieur", MaterielType = "Réseau", Label = true },
            new() { EmployeeService = "R&D", EmployeePost = "Ingénieur", MaterielType = "Clavier", Label = false },
            new() { EmployeeService = "Finance", EmployeePost = "Comptable", MaterielType = "Ordinateur", Label = true },
            new() { EmployeeService = "Finance", EmployeePost = "Comptable", MaterielType = "Écran", Label = true },
            new() { EmployeeService = "Finance", EmployeePost = "Comptable", MaterielType = "Imprimante", Label = true },
            new() { EmployeeService = "Finance", EmployeePost = "Comptable", MaterielType = "Clavier", Label = false },
            new() { EmployeeService = "Finance", EmployeePost = "Comptable", MaterielType = "Logiciel", Label = true },
            new() { EmployeeService = "Finance", EmployeePost = "Comptable", MaterielType = "Souris", Label = false },
        };
    }

    public class RecoInput
    {
        public string EmployeeService { get; set; }
        public string EmployeePost { get; set; }
        public string MaterielType { get; set; }
        public bool Label { get; set; }
    }

    public class RecoPrediction
    {
        public bool PredictedLabel { get; set; }
        public float Probability { get; set; }
        public float Score { get; set; }
    }
}
