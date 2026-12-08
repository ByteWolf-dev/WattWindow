using System.Text.Json;
using System.Threading.Channels;
using Domain;
using Microsoft.EntityFrameworkCore;
using MQTTnet;
using MQTTnet.Protocol;
using Web.MQTT;
using Web.Services;

namespace Web.Workers;

public class SimulatedSmartPlugWorker : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<SimulatedSmartPlugWorker> _logger;

    private readonly Dictionary<long, bool> _states = new();

    private readonly string _host;
    private readonly int _port;
    private readonly string _clientId;
    private readonly string? _username;
    private readonly string? _password;

    public SimulatedSmartPlugWorker(
        IServiceScopeFactory scopeFactory,
        ILogger<SimulatedSmartPlugWorker> logger,
        IConfiguration configuration)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;

        _host = configuration["Mqtt:Host"]
            ?? throw new InvalidOperationException("Mqtt:Host not configured.");
        _port = configuration.GetValue("Mqtt:Port", 1883);
        _clientId = configuration["Mqtt:SimulatorClientId"]
            ?? throw new InvalidOperationException("Mqtt:SimulatorClientId not configured.");

        // The production broker needs a login; the simulator has its own account (see mosquitto/acl).
        _username = configuration["Mqtt:SimulatorUsername"];
        _password = configuration["Mqtt:SimulatorPassword"];
    }

    private sealed record IncomingCommand(
        string Topic,
        string Payload);

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        var factory = new MqttClientFactory();

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var client = factory.CreateMqttClient();

                var queue =
                    Channel.CreateBounded<IncomingCommand>(128);

                client.ApplicationMessageReceivedAsync += args =>
                {
                    if (args.ApplicationMessage.Retain)
                        return Task.CompletedTask;

                    var message = new IncomingCommand(
                        args.ApplicationMessage.Topic,
                        args.ApplicationMessage
                            .ConvertPayloadToString()
                        ?? string.Empty);

                    if (!queue.Writer.TryWrite(message))
                    {
                        _logger.LogWarning(
                            "Simulator command queue is full.");
                    }

                    return Task.CompletedTask;
                };

                var builder = new MqttClientOptionsBuilder()
                    .WithTcpServer(_host, _port)
                    .WithClientId(_clientId)
                    .WithCleanSession();

                if (!string.IsNullOrEmpty(_username))
                    builder.WithCredentials(_username, _password);

                var options = builder.Build();

                await client.ConnectAsync(
                    options,
                    stoppingToken);

                if (!client.IsConnected)
                {
                    throw new InvalidOperationException(
                        "Simulator connection failed.");
                }

                var subscription =
                    new MqttClientSubscribeOptionsBuilder()
                        .WithTopicFilter(filter => filter
                            .WithTopic("wattwindow/plugs/+/set")
                            .WithQualityOfServiceLevel(
                                MqttQualityOfServiceLevel.AtLeastOnce))
                        .Build();

                var result = await client.SubscribeAsync(
                    subscription,
                    stoppingToken);

                if (result.Items.Any(
                        item => (int)item.ResultCode >= 128))
                {
                    throw new InvalidOperationException(
                        "Simulator subscription failed.");
                }

                _logger.LogInformation(
                    "Multi-device smart plug simulator connected.");

                _logger.LogInformation(
                    "Simulator subscribed to wattwindow/plugs/+/set");

                await PublishInitialStatesAsync(
                    client,
                    stoppingToken);

                while (client.IsConnected &&
                       !stoppingToken.IsCancellationRequested)
                {
                    if (queue.Reader.TryRead(out var command))
                    {
                        await ProcessCommandAsync(
                            client,
                            command,
                            stoppingToken);
                    }
                    else
                    {
                        await Task.Delay(
                            100,
                            stoppingToken);
                    }
                }
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "Simulator connection or processing failed.");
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
    }

    private async Task PublishInitialStatesAsync(
        IMqttClient client,
        CancellationToken cancellationToken)
    {
        await using var scope =
            _scopeFactory.CreateAsyncScope();

        var context = scope.ServiceProvider
            .GetRequiredService<WattWindowDbContext>();

        var plugs = await context.SmartPlugs
            .AsNoTracking()
            .Where(p => p.IsSimulated)
            .Select(p => new
            {
                p.Id,
                p.StateTopic,
                p.IsOn
            })
            .ToListAsync(cancellationToken);

        foreach (var plug in plugs)
        {
            // After a restart, resume the last reported state instead of
            // claiming every plug is OFF while a run may still be active.
            if (!_states.TryGetValue(plug.Id, out var isOn))
            {
                isOn = plug.IsOn ?? false;
                _states[plug.Id] = isOn;
            }

            await PublishAsync(
                client,
                plug.StateTopic,
                isOn ? "ON" : "OFF",
                true,
                cancellationToken);
        }

        _logger.LogInformation(
            "Published initial states for {Count} simulated plugs.",
            plugs.Count);
    }

    private async Task ProcessCommandAsync(
        IMqttClient client,
        IncomingCommand message,
        CancellationToken cancellationToken)
    {
        await using var scope =
            _scopeFactory.CreateAsyncScope();

        var context = scope.ServiceProvider
            .GetRequiredService<WattWindowDbContext>();

        var plug = await context.SmartPlugs
            .AsNoTracking()
            .FirstOrDefaultAsync(
                p => p.CommandTopic == message.Topic &&
                     p.IsSimulated,
                cancellationToken);

        if (plug == null)
        {
            _logger.LogWarning(
                "Unknown simulated plug: {Topic}",
                message.Topic);

            return;
        }

        var guard = scope.ServiceProvider
            .GetRequiredService<SimulatorCommandGuard>();

        _states.TryGetValue(
            plug.Id,
            out var isOn);

        var payload = message.Payload.Trim();

        var manualAction = payload.ToUpperInvariant();

        // Handle manual ON/OFF commands.

        if (manualAction is "ON" or "OFF")
        {
            if (await guard.HasActiveRunAsync(
                    plug.Id,
                    cancellationToken))
            {
                _logger.LogWarning(
                    "Manual command rejected: plug {PlugId} " +
                    "has an active scheduled run.",
                    plug.Id);

                return;
            }

            if (manualAction == "ON" && !plug.IsEnabled)
                return;

            isOn = manualAction == "ON";

            _states[plug.Id] = isOn;

            await PublishAsync(
                client,
                plug.StateTopic,
                isOn ? "ON" : "OFF",
                true,
                cancellationToken);

            _logger.LogInformation(
                "Manual command: plug {PlugId} is {State}",
                plug.Id,
                isOn ? "ON" : "OFF");

            return;
        }

        // Deserialize scheduled JSON commands.

        MqttSwitchRequest? request;

        try
        {
            request =
                JsonSerializer.Deserialize<MqttSwitchRequest>(
                    payload,
                    MqttCommandProtocol.JsonOptions);
        }
        catch (JsonException)
        {
            _logger.LogWarning(
                "Invalid MQTT command JSON.");

            return;
        }

        if (request == null ||
            request.CommandId <= 0 ||
            request.AttemptNumber <= 0)
        {
            return;
        }

        string? error = null;

        // Validate the action and expiration.

        if (request.Action is not ("ON" or "OFF"))
        {
            error = "Unsupported command action.";
        }
        else if (request.Action == "ON")
        {
            if (!plug.IsEnabled)
            {
                error = "Smart plug is disabled.";
            }
            else if (!request.ExpiresAtUtc.HasValue ||
                     request.ExpiresAtUtc.Value.Kind !=
                         DateTimeKind.Utc ||
                     request.ExpiresAtUtc.Value <= DateTime.UtcNow)
            {
                error =
                    "ON command has expired or has invalid expiry.";
            }
        }

        // Validate the command against the current database state.

        if (error == null)
        {
            error = await guard.ValidateScheduledAsync(
                plug.Id,
                plug.UserId,
                request,
                cancellationToken);
        }

        // Execute only successfully validated commands.

        if (error == null)
        {
            isOn = request.Action == "ON";

            _states[plug.Id] = isOn;

            _logger.LogInformation(
                "Simulated plug {PlugId}: command {CommandId}, " +
                "attempt {AttemptNumber}, state {State}",
                plug.Id,
                request.CommandId,
                request.AttemptNumber,
                isOn ? "ON" : "OFF");
        }
        else
        {
            _logger.LogWarning(
                "Simulator rejected command {CommandId}: {Error}",
                request.CommandId,
                error);
        }

        // Publish the current device state.

        await PublishAsync(
            client,
            plug.StateTopic,
            isOn ? "ON" : "OFF",
            true,
            cancellationToken);

        // Create the correlated acknowledgement.

        var acknowledgement =
            new MqttSwitchAcknowledgement(
                request.CommandId,
                request.AttemptNumber,
                request.Action,
                isOn,
                error == null,
                error);

        var acknowledgementPayload =
            JsonSerializer.Serialize(
                acknowledgement,
                MqttCommandProtocol.JsonOptions);

        var acknowledgementTopic =
            plug.CommandTopic[..^4] + "/ack";

        // Acknowledgements must not be retained.

        await PublishAsync(
            client,
            acknowledgementTopic,
            acknowledgementPayload,
            false,
            cancellationToken);

        _logger.LogInformation(
            "Published acknowledgement for command {CommandId}. " +
            "Success: {Success}",
            request.CommandId,
            error == null);
    }

    private static async Task PublishAsync(
        IMqttClient client,
        string topic,
        string payload,
        bool retain,
        CancellationToken cancellationToken)
    {
        var message = new MqttApplicationMessageBuilder()
            .WithTopic(topic)
            .WithPayload(payload)
            .WithQualityOfServiceLevel(
                MqttQualityOfServiceLevel.AtLeastOnce)
            .WithRetainFlag(retain)
            .Build();

        var result = await client.PublishAsync(
            message,
            cancellationToken);

        if (!result.IsSuccess)
        {
            throw new InvalidOperationException(
                $"Simulator failed to publish to {topic}.");
        }
    }
}