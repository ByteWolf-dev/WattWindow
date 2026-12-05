using Web.MQTT;

namespace Web.Workers;

public class MqttWorker : BackgroundService
{
    private readonly MqttService _mqttService;
    private readonly ILogger<MqttWorker> _logger;

    private static readonly TimeSpan PollInterval =
        TimeSpan.FromSeconds(5);

    private static readonly TimeSpan ConnectionTimeout =
        TimeSpan.FromSeconds(10);

    public MqttWorker(
        MqttService mqttService,
        ILogger<MqttWorker> logger)
    {
        _mqttService = mqttService;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        _logger.LogInformation(
            "MQTT worker started.");

        try
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    using var timeout =
                        CancellationTokenSource
                            .CreateLinkedTokenSource(
                                stoppingToken);

                    timeout.CancelAfter(ConnectionTimeout);

                    await _mqttService.ConnectAsync(
                        timeout.Token);
                }
                catch (OperationCanceledException)
                    when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (OperationCanceledException)
                {
                    _logger.LogWarning(
                        "MQTT connection initialization timed out.");
                }
                catch (Exception ex)
                {
                    _logger.LogError(
                        ex,
                        "MQTT connection or subscription failed.");
                }

                await Task.Delay(
                    PollInterval,
                    stoppingToken);
            }
        }
        catch (OperationCanceledException)
            when (stoppingToken.IsCancellationRequested)
        {
        }
        finally
        {
            _logger.LogInformation(
                "MQTT worker stopped.");
        }
    }
}