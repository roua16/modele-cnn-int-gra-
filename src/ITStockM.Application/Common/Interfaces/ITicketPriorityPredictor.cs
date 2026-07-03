namespace ITStockM.Application.Common.Interfaces;

public class TicketPredictionResult
{
    public string PredictedPriority { get; set; } = "Medium";
    public float Score { get; set; }
    public float Confidence { get; set; }
    public float[] AllScores { get; set; } = Array.Empty<float>();
    public Dictionary<string, float> ClassProbabilities { get; set; } = new();
}

public interface ITicketPriorityPredictor
{
    Task<TicketPredictionResult> PredictPriorityAsync(int materielId, string problemDescription, string status, int daysOpen);
    Task TrainModelAsync();
    bool IsModelTrained { get; }
}
