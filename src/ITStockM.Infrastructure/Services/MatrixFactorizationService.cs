using ITStockM.Application.Common.Interfaces;
using ITStockM.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ITStockM.Infrastructure.Services;

public class MatrixFactorizationService : IMatrixFactorizationService
{
    private readonly IApplicationDbContext _context;
    private readonly ILogger<MatrixFactorizationService> _logger;

    private Dictionary<int, Dictionary<int, double>> _userItemMatrix = new();
    private Dictionary<int, double[]> _userFactors = new();
    private Dictionary<int, double[]> _itemFactors = new();
    private HashSet<int> _allMaterielIds = new();
    private bool _isTrained;

    private const int LatentDimensions = 8;
    private const int Iterations = 50;
    private const double LearningRate = 0.005;
    private const double Regularization = 0.02;

    public bool IsModelTrained => _isTrained;

    public MatrixFactorizationService(
        IApplicationDbContext context,
        ILogger<MatrixFactorizationService> logger)
    {
        _context = context;
        _logger = logger;
    }

    public async Task TrainModelAsync()
    {
        try
        {
            var assignments = await _context.AssignmentMateriels
                .Include(am => am.Assignment)
                    .ThenInclude(a => a.AssignedEmployee)
                .Include(am => am.Materiel)
                .Where(am => !am.Assignment.IsDeleted && !am.Materiel.IsDeleted)
                .ToListAsync();

            var allMateriels = await _context.Materiels
                .Where(m => !m.IsDeleted)
                .ToListAsync();

            _allMaterielIds = allMateriels.Select(m => m.Id).ToHashSet();

            _userItemMatrix.Clear();

            foreach (var am in assignments)
            {
                if (am.Assignment.AssignedTo == null) continue;
                var empId = am.Assignment.AssignedTo.Value;
                var matId = am.MaterielId;

                if (!_userItemMatrix.ContainsKey(empId))
                    _userItemMatrix[empId] = new Dictionary<int, double>();

                if (_userItemMatrix[empId].ContainsKey(matId))
                    _userItemMatrix[empId][matId] += am.Qte;
                else
                    _userItemMatrix[empId][matId] = am.Qte;
            }

            foreach (var empId in _userItemMatrix.Keys)
            {
                foreach (var matId in _allMaterielIds)
                {
                    if (!_userItemMatrix[empId].ContainsKey(matId))
                        _userItemMatrix[empId][matId] = 0;
                }
            }

            NormalizeRatings();

            var rng = new Random(42);
            var userIds = _userItemMatrix.Keys.ToList();
            var itemIds = _allMaterielIds.ToList();

            _userFactors = userIds.ToDictionary(
                id => id,
                id => Enumerable.Range(0, LatentDimensions).Select(_ => (rng.NextDouble() - 0.5) * 0.1).ToArray());

            _itemFactors = itemIds.ToDictionary(
                id => id,
                id => Enumerable.Range(0, LatentDimensions).Select(_ => (rng.NextDouble() - 0.5) * 0.1).ToArray());

            for (int iter = 0; iter < Iterations; iter++)
            {
                double totalError = 0;
                int count = 0;

                foreach (var (uid, items) in _userItemMatrix)
                {
                    foreach (var (iid, rating) in items)
                    {
                        if (rating <= 0) continue;

                        var pred = PredictRating(uid, iid);
                        var error = rating - pred;
                        totalError += error * error;
                        count++;

                        var uf = _userFactors[uid];
                        var iff = _itemFactors[iid];

                        for (int k = 0; k < LatentDimensions; k++)
                        {
                            var ufk = uf[k];
                            uf[k] += LearningRate * (error * iff[k] - Regularization * uf[k]);
                            iff[k] += LearningRate * (error * ufk - Regularization * iff[k]);
                        }
                    }
                }

                if (count > 0)
                {
                    var rmse = Math.Sqrt(totalError / count);
                    _logger.LogDebug("MatrixFactorization iteration {Iter}: RMSE = {Rmse:F4}", iter + 1, rmse);
                }
            }

            _isTrained = true;
            _logger.LogInformation("MatrixFactorization model trained with {UserCount} users and {ItemCount} items",
                _userFactors.Count, _itemFactors.Count);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to train MatrixFactorization model");
            _isTrained = false;
        }
    }

    public async Task<List<MaterialFactorRecommendation>> RecommendForEmployeeAsync(int employeeId, int topN = 3)
    {
        if (!_isTrained)
        {
            await TrainModelAsync();
        }

        if (!_isTrained || _userFactors.Count == 0)
        {
            return await FallbackRecommendationAsync(employeeId, topN);
        }

        try
        {
            var employee = await _context.Employees.FirstOrDefaultAsync(e => e.Id == employeeId);
            if (employee == null) return new List<MaterialFactorRecommendation>();

            var materiels = await _context.Materiels
                .Where(m => !m.IsDeleted)
                .ToListAsync();

            var predictions = new List<MaterialFactorRecommendation>();

            foreach (var mat in materiels)
            {
                double score;
                if (_userFactors.ContainsKey(employeeId))
                {
                    score = PredictRating(employeeId, mat.Id);
                }
                else
                {
                    score = await PredictForNewUserAsync(employee, mat);
                }

                var reason = score > 0.5
                    ? $"Recommended because: {employee.Post} role + {mat.Type} compatibility"
                    : $"Compatible with {employee.Service} department needs";

                predictions.Add(new MaterialFactorRecommendation
                {
                    MaterielId = mat.Id,
                    MaterielName = mat.MaterielName,
                    MaterielType = mat.Type,
                    PredictedScore = score,
                    Reason = reason
                });
            }

            return predictions
                .Where(p => p.PredictedScore > 0.1)
                .OrderByDescending(p => p.PredictedScore)
                .Take(topN)
                .ToList();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to recommend materials for employee {EmployeeId}", employeeId);
            return await FallbackRecommendationAsync(employeeId, topN);
        }
    }

    private double PredictRating(int userId, int itemId)
    {
        if (!_userFactors.ContainsKey(userId) || !_itemFactors.ContainsKey(itemId))
            return 0;

        var uf = _userFactors[userId];
        var iff = _itemFactors[itemId];
        double dot = 0;
        for (int k = 0; k < LatentDimensions; k++)
            dot += uf[k] * iff[k];

        return Sigmoid(dot);
    }

    private async Task<double> PredictForNewUserAsync(Employee employee, Materiel materiel)
    {
        var similarUsers = _userItemMatrix.Keys
            .Where(uid => uid != employee.Id)
            .ToList();

        if (similarUsers.Count == 0) return 0.3;

        var similarEmployees = await _context.Employees
            .Where(e => similarUsers.Contains(e.Id))
            .ToListAsync();

        var sameService = similarEmployees
            .Where(e => e.Service == employee.Service)
            .Select(e => e.Id)
            .ToList();

        var samePost = similarEmployees
            .Where(e => e.Post == employee.Post)
            .Select(e => e.Id)
            .ToList();

        var candidateIds = sameService.Union(samePost).ToList();
        if (candidateIds.Count == 0) candidateIds = similarUsers.Take(5).ToList();

        var scores = candidateIds
            .Select(uid => _userItemMatrix.ContainsKey(uid) && _userItemMatrix[uid].ContainsKey(materiel.Id)
                ? _userItemMatrix[uid][materiel.Id]
                : 0.0)
            .ToList();

        return scores.Count > 0 ? Sigmoid(scores.Average()) : 0.2;
    }

    private void NormalizeRatings()
    {
        foreach (var uid in _userItemMatrix.Keys)
        {
            var ratings = _userItemMatrix[uid].Values.ToList();
            if (ratings.Count == 0) continue;
            var max = ratings.Max();
            if (max > 0)
            {
                var keys = _userItemMatrix[uid].Keys.ToList();
                foreach (var k in keys)
                    _userItemMatrix[uid][k] /= max;
            }
        }
    }

    private static double Sigmoid(double x) => 1.0 / (1.0 + Math.Exp(-x));

    private async Task<List<MaterialFactorRecommendation>> FallbackRecommendationAsync(int employeeId, int topN)
    {
        var employee = await _context.Employees.FirstOrDefaultAsync(e => e.Id == employeeId);
        if (employee == null) return new List<MaterialFactorRecommendation>();

        var similarEmpIds = await _context.Employees
            .Where(e => !e.IsDeleted && e.Id != employeeId &&
                        (e.Service == employee.Service || e.Post == employee.Post))
            .Select(e => e.Id)
            .ToListAsync();

        similarEmpIds.Add(employeeId);

        var materielCounts = await _context.AssignmentMateriels
            .Include(am => am.Assignment)
            .Include(am => am.Materiel)
            .Where(am => similarEmpIds.Contains(am.Assignment.AssignedTo ?? 0) && !am.Assignment.IsDeleted)
            .GroupBy(am => new { am.MaterielId, am.Materiel.MaterielName, am.Materiel.Type })
            .OrderByDescending(g => g.Count())
            .Take(topN)
            .ToListAsync();

        return materielCounts.Select(g => new MaterialFactorRecommendation
        {
            MaterielId = g.Key.MaterielId,
            MaterielName = g.Key.MaterielName,
            MaterielType = g.Key.Type,
            PredictedScore = 0.7,
            Reason = $"Recommended because: {employee.Post} role + {g.Key.Type} compatibility"
        }).ToList();
    }
}
