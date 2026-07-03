namespace ITStockM.Application.Common.DTOs.LifecycleDashboard
{
    /// <summary>
    /// Represents a risk matrix data point (Probability vs Impact).
    /// Used for 2D risk visualization.
    /// </summary>
    public class RiskMatrixDataDto
    {
        public int AssetId { get; set; }
        public string AssetName { get; set; } = "";
        public decimal FailureProbability { get; set; } // 0-100 (Y-axis)
        public decimal ImpactScore { get; set; } // 0-100 (X-axis)
        public string RiskLevel { get; set; } = ""; // Green, Yellow, Orange, Red
        public string? Recommendation { get; set; }
    }
}
