namespace ITStockM.WebApi.Services;

public class CnnPredictionResult
{
    public string Label { get; set; } = string.Empty;
    public float Confidence { get; set; }
}

public class CnnClassificationResponse
{
    public List<CnnPredictionResult> Predictions { get; set; } = [];
    public long ProcessingTimeMs { get; set; }
    public bool Success { get; set; }
    public string? Error { get; set; }
}

public interface ICnnService
{
    Task<CnnClassificationResponse> ClassifyImageAsync(Stream imageStream, string fileName);
    Task<bool> HealthCheckAsync();
}
