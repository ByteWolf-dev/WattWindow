using Web.Services;

namespace Web.Workers;

public sealed class AchievementWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<AchievementWorker> _logger;

    private static readonly TimeSpan Interval =
        TimeSpan.FromMinutes(1);

    public AchievementWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<AchievementWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        _logger.LogInformation(
            "Achievement worker started.");

        using var timer = new PeriodicTimer(Interval);

        try
        {
            do
            {
                await EvaluateAchievementsAsync(
                    stoppingToken);
            }
            while (await timer.WaitForNextTickAsync(
                       stoppingToken));
        }
        catch (OperationCanceledException)
            when (stoppingToken.IsCancellationRequested)
        {
        }

        _logger.LogInformation(
            "Achievement worker stopped.");
    }

    private async Task EvaluateAchievementsAsync(
        CancellationToken cancellationToken)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();

            var service = scope.ServiceProvider
                .GetRequiredService<AchievementService>();

            var awarded = await service.EvaluateAllUsersAsync(
                cancellationToken);

            if (awarded > 0)
            {
                _logger.LogInformation(
                    "Awarded {AchievementCount} achievements.",
                    awarded);
            }
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            _logger.LogError(
                exception,
                "Achievement evaluation failed.");
        }
    }
}