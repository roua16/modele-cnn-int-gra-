namespace ITStockM.Application.Common.DTOs.LifecycleDashboard
{
    /// <summary>
    /// Represents data for lifecycle distribution charts (Donut, Bar charts).
    /// Shows count and percentage of assets in each lifecycle stage.
    /// </summary>
    public class LifecycleDistributionDto
    {
        public string Stage { get; set; } = "";
        public int Count { get; set; }
        public decimal Percentage { get; set; }
        public string Color { get; set; } = "#3B82F6"; // Default color
    }
}
