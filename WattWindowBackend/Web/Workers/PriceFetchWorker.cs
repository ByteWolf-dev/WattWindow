using Web.Services;

namespace Web.Workers;

public class PriceFetchWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<PriceFetchWorker> _logger;

    public PriceFetchWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<PriceFetchWorker> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(
            TimeSpan.FromHours(1));

        do
        {
            try
            {
                await using var scope =
                    _scopeFactory.CreateAsyncScope();

                var service = scope.ServiceProvider
                    .GetRequiredService<PriceImportService>();

                await service.ImportPricesAsync(stoppingToken);

                _logger.LogInformation(
                    "Electricity prices imported successfully at {Time}",
                    DateTime.UtcNow);
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex, "Failed to import electricity prices.");
            }

        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}