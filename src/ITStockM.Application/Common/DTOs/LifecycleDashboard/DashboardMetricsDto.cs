namespace ITStockM.Application.Common.DTOs.LifecycleDashboard
{
    /// <summary>
    /// Executive dashboard metrics for the lifecycle prediction page.
    /// Aggregates key performance indicators for asset management.
    /// </summary>
    public class DashboardMetricsDto
    {
        /// <summary>Total number of IT assets in the system.</summary>
        public int TotalAssets { get; set; }

        /// <summary>Assets with health score >= 80.</summary>
        public int HealthyAssets { get; set; }

        /// <summary>Assets with health score between 50-79.</summary>
        public int WarningAssets { get; set; }

        /// <summary>Assets with health score < 50.</summary>
        public int CriticalAssets { get; set; }

        /// <summary>Assets currently under maintenance.</summary>
        public int AssetsUnderMaintenance { get; set; }

        /// <summary>Assets approaching end of life (warranty expires within 6 months).</summary>
        public int AssetsNearEndOfLife { get; set; }

        /// <summary>Assets with predicted failures within the next 3 months.</summary>
        public int PredictedFailuresInThreeMonths { get; set; }

        /// <summary>Average health score across all assets (0-100).</summary>
        public decimal AverageHealthScore { get; set; }

        /// <summary>Average confidence level of ML predictions (0-100).</summary>
        public decimal AverageConfidenceLevel { get; set; }

        /// <summary>Estimated replacement budget for assets predicted to fail.</summary>
        public decimal EstimatedReplacementBudget { get; set; }

        /// <summary>Estimated maintenance cost for assets in warning state.</summary>
        public decimal EstimatedMaintenanceCost { get; set; }

        /// <summary>Average remaining useful life across all assets (in months).</summary>
        public double AverageRemainingUsefulLifeMonths { get; set; }

        /// <summary>Percentage of assets with up-to-date warranties.</summary>
        public decimal WarrantyCoveragePercentage { get; set; }

        /// <summary>Total number of maintenance alerts.</summary>
        public int ActiveMaintenanceAlerts { get; set; }

        /// <summary>Timestamp when metrics were last calculated.</summary>
        public DateTime LastCalculated { get; set; } = DateTime.UtcNow;
    }
}
