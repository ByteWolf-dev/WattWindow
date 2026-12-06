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

    private readonly string _host;
    private readonly int _port;

    private readonly SemaphoreSlim _connectionLock = new(1, 1);

    private volatile bool _subscriptionsReady;

    private static readonly string[] RequiredSubscriptions =
    {
        "wattwindow/plugs/+/state",
        "wattwindow/plugs/+/ack",
        "wattwindow/test"
    };

    public bool IsConnected => _client.IsConnected;

    public bool IsReady =>
        _client.IsConnected && _subscriptionsReady;

    public MqttService(
        ILogger<MqttService> logger,
        IServiceScopeFactory scopeFactory,
        IConfiguration configuration)
    {
        _logger = logger;
        _scopeFactory = scopeFactory;

        _host = configuration["Mqtt:Host"] ?? "127.0.0.1";
        _port = configuration.GetValue("Mqtt:Port", 1883);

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
            await EnsureReadyAsync(cancellationToken);
        }
        finally
        {
            _connectionLock.Release();
        }
    }

    private async Task EnsureReadyAsync(
        CancellationToken cancellationToken)
    {
        if (!_client.IsConnected)
        {
            _subscriptionsReady = false;

            var options = new MqttClientOptionsBuilder()
                .WithTcpServer(_host, _port)
                .WithClientId("wattwindow-backend")
                .WithCleanSession()
                .Build();

            var result = await _client.ConnectAsync(
                options,
                cancellationToken);

            if (!_client.IsConnected)
            {
                throw new InvalidOperationException(
                    $"Connection failed: {result.ResultCode}");
            }

            _logger.LogInformation(
                "Connected to MQTT broker.");
        }

        if (_subscriptionsReady)
            return;

        _subscriptionsReady = false;

        foreach (var topic in RequiredSubscriptions)
        {
            await SubscribeCoreAsync(
                topic,
                cancellationToken);
        }

        if (!_client.IsConnected)
        {
            throw new InvalidOperationException(
                "MQTT connection lost during subscription setup.");
        }

        _subscriptionsReady = true;

        _logger.LogInformation(
            "All MQTT subscriptions initialized.");

        _logger.LogInformation(
            "MQTT connection is ready.");
    }

    public async Task PublishAsync(
        string topic,
        string payload,
        CancellationToken cancellationToken = default)
    {
        await _connectionLock.WaitAsync(cancellationToken);

        try
        {
            await EnsureReadyAsync(cancellationToken);

            var message = new MqttApplicationMessageBuilder()
                .WithTopic(topic)
                .WithPayload(payload)
                .WithQualityOfServiceLevel(
                    MqttQualityOfServiceLevel.AtLeastOnce)
                .WithRetainFlag(false)
                .Build();

            var result = await _client.PublishAsync(
                message,
                cancellationToken);

            if (!result.IsSuccess)
            {
                throw new InvalidOperationException(
                    $"Publish failed: {result.ReasonCode}");
            }

            _logger.LogInformation(
                "Published: {Topic} - {Payload}",
                topic,
                payload);
        }
        catch
        {
            if (!_client.IsConnected)
                _subscriptionsReady = false;

            throw;
        }
        finally
        {
            _connectionLock.Release();
        }
    }

    public async Task SubscribeAsync(
        string topic,
        CancellationToken cancellationToken = default)
    {
        await _connectionLock.WaitAsync(cancellationToken);

        try
        {
            await EnsureReadyAsync(cancellationToken);

            await SubscribeCoreAsync(
                topic,
                cancellationToken);
        }
        finally
        {
            _connectionLock.Release();
        }
    }

    private async Task SubscribeCoreAsync(
        string topic,
        CancellationToken cancellationToken)
    {
        var options = new MqttClientSubscribeOptionsBuilder()
            .WithTopicFilter(filter => filter
                .WithTopic(topic)
                .WithQualityOfServiceLevel(
                    MqttQualityOfServiceLevel.AtLeastOnce))
            .Build();

        var result = await _client.SubscribeAsync(
            options,
            cancellationToken);

        if (!result.Items.Any() ||
            result.Items.Any(i => (int)i.ResultCode >= 128))
        {
            throw new InvalidOperationException(
                $"MQTT subscription failed for {topic}.");
        }

        _logger.LogInformation(
            "Subscribed to {Topic}",
            topic);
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