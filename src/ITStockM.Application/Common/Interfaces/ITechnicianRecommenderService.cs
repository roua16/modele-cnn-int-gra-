using ITStockM.Domain.Entities;

namespace ITStockM.Application.Common.Interfaces;

public class TechnicianRecommendation
{
    public int TechnicianId { get; set; }
    public string TechnicianName { get; set; } = string.Empty;
    public string Service { get; set; } = string.Empty;
    public double Score { get; set; }
}

public interface ITechnicianRecommenderService
{
    Task<List<TechnicianRecommendation>> RecommendTechniciansAsync(int ticketId, int topN = 3);
    Task<List<TechnicianRecommendation>> RecommendTechniciansForMaterielAsync(int materielId, int topN = 3);
    Task TrainModelAsync();
    bool IsModelTrained { get; }
}

public class MaterielTechRecommendation
{
    public int MaterielId { get; set; }
    public string MaterielName { get; set; } = string.Empty;
    public string MaterielType { get; set; } = string.Empty;
    public List<TechnicianRecommendation> Technicians { get; set; } = [];
    public double Confidence { get; set; }
    public string Explanation { get; set; } = string.Empty;
}
