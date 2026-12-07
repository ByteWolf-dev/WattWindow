using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using Domain.enums;
using Domain.model.enums;
using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Web.Dtos;
using Web.Services;
using Web.Workers;

namespace TestProject.EndToEnd;

/// <summary>
/// Full runs with the real background workers (MQTT connection, scheduler, plug simulator)
/// while the broker or the backend goes down in the middle.
/// </summary>
[Collection(ApiCollection.Name)]
public class RecoveryTests
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

    private readonly WattWindowApiFactory _factory;

    public RecoveryTests(WattWindowApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Run_CompletesAfterBrokerOutage()
    {
        // Own broker on a fixed port, so it comes back on the same address after a restart.
        var port = FreePort();

        await using var broker = new ContainerBuilder("eclipse-mosquitto:2")
            .WithPortBinding(port, 1883)
            .WithCommand("mosquitto", "-c", "/mosquitto-no-auth.conf")
            .WithWaitStrategy(Wait.ForUnixContainer()
                .UntilMessageIsLogged("mosquitto version .* running"))
            .Build();

        await broker.StartAsync();

        var runId = await CreateRunStartingNowAsync();

        using var backend = WorkerHost(port, runId);
        var client = backend.CreateClient();

        await WaitForAsync(() => RunStatusAsync(runId), ScheduledRunStatus.Running);

        await broker.StopAsync();

        await WaitForAsync(
            async () => (await client.GetAsync("/health")).StatusCode,
            HttpStatusCode.ServiceUnavailable);

        // The run ends while the broker is down: OFF cannot reach the plug.
        await EndRunNowAsync(runId);
        await Task.Delay(TimeSpan.FromSeconds(3));

        Assert.Equal(ScheduledRunStatus.Running, await RunStatusAsync(runId));

        await broker.StartAsync();

        await WaitForAsync(() => RunStatusAsync(runId), ScheduledRunStatus.Completed);

        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/health")).StatusCode);
    }

    [Fact]
    public async Task Run_CompletesAfterBackendCrashedBetweenClaimAndPublish()
    {
        var runId = await CreateRunStartingNowAsync();

        // Backend A claims the ON command and dies before publishing it.
        using (var crashed = _factory.WithWebHostBuilder(_ => { }))
        {
            await using var scope = crashed.Services.CreateAsyncScope();

            var claimed = await scope.ServiceProvider
                .GetRequiredService<SwitchCommandService>()
                .ClaimNextAsync(onlyRunId: runId);

            Assert.Equal("ON", claimed!.Payload);
            Assert.Equal(1, claimed.AttemptNumber);
        }

        // The acknowledgement timeout runs out while no backend is up.
        await _factory.UseDbAsync(context =>
            context.SwitchCommands
                .Where(c => c.ScheduledRunId == runId && c.Action == SwitchAction.On)
                .ExecuteUpdateAsync(s => s.SetProperty(
                    c => c.NextAttemptAtUtc,
                    (DateTime?)DateTime.UtcNow.AddSeconds(-1))));

        // Backend B starts and takes over from the database state alone.
        using var restarted = WorkerHost(_factory.MqttPort, runId);
        restarted.CreateClient();

        await WaitForAsync(() => RunStatusAsync(runId), ScheduledRunStatus.Running);

        var on = await _factory.UseDbAsync(context =>
            context.SwitchCommands.SingleAsync(c =>
                c.ScheduledRunId == runId && c.Action == SwitchAction.On));

        Assert.Equal(SwitchCommandStatus.Acknowledged, on.Status);
        Assert.Equal(2, on.AttemptCount);

        await EndRunNowAsync(runId);

        await WaitForAsync(() => RunStatusAsync(runId), ScheduledRunStatus.Completed);
    }

    // A backend with its real workers, scheduling only runId so leftovers of other tests stay untouched.
    private WebApplicationFactory<api.Program> WorkerHost(int mqttPort, long runId)
    {
        var id = Guid.NewGuid().ToString("N");

        return _factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("Mqtt:Port", mqttPort.ToString());
            builder.UseSetting("Mqtt:ClientId", "backend-" + id);
            builder.UseSetting("Mqtt:SimulatorClientId", "simulator-" + id);
            builder.UseSetting("Scheduler:TestRunId", runId.ToString());

            builder.ConfigureTestServices(services =>
            {
                services.AddHostedService<MqttWorker>();
                services.AddHostedService<SchedulerWorker>();
                services.AddHostedService<SimulatedSmartPlugWorker>();
            });
        });
    }

    private async Task<long> CreateRunStartingNowAsync()
    {
        await _factory.ReplacePricesAsync(
            ApiTestHelpers.HourlyPrices(
                ApiTestHelpers.TomorrowInVienna(), 200m, (13, 20m), (14, 20m)));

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

        await MoveRunAsync(run.Id, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(30));

        return run.Id;
    }

    private Task EndRunNowAsync(long runId)
    {
        return MoveRunAsync(runId, TimeSpan.FromMinutes(1), TimeSpan.FromSeconds(-1));
    }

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

    private Task<ScheduledRunStatus> RunStatusAsync(long runId)
    {
        return _factory.UseDbAsync(context =>
            context.ScheduledRuns
                .Where(r => r.Id == runId)
                .Select(r => r.Status)
                .SingleAsync());
    }

    private static async Task WaitForAsync<T>(Func<Task<T>> read, T expected)
    {
        var deadline = DateTime.UtcNow + Patience;
        var last = await read();

        while (!EqualityComparer<T>.Default.Equals(last, expected))
        {
            Assert.True(
                DateTime.UtcNow < deadline,
                $"Expected {expected} within {Patience.TotalSeconds} s, still {last}.");

            await Task.Delay(250);
            last = await read();
        }
    }

    private static int FreePort()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();

        return ((IPEndPoint)listener.LocalEndpoint).Port;
    }
}
