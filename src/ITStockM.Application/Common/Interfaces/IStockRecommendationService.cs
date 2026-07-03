namespace ITStockM.Application.Common.Interfaces;

public class StockRecommendation
{
    public int MaterielId { get; set; }
    public string MaterielName { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public int AvailableStock { get; set; }
    public double Score { get; set; }
}

public interface IStockRecommendationService
{
    Task<List<StockRecommendation>> RecommendAsync(string searchQuery, int topN = 3);
}
