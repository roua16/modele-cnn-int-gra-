using ITStockM.Application.Common.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace ITStockM.Infrastructure.Services
{
    public class RecommendationBackgroundService : BackgroundService
    {
        private readonly IServiceProvider _serviceProvider;
        private readonly ILogger<RecommendationBackgroundService> _logger;

        public RecommendationBackgroundService(IServiceProvider serviceProvider, ILogger<RecommendationBackgroundService> logger)
        {
            _serviceProvider = serviceProvider;
            _logger = logger;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("RecommendationBackgroundService started");

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var scope = _serviceProvider.CreateScope();
                    var engine = scope.ServiceProvider.GetRequiredService<IRecommendationEngine>();
                    var context = scope.ServiceProvider.GetRequiredService<ITStockM.Data.ITStockManagmentContext>();

                    var recommendations = await engine.GenerateRecommendationsAsync(stoppingToken);

                    if (recommendations.Count > 0)
                    {
                        context.Set<ITStockM.Domain.Entities.EquipmentRecommendation>().AddRange(recommendations);
                        await context.SaveChangesAsync(stoppingToken);
                        _logger.LogInformation("Generated {Count} new recommendations", recommendations.Count);
                    }
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error during recommendation generation run");
                }

                await Task.Delay(TimeSpan.FromHours(12), stoppingToken);
            }
        }
    }
}
