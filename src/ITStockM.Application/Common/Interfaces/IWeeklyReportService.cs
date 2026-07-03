namespace ITStockM.Application.Common.Interfaces;

public interface IWeeklyReportService
{
    Task<byte[]> GenerateWeeklyReportPdfAsync();
    Task GenerateAndSendWeeklyReportAsync();
    bool HasPendingWeeklyReport();
    void MarkReportSent();
}
