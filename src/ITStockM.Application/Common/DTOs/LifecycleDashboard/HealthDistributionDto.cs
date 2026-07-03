namespace ITStockM.Application.Common.DTOs.LifecycleDashboard
{
    /// <summary>
    /// Represents health distribution data for charts showing health scores grouped by ranges.
    /// </summary>
    public class HealthDistributionDto
    {
        public string Category { get; set; } = ""; // e.g., "90-100", "80-89", "70-79", etc.
        public int Count { get; set; }
        public decimal Percentage { get; set; }
    }
}
