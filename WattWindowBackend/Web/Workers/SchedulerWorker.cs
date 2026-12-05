using System.Text.Json;
using Web.MQTT;
using Web.Services;

namespace Web.Workers;

public class SchedulerWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly MqttService _mqttService;
    private readonly ILogger<SchedulerWorker> _logger;
    private readonly long _testRunId;

    private static readonly TimeSpan PollInterval =
        TimeSpan.FromSeconds(2);

    private static readonly TimeSpan PublishTimeout =
        TimeSpan.FromSeconds(10);

    public SchedulerWorker(
        IServiceScopeFactory scopeFactory,
        MqttService mqttService,
        ILogger<SchedulerWorker> logger,
        IConfiguration configuration)
    {
        _scopeFactory = scopeFactory;
        _mqttService = mqttService;
        _logger = logger;

        _testRunId = configuration
            .GetValue<long>("Scheduler:TestRunId");

        if (_testRunId <= 0)
        {
            throw new InvalidOperationException(
                "A valid scheduler test run ID is required.");
        }
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        _logger.LogInformation(
            "Scheduler worker started for run {RunId}.",
            _testRunId);

        using var timer = new PeriodicTimer(PollInterval);

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await ProcessNextCommandAsync(stoppingToken);
                }
                catch (OperationCanceledException)
                    when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    _logger.LogError(
                        ex,
                        "Scheduler iteration failed.");
                }

                if (!await timer.WaitForNextTickAsync(
                        stoppingToken))
                {
                    break;
                }
            }
        }
        catch (OperationCanceledException)
            when (stoppingToken.IsCancellationRequested)
        {
        }
        finally
        {
            _logger.LogInformation(
                "Scheduler worker stopped.");
        }
    }

    private async Task ProcessNextCommandAsync(
        CancellationToken stoppingToken)
    {
        if (!_mqttService.IsConnected)
            return;

        await using var scope =
            _scopeFactory.CreateAsyncScope();

        var commandService = scope.ServiceProvider
            .GetRequiredService<SwitchCommandService>();

        var command = await commandService.ClaimNextAsync(
            stoppingToken,
            _testRunId);

        if (command == null)
            return;

        try
        {
            using var timeout =
                CancellationTokenSource
                    .CreateLinkedTokenSource(stoppingToken);

            timeout.CancelAfter(PublishTimeout);

            var request = new MqttSwitchRequest(
                command.CommandId,
                command.AttemptNumber,
                command.Payload,
                command.ExpiresAtUtc);

            var payload = JsonSerializer.Serialize(
                request,
                MqttCommandProtocol.JsonOptions);

            await _mqttService.PublishAsync(
                command.Topic,
                payload,
                timeout.Token);

            _logger.LogInformation(
                "Published command {CommandId}, " +
                "attempt {AttemptNumber}, action {Action}.",
                command.CommandId,
                command.AttemptNumber,
                command.Payload);
        }
        catch (OperationCanceledException)
            when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to publish command {CommandId}, " +
                "attempt {AttemptNumber}.",
                command.CommandId,
                command.AttemptNumber);

            await commandService.RecordPublishFailureAsync(
                command.CommandId,
                command.AttemptNumber,
                ex.Message,
                stoppingToken);
        }
    }
}