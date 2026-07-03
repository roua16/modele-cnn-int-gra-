using ITStockM.Application.Common.Interfaces;
using ITStockM.Data;
using ITStockM.Domain.Entities;
using ITStockM.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ITStockM.Infrastructure.Services
{
    public class RecommendationEngineService : IRecommendationEngine
    {
        private readonly ITStockManagmentContext _context;
        private readonly ILogger<RecommendationEngineService> _logger;

        public RecommendationEngineService(ITStockManagmentContext context, ILogger<RecommendationEngineService> logger)
        {
            _context = context;
            _logger = logger;
        }

        public async Task<List<EquipmentRecommendation>> GenerateRecommendationsAsync(CancellationToken ct = default)
        {
            var recommendations = new List<EquipmentRecommendation>();

            var materiels = await _context.Set<Materiel>()
                .Include(m => m.MaintenanceTickets)
                .Include(m => m.AssetPredictions.OrderByDescending(p => p.CalculatedAt).Take(1))
                .Where(m => !m.IsDeleted)
                .ToListAsync(ct);

            foreach (var materiel in materiels)
            {
                var rec = await RecommendReplaceOrMaintainAsync(materiel, ct);
                if (rec != null) recommendations.Add(rec);

                rec = await RecommendMonitorAsync(materiel, ct);
                if (rec != null) recommendations.Add(rec);

                rec = await RecommendUpgradeAsync(materiel, ct);
                if (rec != null) recommendations.Add(rec);

                rec = await RecommendRetireAsync(materiel, ct);
                if (rec != null) recommendations.Add(rec);
            }

            return recommendations;
        }

        public async Task<List<EquipmentRecommendation>> GetActiveRecommendationsAsync(int? materielId = null)
        {
            var query = _context.Set<EquipmentRecommendation>()
                .Include(r => r.Materiel)
                .Where(r => !r.IsApplied && !r.Materiel.IsDeleted);

            if (materielId.HasValue)
                query = query.Where(r => r.MaterielId == materielId.Value);

            return await query.OrderByDescending(r => r.Priority)
                .ThenByDescending(r => r.GeneratedAt)
                .ToListAsync();
        }

        public async Task ApplyRecommendationAsync(int recommendationId)
        {
            var rec = await _context.Set<EquipmentRecommendation>().FindAsync(recommendationId);
            if (rec == null) return;

            rec.IsApplied = true;
            await _context.SaveChangesAsync();
        }

        public async Task DismissRecommendationAsync(int recommendationId)
        {
            var rec = await _context.Set<EquipmentRecommendation>().FindAsync(recommendationId);
            if (rec == null) return;

            _context.Set<EquipmentRecommendation>().Remove(rec);
            await _context.SaveChangesAsync();
        }

        private async Task<EquipmentRecommendation?> RecommendReplaceOrMaintainAsync(Materiel m, CancellationToken ct)
        {
            var latestPrediction = m.AssetPredictions?.OrderByDescending(p => p.CalculatedAt).FirstOrDefault();
            var healthScore = m.CurrentHealthScore ?? 100;

            if (healthScore >= 75)
                return null;

            var existing = await _context.Set<EquipmentRecommendation>()
                .AnyAsync(r => r.MaterielId == m.Id
                    && (r.RecommendationType == "Replace" || r.RecommendationType == "Maintain")
                    && !r.IsApplied, ct);

            if (existing) return null;

            if (healthScore < 45)
            {
                return new EquipmentRecommendation
                {
                    MaterielId = m.Id,
                    RecommendationType = "Replace",
                    Priority = RecommendationPriority.High,
                    Title = $"Replace {m.MaterielName}",
                    Description = $"{m.MaterielName} has a health score of {healthScore:F1}/100. " +
                        $"{(latestPrediction?.PredictedFailureDate != null ? $"Predicted failure: {latestPrediction.PredictedFailureDate:d}. " : "")}" +
                        "Replacement is recommended to avoid operational disruption.",
                    ExpectedCost = latestPrediction?.EstimatedReplacementCost ?? 1000m,
                    ExpectedBenefit = "Restore full operational reliability, eliminate recurring maintenance costs.",
                    GeneratedAt = DateTime.UtcNow
                };
            }

            return new EquipmentRecommendation
            {
                MaterielId = m.Id,
                RecommendationType = "Maintain",
                Priority = RecommendationPriority.Medium,
                Title = $"Schedule maintenance for {m.MaterielName}",
                Description = $"{m.MaterielName} has a health score of {healthScore:F1}/100. " +
                    "Scheduled maintenance is recommended to prevent further degradation.",
                ExpectedCost = 300m,
                ExpectedBenefit = "Extend asset lifespan, prevent costly emergency repairs.",
                GeneratedAt = DateTime.UtcNow
            };
        }

        private async Task<EquipmentRecommendation?> RecommendMonitorAsync(Materiel m, CancellationToken ct)
        {
            if (m.CurrentHealthScore == null || m.CurrentHealthScore < 60 || m.CurrentHealthScore >= 90)
                return null;

            var existing = await _context.Set<EquipmentRecommendation>()
                .AnyAsync(r => r.MaterielId == m.Id
                    && r.RecommendationType == "Monitor" && !r.IsApplied, ct);

            if (existing) return null;

            return new EquipmentRecommendation
            {
                MaterielId = m.Id,
                RecommendationType = "Monitor",
                Priority = RecommendationPriority.Low,
                Title = $"Monitor {m.MaterielName}",
                Description = $"{m.MaterielName} is in average condition (score: {m.CurrentHealthScore:F1}/100). " +
                    "Continue regular monitoring and schedule a maintenance review within 6 months.",
                ExpectedCost = 0m,
                ExpectedBenefit = "Proactive detection of degradation, better budget planning.",
                GeneratedAt = DateTime.UtcNow
            };
        }

        private async Task<EquipmentRecommendation?> RecommendRetireAsync(Materiel m, CancellationToken ct)
        {
            var healthScore = m.CurrentHealthScore ?? 100;
            var ageMonths = m.PurchaseDate != null
                ? (decimal)(DateTime.UtcNow - m.PurchaseDate.Value).TotalDays / 30.44m
                : 0;
            var lifetimeMonths = m.ExpectedLifetimeMonths ?? 48;

            if (healthScore >= 20 && ageMonths < lifetimeMonths * 1.1m)
                return null;

            var existing = await _context.Set<EquipmentRecommendation>()
                .AnyAsync(r => r.MaterielId == m.Id
                    && r.RecommendationType == "Retire" && !r.IsApplied, ct);

            if (existing) return null;

            return new EquipmentRecommendation
            {
                MaterielId = m.Id,
                RecommendationType = "Retire",
                Priority = healthScore < 20 ? RecommendationPriority.High : RecommendationPriority.Medium,
                Title = $"Retire {m.MaterielName}",
                Description = $"{m.MaterielName} has a health score of {healthScore:F1}/100 and is {(ageMonths >= lifetimeMonths ? "past" : "approaching")} its expected lifetime. " +
                    "Consider retiring this asset and recycling it according to company policy.",
                ExpectedCost = 0m,
                ExpectedBenefit = "Free up inventory space, reduce maintenance costs, improve security compliance.",
                GeneratedAt = DateTime.UtcNow
            };
        }

        private async Task<EquipmentRecommendation?> RecommendUpgradeAsync(Materiel m, CancellationToken ct)
        {
            var ageMonths = m.PurchaseDate != null
                ? (decimal)(DateTime.UtcNow - m.PurchaseDate.Value).TotalDays / 30.44m
                : 0;

            var lifetimeMonths = m.ExpectedLifetimeMonths ?? 48;

            if (ageMonths < lifetimeMonths * 0.7m)
                return null;

            var existing = await _context.Set<EquipmentRecommendation>()
                .AnyAsync(r => r.MaterielId == m.Id
                    && r.RecommendationType == "Upgrade" && !r.IsApplied, ct);

            if (existing) return null;

            return new EquipmentRecommendation
            {
                MaterielId = m.Id,
                RecommendationType = "Upgrade",
                Priority = ageMonths >= lifetimeMonths ? RecommendationPriority.High : RecommendationPriority.Medium,
                Title = $"Consider upgrading {m.MaterielName}",
                Description = $"{m.MaterielName} is {(ageMonths >= lifetimeMonths ? "past" : "approaching")} its expected lifetime ({lifetimeMonths} months). " +
                    $"Age: {(int)ageMonths} months. An upgrade would improve performance and reliability.",
                ExpectedCost = 2000m,
                ExpectedBenefit = "Improved performance, reduced maintenance, better security compliance.",
                GeneratedAt = DateTime.UtcNow
            };
        }
    }
}
