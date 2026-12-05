using System.Text.Json;
using MQTTnet;
using MQTTnet.Protocol;
using Web.Services;

namespace Web.MQTT;

public class MqttService : IDisposable
{
    private readonly IMqttClient _client;
    private readonly ILogger<MqttService> _logger;
    private readonly IServiceScopeFactory _scopeFactory;

    private readonly SemaphoreSlim _connectionLock = new(1, 1);

    public bool IsConnected => _client.IsConnected;

    public MqttService(
        ILogger<MqttService> logger,
        IServiceScopeFactory scopeFactory)
    {
        _logger = logger;
        _scopeFactory = scopeFactory;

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

    private async Task OnMessageReceivedAsync(
    MqttApplicationMessageReceivedEventArgs args)
{
    var topic = args.ApplicationMessage.Topic;

    var payload =
        args.ApplicationMessage.ConvertPayloadToString()
        ?? string.Empty;

    _logger.LogInformation(
        "Received: {Topic} - {Payload}",
        topic,
        payload);

    if (!topic.StartsWith(
            "wattwindow/plugs/",
            StringComparison.Ordinal))
    {
        return;
    }

    try
    {
        await using var scope =
            _scopeFactory.CreateAsyncScope();

        if (topic.EndsWith(
                "/state",
                StringComparison.Ordinal))
        {
            var stateService = scope.ServiceProvider
                .GetRequiredService<SmartPlugStateService>();

            await stateService.HandleStateAsync(
                topic,
                payload);
        }
        else if (topic.EndsWith(
                     "/ack",
                     StringComparison.Ordinal))
        {
            if (args.ApplicationMessage.Retain)
            {
                _logger.LogWarning(
                    "Ignoring retained acknowledgement.");

                return;
            }

            var acknowledgement =
                JsonSerializer
                    .Deserialize<MqttSwitchAcknowledgement>(
                        payload,
                        MqttCommandProtocol.JsonOptions);

            if (acknowledgement == null)
                return;

            var acknowledgementService =
                scope.ServiceProvider
                    .GetRequiredService<
                        SwitchCommandAcknowledgementService>();

            await acknowledgementService.HandleAsync(
                topic,
                acknowledgement);
        }
    }
    catch (JsonException ex)
    {
        _logger.LogWarning(
            ex,
            "Invalid acknowledgement JSON on {Topic}.",
            topic);
    }
    catch (Exception ex)
    {
        _logger.LogError(
            ex,
            "Failed to process MQTT message: {Topic}",
            topic);
    }
}

    public void Dispose()
    {
        _client.Dispose();
        _connectionLock.Dispose();
    }
}