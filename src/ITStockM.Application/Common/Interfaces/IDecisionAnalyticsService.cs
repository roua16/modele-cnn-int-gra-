namespace ITStockM.Application.Common.Interfaces
{
    public class HealthDistribution
    {
        public int ExcellentCount { get; set; }
        public int GoodCount { get; set; }
        public int AverageCount { get; set; }
        public int PoorCount { get; set; }
        public int CriticalCount { get; set; }
        public int TotalAssets { get; set; }
        public decimal AverageHealthScore { get; set; }
    }

    public class MaintenanceAnalytics
    {
        public int TotalTickets { get; set; }
        public int OpenTickets { get; set; }
        public decimal AverageCostPerTicket { get; set; }
        public decimal TotalMaintenanceCost { get; set; }
        public Dictionary<string, int> TicketsByType { get; set; } = new();
    }

    public class AnomalySummary
    {
        public int TotalAlerts { get; set; }
        public int ActiveAlerts { get; set; }
        public int CriticalAlerts { get; set; }
        public Dictionary<string, int> AlertsByType { get; set; } = new();
    }

    public class RecommendationSummary
    {
        public int TotalRecommendations { get; set; }
        public int PendingCount { get; set; }
        public decimal TotalEstimatedCost { get; set; }
        public Dictionary<string, int> ByPriority { get; set; } = new();
    }

    public class DecisionDashboardData
    {
        public HealthDistribution HealthDistribution { get; set; } = new();
        public MaintenanceAnalytics MaintenanceAnalytics { get; set; } = new();
        public AnomalySummary AnomalySummary { get; set; } = new();
        public RecommendationSummary RecommendationSummary { get; set; } = new();
        public List<Domain.Entities.AssetPrediction> RecentPredictions { get; set; } = new();
        public List<Domain.Entities.AnomalyAlert> RecentAlerts { get; set; } = new();
        public List<Domain.Entities.EquipmentRecommendation> TopRecommendations { get; set; } = new();
    }

    public interface IDecisionAnalyticsService
    {
        Task<DecisionDashboardData> GetDashboardDataAsync();
        Task<HealthDistribution> GetHealthDistributionAsync();
        Task<MaintenanceAnalytics> GetMaintenanceAnalyticsAsync();
        Task<AnomalySummary> GetAnomalySummaryAsync();
        Task<RecommendationSummary> GetRecommendationSummaryAsync();
    }
}
