namespace ADApi.Services;

public sealed class LocalAdminPasswordBackgroundService(
    ILocalAdminPasswordService datasetService,
    ILogger<LocalAdminPasswordBackgroundService> logger) : BackgroundService
{
    private static readonly TimeSpan RefreshInterval = TimeSpan.FromHours(24);

    public override async Task StartAsync(CancellationToken cancellationToken)
    {
        await datasetService.InitializeAsync(cancellationToken);
        await base.StartAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await datasetService.RefreshAsync(stoppingToken);
        datasetService.SetNextScheduledDownload(DateTimeOffset.UtcNow.Add(RefreshInterval));

        using var timer = new PeriodicTimer(RefreshInterval);
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            await datasetService.RefreshAsync(stoppingToken);
            datasetService.SetNextScheduledDownload(DateTimeOffset.UtcNow.Add(RefreshInterval));
            logger.LogInformation("The next Local Admin Password dataset refresh is scheduled for {NextRunUtc}.",
                DateTimeOffset.UtcNow.Add(RefreshInterval));
        }
    }
}
