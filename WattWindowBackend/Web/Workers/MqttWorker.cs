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

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!_mqttService.IsConnected)
                {
                    subscribed = false;

                    await _mqttService.ConnectAsync(stoppingToken);
                }

                if (!subscribed)
                {
                    await _mqttService.SubscribeAsync(
                        "wattwindow/plugs/+/state",
                        stoppingToken);

                    await _mqttService.SubscribeAsync(
                        "wattwindow/test",
                        stoppingToken);

                    subscribed = true;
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
                    ex, "MQTT connection or subscription failed.");
            }

            await Task.Delay(
                TimeSpan.FromSeconds(5),
                stoppingToken);
        }
    }
}