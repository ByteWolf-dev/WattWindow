using System.Text.Json;
using Web.MQTT;
using Web.Services;

namespace Web.Workers;

public class SchedulerWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly MqttService _mqttService;
    private readonly ILogger<SchedulerWorker> _logger;
    // Test mode: only this run is processed. Null in normal operation.
    private readonly long? _testRunId;

    private static readonly TimeSpan PollInterval =
        TimeSpan.FromSeconds(2);

    private static readonly TimeSpan PublishTimeout =
        TimeSpan.FromSeconds(10);

    // Bounds one tick so a backlog cannot starve shutdown or the poll loop.
    private const int MaxCommandsPerTick = 50;

    public SchedulerWorker(
        IServiceScopeFactory scopeFactory,
        MqttService mqttService,
        ILogger<SchedulerWorker> logger,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        _scopeFactory = scopeFactory;
        _mqttService = mqttService;
        _logger = logger;

        _testRunId = configuration
            .GetValue<long?>("Scheduler:TestRunId");

        if (_testRunId is <= 0)
        {
            throw new InvalidOperationException(
                "Scheduler:TestRunId must be a positive run ID.");
        }

        if (_testRunId != null && !environment.IsDevelopment())
        {
            throw new InvalidOperationException(
                "Scheduler:TestRunId is only allowed in Development.");
        }
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        if (_testRunId == null)
        {
            _logger.LogInformation(
                "Scheduler worker started for all runs.");
        }
        else
        {
            _logger.LogWarning(
                "Scheduler worker started in test mode for run {RunId} only.",
                _testRunId);
        }

        using var timer = new PeriodicTimer(PollInterval);

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await ProcessDueCommandsAsync(stoppingToken);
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

    // Publishes every due command, not just one per tick, so runs of many
    // users starting at the same time are switched together.
    private async Task ProcessDueCommandsAsync(
        CancellationToken stoppingToken)
    {
        await using var scope =
            _scopeFactory.CreateAsyncScope();

        var commandService = scope.ServiceProvider
            .GetRequiredService<SwitchCommandService>();

        for (var i = 0; i < MaxCommandsPerTick; i++)
        {
            if (!_mqttService.IsReady)
                return;

            var command = await commandService.ClaimNextAsync(
                stoppingToken,
                _testRunId);

            if (command == null)
                return;

            await PublishAsync(
                commandService,
                command,
                stoppingToken);
        }
    }

    private async Task PublishAsync(
        SwitchCommandService commandService,
        SwitchCommandDispatch command,
        CancellationToken stoppingToken)
    {
        using var logScope = _logger.BeginScope(
            new Dictionary<string, object>
            {
                ["CommandId"] = command.CommandId,
                ["AttemptNumber"] = command.AttemptNumber
            });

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
                // Users see this text; the exception (broker host, socket details) stays in the log.
                "Could not reach the smart plug.",
                stoppingToken);
        }
    }
}