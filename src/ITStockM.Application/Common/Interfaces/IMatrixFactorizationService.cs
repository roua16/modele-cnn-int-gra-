namespace ITStockM.Application.Common.Interfaces;

public class MaterialFactorRecommendation
{
    public int MaterielId { get; set; }
    public string MaterielName { get; set; } = string.Empty;
    public string MaterielType { get; set; } = string.Empty;
    public double PredictedScore { get; set; }
    public string Reason { get; set; } = string.Empty;
}

public interface IMatrixFactorizationService
{
    Task<List<MaterialFactorRecommendation>> RecommendForEmployeeAsync(int employeeId, int topN = 3);
    Task TrainModelAsync();
    bool IsModelTrained { get; }
}
