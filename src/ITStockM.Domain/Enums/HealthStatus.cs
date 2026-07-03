namespace ITStockM.Domain.Enums
{
    public static class HealthStatus
    {
        public const string Excellent = "Excellent";
        public const string Good = "Good";
        public const string Average = "Average";
        public const string Poor = "Poor";
        public const string Critical = "Critical";

        public static string FromScore(decimal score) => score switch
        {
            >= 90 => Excellent,
            >= 75 => Good,
            >= 50 => Average,
            >= 25 => Poor,
            _     => Critical
        };

        public static string ToColor(string status) => status switch
        {
            Excellent => "#10b981",
            Good => "#3b82f6",
            Average => "#f59e0b",
            Poor => "#f97316",
            Critical => "#ef4444",
            _ => "#94a3b8"
        };

        public static (string CssClass, string BadgeClass, string ProgressClass) GetClasses(string status)
        {
            var baseClass = status.ToLowerInvariant();
            return ($"health-{baseClass}", $"badge-{baseClass}", $"progress-{baseClass}");
        }
    }
}
