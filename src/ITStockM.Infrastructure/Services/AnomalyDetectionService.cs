using ITStockM.Application.Common.Interfaces;
using ITStockM.Data;
using ITStockM.Domain.Entities;
using ITStockM.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace ITStockM.Infrastructure.Services
{
    public class AnomalyDetectionService : IAnomalyDetectionService
    {
        private readonly ITStockManagmentContext _context;
        private readonly ILogger<AnomalyDetectionService> _logger;

        public AnomalyDetectionService(ITStockManagmentContext context, ILogger<AnomalyDetectionService> logger)
        {
            _context = context;
            _logger = logger;
        }

        public async Task<List<AnomalyAlert>> DetectAnomaliesAsync(CancellationToken ct = default)
        {
            var alerts = new List<AnomalyAlert>();

            var materiels = await _context.Set<Materiel>()
                .Include(m => m.MaintenanceTickets)
                .Where(m => !m.IsDeleted)
                .ToListAsync(ct);

            foreach (var materiel in materiels)
            {
                var anomaly = await DetectUnusualMaintenanceFrequencyAsync(materiel, ct);
                if (anomaly != null) alerts.Add(anomaly);

                anomaly = await DetectCostSpikeAsync(materiel, ct);
                if (anomaly != null) alerts.Add(anomaly);

                anomaly = await DetectLowHealthScoreAsync(materiel, ct);
                if (anomaly != null) alerts.Add(anomaly);

                anomaly = await DetectWarrantyExpiryAsync(materiel, ct);
                if (anomaly != null) alerts.Add(anomaly);
            }

            return alerts;
        }

        public async Task<List<AnomalyAlert>> GetActiveAlertsAsync(int? materielId = null)
        {
            var query = _context.Set<AnomalyAlert>()
                .Include(a => a.Materiel)
                .Where(a => !a.IsResolved && !a.Materiel.IsDeleted);

            if (materielId.HasValue)
                query = query.Where(a => a.MaterielId == materielId.Value);

            return await query.OrderByDescending(a => a.DetectedAt).ToListAsync();
        }

        public async Task ResolveAlertAsync(int alertId)
        {
            var alert = await _context.Set<AnomalyAlert>().FindAsync(alertId);
            if (alert == null) return;

            alert.IsResolved = true;
            alert.ResolvedAt = DateTime.UtcNow;
            await _context.SaveChangesAsync();
        }

        private async Task<AnomalyAlert?> DetectUnusualMaintenanceFrequencyAsync(Materiel materiel, CancellationToken ct)
        {
            if (materiel.MaintenanceTickets == null || materiel.MaintenanceTickets.Count < 3)
                return null;

            var recentTickets = materiel.MaintenanceTickets
                .Count(t => t.ReportedAt > DateTime.UtcNow.AddMonths(-3));

            if (recentTickets >= 3)
            {
                var existing = await _context.Set<AnomalyAlert>()
                    .AnyAsync(a => a.MaterielId == materiel.Id
                        && a.AlertType == "UnusualMaintenanceFrequency"
                        && !a.IsResolved, ct);

                if (existing) return null;

                return new AnomalyAlert
                {
                    MaterielId = materiel.Id,
                    AlertType = "UnusualMaintenanceFrequency",
                    Severity = AlertSeverity.Warning,
                    Description = $"{materiel.MaterielName} has {recentTickets} maintenance tickets in the last 3 months (threshold: 3). Investigate potential recurring issue.",
                    DetectedAt = DateTime.UtcNow
                };
            }

            return null;
        }

        private async Task<AnomalyAlert?> DetectCostSpikeAsync(Materiel materiel, CancellationToken ct)
        {
            if (materiel.MaintenanceTickets == null || materiel.MaintenanceTickets.Count < 2)
                return null;

            var tickets = materiel.MaintenanceTickets
                .OrderBy(t => t.ReportedAt)
                .ToList();

            var recentAvg = tickets.Where(t => t.ReportedAt > DateTime.UtcNow.AddMonths(-6))
                .DefaultIfEmpty()
                .Average(t => t.Cost ?? 0);

            var olderAvg = tickets.Where(t => t.ReportedAt <= DateTime.UtcNow.AddMonths(-6))
                .DefaultIfEmpty()
                .Average(t => t.Cost ?? 0);

            if (olderAvg > 0 && recentAvg > olderAvg * 1.5m)
            {
                var existing = await _context.Set<AnomalyAlert>()
                    .AnyAsync(a => a.MaterielId == materiel.Id
                        && a.AlertType == "CostSpike"
                        && !a.IsResolved, ct);

                if (existing) return null;

                return new AnomalyAlert
                {
                    MaterielId = materiel.Id,
                    AlertType = "CostSpike",
                    Severity = AlertSeverity.Warning,
                    Description = $"Maintenance cost for {materiel.MaterielName} has increased significantly. Recent avg: ${recentAvg:F2} vs older avg: ${olderAvg:F2}.",
                    DetectedAt = DateTime.UtcNow
                };
            }

            return null;
        }

        private async Task<AnomalyAlert?> DetectLowHealthScoreAsync(Materiel materiel, CancellationToken ct)
        {
            if (materiel.CurrentHealthScore == null || materiel.CurrentHealthScore >= 45)
                return null;

            var existing = await _context.Set<AnomalyAlert>()
                .AnyAsync(a => a.MaterielId == materiel.Id
                    && a.AlertType == "LowHealthScore"
                    && !a.IsResolved, ct);

            if (existing) return null;

            return new AnomalyAlert
            {
                MaterielId = materiel.Id,
                AlertType = "LowHealthScore",
                Severity = materiel.CurrentHealthScore < 30 ? AlertSeverity.Critical : AlertSeverity.Warning,
                Description = $"{materiel.MaterielName} has a low health score of {materiel.CurrentHealthScore:F1}/100. Immediate attention recommended.",
                DetectedAt = DateTime.UtcNow
            };
        }

        private async Task<AnomalyAlert?> DetectWarrantyExpiryAsync(Materiel materiel, CancellationToken ct)
        {
            if (materiel.Warranty == default || materiel.Warranty > DateTime.UtcNow.AddMonths(1))
                return null;

            var existing = await _context.Set<AnomalyAlert>()
                .AnyAsync(a => a.MaterielId == materiel.Id
                    && a.AlertType == "WarrantyExpiry"
                    && !a.IsResolved, ct);

            if (existing) return null;

            return new AnomalyAlert
            {
                MaterielId = materiel.Id,
                AlertType = "WarrantyExpiry",
                Severity = materiel.Warranty < DateTime.UtcNow ? AlertSeverity.Critical : AlertSeverity.Warning,
                Description = $"Warranty for {materiel.MaterielName} has {(materiel.Warranty < DateTime.UtcNow ? "expired" : "expiring within 30 days")}.",
                DetectedAt = DateTime.UtcNow
            };
        }
    }
}
