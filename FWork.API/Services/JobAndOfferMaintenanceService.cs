using Applications = FWork.Service.ApplicationService;

namespace FWork.API.Services;

public sealed class JobAndOfferMaintenanceService(
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    ILogger<JobAndOfferMaintenanceService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var intervalMinutes = configuration.GetValue("Maintenance:IntervalMinutes", 5);
        if (intervalMinutes < 1)
        {
            intervalMinutes = 5;
        }

        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(intervalMinutes));

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var applicationService = scope.ServiceProvider.GetRequiredService<Applications.IApplicationService>();
                var result = await applicationService.RunMaintenanceAsync(stoppingToken);

                if (result.ClosedJobsCount > 0 || result.OverdueOffersNotifiedCount > 0)
                {
                    logger.LogInformation(
                        "Maintenance cycle completed: closed {ClosedJobs} expired jobs, notified {OverdueOffers} overdue offers.",
                        result.ClosedJobsCount, result.OverdueOffersNotifiedCount);
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Error during job and offer maintenance cycle.");
            }

            try
            {
                if (!await timer.WaitForNextTickAsync(stoppingToken))
                {
                    break;
                }
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}
