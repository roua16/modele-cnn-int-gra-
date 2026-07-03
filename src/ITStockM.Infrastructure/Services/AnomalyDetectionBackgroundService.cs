using ITStockM.Application.Common.Interfaces;
using ITStockM.Data;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ITStockM.Infrastructure.Services
{
    public class AnomalyDetectionBackgroundService : BackgroundService
    {
        private readonly IServiceProvider _serviceProvider;
        private readonly ILogger<AnomalyDetectionBackgroundService> _logger;

        public AnomalyDetectionBackgroundService(IServiceProvider serviceProvider, ILogger<AnomalyDetectionBackgroundService> logger)
        {
            _serviceProvider = serviceProvider;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("AnomalyDetectionBackgroundService started");

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = _serviceProvider.CreateScope();
                    var anomalyService = scope.ServiceProvider.GetRequiredService<IAnomalyDetectionService>();
                    var context = scope.ServiceProvider.GetRequiredService<ITStockM.Data.ITStockManagmentContext>();

                    var alerts = await anomalyService.DetectAnomaliesAsync(stoppingToken);

                    if (alerts.Count > 0)
                    {
                        context.Set<ITStockM.Domain.Entities.AnomalyAlert>().AddRange(alerts);
                        await context.SaveChangesAsync(stoppingToken);
                        _logger.LogInformation("Detected {Count} new anomaly alerts", alerts.Count);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error during anomaly detection run");
                }

                await Task.Delay(TimeSpan.FromHours(6), stoppingToken);
            }
        }
    }
}
