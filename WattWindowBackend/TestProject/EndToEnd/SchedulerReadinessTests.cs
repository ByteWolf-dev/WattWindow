using System.Net;
using System.Net.Http.Json;
using Domain.enums;
using Domain.model.enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Hosting.Internal;
using Microsoft.Extensions.Logging.Abstractions;
using MQTTnet;
using Web.Dtos;
using Web.MQTT;
using Web.Services;
using Web.Workers;

namespace TestProject.EndToEnd;

[Collection(ApiCollection.Name)]
public class SchedulerReadinessTests
{
    private readonly WattWindowApiFactory _factory;

    public SchedulerReadinessTests(WattWindowApiFactory factory)
    {
        _factory = factory;
    }

    private sealed record Setup(
        HttpClient Client,
        SmartPlugDto Plug,
        ApplianceDto Appliance,
        ScheduledRunDto Run);

    private async Task<Setup> CreateRunAsync()
    {
        var client = await _factory.CreateUserClientAsync();
        var plug = await client.CreatePlugAsync();
        var appliance = await client.CreateApplianceAsync(plug.Id);

        var response = await client.PostAsJsonAsync(
            "/api/scheduledrun",
            new CreateScheduledRunDto
            {
                ApplianceId = appliance.Id,
                Date = ApiTestHelpers.TomorrowInVienna()
            });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        var run = (await response.Content.ReadFromJsonAsync<ScheduledRunDto>())!;

        return new Setup(client, plug, appliance, run);
    }

    private Task SeedPricesAsync()
    {
        return _factory.ReplacePricesAsync(
            ApiTestHelpers.HourlyPrices(
                ApiTestHelpers.TomorrowInVienna(), 200m, (13, 20m), (14, 20m)));
    }

    // Moves the run so that it started startedAgo ago and ends endsIn from now.
    private Task MoveRunAsync(long runId, TimeSpan startedAgo, TimeSpan endsIn)
    {
        return _factory.UseDbAsync(async context =>
        {
            var run = await context.ScheduledRuns
                .Include(r => r.SwitchCommands)
                .SingleAsync(r => r.Id == runId);

            var now = DateTime.UtcNow;

            run.StartUtc = now - startedAgo;
            run.EndUtc = now + endsIn;

            foreach (var command in run.SwitchCommands)
            {
                command.DueAtUtc = command.Action == SwitchAction.On
                    ? run.StartUtc
                    : run.EndUtc;
            }

            await context.SaveChangesAsync();
        });
    }

    private Task<SwitchCommandDispatch?> ClaimAsync(long? runId = null)
    {
        return _factory.UseServiceAsync<SwitchCommandService, SwitchCommandDispatch?>(
            service => service.ClaimNextAsync(onlyRunId: runId));
    }

    // Claims everything that is due, the way one scheduler tick does.
    private async Task<List<SwitchCommandDispatch>> ClaimAllDueAsync()
    {
        var dispatches = new List<SwitchCommandDispatch>();

        while (await ClaimAsync() is { } dispatch)
            dispatches.Add(dispatch);

        return dispatches;
    }

    private Task AcknowledgeAsync(SwitchCommandDispatch dispatch, SmartPlugDto plug)
    {
        return _factory.UseServiceAsync<SwitchCommandAcknowledgementService, bool>(
            async service =>
            {
                await service.HandleAsync(
                    plug.CommandTopic[..^4] + "/ack",
                    new MqttSwitchAcknowledgement(
                        dispatch.CommandId,
                        dispatch.AttemptNumber,
                        dispatch.Payload,
                        dispatch.Payload == "ON",
                        true,
                        null));

                return true;
            });
    }

    private Task<Domain.model.ScheduledRun> LoadRunAsync(long runId)
    {
        return _factory.UseDbAsync(context =>
            context.ScheduledRuns
                .Include(r => r.SwitchCommands)
                .SingleAsync(r => r.Id == runId));
    }

    private static long CommandId(Domain.model.ScheduledRun run, SwitchAction action)
    {
        return run.SwitchCommands.Single(c => c.Action == action).Id;
    }

    [Fact]
    public async Task RunsOfMultipleUsers_AreAllSwitchedInOneTick()
    {
        await SeedPricesAsync();

        var setups = new List<Setup>();

        for (var i = 0; i < 3; i++)
            setups.Add(await CreateRunAsync());

        // Leftovers from other tests must not be due during this test.
        await ClaimAllDueAsync();

        foreach (var setup in setups)
            await MoveRunAsync(setup.Run.Id, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(30));

        var onTick = await ClaimAllDueAsync();

        foreach (var setup in setups)
        {
            var on = onTick.Single(d => d.Topic == setup.Plug.CommandTopic);

            Assert.Equal("ON", on.Payload);
            await AcknowledgeAsync(on, setup.Plug);
        }

        foreach (var setup in setups)
            await MoveRunAsync(setup.Run.Id, TimeSpan.FromMinutes(1), TimeSpan.FromSeconds(-1));

        var offTick = await ClaimAllDueAsync();

        foreach (var setup in setups)
        {
            var off = offTick.Single(d => d.Topic == setup.Plug.CommandTopic);

            Assert.Equal("OFF", off.Payload);
            await AcknowledgeAsync(off, setup.Plug);

            Assert.Equal(
                ScheduledRunStatus.Completed,
                (await LoadRunAsync(setup.Run.Id)).Status);
        }
    }

    [Fact]
    public async Task OverdueOff_IsDispatchedBeforeDueOn()
    {
        await SeedPricesAsync();

        var running = await CreateRunAsync();
        var starting = await CreateRunAsync();

        await ClaimAllDueAsync();

        await MoveRunAsync(running.Run.Id, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(30));
        await AcknowledgeAsync((await ClaimAsync(running.Run.Id))!, running.Plug);

        // The OFF has been overdue longer than the ON has been due.
        await MoveRunAsync(running.Run.Id, TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(-3));
        await MoveRunAsync(starting.Run.Id, TimeSpan.FromMinutes(4), TimeSpan.FromMinutes(30));

        var tick = await ClaimAllDueAsync();

        var off = tick.FindIndex(d => d.Topic == running.Plug.CommandTopic);
        var on = tick.FindIndex(d => d.Topic == starting.Plug.CommandTopic);

        Assert.Equal("OFF", tick[off].Payload);
        Assert.Equal("ON", tick[on].Payload);
        Assert.True(off < on);
    }

    [Fact]
    public async Task FailedCommand_DoesNotHideOtherDueCommands()
    {
        await SeedPricesAsync();

        var disabled = await CreateRunAsync();
        var healthy = await CreateRunAsync();

        await ClaimAllDueAsync();

        await _factory.UseDbAsync(context =>
            context.Appliances
                .Where(a => a.Id == disabled.Appliance.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(a => a.IsEnabled, false)));

        // The disabled run is due first, so it is processed first.
        await MoveRunAsync(disabled.Run.Id, TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(30));
        await MoveRunAsync(healthy.Run.Id, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(30));

        var dispatch = await ClaimAsync();

        Assert.Equal(healthy.Plug.CommandTopic, dispatch!.Topic);

        var failed = (await LoadRunAsync(disabled.Run.Id))
            .SwitchCommands.Single(c => c.Action == SwitchAction.On);

        Assert.Equal(SwitchCommandStatus.Failed, failed.Status);
        Assert.Equal(0, failed.AttemptCount);
    }

    [Fact]
    public async Task ExpiredOn_IsNeverPublished()
    {
        await SeedPricesAsync();

        var setup = await CreateRunAsync();

        // ON is due but the run window is over; OFF is not due yet, so the
        // ON command itself has to be rejected.
        await _factory.UseDbAsync(async context =>
        {
            var run = await context.ScheduledRuns
                .Include(r => r.SwitchCommands)
                .SingleAsync(r => r.Id == setup.Run.Id);

            var now = DateTime.UtcNow;

            run.StartUtc = now.AddMinutes(-30);
            run.EndUtc = now.AddSeconds(-1);
            run.SwitchCommands.Single(c => c.Action == SwitchAction.On).DueAtUtc = run.StartUtc;
            run.SwitchCommands.Single(c => c.Action == SwitchAction.Off).DueAtUtc = now.AddHours(1);

            await context.SaveChangesAsync();
        });

        Assert.Null(await ClaimAsync(setup.Run.Id));

        var on = (await LoadRunAsync(setup.Run.Id))
            .SwitchCommands.Single(c => c.Action == SwitchAction.On);

        Assert.Equal(SwitchCommandStatus.Failed, on.Status);
        Assert.Equal("ON command expired.", on.LastError);
        Assert.Equal(0, on.AttemptCount);
    }

    [Fact]
    public async Task UnacknowledgedOff_BacksOffButNeverGivesUp()
    {
        await SeedPricesAsync();

        var setup = await CreateRunAsync();

        await MoveRunAsync(setup.Run.Id, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(30));
        await AcknowledgeAsync((await ClaimAsync(setup.Run.Id))!, setup.Plug);
        await MoveRunAsync(setup.Run.Id, TimeSpan.FromMinutes(1), TimeSpan.FromSeconds(-1));

        int[] expectedSeconds = [15, 30, 60, 120, 240, 300, 300];

        for (var attempt = 1; attempt <= expectedSeconds.Length; attempt++)
        {
            var off = await ClaimAsync(setup.Run.Id);

            Assert.Equal("OFF", off!.Payload);
            Assert.Equal(attempt, off.AttemptNumber);

            var command = await _factory.UseDbAsync(context =>
                context.SwitchCommands.SingleAsync(c => c.Id == off.CommandId));

            Assert.Equal(
                expectedSeconds[attempt - 1],
                (command.NextAttemptAtUtc!.Value - command.LastAttemptAtUtc!.Value).TotalSeconds,
                precision: 0);

            // Simulate the acknowledgement timeout passing.
            await _factory.UseDbAsync(context =>
                context.SwitchCommands
                    .Where(c => c.Id == off.CommandId)
                    .ExecuteUpdateAsync(s => s.SetProperty(
                        c => c.NextAttemptAtUtc,
                        (DateTime?)DateTime.UtcNow.AddSeconds(-1))));
        }

        Assert.Equal(ScheduledRunStatus.Running, (await LoadRunAsync(setup.Run.Id)).Status);
    }

    [Theory]
    [InlineData(10, 0)] // switched on 10 minutes late
    [InlineData(0, 10)] // switched off 10 minutes late
    public async Task RunOutsideItsPlannedWindow_IsNotCountedAsSavings(
        int startLateMinutes,
        int endLateMinutes)
    {
        await SeedPricesAsync();

        var setup = await CreateRunAsync();

        await MoveRunAsync(
            setup.Run.Id,
            TimeSpan.FromMinutes(1 + startLateMinutes),
            TimeSpan.FromMinutes(30));

        await AcknowledgeAsync((await ClaimAsync(setup.Run.Id))!, setup.Plug);

        // Shift the past an hour back (keeping the start delay) and let the
        // planned window end endLateMinutes ago.
        await _factory.UseDbAsync(async context =>
        {
            var stored = await context.ScheduledRuns
                .Include(r => r.SwitchCommands)
                .SingleAsync(r => r.Id == setup.Run.Id);

            stored.StartUtc = stored.StartUtc.AddHours(-1);
            stored.ActualStartUtc = stored.ActualStartUtc!.Value.AddHours(-1);
            stored.EndUtc = DateTime.UtcNow.AddMinutes(-endLateMinutes).AddSeconds(-1);
            stored.SwitchCommands.Single(c => c.Action == SwitchAction.Off).DueAtUtc = stored.EndUtc;

            await context.SaveChangesAsync();
        });

        var off = await ClaimAsync(setup.Run.Id);
        await AcknowledgeAsync(off!, setup.Plug);

        var run = await LoadRunAsync(setup.Run.Id);

        Assert.Equal(ScheduledRunStatus.Failed, run.Status);
        Assert.Contains(
            "savings are not counted",
            run.SwitchCommands.Single(c => c.Action == SwitchAction.Off).LastError);

        var local = TimeZoneInfo.ConvertTimeFromUtc(run.StartUtc, ApiTestHelpers.Vienna);

        var savings = await setup.Client.GetFromJsonAsync<SavingsDto>(
            $"/api/savings/monthly?year={local.Year}&month={local.Month}");

        Assert.Equal(0, savings!.CompletedRuns);
        Assert.Equal(0m, savings.TotalEstimatedSavingsEur);
    }

    [Fact]
    public async Task Simulator_RestoresLastKnownPlugStateOnStartup()
    {
        var client = await _factory.CreateUserClientAsync();
        var plug = await client.CreatePlugAsync();

        await _factory.UseDbAsync(context =>
            context.SmartPlugs
                .Where(p => p.Id == plug.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(p => p.IsOn, true)));

        var state = new TaskCompletionSource<string>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        using var observer = new MqttClientFactory().CreateMqttClient();

        observer.ApplicationMessageReceivedAsync += args =>
        {
            if (args.ApplicationMessage.Topic == plug.StateTopic)
                state.TrySetResult(args.ApplicationMessage.ConvertPayloadToString());

            return Task.CompletedTask;
        };

        await observer.ConnectAsync(
            new MqttClientOptionsBuilder()
                .WithTcpServer(_factory.MqttHost, _factory.MqttPort)
                .WithClientId("observer-" + Guid.NewGuid().ToString("N"))
                .WithCleanSession()
                .Build());

        await observer.SubscribeAsync(plug.StateTopic);

        using var simulator = ActivatorUtilities
            .CreateInstance<SimulatedSmartPlugWorker>(_factory.Services);

        await simulator.StartAsync(CancellationToken.None);

        try
        {
            Assert.Equal("ON", await state.Task.WaitAsync(TimeSpan.FromSeconds(15)));
        }
        finally
        {
            await simulator.StopAsync(CancellationToken.None);
        }
    }

    [Theory]
    [InlineData(null, "Production", true)]
    [InlineData("42", "Development", true)]
    [InlineData("42", "Production", false)]
    [InlineData("0", "Development", false)]
    public void TestRunId_IsOptionalAndDevelopmentOnly(
        string? testRunId,
        string environment,
        bool allowed)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Scheduler:TestRunId"] = testRunId
            })
            .Build();

        SchedulerWorker Create() => new(
            null!,
            null!,
            NullLogger<SchedulerWorker>.Instance,
            configuration,
            new HostingEnvironment { EnvironmentName = environment });

        if (allowed)
            Create().Dispose();
        else
            Assert.Throws<InvalidOperationException>(Create);
    }
}
