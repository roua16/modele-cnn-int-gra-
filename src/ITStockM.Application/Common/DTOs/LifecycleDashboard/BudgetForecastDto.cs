namespace ITStockM.Application.Common.DTOs.LifecycleDashboard
{
    /// <summary>
    /// Represents budget forecast data for cost planning.
    /// Shows maintenance vs replacement costs over time periods.
    /// </summary>
    public class BudgetForecastDto
    {
        public string Period { get; set; } = ""; // e.g., "Month 1", "Q1", "2024 Q1"
        public decimal MaintenanceCost { get; set; }
        public decimal ReplacementCost { get; set; }
        public decimal SavingsFromPredictiveMaintenance { get; set; }
    }
}
