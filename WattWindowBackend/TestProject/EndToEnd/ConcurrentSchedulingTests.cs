using System.Net;
using System.Net.Http.Json;
using Domain.enums;
using Domain.model.enums;
using Microsoft.EntityFrameworkCore;
using Web.Dtos;
using Web.Services;

namespace TestProject.EndToEnd;

[Collection(ApiCollection.Name)]
public class ConcurrentSchedulingTests
{
    private const int Parallelism = 8;

    private readonly WattWindowApiFactory _factory;

    public ConcurrentSchedulingTests(WattWindowApiFactory factory)
    {
        _factory = factory;
    }

    private async Task<DateOnly> SeedPricesAsync()
    {
        var date = ApiTestHelpers.TomorrowInVienna();

        await _factory.ReplacePricesAsync(
            ApiTestHelpers.HourlyPrices(date, 200m, (13, 20m), (14, 20m)));

        return date;
    }

    private static Task<HttpResponseMessage> PostScheduleAsync(
        HttpClient client,
        long applianceId,
        DateOnly date)
    {
        return client.PostAsJsonAsync(
            "/api/scheduledrun",
            new CreateScheduledRunDto
            {
                ApplianceId = applianceId,
                Date = date
            });
    }

    // Fires all requests at once so they really overlap inside Postgres.
    private static async Task<HttpResponseMessage[]> FireTogetherAsync(
        IEnumerable<Func<Task<HttpResponseMessage>>> requests)
    {
        var gate = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var tasks = requests
            .Select(async request =>
            {
                await gate.Task;
                return await request();
            })
            .ToList();

        gate.SetResult();

        return await Task.WhenAll(tasks);
    }

    private Task AssertNoOverlappingActiveRunsAsync(long smartPlugId)
    {
        return _factory.UseDbAsync(async context =>
        {
            var runs = await context.ScheduledRuns
                .Where(r =>
                    r.SmartPlugId == smartPlugId &&
                    (r.Status == ScheduledRunStatus.Pending ||
                     r.Status == ScheduledRunStatus.Scheduled ||
                     r.Status == ScheduledRunStatus.Running))
                .OrderBy(r => r.StartUtc)
                .ToListAsync();

            for (var i = 1; i < runs.Count; i++)
                Assert.True(runs[i].StartUtc > runs[i - 1].EndUtc);
        });
    }

    private Task<int> CountRunsAsync(long smartPlugId)
    {
        return _factory.UseDbAsync(context =>
            context.ScheduledRuns.CountAsync(r => r.SmartPlugId == smartPlugId));
    }

    [Fact]
    public async Task SimultaneousRequests_ForSameAppliance_CreateExactlyOneRun()
    {
        var client = await _factory.CreateUserClientAsync();
        var plug = await client.CreatePlugAsync();
        var appliance = await client.CreateApplianceAsync(plug.Id);
        var date = await SeedPricesAsync();

        var responses = await FireTogetherAsync(
            Enumerable.Range(0, Parallelism)
                .Select(_ => (Func<Task<HttpResponseMessage>>)(
                    () => PostScheduleAsync(client, appliance.Id, date))));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.All(
            responses.Where(r => r.StatusCode != HttpStatusCode.Created),
            r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));

        Assert.Equal(1, await CountRunsAsync(plug.Id));
        await AssertNoOverlappingActiveRunsAsync(plug.Id);
    }

    [Fact]
    public async Task SimultaneousRequests_ForAppliancesSharingOnePlug_CreateExactlyOneRun()
    {
        var client = await _factory.CreateUserClientAsync();
        var plug = await client.CreatePlugAsync();
        var first = await client.CreateApplianceAsync(plug.Id);
        var second = await client.CreateApplianceAsync(plug.Id);
        var date = await SeedPricesAsync();

        var responses = await FireTogetherAsync(
            Enumerable.Range(0, Parallelism)
                .Select(i => i % 2 == 0 ? first.Id : second.Id)
                .Select(id => (Func<Task<HttpResponseMessage>>)(
                    () => PostScheduleAsync(client, id, date))));

        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.All(
            responses.Where(r => r.StatusCode != HttpStatusCode.Created),
            r => Assert.Equal(HttpStatusCode.Conflict, r.StatusCode));

        Assert.Equal(1, await CountRunsAsync(plug.Id));
        await AssertNoOverlappingActiveRunsAsync(plug.Id);
    }

    [Fact]
    public async Task SimultaneousRequests_ForIndependentAppliances_AllSucceed()
    {
        var date = await SeedPricesAsync();

        // Two users with two plugs each: nothing is shared, so nothing may be rejected.
        var setups = new List<(HttpClient Client, long PlugId, long ApplianceId)>();

        for (var u = 0; u < 2; u++)
        {
            var client = await _factory.CreateUserClientAsync();

            for (var p = 0; p < Parallelism / 2; p++)
            {
                var plug = await client.CreatePlugAsync();
                var appliance = await client.CreateApplianceAsync(plug.Id);
                setups.Add((client, plug.Id, appliance.Id));
            }
        }

        var responses = await FireTogetherAsync(
            setups.Select(s => (Func<Task<HttpResponseMessage>>)(
                () => PostScheduleAsync(s.Client, s.ApplianceId, date))));

        foreach (var response in responses)
        {
            Assert.True(
                response.StatusCode == HttpStatusCode.Created,
                $"{response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        }

        foreach (var setup in setups)
            Assert.Equal(1, await CountRunsAsync(setup.PlugId));
    }

    [Fact]
    public async Task SimultaneousCancellations_AllSucceedAndCancelEverything()
    {
        var client = await _factory.CreateUserClientAsync();
        var plug = await client.CreatePlugAsync();
        var appliance = await client.CreateApplianceAsync(plug.Id);
        var date = await SeedPricesAsync();

        var created = await PostScheduleAsync(client, appliance.Id, date);
        var run = (await created.Content.ReadFromJsonAsync<ScheduledRunDto>())!;

        var responses = await FireTogetherAsync(
            Enumerable.Range(0, Parallelism)
                .Select(_ => (Func<Task<HttpResponseMessage>>)(
                    () => client.PostAsync($"/api/scheduledrun/{run.Id}/cancel", null))));

        Assert.All(responses, r => Assert.Equal(HttpStatusCode.OK, r.StatusCode));

        var stored = await _factory.UseDbAsync(context =>
            context.ScheduledRuns
                .Include(r => r.SwitchCommands)
                .SingleAsync(r => r.Id == run.Id));

        Assert.Equal(ScheduledRunStatus.Cancelled, stored.Status);
        Assert.All(
            stored.SwitchCommands,
            c => Assert.Equal(SwitchCommandStatus.Cancelled, c.Status));
    }

    [Fact]
    public async Task CancellationRacingDispatch_ExactlyOneWins()
    {
        var client = await _factory.CreateUserClientAsync();
        var date = await SeedPricesAsync();

        for (var round = 0; round < 5; round++)
        {
            var plug = await client.CreatePlugAsync();
            var appliance = await client.CreateApplianceAsync(plug.Id);

            var created = await PostScheduleAsync(client, appliance.Id, date);
            var run = (await created.Content.ReadFromJsonAsync<ScheduledRunDto>())!;

            // The run still starts in the future (cancellable) but its ON command
            // is already due (claimable): both sides of the race are allowed to win.
            await _factory.UseDbAsync(context =>
                context.SwitchCommands
                    .Where(c => c.ScheduledRunId == run.Id && c.Action == SwitchAction.On)
                    .ExecuteUpdateAsync(s => s.SetProperty(
                        c => c.DueAtUtc,
                        DateTime.UtcNow.AddSeconds(-1))));

            var gate = new TaskCompletionSource(
                TaskCreationOptions.RunContinuationsAsynchronously);

            var cancelTask = Task.Run(async () =>
            {
                await gate.Task;
                return await client.PostAsync($"/api/scheduledrun/{run.Id}/cancel", null);
            });

            var claimTask = Task.Run(async () =>
            {
                await gate.Task;
                return await _factory.UseServiceAsync<SwitchCommandService, SwitchCommandDispatch?>(
                    service => service.ClaimNextAsync(onlyRunId: run.Id));
            });

            gate.SetResult();

            var cancel = await cancelTask;
            var dispatch = await claimTask;

            var stored = await _factory.UseDbAsync(context =>
                context.ScheduledRuns
                    .Include(r => r.SwitchCommands)
                    .SingleAsync(r => r.Id == run.Id));

            var on = stored.SwitchCommands.Single(c => c.Action == SwitchAction.On);

            if (cancel.StatusCode == HttpStatusCode.OK)
            {
                Assert.Null(dispatch);
                Assert.Equal(ScheduledRunStatus.Cancelled, stored.Status);
                Assert.Equal(SwitchCommandStatus.Cancelled, on.Status);
                Assert.Equal(0, on.AttemptCount);
            }
            else
            {
                Assert.Equal(HttpStatusCode.Conflict, cancel.StatusCode);
                Assert.NotNull(dispatch);
                Assert.Equal("ON", dispatch!.Payload);
                Assert.Equal(ScheduledRunStatus.Scheduled, stored.Status);
                Assert.Equal(SwitchCommandStatus.Published, on.Status);
                Assert.Equal(1, on.AttemptCount);
            }
        }
    }
}
