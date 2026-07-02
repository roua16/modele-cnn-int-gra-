namespace ITStockM.Application.Common.DTOs.LifecycleDashboard
{
    /// <summary>
    /// Represents a single asset with its health prediction and lifecycle information.
    /// Used for displaying prediction cards in the dashboard.
    /// </summary>
    public class AssetPredictionDetailDto
    {
        public int AssetId { get; set; }
        public string AssetName { get; set; } = "";
        public string Category { get; set; } = "";
        public string Department { get; set; } = "";
        public string? AssignedEmployee { get; set; }
        public string? Manufacturer { get; set; }
        public string? Model { get; set; }
        public string? SerialNumber { get; set; }
        
        public DateTime? PurchaseDate { get; set; }
        public DateTime? WarrantyExpiration { get; set; }
        public string CurrentLifecycleStage { get; set; } = "";
        
        public decimal HealthScore { get; set; } // 0-100
        public string HealthStatus { get; set; } = ""; // Good, Warning, Critical
        public double RemainingUsefulLifeMonths { get; set; }
        
        public decimal FailureProbability { get; set; } // 0-100
        public decimal PredictionConfidence { get; set; } // 0-100
        public DateTime? PredictedFailureDate { get; set; }
        public DateTime? RecommendedReplacementDate { get; set; }
        
        public decimal? EstimatedMaintenanceCost { get; set; }
        public decimal? EstimatedReplacementCost { get; set; }
        
        public string PriorityLevel { get; set; } = ""; // Low, Medium, High, Critical
        public string RiskLevel { get; set; } = ""; // Green, Yellow, Orange, Red
        public string? Recommendation { get; set; }
        
        public List<string> ExplanationFactors { get; set; } = new();
        public DateTime LastPredictionDate { get; set; } = DateTime.UtcNow;
    }
}
