using ITStockM.Application.Common.DTOs.LifecycleDashboard;

namespace ITStockM.Application.Common.Interfaces
{
    /// <summary>
    /// Service for fetching lifecycle dashboard metrics, predictions, and analytics.
    /// Aggregates data from asset lifecycle and health prediction services.
    /// </summary>
    public interface ILifecycleDashboardService
    {
        /// <summary>
        /// Gets executive dashboard metrics (KPIs).
        /// </summary>
        Task<DashboardMetricsDto> GetDashboardMetricsAsync(CancellationToken ct = default);

        /// <summary>
        /// Gets paginated asset predictions for the prediction center.
        /// </summary>
        Task<(List<AssetPredictionDetailDto> Assets, int TotalCount)> GetAssetPredictionsAsync(
            int pageNumber = 1,
            int pageSize = 20,
            string? searchTerm = null,
            string? filterByHealth = null,
            string? filterByRisk = null,
            CancellationToken ct = default);

        /// <summary>
        /// Gets lifecycle distribution data (count and percentage per stage).
        /// </summary>
        Task<List<LifecycleDistributionDto>> GetLifecycleDistributionAsync(CancellationToken ct = default);

        /// <summary>
        /// Gets health score distribution data for histogram/donut charts.
        /// </summary>
        Task<List<HealthDistributionDto>> GetHealthDistributionAsync(CancellationToken ct = default);

        /// <summary>
        /// Gets risk matrix data (probability vs impact for all assets).
        /// </summary>
        Task<List<RiskMatrixDataDto>> GetRiskMatrixDataAsync(CancellationToken ct = default);

        /// <summary>
        /// Gets budget forecast data for 12, 24, and 36 month periods.
        /// </summary>
        Task<List<BudgetForecastDto>> GetBudgetForecastAsync(CancellationToken ct = default);

        /// <summary>
        /// Gets AI-generated recommendations for asset management.
        /// </summary>
        Task<List<RecommendationDto>> GetRecommendationsAsync(
            string? priorityFilter = null,
            string? categoryFilter = null,
            CancellationToken ct = default);

        /// <summary>
        /// Gets detailed lifecycle history for a specific asset.
        /// </summary>
        Task<AssetPredictionDetailDto?> GetAssetDetailAsync(int assetId, CancellationToken ct = default);

        /// <summary>
        /// Gets health score evolution over time for a specific asset.
        /// </summary>
        Task<List<(DateTime Date, decimal Score)>> GetAssetHealthEvolutionAsync(
            int assetId,
            int monthsBack = 12,
            CancellationToken ct = default);

        /// <summary>
        /// Gets maintenance and failure trend data (last 12 months).
        /// </summary>
        Task<List<(DateTime Month, int MaintenanceCount, int FailureCount)>> GetMaintenanceFailureTrendAsync(
            CancellationToken ct = default);
    }
}
