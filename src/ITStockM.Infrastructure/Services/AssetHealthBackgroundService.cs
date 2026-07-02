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

            var ageMonths = (decimal)(DateTime.UtcNow - m.PurchaseDate.Value).TotalDays / 30.44m;
            var lifetimeMonths = m.ExpectedLifetimeMonths ?? 48;

            var ageRatio = ageMonths / lifetimeMonths;
            score -= ageRatio * 30m;

            if (m.Warranty < DateTime.UtcNow)
                score -= 10m;
            else
            {
                var warrantyMonthsLeft = (decimal)(m.Warranty - DateTime.UtcNow).TotalDays / 30.44m;
                if (warrantyMonthsLeft < 6)
                    score -= 5m;
            }

            var ticketCount = m.MaintenanceTickets?.Count ?? 0;
            score -= ticketCount * 5m;
            if (ticketCount > 0 && m.MaintenanceTickets != null)
            {
                var recentTickets = m.MaintenanceTickets
                    .Count(t => t.ReportedAt > DateTime.UtcNow.AddMonths(-6));
                score -= recentTickets * 8m;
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
            if (score >= 60 || m.PurchaseDate == null)
                return null;

            var failureDate = PredictFailureDate(m, score);
            return failureDate?.AddMonths(-1);
        }

        private static string? GenerateRecommendationReason(Materiel m, decimal score)
        {
            if (score >= 75) return "Asset is in good health. Continue regular maintenance.";
            if (score >= 45) return "Asset health is fair. Consider maintenance review within 3 months.";
            return "Asset health is poor. Plan for replacement soon.";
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
