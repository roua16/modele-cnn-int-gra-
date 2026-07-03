namespace ITStockM.Application.Common.DTOs.LifecycleDashboard
{
    /// <summary>
    /// Represents an AI recommendation for asset management actions.
    /// Examples: "Replace before October", "Battery health critical", etc.
    /// </summary>
    public class RecommendationDto
    {
        public int AssetId { get; set; }
        public string AssetName { get; set; } = "";
        public string Recommendation { get; set; } = "";
        public string Priority { get; set; } = ""; // Low, Medium, High, Critical
        public string Category { get; set; } = ""; // Maintenance, Replacement, Health, Warranty
        public DateTime TargetDate { get; set; }
        public decimal? EstimatedCost { get; set; }
        public List<string> Reasons { get; set; } = new();
    }
}
