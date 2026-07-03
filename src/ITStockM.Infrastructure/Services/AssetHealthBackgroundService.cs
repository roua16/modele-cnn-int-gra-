using ITStockM.Application.Common.Interfaces;
using ITStockM.Data;
using ITStockM.Domain.Entities;
using ITStockM.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ITStockM.Infrastructure.Services
{
    public class AssetHealthBackgroundService : BackgroundService
    {
        private readonly IServiceProvider _serviceProvider;
        private readonly ILogger<AssetHealthBackgroundService> _logger;

        public AssetHealthBackgroundService(IServiceProvider serviceProvider, ILogger<AssetHealthBackgroundService> logger)
        {
            _serviceProvider = serviceProvider;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("AssetHealthBackgroundService started");

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = _serviceProvider.CreateScope();
                    var context = scope.ServiceProvider.GetRequiredService<ITStockManagmentContext>();

                    await RecalculateHealthScoresAsync(context, stoppingToken);

                    _logger.LogInformation("Health scores recalculated successfully");
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error recalculating health scores");
                }

                await Task.Delay(TimeSpan.FromHours(24), stoppingToken);
            }
        }

        public async Task RecalculateHealthScoresAsync(ITStockManagmentContext context, CancellationToken ct = default)
        {
            var materiels = await context.Set<Materiel>()
                .Include(m => m.MaintenanceTickets)
                .Include(m => m.AssetPredictions)
                .Where(m => !m.IsDeleted)
                .ToListAsync(ct);

            foreach (var materiel in materiels)
            {
                var score = ComputeHealthScore(materiel);
                materiel.CurrentHealthScore = score;

                var prediction = new AssetPrediction
                {
                    MaterielId = materiel.Id,
                    CalculatedAt = DateTime.UtcNow,
                    HealthScore = score,
                    HealthStatus = HealthStatus.FromScore(score),
                    PredictedFailureDate = PredictFailureDate(materiel, score),
                    RecommendedReplacementDate = PredictReplacementDate(materiel, score),
                    RecommendationReason = GenerateRecommendationReason(materiel, score),
                    EstimatedReplacementCost = EstimateReplacementCost(materiel)
                };

                context.Set<AssetPrediction>().Add(prediction);
            }

            await context.SaveChangesAsync(ct);
        }

        private static decimal ComputeHealthScore(Materiel m)
        {
            var score = 100m;

            if (m.PurchaseDate == null)
                return score;

            var now = DateTime.UtcNow;
            var ageMonths = (decimal)(now - m.PurchaseDate.Value).TotalDays / 30.44m;
            var lifetimeMonths = m.ExpectedLifetimeMonths ?? 48;

            var ageRatio = ageMonths / lifetimeMonths;
            score -= ageRatio * 30m;

            if (m.Warranty < now)
                score -= 15m;
            else
            {
                var warrantyMonthsLeft = (decimal)(m.Warranty - now).TotalDays / 30.44m;
                if (warrantyMonthsLeft < 3)
                    score -= 10m;
                else if (warrantyMonthsLeft < 6)
                    score -= 5m;
            }

            if (m.MaintenanceTickets != null && m.MaintenanceTickets.Count > 0)
            {
                var tickets = m.MaintenanceTickets.ToList();
                var totalCost = tickets.Sum(t => t.Cost ?? 0m);

                var criticalCount = tickets.Count(t =>
                    string.Equals(t.Priority, TicketPriority.Critical, StringComparison.OrdinalIgnoreCase));
                var highCount = tickets.Count(t =>
                    string.Equals(t.Priority, TicketPriority.High, StringComparison.OrdinalIgnoreCase));

                score -= Math.Min(tickets.Count * 3m, 20m);
                score -= criticalCount * 8m;
                score -= highCount * 5m;

                var recentTickets = tickets.Count(t => t.ReportedAt > now.AddMonths(-3));
                score -= recentTickets * 10m;

                if (totalCost > 1000m)
                    score -= 10m;
                else if (totalCost > 500m)
                    score -= 5m;
                else if (totalCost > 200m)
                    score -= 2m;

                var lastMaintenance = tickets
                    .Where(t => t.ResolvedAt.HasValue)
                    .OrderByDescending(t => t.ResolvedAt)
                    .Select(t => t.ResolvedAt!.Value)
                    .FirstOrDefault();

                if (lastMaintenance == default)
                    score -= 10m;
                else
                {
                    var monthsSinceLastMaint = (decimal)(now - lastMaintenance).TotalDays / 30.44m;
                    if (monthsSinceLastMaint > 12)
                        score -= 10m;
                    else if (monthsSinceLastMaint > 6)
                        score -= 5m;
                }
            }

            return Math.Max(0, Math.Min(100, score));
        }

        private static DateTime? PredictFailureDate(Materiel m, decimal score)
        {
            if (score >= 75 || m.PurchaseDate == null)
                return null;

            var lifetimeMonths = m.ExpectedLifetimeMonths ?? 48;
            var ageMonths = (decimal)(DateTime.UtcNow - m.PurchaseDate.Value).TotalDays / 30.44m;
            var remainingMonths = lifetimeMonths - ageMonths;

            remainingMonths *= score / 100m;

            return DateTime.UtcNow.AddMonths(Math.Max(1, (int)remainingMonths));
        }

        private static DateTime? PredictReplacementDate(Materiel m, decimal score)
        {
            if (score >= 75 || m.PurchaseDate == null)
                return null;

            var failureDate = PredictFailureDate(m, score);
            return failureDate?.AddMonths(-1);
        }

        private static string? GenerateRecommendationReason(Materiel m, decimal score)
        {
            if (score >= 90) return "Asset is in excellent health. Continue regular preventive maintenance.";
            if (score >= 75) return "Asset is in good health. Schedule routine inspection.";
            if (score >= 50) return "Asset health is average. Plan maintenance review within 3 months.";
            if (score >= 25) return "Asset health is poor. Schedule repair and consider replacement planning.";
            return "Asset health is critical. Immediate intervention required. Plan for urgent replacement.";
        }

        private static decimal? EstimateReplacementCost(Materiel m)
        {
            return m switch
            {
                { Type: "Laptop" or "Laptops" } => 1500m,
                { Type: "Desktop" or "Desktops" } => 1200m,
                { Type: "Monitor" or "Monitors" } => 400m,
                { Type: "Server" or "Servers" } => 5000m,
                { Type: "Printer" or "Printers" } => 800m,
                { Type: "Phone" or "Phones" } => 300m,
                _ => 1000m
            };
        }
    }
}
