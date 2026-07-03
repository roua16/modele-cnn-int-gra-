using ITStockM.Application.Common.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ITStockM.Infrastructure.Services;

public class WeeklyReportBackgroundService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<WeeklyReportBackgroundService> _logger;

    public WeeklyReportBackgroundService(
        IServiceScopeFactory scopeFactory,
        ILogger<WeeklyReportBackgroundService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("WeeklyReportBackgroundService started");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (IsMonday())
                {
                    using var scope = _scopeFactory.CreateScope();
                    var reportService = scope.ServiceProvider.GetRequiredService<IWeeklyReportService>();

                    if (reportService.HasPendingWeeklyReport())
                    {
                        _logger.LogInformation("Monday detected and report pending — generating weekly report");
                        await reportService.GenerateAndSendWeeklyReportAsync();
                        _logger.LogInformation("Weekly report generated and sent successfully");
                    }
                    else
                    {
                        _logger.LogDebug("Monday checked — report already sent this week");
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in WeeklyReportBackgroundService cycle");
            }

            await Task.Delay(TimeSpan.FromHours(1), stoppingToken);
        }
    }

    private static bool IsMonday()
    {
        return DateTime.UtcNow.DayOfWeek == DayOfWeek.Monday;
    }
}
