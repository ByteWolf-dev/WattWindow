using MQTTnet;
using MQTTnet.Protocol;

namespace Web.Workers;

public class SimulatedSmartPlugWorker : BackgroundService
{
    private readonly ILogger<SimulatedSmartPlugWorker> _logger;

    private const string CommandTopic =
        "wattwindow/plugs/1/set";

    private const string StateTopic =
        "wattwindow/plugs/1/state";

    private bool _isOn;

    public SimulatedSmartPlugWorker(
        ILogger<SimulatedSmartPlugWorker> logger)
    {
        _logger = logger;
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        var factory = new MqttClientFactory();

        using var client = factory.CreateMqttClient();

        var options = new MqttClientOptionsBuilder()
            .WithTcpServer("127.0.0.1", 1883)
            .WithClientId("wattwindow-simulated-plug-1")
            .WithCleanSession()
            .Build();

        client.ApplicationMessageReceivedAsync += async args =>
        {
            if (args.ApplicationMessage.Topic != CommandTopic)
                return;

            var payload = args.ApplicationMessage
                .ConvertPayloadToString()
                .Trim()
                .ToUpperInvariant();

            switch (payload)
            {
                case "ON":
                    _isOn = true;
                    break;

                case "OFF":
                    _isOn = false;
                    break;

                default:
                    _logger.LogWarning(
                        "Invalid plug command: {Command}",
                        payload);
                    return;
            }

            _logger.LogInformation(
                "Simulated plug received command: {Command}",
                payload);

            // Queue the state response instead of waiting for
            // a QoS 1 acknowledgement inside the receive handler.
            await Task.CompletedTask;
        };

        // State publication is handled outside the receive callback.
        bool? lastPublishedState = null;
        bool subscribed = false;

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!client.IsConnected)
                {
                    subscribed = false;
                    lastPublishedState = null;

                    await client.ConnectAsync(
                        options, stoppingToken);

                    _logger.LogInformation(
                        "Simulated smart plug connected.");
                }

                if (!subscribed)
                {
                    var subscription =
                        new MqttClientSubscribeOptionsBuilder()
                            .WithTopicFilter(filter => filter
                                .WithTopic(CommandTopic)
                                .WithQualityOfServiceLevel(
                                    MqttQualityOfServiceLevel.AtLeastOnce))
                            .Build();

                    var result = await client.SubscribeAsync(
                        subscription, stoppingToken);

                    if (result.Items.Any(
                        i => (int)i.ResultCode >= 128))
                    {
                        throw new InvalidOperationException(
                            "Plug subscription failed.");
                    }

                    subscribed = true;
                }

                var state = _isOn;

                if (lastPublishedState != state)
                {
                    var message =
                        new MqttApplicationMessageBuilder()
                            .WithTopic(StateTopic)
                            .WithPayload(state ? "ON" : "OFF")
                            .WithQualityOfServiceLevel(
                                MqttQualityOfServiceLevel.AtLeastOnce)
                            .WithRetainFlag(true)
                            .Build();

                    var result = await client.PublishAsync(
                        message, stoppingToken);

                    if (!result.IsSuccess)
                        throw new InvalidOperationException(
                            "State publication failed.");

                    lastPublishedState = state;

                    _logger.LogInformation(
                        "Simulated plug state: {State}",
                        state ? "ON" : "OFF");
                }

                await Task.Delay(250, stoppingToken);
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex, "Simulated smart plug failed.");

                await Task.Delay(
                    TimeSpan.FromSeconds(5),
                    stoppingToken);
            }
        }
    }
}