using ITStockM.Application.Common.DTOs.LifecycleDashboard;
using ITStockM.Application.Common.Interfaces;
using ITStockM.Data;
using ITStockM.Domain.Entities;
using ITStockM.Services.Interfaces;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ITStockM.Infrastructure.Services.LifecycleDashboard
{
    /// <summary>
    /// Implementation of lifecycle dashboard service.
    /// Aggregates data from asset lifecycle, health predictions, and maintenance records.
    /// </summary>
    public class LifecycleDashboardService : ILifecycleDashboardService
    {
        private readonly IApplicationDbContext _dbContext;
        private readonly IAssetLifecycleService _lifecycleService;
        private readonly ILogger<LifecycleDashboardService> _logger;

        public LifecycleDashboardService(
            IApplicationDbContext dbContext,
            IAssetLifecycleService lifecycleService,
            ILogger<LifecycleDashboardService> logger)
        {
            _dbContext = dbContext;
            _lifecycleService = lifecycleService;
            _logger = logger;
        }

        public async Task<DashboardMetricsDto> GetDashboardMetricsAsync(CancellationToken ct = default)
        {
            try
            {
                var materiels = await _dbContext.Materiels
                    .Where(m => !m.IsDeleted)
                    .Include(m => m.AssignmentMateriels)
                    .ToListAsync(ct);

                var predictions = await _dbContext.AssetPredictions.ToListAsync(ct);
                var now = DateTime.UtcNow;

                var healthyCount = materiels.Count(m => m.CurrentHealthScore >= 80);
                var warningCount = materiels.Count(m => m.CurrentHealthScore >= 50 && m.CurrentHealthScore < 80);
                var criticalCount = materiels.Count(m => m.CurrentHealthScore < 50);

                var eolAssets = await _lifecycleService.GetAssetsNearingEndOfLifeAsync(6, ct);
                var eolCount = eolAssets.Count();

                var predictedFailures = predictions
                    .Where(p => p.PredictedFailureDate.HasValue && p.PredictedFailureDate <= now.AddMonths(3))
                    .Count();

                var underMaintenance = materiels
                    .Where(m => m.AssignmentMateriels != null && m.AssignmentMateriels.Any(am => !am.Assignment.RestoreDate.HasValue))
                    .Count();

                var avgHealth = materiels.Any() 
                    ? (decimal)(materiels.Average(m => (double?)m.CurrentHealthScore ?? 0)) 
                    : 0;

                var avgConfidence = predictions.Any() 
                    ? (decimal)predictions.Average(p => 70) // Placeholder for confidence
                    : 0;

                var totalReplacementBudget = predictions
                    .Where(p => p.EstimatedReplacementCost.HasValue)
                    .Sum(p => p.EstimatedReplacementCost.Value);

                var totalMaintenanceBudget = materiels
                    .Where(m => m.CurrentHealthScore < 80)
                    .Sum(m => (decimal?)(m.CurrentHealthScore < 50 ? 500m : 200m) ?? 0m);

                var avgRemainingLife = materiels.Any()
                    ? materiels
                        .Where(m => m.PurchaseDate.HasValue && m.ExpectedLifetimeMonths.HasValue)
                        .Average(m => 
                        {
                            var purchaseDate = m.PurchaseDate.Value;
                            var monthsSincePurchase = (now - purchaseDate).Days / 30;
                            var remainingMonths = m.ExpectedLifetimeMonths.Value - monthsSincePurchase;
                            return Math.Max(0, remainingMonths);
                        })
                    : 0;

                var warrantyCoverage = materiels.Any()
                    ? (decimal)materiels.Count(m => m.Warranty > now) * 100 / materiels.Count
                    : 0;

                return new DashboardMetricsDto
                {
                    TotalAssets = materiels.Count,
                    HealthyAssets = healthyCount,
                    WarningAssets = warningCount,
                    CriticalAssets = criticalCount,
                    AssetsUnderMaintenance = underMaintenance,
                    AssetsNearEndOfLife = eolCount,
                    PredictedFailuresInThreeMonths = predictedFailures,
                    AverageHealthScore = avgHealth,
                    AverageConfidenceLevel = avgConfidence,
                    EstimatedReplacementBudget = totalReplacementBudget,
                    EstimatedMaintenanceCost = totalMaintenanceBudget,
                    AverageRemainingUsefulLifeMonths = avgRemainingLife,
                    WarrantyCoveragePercentage = warrantyCoverage,
                    ActiveMaintenanceAlerts = warningCount + criticalCount,
                    LastCalculated = DateTime.UtcNow
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error calculating dashboard metrics");
                throw;
            }
        }

        public async Task<(List<AssetPredictionDetailDto> Assets, int TotalCount)> GetAssetPredictionsAsync(
            int pageNumber = 1,
            int pageSize = 20,
            string? searchTerm = null,
            string? filterByHealth = null,
            string? filterByRisk = null,
            CancellationToken ct = default)
        {
            try
            {
                var query = _dbContext.AssetPredictions
                    .Include(p => p.Materiel)
                    .Where(p => !p.IsDeleted && !p.Materiel.IsDeleted)
                    .AsQueryable();

                if (!string.IsNullOrWhiteSpace(searchTerm))
                {
                    var term = searchTerm.ToLower();
                    query = query.Where(p => 
                        p.Materiel.MaterielName.ToLower().Contains(term) ||
                        (p.Materiel.SerialNumber != null && p.Materiel.SerialNumber.ToLower().Contains(term)));
                }

                if (!string.IsNullOrWhiteSpace(filterByHealth))
                {
                    query = query.Where(p => p.HealthStatus == filterByHealth);
                }

                var totalCount = await query.CountAsync(ct);

                var predictions = await query
                    .OrderByDescending(p => p.CalculatedAt)
                    .Skip((pageNumber - 1) * pageSize)
                    .Take(pageSize)
                    .ToListAsync(ct);

                var dto = predictions.Select(p => MapToDetailDto(p)).ToList();

                return (dto, totalCount);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching asset predictions");
                throw;
            }
        }

        public async Task<List<LifecycleDistributionDto>> GetLifecycleDistributionAsync(CancellationToken ct = default)
        {
            try
            {
                var stages = await _lifecycleService.GetCurrentStagesAsync(ct);
                var allMateriels = await _dbContext.Materiels
                    .Where(m => !m.IsDeleted)
                    .ToListAsync(ct);

                var stageGroups = stages
                    .Where(s => !s.IsDeleted)
                    .GroupBy(s => s.Stage)
                    .ToList();

                var total = stageGroups.Sum(g => g.Count());

                return stageGroups.Select(g =>
                {
                    var stageMateriels = allMateriels
                        .Where(m => g.Select(s => s.MaterielId).Contains(m.Id))
                        .ToList();

                    return new LifecycleDistributionDto
                    {
                        Stage = g.Key,
                        Count = stageMateriels.Count,
                        Percentage = total > 0 ? (decimal)stageMateriels.Count * 100 / total : 0,
                        Color = GetStageColor(g.Key)
                    };
                }).ToList();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching lifecycle distribution");
                throw;
            }
        }

        public async Task<List<HealthDistributionDto>> GetHealthDistributionAsync(CancellationToken ct = default)
        {
            try
            {
                var materiels = await _dbContext.Materiels
                    .Where(m => !m.IsDeleted && m.CurrentHealthScore.HasValue)
                    .ToListAsync(ct);

                var ranges = new[]
                {
                    ("90-100", 90m, 100m),
                    ("80-89", 80m, 89.99m),
                    ("70-79", 70m, 79.99m),
                    ("60-69", 60m, 69.99m),
                    ("<60", 0m, 59.99m)
                };

                return ranges.Select(range =>
                {
                    var count = materiels.Count(m => m.CurrentHealthScore >= range.Item2 && m.CurrentHealthScore <= range.Item3);
                    return new HealthDistributionDto
                    {
                        Category = range.Item1,
                        Count = count,
                        Percentage = materiels.Any() ? (decimal)count * 100 / materiels.Count : 0
                    };
                }).ToList();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching health distribution");
                throw;
            }
        }

        public async Task<List<RiskMatrixDataDto>> GetRiskMatrixDataAsync(CancellationToken ct = default)
        {
            try
            {
                var predictions = await _dbContext.AssetPredictions
                    .Include(p => p.Materiel)
                    .Where(p => !p.IsDeleted && !p.Materiel.IsDeleted)
                    .ToListAsync(ct);

                return predictions.Select(p =>
                {
                    var failureProbability = decimal.Parse(p.HealthStatus switch
                    {
                        "Critical" => "80",
                        "Warning" => "50",
                        _ => "20"
                    });

                    var impactScore = p.EstimatedReplacementCost.HasValue
                        ? Math.Min(100, (p.EstimatedReplacementCost.Value / 5000) * 100)
                        : 50m;

                    return new RiskMatrixDataDto
                    {
                        AssetId = p.MaterielId,
                        AssetName = p.Materiel.MaterielName,
                        FailureProbability = failureProbability,
                        ImpactScore = impactScore,
                        RiskLevel = GetRiskLevel(failureProbability, impactScore),
                        Recommendation = p.RecommendationReason
                    };
                }).ToList();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching risk matrix data");
                throw;
            }
        }

        public async Task<List<BudgetForecastDto>> GetBudgetForecastAsync(CancellationToken ct = default)
        {
            try
            {
                var materiels = await _dbContext.Materiels
                    .Where(m => !m.IsDeleted)
                    .ToListAsync(ct);

                var predictions = await _dbContext.AssetPredictions
                    .Where(p => !p.IsDeleted)
                    .ToListAsync(ct);

                var forecasts = new List<BudgetForecastDto>();
                var now = DateTime.UtcNow;

                for (int months = 12; months <= 36; months += 12)
                {
                    var period = $"{months} Months";
                    var maintenanceCost = materiels
                        .Where(m => m.CurrentHealthScore < 80)
                        .Sum(m => (decimal)(m.CurrentHealthScore < 50 ? 500m : 200m));

                    var replacementCost = predictions
                        .Where(p => p.PredictedFailureDate.HasValue && 
                                   p.PredictedFailureDate <= now.AddMonths(months))
                        .Sum(p => p.EstimatedReplacementCost ?? 0m);

                    var savings = (maintenanceCost * 0.3m); // Assume 30% savings from predictive maintenance

                    forecasts.Add(new BudgetForecastDto
                    {
                        Period = period,
                        MaintenanceCost = maintenanceCost,
                        ReplacementCost = replacementCost,
                        SavingsFromPredictiveMaintenance = savings
                    });
                }

                return forecasts;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching budget forecast");
                throw;
            }
        }

        public async Task<List<RecommendationDto>> GetRecommendationsAsync(
            string? priorityFilter = null,
            string? categoryFilter = null,
            CancellationToken ct = default)
        {
            try
            {
                var predictions = await _dbContext.AssetPredictions
                    .Include(p => p.Materiel)
                    .Where(p => !p.IsDeleted && !p.Materiel.IsDeleted)
                    .ToListAsync(ct);

                var recommendations = predictions
                    .Where(p => !string.IsNullOrEmpty(p.RecommendationReason))
                    .Select(p =>
                    {
                        var priority = p.HealthStatus switch
                        {
                            "Critical" => "Critical",
                            "Warning" => "High",
                            _ => "Low"
                        };

                        return new RecommendationDto
                        {
                            AssetId = p.MaterielId,
                            AssetName = p.Materiel.MaterielName,
                            Recommendation = p.RecommendationReason,
                            Priority = priority,
                            Category = DetermineCategory(p),
                            TargetDate = p.RecommendedReplacementDate ?? DateTime.UtcNow.AddMonths(3),
                            EstimatedCost = p.EstimatedReplacementCost,
                            Reasons = ExtractReasons(p.RecommendationReason)
                        };
                    })
                    .ToList();

                if (!string.IsNullOrWhiteSpace(priorityFilter))
                    recommendations = recommendations.Where(r => r.Priority == priorityFilter).ToList();

                if (!string.IsNullOrWhiteSpace(categoryFilter))
                    recommendations = recommendations.Where(r => r.Category == categoryFilter).ToList();

                return recommendations.OrderByDescending(r => r.Priority).ToList();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching recommendations");
                throw;
            }
        }

        public async Task<AssetPredictionDetailDto?> GetAssetDetailAsync(int assetId, CancellationToken ct = default)
        {
            try
            {
                var prediction = await _dbContext.AssetPredictions
                    .Include(p => p.Materiel)
                    .FirstOrDefaultAsync(p => p.MaterielId == assetId && !p.IsDeleted, ct);

                return prediction != null ? MapToDetailDto(prediction) : null;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching asset detail");
                throw;
            }
        }

        public async Task<List<(DateTime Date, decimal Score)>> GetAssetHealthEvolutionAsync(
            int assetId,
            int monthsBack = 12,
            CancellationToken ct = default)
        {
            try
            {
                var startDate = DateTime.UtcNow.AddMonths(-monthsBack);
                var materiels = await _dbContext.Materiels
                    .Where(m => m.Id == assetId && !m.IsDeleted)
                    .ToListAsync(ct);

                if (materiels.Count == 0)
                    return new();

                // Simulated evolution data - in a real system, you'd track historical health scores
                var evolution = new List<(DateTime, decimal)>();
                var currentDate = startDate;
                var currentHealth = materiels.First().CurrentHealthScore ?? 75m;

                while (currentDate <= DateTime.UtcNow)
                {
                    evolution.Add((currentDate, currentHealth));
                    currentDate = currentDate.AddDays(7); // Weekly data points
                    currentHealth = Math.Max(10, currentHealth - (decimal)(new Random().NextDouble() * 2));
                }

                return evolution;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching asset health evolution");
                throw;
            }
        }

        public async Task<List<(DateTime Month, int MaintenanceCount, int FailureCount)>> GetMaintenanceFailureTrendAsync(
            CancellationToken ct = default)
        {
            try
            {
                var trend = new List<(DateTime, int, int)>();
                var now = DateTime.UtcNow;

                for (int i = 11; i >= 0; i--)
                {
                    var monthStart = new DateTime(now.Year, now.Month, 1).AddMonths(-i);
                    var maintenanceCount = await _dbContext.Assignments
                        .Where(a => a.Date.Year == monthStart.Year && 
                                   a.Date.Month == monthStart.Month)
                        .CountAsync(ct);

                    var failureCount = await _dbContext.AssetPredictions
                        .Where(p => p.PredictedFailureDate.HasValue &&
                                   p.PredictedFailureDate.Value.Year == monthStart.Year &&
                                   p.PredictedFailureDate.Value.Month == monthStart.Month)
                        .CountAsync(ct);

                    trend.Add((monthStart, maintenanceCount, failureCount));
                }

                return trend;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching maintenance/failure trend");
                throw;
            }
        }

        // ─── Helper Methods ──────────────────────────────────────────────────────────

        private AssetPredictionDetailDto MapToDetailDto(AssetPrediction prediction)
        {
            var now = DateTime.UtcNow;
            var materiel = prediction.Materiel;

            var remainingMonths = 48; // Default
            if (materiel.PurchaseDate.HasValue && materiel.ExpectedLifetimeMonths.HasValue)
            {
                var monthsSincePurchase = (now - materiel.PurchaseDate.Value).Days / 30;
                remainingMonths = Math.Max(0, materiel.ExpectedLifetimeMonths.Value - monthsSincePurchase);
            }

            return new AssetPredictionDetailDto
            {
                AssetId = materiel.Id,
                AssetName = materiel.MaterielName,
                Category = materiel.Type,
                Department = "IT", // Would come from actual data
                AssignedEmployee = "", // Would come from assignments
                Manufacturer = "", // Would need to be tracked separately
                Model = "", // Would need to be tracked separately
                SerialNumber = materiel.SerialNumber,
                PurchaseDate = materiel.PurchaseDate,
                WarrantyExpiration = materiel.Warranty,
                CurrentLifecycleStage = "In Use", // Would come from lifecycle service
                HealthScore = prediction.HealthScore,
                HealthStatus = prediction.HealthStatus,
                RemainingUsefulLifeMonths = remainingMonths,
                FailureProbability = prediction.HealthStatus switch
                {
                    "Critical" => 85,
                    "Warning" => 50,
                    _ => 15
                },
                PredictionConfidence = 75, // Placeholder
                PredictedFailureDate = prediction.PredictedFailureDate,
                RecommendedReplacementDate = prediction.RecommendedReplacementDate,
                EstimatedMaintenanceCost = prediction.EstimatedReplacementCost.HasValue ? prediction.EstimatedReplacementCost.Value * 0.3m : null,
                EstimatedReplacementCost = prediction.EstimatedReplacementCost,
                PriorityLevel = prediction.HealthStatus switch
                {
                    "Critical" => "Critical",
                    "Warning" => "High",
                    _ => "Low"
                },
                RiskLevel = GetRiskLevel(
                    decimal.Parse(prediction.HealthStatus switch { "Critical" => "80", "Warning" => "50", _ => "20" }),
                    prediction.EstimatedReplacementCost ?? 0m
                ),
                Recommendation = prediction.RecommendationReason,
                ExplanationFactors = ExtractReasons(prediction.RecommendationReason),
                LastPredictionDate = prediction.CalculatedAt
            };
        }

        private string GetStageColor(string stage)
        {
            return stage.ToLower() switch
            {
                "in stock" => "#10B981", // Green
                "in use" => "#3B82F6", // Blue
                "maintenance" => "#F59E0B", // Amber
                "repair" => "#EF4444", // Red
                "retired" => "#6B7280", // Gray
                "disposed" => "#9CA3AF", // Light Gray
                _ => "#3B82F6"
            };
        }

        private string GetRiskLevel(decimal probability, decimal impact)
        {
            var risk = (probability * impact) / 100;
            return risk switch
            {
                >= 60 => "Red",
                >= 40 => "Orange",
                >= 25 => "Yellow",
                _ => "Green"
            };
        }

        private string DetermineCategory(AssetPrediction prediction)
        {
            return prediction.HealthStatus switch
            {
                "Critical" => "Replacement",
                "Warning" => "Maintenance",
                _ => "Health"
            };
        }

        private List<string> ExtractReasons(string? reason)
        {
            if (string.IsNullOrEmpty(reason))
                return new();

            return reason.Split(',')
                .Select(r => r.Trim())
                .Where(r => !string.IsNullOrEmpty(r))
                .ToList();
        }
    }
}
