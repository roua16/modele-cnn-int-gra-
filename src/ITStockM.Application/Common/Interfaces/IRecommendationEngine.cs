using ITStockM.Domain.Entities;

namespace ITStockM.Application.Common.Interfaces
{
    public interface IRecommendationEngine
    {
        Task<List<EquipmentRecommendation>> GenerateRecommendationsAsync(CancellationToken ct = default);
        Task<List<EquipmentRecommendation>> GetActiveRecommendationsAsync(int? materielId = null);
        Task ApplyRecommendationAsync(int recommendationId);
        Task DismissRecommendationAsync(int recommendationId);
    }
}
