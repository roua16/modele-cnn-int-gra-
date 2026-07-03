namespace ITStockM.Application.Common.Interfaces;

public class MaterielRecommendation
{
    public int MaterielId { get; set; }
    public string MaterielName { get; set; } = string.Empty;
    public float Score { get; set; }
}

public interface IMaterielRecommender
{
    Task<List<MaterielRecommendation>> RecommendForEmployeeAsync(int employeeId, int topN = 5);
    Task TrainModelAsync();
    bool IsModelTrained { get; }
}
