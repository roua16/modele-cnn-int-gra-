using ITStockM.Application.Common.Interfaces;
using ITStockM.Data;
using ITStockM.Domain.Entities;
using ITStockM.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ITStockM.Infrastructure.Services
{
    public class DecisionAnalyticsService : IDecisionAnalyticsService
    {
        private readonly ITStockManagmentContext _context;
        private readonly ILogger<DecisionAnalyticsService> _logger;

        public DecisionAnalyticsService(ITStockManagmentContext context, ILogger<DecisionAnalyticsService> logger)
        {
            _context = context;
            _logger = logger;
        }

        public async Task<DecisionDashboardData> GetDashboardDataAsync()
        {
            var health = await GetHealthDistributionAsync();
            var maintenance = await GetMaintenanceAnalyticsAsync();
            var anomalies = await GetAnomalySummaryAsync();
            var recommendations = await GetRecommendationSummaryAsync();

            var recentPredictions = await _context.Set<AssetPrediction>()
                .Include(p => p.Materiel)
                .OrderByDescending(p => p.CalculatedAt)
                .Take(10)
                .ToListAsync();

            var recentAlerts = await _context.Set<AnomalyAlert>()
                .Include(a => a.Materiel)
                .Where(a => !a.IsResolved)
                .OrderByDescending(a => a.DetectedAt)
                .Take(10)
                .ToListAsync();

            var topRecommendations = await _context.Set<EquipmentRecommendation>()
                .Include(r => r.Materiel)
                .Where(r => !r.IsApplied)
                .OrderBy(r => r.Priority == RecommendationPriority.High ? 0 :
                             r.Priority == RecommendationPriority.Medium ? 1 : 2)
                .ThenByDescending(r => r.GeneratedAt)
                .Take(10)
                .ToListAsync();

            return new DecisionDashboardData
            {
                HealthDistribution = health,
                MaintenanceAnalytics = maintenance,
                AnomalySummary = anomalies,
                RecommendationSummary = recommendations,
                RecentPredictions = recentPredictions,
                RecentAlerts = recentAlerts,
                TopRecommendations = topRecommendations
            };
        }

        public async Task<HealthDistribution> GetHealthDistributionAsync()
        {
            var materiels = await _context.Set<Materiel>()
                .Where(m => !m.IsDeleted)
                .ToListAsync();

            var withScores = materiels.Where(m => m.CurrentHealthScore.HasValue).ToList();

            return new HealthDistribution
            {
                TotalAssets = materiels.Count,
                AverageHealthScore = withScores.Count > 0 ? withScores.Average(m => m.CurrentHealthScore!.Value) : 0,
                ExcellentCount = withScores.Count(m => m.CurrentHealthScore >= 90),
                GoodCount = withScores.Count(m => m.CurrentHealthScore >= 75 && m.CurrentHealthScore < 90),
                AverageCount = withScores.Count(m => m.CurrentHealthScore >= 50 && m.CurrentHealthScore < 75),
                PoorCount = withScores.Count(m => m.CurrentHealthScore >= 25 && m.CurrentHealthScore < 50),
                CriticalCount = withScores.Count(m => m.CurrentHealthScore < 25)
            };
        }

        public async Task<MaintenanceAnalytics> GetMaintenanceAnalyticsAsync()
        {
            var tickets = await _context.Set<MaintenanceTicket>()
                .Where(t => !t.IsDeleted)
                .ToListAsync();

            return new MaintenanceAnalytics
            {
                TotalTickets = tickets.Count,
                OpenTickets = tickets.Count(t => t.Status == "Open" || t.Status == "InProgress"),
                AverageCostPerTicket = tickets.Count > 0 ? tickets.Average(t => t.Cost ?? 0) : 0,
                TotalMaintenanceCost = tickets.Sum(t => t.Cost ?? 0),
                TicketsByType = tickets.GroupBy(t => t.Priority ?? "Unknown")
                    .ToDictionary(g => g.Key, g => g.Count())
            };
        }

        public async Task<AnomalySummary> GetAnomalySummaryAsync()
        {
            var alerts = await _context.Set<AnomalyAlert>()
                .Where(a => !a.IsDeleted)
                .ToListAsync();

            return new AnomalySummary
            {
                TotalAlerts = alerts.Count,
                ActiveAlerts = alerts.Count(a => !a.IsResolved),
                CriticalAlerts = alerts.Count(a => a.Severity == AlertSeverity.Critical && !a.IsResolved),
                AlertsByType = alerts.Where(a => !a.IsResolved)
                    .GroupBy(a => a.AlertType)
                    .ToDictionary(g => g.Key, g => g.Count())
            };
        }

        public async Task<RecommendationSummary> GetRecommendationSummaryAsync()
        {
            var recommendations = await _context.Set<EquipmentRecommendation>()
                .Where(r => !r.IsDeleted)
                .ToListAsync();

            return new RecommendationSummary
            {
                TotalRecommendations = recommendations.Count,
                PendingCount = recommendations.Count(r => !r.IsApplied),
                TotalEstimatedCost = recommendations.Where(r => !r.IsApplied).Sum(r => r.ExpectedCost ?? 0),
                ByPriority = recommendations.Where(r => !r.IsApplied)
                    .GroupBy(r => r.Priority)
                    .ToDictionary(g => g.Key, g => g.Count())
            };
        }
    }
}
