namespace ITStockM.Domain.Enums
{
    public static class TicketPriority
    {
        public const string Low = "Low";
        public const string Medium = "Medium";
        public const string High = "High";
        public const string Critical = "Critical";

        public static readonly IReadOnlyList<string> All = new[]
        {
            Low, Medium, High, Critical
        };
    }
}
