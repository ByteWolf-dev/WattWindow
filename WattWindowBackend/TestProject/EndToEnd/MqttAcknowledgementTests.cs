using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Domain.enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using MQTTnet;
using MQTTnet.Protocol;
using Web.Dtos;
using Web.MQTT;
using Web.Services;

namespace TestProject.EndToEnd;

[Collection(ApiCollection.Name)]
public class MqttAcknowledgementTests
{
    private readonly WattWindowApiFactory _factory;

    public MqttAcknowledgementTests(WattWindowApiFactory factory)
    {
        _factory = factory;
    }

    private sealed record Setup(
        HttpClient Client,
        SmartPlugDto Plug,
        ScheduledRunDto Run);

    private async Task<Setup> CreateStartedRunAsync()
    {
        var client = await _factory.CreateUserClientAsync();
        var plug = await client.CreatePlugAsync();
        var appliance = await client.CreateApplianceAsync(plug.Id);
        var date = ApiTestHelpers.TomorrowInVienna();

        await _factory.ReplacePricesAsync(
            ApiTestHelpers.HourlyPrices(date, 200m, (13, 20m), (14, 20m)));

        var response = await client.PostAsJsonAsync(
            "/api/scheduledrun",
            new CreateScheduledRunDto
            {
                ApplianceId = appliance.Id,
                Date = date
            });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var run = (await response.Content
            .ReadFromJsonAsync<ScheduledRunDto>())!;

        await _factory.UseDbAsync(async context =>
        {
            var stored = await context.ScheduledRuns
                .Include(r => r.SwitchCommands)
                .SingleAsync(r => r.Id == run.Id);

            var now = DateTime.UtcNow;

            stored.StartUtc = now.AddMinutes(-1);
            stored.EndUtc = now.AddMinutes(30);

            foreach (var command in stored.SwitchCommands)
            {
                command.DueAtUtc = command.Action == SwitchAction.On
                    ? stored.StartUtc
                    : stored.EndUtc;
            }

            await context.SaveChangesAsync();
        });

        return new Setup(client, plug, run);
    }

    private Task EndRunNowAsync(long runId)
    {
        return _factory.UseDbAsync(async context =>
        {
            var run = await context.ScheduledRuns
                .Include(r => r.SwitchCommands)
                .SingleAsync(r => r.Id == runId);

            run.EndUtc = DateTime.UtcNow.AddSeconds(-1);

            run.SwitchCommands
                .Single(c => c.Action == SwitchAction.Off)
                .DueAtUtc = run.EndUtc;

            await context.SaveChangesAsync();
        });
    }

    private Task AllowRetryNowAsync(long commandId)
    {
        return _factory.UseDbAsync(context =>
            context.SwitchCommands
                .Where(c => c.Id == commandId)
                .ExecuteUpdateAsync(s => s.SetProperty(
                    c => c.NextAttemptAtUtc,
                    (DateTime?)DateTime.UtcNow.AddSeconds(-1))));
    }

    private Task<SwitchCommandDispatch?> ClaimAsync(long runId)
    {
        return _factory.UseServiceAsync<SwitchCommandService, SwitchCommandDispatch?>(
            service => service.ClaimNextAsync(onlyRunId: runId));
    }

    private async Task<SwitchCommandDispatch> ClaimOnAsync(Setup setup)
    {
        var on = await ClaimAsync(setup.Run.Id);

        Assert.NotNull(on);
        Assert.Equal("ON", on!.Payload);

        return on;
    }

    private async Task<SwitchCommandDispatch> StartAndClaimOffAsync(Setup setup)
    {
        await AcknowledgeAsync(setup.Plug, await ClaimOnAsync(setup));
        await EndRunNowAsync(setup.Run.Id);

        var off = await ClaimAsync(setup.Run.Id);

        Assert.NotNull(off);
        Assert.Equal("OFF", off!.Payload);

        return off;
    }

    private static string AckTopic(SmartPlugDto plug)
    {
        return plug.CommandTopic[..^4] + "/ack";
    }

    private static MqttSwitchAcknowledgement Ack(
        SwitchCommandDispatch dispatch,
        bool success = true,
        bool? isOn = null,
        string? error = null)
    {
        return new MqttSwitchAcknowledgement(
            dispatch.CommandId,
            dispatch.AttemptNumber,
            dispatch.Payload,
            isOn ?? dispatch.Payload == "ON",
            success,
            error);
    }

    private Task AcknowledgeAsync(
        string topic,
        MqttSwitchAcknowledgement acknowledgement)
    {
        return _factory.UseServiceAsync<SwitchCommandAcknowledgementService, bool>(
            async service =>
            {
                await service.HandleAsync(topic, acknowledgement);
                return true;
            });
    }

    private Task AcknowledgeAsync(
        SmartPlugDto plug,
        SwitchCommandDispatch dispatch,
        bool success = true,
        bool? isOn = null,
        string? error = null)
    {
        return AcknowledgeAsync(
            AckTopic(plug),
            Ack(dispatch, success, isOn, error));
    }

    private static async Task<ScheduledRunDto> GetRunAsync(Setup setup)
    {
        return (await setup.Client.GetFromJsonAsync<ScheduledRunDto>(
            $"/api/scheduledrun/{setup.Run.Id}"))!;
    }

    private static SwitchCommandDto On(ScheduledRunDto run)
    {
        return run.SwitchCommands.Single(c => c.Action == "On");
    }

    private static SwitchCommandDto Off(ScheduledRunDto run)
    {
        return run.SwitchCommands.Single(c => c.Action == "Off");
    }

    private static async Task AssertOnStillPublishedAsync(Setup setup)
    {
        var current = await GetRunAsync(setup);

        Assert.Equal("Scheduled", current.Status);
        Assert.Null(current.ActualStartUtc);
        Assert.Equal("Published", On(current).Status);
        Assert.Null(On(current).AcknowledgedAtUtc);
    }

    private MqttService CreateBackend()
    {
        return ActivatorUtilities.CreateInstance<MqttService>(
            _factory.Services);
    }

    private async Task<IMqttClient> ConnectDeviceAsync()
    {
        var client = new MqttClientFactory().CreateMqttClient();

        await client.ConnectAsync(
            new MqttClientOptionsBuilder()
                .WithTcpServer(_factory.MqttHost, _factory.MqttPort)
                .WithClientId("device-" + Guid.NewGuid().ToString("N"))
                .WithCleanSession()
                .Build());

        return client;
    }

    private static async Task PublishAsync(
        IMqttClient device,
        string topic,
        string payload,
        bool retain = false)
    {
        var result = await device.PublishAsync(
            new MqttApplicationMessageBuilder()
                .WithTopic(topic)
                .WithPayload(payload)
                .WithQualityOfServiceLevel(
                    MqttQualityOfServiceLevel.AtLeastOnce)
                .WithRetainFlag(retain)
                .Build());

        Assert.True(result.IsSuccess);
    }

    private static string Json(MqttSwitchAcknowledgement acknowledgement)
    {
        return JsonSerializer.Serialize(
            acknowledgement,
            MqttCommandProtocol.JsonOptions);
    }

    private static async Task<ScheduledRunDto> WaitForRunAsync(
        Setup setup,
        Func<ScheduledRunDto, bool> condition)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);

        while (true)
        {
            var run = await GetRunAsync(setup);

            if (condition(run))
                return run;

            if (DateTime.UtcNow > deadline)
                Assert.Fail($"Run {run.Id} stayed {run.Status}.");

            await Task.Delay(100);
        }
    }

    [Fact]
    public async Task DuplicateOnAcknowledgement_KeepsFirstConfirmation()
    {
        var setup = await CreateStartedRunAsync();
        var on = await ClaimOnAsync(setup);

        await AcknowledgeAsync(setup.Plug, on);

        var first = await GetRunAsync(setup);

        await AcknowledgeAsync(setup.Plug, on);
        await AcknowledgeAsync(setup.Plug, on, success: false, isOn: false, error: "Late duplicate.");

        var current = await GetRunAsync(setup);

        Assert.Equal("Running", current.Status);
        Assert.Equal(first.ActualStartUtc, current.ActualStartUtc);
        Assert.Equal("Acknowledged", On(current).Status);
        Assert.Equal(On(first).AcknowledgedAtUtc, On(current).AcknowledgedAtUtc);
        Assert.Null(On(current).LastError);
    }

    [Fact]
    public async Task DuplicateOffAcknowledgement_KeepsCompletedRun()
    {
        var setup = await CreateStartedRunAsync();
        var off = await StartAndClaimOffAsync(setup);

        await AcknowledgeAsync(setup.Plug, off);

        var first = await GetRunAsync(setup);

        await AcknowledgeAsync(setup.Plug, off);

        var current = await GetRunAsync(setup);

        Assert.Equal("Completed", current.Status);
        Assert.Equal(first.ActualEndUtc, current.ActualEndUtc);
        Assert.Equal(Off(first).AcknowledgedAtUtc, Off(current).AcknowledgedAtUtc);
    }

    [Theory]
    [InlineData(0L)]
    [InlineData(-1L)]
    [InlineData(long.MaxValue)]
    public async Task AcknowledgementForUnknownCommand_IsIgnored(long commandId)
    {
        var setup = await CreateStartedRunAsync();
        var on = await ClaimOnAsync(setup);

        await AcknowledgeAsync(setup.Plug, on with { CommandId = commandId });

        await AssertOnStillPublishedAsync(setup);
    }

    [Fact]
    public async Task AcknowledgementForOtherRunsCommand_IsIgnored()
    {
        var setup = await CreateStartedRunAsync();
        var other = await CreateStartedRunAsync();

        var on = await ClaimOnAsync(setup);
        await ClaimOnAsync(other);

        await AcknowledgeAsync(other.Plug, on);

        await AssertOnStillPublishedAsync(setup);
        await AssertOnStillPublishedAsync(other);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(2)]
    [InlineData(int.MaxValue)]
    public async Task AcknowledgementWithIncorrectAttemptNumber_IsIgnored(int attemptNumber)
    {
        var setup = await CreateStartedRunAsync();
        var on = await ClaimOnAsync(setup);

        await AcknowledgeAsync(setup.Plug, on with { AttemptNumber = attemptNumber });

        await AssertOnStillPublishedAsync(setup);
    }

    [Fact]
    public async Task AcknowledgementForPreviousAttempt_IsIgnoredAfterRetry()
    {
        var setup = await CreateStartedRunAsync();
        var first = await ClaimOnAsync(setup);

        await AcknowledgeAsync(setup.Plug, first, success: false, isOn: false, error: "Relay stuck.");
        await AllowRetryNowAsync(first.CommandId);

        var second = await ClaimOnAsync(setup);

        Assert.Equal(2, second.AttemptNumber);

        await AcknowledgeAsync(setup.Plug, first);

        var current = await GetRunAsync(setup);

        Assert.Equal("Scheduled", current.Status);
        Assert.Equal("Published", On(current).Status);
        Assert.Equal(2, On(current).AttemptCount);
    }

    [Theory]
    [InlineData("set")]
    [InlineData("state")]
    [InlineData("ACK")]
    [InlineData("ack/")]
    [InlineData("ack/extra")]
    public async Task AcknowledgementOnWrongPlugTopic_IsIgnored(string suffix)
    {
        var setup = await CreateStartedRunAsync();
        var on = await ClaimOnAsync(setup);

        await AcknowledgeAsync(
            setup.Plug.CommandTopic[..^3] + suffix,
            Ack(on));

        await AssertOnStillPublishedAsync(setup);
    }

    [Fact]
    public async Task AcknowledgementOnOtherUsersPlugTopic_IsIgnored()
    {
        var setup = await CreateStartedRunAsync();
        var on = await ClaimOnAsync(setup);

        var stranger = await _factory.CreateUserClientAsync();
        var foreignPlug = await stranger.CreatePlugAsync();

        await AcknowledgeAsync(foreignPlug, on);

        await AssertOnStillPublishedAsync(setup);
    }

    [Theory]
    [InlineData("OFF")]
    [InlineData("on")]
    [InlineData("On")]
    [InlineData(" ON")]
    [InlineData("TOGGLE")]
    [InlineData("")]
    public async Task OnAcknowledgementWithIncorrectAction_IsIgnored(string action)
    {
        var setup = await CreateStartedRunAsync();
        var on = await ClaimOnAsync(setup);

        await AcknowledgeAsync(
            AckTopic(setup.Plug),
            Ack(on) with { Action = action });

        await AssertOnStillPublishedAsync(setup);
    }

    [Fact]
    public async Task OffAcknowledgementWithOnAction_IsIgnored()
    {
        var setup = await CreateStartedRunAsync();
        var off = await StartAndClaimOffAsync(setup);

        await AcknowledgeAsync(
            AckTopic(setup.Plug),
            Ack(off) with { Action = "ON", IsOn = true });

        var current = await GetRunAsync(setup);

        Assert.Equal("Running", current.Status);
        Assert.Null(current.ActualEndUtc);
        Assert.Equal("Published", Off(current).Status);
    }

    [Fact]
    public async Task NegativeAcknowledgement_WithoutError_UsesDefaultMessage()
    {
        var setup = await CreateStartedRunAsync();
        var on = await ClaimOnAsync(setup);

        await AcknowledgeAsync(setup.Plug, on, success: false, isOn: false);

        var command = On(await GetRunAsync(setup));

        Assert.Equal("RetryPending", command.Status);
        Assert.Equal("Device state does not match the requested action.", command.LastError);
    }

    [Fact]
    public async Task NegativeAcknowledgement_IsRetriedAndLaterSucceeds()
    {
        var setup = await CreateStartedRunAsync();
        var first = await ClaimOnAsync(setup);

        await AcknowledgeAsync(setup.Plug, first, success: false, isOn: false, error: "Relay stuck.");

        var rejected = On(await GetRunAsync(setup));

        Assert.Equal("RetryPending", rejected.Status);
        Assert.Equal("Relay stuck.", rejected.LastError);
        Assert.True(rejected.NextAttemptAtUtc > DateTime.UtcNow);

        Assert.Null(await ClaimAsync(setup.Run.Id));

        await AllowRetryNowAsync(first.CommandId);

        var second = await ClaimOnAsync(setup);

        Assert.Equal(first.CommandId, second.CommandId);
        Assert.Equal(2, second.AttemptNumber);

        await AcknowledgeAsync(setup.Plug, second);

        var current = await GetRunAsync(setup);

        Assert.Equal("Running", current.Status);
        Assert.NotNull(current.ActualStartUtc);
        Assert.Equal("Acknowledged", On(current).Status);
        Assert.Null(On(current).LastError);
        Assert.Null(On(current).NextAttemptAtUtc);
    }

    [Fact]
    public async Task NegativeAcknowledgements_FailOnCommandAfterRetryLimit()
    {
        var setup = await CreateStartedRunAsync();

        for (var attempt = 1; attempt <= 3; attempt++)
        {
            var on = await ClaimOnAsync(setup);

            Assert.Equal(attempt, on.AttemptNumber);

            await AcknowledgeAsync(setup.Plug, on, success: false, isOn: false, error: "Relay stuck.");
            await AllowRetryNowAsync(on.CommandId);
        }

        Assert.Null(await ClaimAsync(setup.Run.Id));

        var command = On(await GetRunAsync(setup));

        Assert.Equal("Failed", command.Status);
        Assert.Equal("ON retry limit reached.", command.LastError);
    }

    [Fact]
    public async Task NegativeOffAcknowledgement_KeepsRunRunningUntilRetrySucceeds()
    {
        var setup = await CreateStartedRunAsync();
        var off = await StartAndClaimOffAsync(setup);

        await AcknowledgeAsync(setup.Plug, off, success: false, isOn: true, error: "Relay welded.");

        var rejected = await GetRunAsync(setup);

        Assert.Equal("Running", rejected.Status);
        Assert.Null(rejected.ActualEndUtc);
        Assert.Equal("RetryPending", Off(rejected).Status);
        Assert.Equal("Relay welded.", Off(rejected).LastError);

        await AllowRetryNowAsync(off.CommandId);

        var retry = await ClaimAsync(setup.Run.Id);

        Assert.Equal("OFF", retry!.Payload);
        Assert.Equal(2, retry.AttemptNumber);

        await AcknowledgeAsync(setup.Plug, retry);

        var current = await GetRunAsync(setup);

        Assert.Equal("Completed", current.Status);
        Assert.NotNull(current.ActualEndUtc);
    }

    [Fact]
    public async Task SuccessfulOnAcknowledgement_ReportingOffState_SchedulesRetry()
    {
        var setup = await CreateStartedRunAsync();
        var on = await ClaimOnAsync(setup);

        await AcknowledgeAsync(setup.Plug, on, success: true, isOn: false);

        var current = await GetRunAsync(setup);

        Assert.Equal("Scheduled", current.Status);
        Assert.Null(current.ActualStartUtc);
        Assert.Equal("RetryPending", On(current).Status);
        Assert.Equal("Device state does not match the requested action.", On(current).LastError);
    }

    [Fact]
    public async Task SuccessfulOffAcknowledgement_ReportingOnState_SchedulesRetry()
    {
        var setup = await CreateStartedRunAsync();
        var off = await StartAndClaimOffAsync(setup);

        await AcknowledgeAsync(setup.Plug, off, success: true, isOn: true);

        var current = await GetRunAsync(setup);

        Assert.Equal("Running", current.Status);
        Assert.Null(current.ActualEndUtc);
        Assert.Equal("RetryPending", Off(current).Status);
        Assert.Equal("Device state does not match the requested action.", Off(current).LastError);
    }

    [Fact]
    public async Task LateOnAcknowledgement_AfterRunEnded_IsIgnored()
    {
        var setup = await CreateStartedRunAsync();
        var on = await ClaimOnAsync(setup);

        await EndRunNowAsync(setup.Run.Id);
        await AcknowledgeAsync(setup.Plug, on);

        await AssertOnStillPublishedAsync(setup);

        var off = await ClaimAsync(setup.Run.Id);

        Assert.Equal("OFF", off!.Payload);

        await AcknowledgeAsync(setup.Plug, on);
        await AcknowledgeAsync(setup.Plug, off);

        var current = await GetRunAsync(setup);

        Assert.Equal("Failed", current.Status);
        Assert.Null(current.ActualStartUtc);
        Assert.Equal("Failed", On(current).Status);
    }

    [Fact]
    public async Task LateOnAcknowledgement_AfterDeactivationAttempt_IsIgnored()
    {
        var setup = await CreateStartedRunAsync();
        var on = await ClaimOnAsync(setup);

        await _factory.UseDbAsync(context =>
            context.SwitchCommands
                .Where(c =>
                    c.ScheduledRunId == setup.Run.Id &&
                    c.Action == SwitchAction.Off)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.AttemptCount, 1)));

        await AcknowledgeAsync(setup.Plug, on);

        await AssertOnStillPublishedAsync(setup);
    }

    [Fact]
    public async Task ValidAcknowledgements_StartAndCompleteRun()
    {
        var setup = await CreateStartedRunAsync();
        var on = await ClaimOnAsync(setup);

        await AcknowledgeAsync(setup.Plug, on);

        var running = await GetRunAsync(setup);

        Assert.Equal("Running", running.Status);
        Assert.NotNull(running.ActualStartUtc);
        Assert.Equal("Acknowledged", On(running).Status);
        Assert.NotNull(On(running).AcknowledgedAtUtc);
        Assert.Null(On(running).NextAttemptAtUtc);

        await EndRunNowAsync(setup.Run.Id);

        var off = await ClaimAsync(setup.Run.Id);

        await AcknowledgeAsync(setup.Plug, off!);

        var completed = await GetRunAsync(setup);

        Assert.Equal("Completed", completed.Status);
        Assert.NotNull(completed.ActualEndUtc);
        Assert.All(completed.SwitchCommands, c => Assert.Equal("Acknowledged", c.Status));
    }

    [Fact]
    public async Task ValidAcknowledgementsOverBroker_StartAndCompleteRun()
    {
        var setup = await CreateStartedRunAsync();
        var on = await ClaimOnAsync(setup);

        using var backend = CreateBackend();
        using var device = await ConnectDeviceAsync();

        await backend.ConnectAsync();

        await PublishAsync(device, AckTopic(setup.Plug), Json(Ack(on)));

        await WaitForRunAsync(setup, r => r.Status == "Running");

        await EndRunNowAsync(setup.Run.Id);

        var off = await ClaimAsync(setup.Run.Id);

        await PublishAsync(device, AckTopic(setup.Plug), Json(Ack(off!)));

        var completed = await WaitForRunAsync(setup, r => r.Status == "Completed");

        Assert.All(completed.SwitchCommands, c => Assert.Equal("Acknowledged", c.Status));
    }

    [Fact]
    public async Task MalformedAcknowledgementsOverBroker_AreIgnored()
    {
        var setup = await CreateStartedRunAsync();
        var on = await ClaimOnAsync(setup);

        using var backend = CreateBackend();
        using var device = await ConnectDeviceAsync();

        await backend.ConnectAsync();

        var topic = AckTopic(setup.Plug);
        var id = on.CommandId;

        string[] payloads =
        [
            "",
            "ON",
            "null",
            "[]",
            "{",
            "{\"commandId\":" + id,
            "{\"commandId\":\"abc\",\"attemptNumber\":1,\"action\":\"ON\",\"isOn\":true,\"success\":true}",
            "{\"commandId\":" + id + ",\"attemptNumber\":\"1\",\"action\":\"ON\",\"isOn\":true,\"success\":true}",
            "{\"commandId\":" + id + ",\"attemptNumber\":1,\"action\":\"ON\",\"isOn\":\"yes\",\"success\":true}",
            "{\"attemptNumber\":1,\"action\":\"ON\",\"isOn\":true,\"success\":true}",
            "{\"commandId\":" + id + ",\"action\":\"ON\",\"isOn\":true,\"success\":true}",
            "{\"commandId\":" + id + ",\"attemptNumber\":1,\"isOn\":true,\"success\":true}",
            "{\"commandId\":" + id + ",\"attemptNumber\":1,\"action\":\"ON\",\"success\":true}",
            "{\"commandId\":" + id + ",\"attemptNumber\":1,\"action\":\"ON\",\"isOn\":true}",
            "{\"commandId\":" + id + ",\"attemptNumber\":1,\"action\":null,\"isOn\":true,\"success\":true}"
        ];

        foreach (var payload in payloads)
            await PublishAsync(device, topic, payload);

        await PublishAsync(
            device,
            topic,
            Json(Ack(on, success: false, isOn: false, error: "Marker.")));

        var current = await WaitForRunAsync(
            setup,
            r => On(r).Status == "RetryPending");

        Assert.Equal("Scheduled", current.Status);
        Assert.Equal("Marker.", On(current).LastError);
        Assert.True(backend.IsReady);
    }

    [Fact]
    public async Task RetainedAcknowledgementOverBroker_IsIgnored()
    {
        var retained = await CreateStartedRunAsync();
        var live = await CreateStartedRunAsync();

        var retainedOn = await ClaimOnAsync(retained);
        var liveOn = await ClaimOnAsync(live);

        using var device = await ConnectDeviceAsync();

        await PublishAsync(
            device,
            AckTopic(retained.Plug),
            Json(Ack(retainedOn)),
            retain: true);

        try
        {
            using var backend = CreateBackend();

            await backend.ConnectAsync();

            await PublishAsync(device, AckTopic(live.Plug), Json(Ack(liveOn)));

            await WaitForRunAsync(live, r => r.Status == "Running");

            await AssertOnStillPublishedAsync(retained);
        }
        finally
        {
            await PublishAsync(device, AckTopic(retained.Plug), "", retain: true);
        }
    }
}
