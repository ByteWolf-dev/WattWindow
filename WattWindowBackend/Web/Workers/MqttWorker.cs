using Web.MQTT;

namespace Web.Workers;

public class MqttWorker : BackgroundService
{
    private readonly MqttService _mqttService;
    private readonly ILogger<MqttWorker> _logger;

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
        bool subscribed = false;

        _logger.LogInformation("MQTT worker started.");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!_mqttService.IsConnected)
                {
                    subscribed = false;

                    await _mqttService.ConnectAsync(
                        stoppingToken);
                }

                if (!subscribed)
                {
                    await _mqttService.SubscribeAsync(
                        "wattwindow/plugs/+/state",
                        stoppingToken);

                    await _mqttService.SubscribeAsync(
                        "wattwindow/plugs/+/ack",
                        stoppingToken);

                    await _mqttService.SubscribeAsync(
                        "wattwindow/test",
                        stoppingToken);

                    subscribed = true;

                    _logger.LogInformation(
                        "All MQTT subscriptions initialized.");
                }
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                subscribed = false;

                _logger.LogError(
                    ex,
                    "MQTT connection or subscription failed.");
            }

            try
            {
                await Task.Delay(
                    TimeSpan.FromSeconds(5),
                    stoppingToken);
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }

        _logger.LogInformation("MQTT worker stopped.");
    }
}