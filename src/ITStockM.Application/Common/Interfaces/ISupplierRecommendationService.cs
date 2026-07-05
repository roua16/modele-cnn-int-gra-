namespace ITStockM.Application.Common.Interfaces;

public class SupplierRecommendationDto
{
    public int SupplierId { get; set; }
    public string SupplierName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string PhoneNumber { get; set; } = string.Empty;
    public string Address { get; set; } = string.Empty;
    public double Score { get; set; }
    public string RecommendationPhrase { get; set; } = string.Empty;
}

public class SupplierFeedbackDto
{
    public int SupplierId { get; set; }
    public bool IsPositive { get; set; }
    public string FeedbackText { get; set; } = string.Empty;
}

public interface ISupplierRecommendationService
{
    Task<List<SupplierRecommendationDto>> GetTopRecommendedSuppliersAsync(string materialName, string materialType, int topN = 3);

    void RecordFeedback(SupplierFeedbackDto feedback);
}
