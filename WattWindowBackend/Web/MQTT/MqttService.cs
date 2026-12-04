using MQTTnet;
using MQTTnet.Protocol;

namespace Web.MQTT;

public class MqttService : IDisposable
{
    private readonly IMqttClient _client;
    private readonly ILogger<MqttService> _logger;

    private readonly SemaphoreSlim _connectionLock = new(1, 1);

    public bool IsConnected => _client.IsConnected;

    public MqttService(ILogger<MqttService> logger)
    {
        _logger = logger;

        var factory = new MqttClientFactory();

        _client = factory.CreateMqttClient();

        _client.ApplicationMessageReceivedAsync +=
            OnMessageReceivedAsync;
    }

    public async Task ConnectAsync(
        CancellationToken cancellationToken = default)
    {
        await _connectionLock.WaitAsync(cancellationToken);

        try
        {
            if (_client.IsConnected)
                return;

            var options = new MqttClientOptionsBuilder()
                .WithTcpServer("127.0.0.1", 1883)
                .WithClientId("wattwindow-backend")
                .WithCleanSession()
                .Build();

            var result = await _client.ConnectAsync(
                options, cancellationToken);

            if (!_client.IsConnected)
                throw new InvalidOperationException(
                    $"Connection failed: {result.ResultCode}");

            _logger.LogInformation("Connected to MQTT broker.");
        }
        finally
        {
            _connectionLock.Release();
        }
    }

    public async Task PublishAsync(
        string topic,
        string payload,
        CancellationToken cancellationToken = default)
    {
        await ConnectAsync(cancellationToken);

        var message = new MqttApplicationMessageBuilder()
            .WithTopic(topic)
            .WithPayload(payload)
            .WithQualityOfServiceLevel(
                MqttQualityOfServiceLevel.AtLeastOnce)
            .WithRetainFlag(false)
            .Build();

        var result = await _client.PublishAsync(
            message, cancellationToken);

        if (!result.IsSuccess)
            throw new InvalidOperationException(
                $"Publish failed: {result.ReasonCode}");

        _logger.LogInformation(
            "Published: {Topic} - {Payload}",
            topic, payload);
    }

    public async Task SubscribeAsync(
        string topic,
        CancellationToken cancellationToken = default)
    {
        await ConnectAsync(cancellationToken);

        var options = new MqttClientSubscribeOptionsBuilder()
            .WithTopicFilter(filter => filter
                .WithTopic(topic)
                .WithQualityOfServiceLevel(
                    MqttQualityOfServiceLevel.AtLeastOnce))
            .Build();

        var result = await _client.SubscribeAsync(
            options, cancellationToken);

        if (result.Items.Any(i => (int)i.ResultCode >= 128))
            throw new InvalidOperationException(
                "MQTT subscription failed.");

        _logger.LogInformation(
            "Subscribed to {Topic}", topic);
    }

    private Task OnMessageReceivedAsync(
        MqttApplicationMessageReceivedEventArgs args)
    {
        var topic = args.ApplicationMessage.Topic;

        var payload = args.ApplicationMessage
            .ConvertPayloadToString();

        _logger.LogInformation(
            "Received: {Topic} - {Payload}",
            topic, payload);

        return Task.CompletedTask;
    }

    public void Dispose()
    {
        _client.Dispose();
        _connectionLock.Dispose();
    }
}