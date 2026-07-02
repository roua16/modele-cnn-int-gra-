using ITStockM.Domain.Entities;

namespace ITStockM.Application.Common.Interfaces
{
    public interface IAnomalyDetectionService
    {
        Task<List<AnomalyAlert>> DetectAnomaliesAsync(CancellationToken ct = default);
        Task<List<AnomalyAlert>> GetActiveAlertsAsync(int? materielId = null);
        Task ResolveAlertAsync(int alertId);
    }
}
