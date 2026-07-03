namespace ITStockM.Application.Common.Interfaces;

public class TicketPredictionResult
{
    public string PredictedPriority { get; set; } = "Medium";
    public float Score { get; set; }
}

public interface ITicketPriorityPredictor
{
    Task<string> PredictPriorityAsync(int materielId, string problemDescription, string status, int daysOpen);
    Task TrainModelAsync();
    bool IsModelTrained { get; }
}
