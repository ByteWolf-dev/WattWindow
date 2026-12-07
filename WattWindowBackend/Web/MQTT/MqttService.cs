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
    private readonly string _clientId;
    private readonly string? _username;
    private readonly string? _password;
    private readonly bool _useTls;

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

        _host = configuration["Mqtt:Host"]
            ?? throw new InvalidOperationException("Mqtt:Host not configured.");
        _port = configuration.GetValue("Mqtt:Port", 1883);
        // Two backends with the same client ID would keep disconnecting each other.
        _clientId = configuration["Mqtt:ClientId"]
            ?? throw new InvalidOperationException("Mqtt:ClientId not configured.");

        // Production brokers require a login (see mosquitto/production.conf); set via environment or user secrets.
        _username = configuration["Mqtt:Username"];
        _password = configuration["Mqtt:Password"];
        _useTls = configuration.GetValue("Mqtt:UseTls", false);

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

            var builder = new MqttClientOptionsBuilder()
                .WithTcpServer(_host, _port)
                .WithClientId(_clientId)
                .WithCleanSession();

            if (!string.IsNullOrEmpty(_username))
                builder.WithCredentials(_username, _password);

            if (_useTls)
                builder.WithTlsOptions(tls => tls.UseTls());

            var options = builder.Build();

            var result = await _client.ConnectAsync(
                options,
                cancellationToken);

            if (!_client.IsConnected)
            {
                throw new InvalidOperationException(
                    $"Connection failed: {result.ResultCode}");
            }

            _logger.LogInformation(
                "Connected to MQTT broker {MqttHost}:{MqttPort} as {MqttClientId}.",
                _host,
                _port,
                _clientId);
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

            _logger.LogDebug(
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

        // Services called below log inside this scope, so their lines carry the topic too.
        using var logScope = _logger.BeginScope(
            new Dictionary<string, object>
            {
                ["MqttTopic"] = MqttCommandProtocol.ForLog(topic)
            });

        if (args.ApplicationMessage.Payload.Length >
            MqttCommandProtocol.MaxPayloadBytes)
        {
            _logger.LogWarning(
                "Dropped oversized MQTT message on {Topic} ({Bytes} bytes).",
                MqttCommandProtocol.ForLog(topic),
                args.ApplicationMessage.Payload.Length);

            return;
        }

        var payload =
            args.ApplicationMessage.ConvertPayloadToString()
            ?? string.Empty;

        _logger.LogDebug(
            "Received: {Topic} - {Payload}",
            MqttCommandProtocol.ForLog(topic),
            MqttCommandProtocol.ForLog(payload));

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
                MqttCommandProtocol.ForLog(topic));
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to process MQTT message: {Topic}",
                MqttCommandProtocol.ForLog(topic));
        }
    }

    public void Dispose()
    {
        _client.Dispose();
        _connectionLock.Dispose();
    }
}