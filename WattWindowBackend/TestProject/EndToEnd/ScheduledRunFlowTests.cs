using System.Net;
using System.Net.Http.Json;
using Domain.enums;
using Microsoft.EntityFrameworkCore;
using Web.Dtos;
using Web.MQTT;
using Web.Services;

namespace TestProject.EndToEnd;

[Collection(ApiCollection.Name)]
public class ScheduledRunFlowTests
{
    private readonly WattWindowApiFactory _factory;

    public ScheduledRunFlowTests(WattWindowApiFactory factory)
    {
        _factory = factory;
    }

    private sealed record Setup(
        HttpClient Client,
        SmartPlugDto Plug,
        ApplianceDto Appliance,
        DateOnly Date);

    private async Task<Setup> CreateSetupAsync()
    {
        var client = await _factory.CreateUserClientAsync();
        var plug = await client.CreatePlugAsync();
        var appliance = await client.CreateApplianceAsync(plug.Id);
        var date = ApiTestHelpers.TomorrowInVienna();

        await _factory.ReplacePricesAsync(
            ApiTestHelpers.HourlyPrices(date, 200m, (13, 20m), (14, 20m)));

        return new Setup(client, plug, appliance, date);
    }

    private static async Task<ScheduledRunDto> ScheduleAsync(Setup setup)
    {
        var response = await setup.Client.PostAsJsonAsync(
            "/api/scheduledrun",
            new CreateScheduledRunDto
            {
                ApplianceId = setup.Appliance.Id,
                Date = setup.Date
            });

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);

        return (await response.Content
            .ReadFromJsonAsync<ScheduledRunDto>())!;
    }

    private Task StartRunNowAsync(long runId)
    {
        return _factory.UseDbAsync(async context =>
        {
            var run = await context.ScheduledRuns
                .Include(r => r.SwitchCommands)
                .SingleAsync(r => r.Id == runId);

            var now = DateTime.UtcNow;

            run.StartUtc = now.AddMinutes(-1);
            run.EndUtc = now.AddMinutes(30);

            foreach (var command in run.SwitchCommands)
            {
                command.DueAtUtc = command.Action == SwitchAction.On
                    ? run.StartUtc
                    : run.EndUtc;
            }

            await context.SaveChangesAsync();
        });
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

    private Task<SwitchCommandDispatch?> ClaimAsync(long runId)
    {
        return _factory.UseServiceAsync<SwitchCommandService, SwitchCommandDispatch?>(
            service => service.ClaimNextAsync(onlyRunId: runId));
    }

    private Task AcknowledgeAsync(
        SmartPlugDto plug,
        SwitchCommandDispatch dispatch,
        bool success = true,
        bool? isOn = null,
        string? error = null)
    {
        var ackTopic = plug.CommandTopic[..^4] + "/ack";

        var acknowledgement = new MqttSwitchAcknowledgement(
            dispatch.CommandId,
            dispatch.AttemptNumber,
            dispatch.Payload,
            isOn ?? dispatch.Payload == "ON",
            success,
            error);

        return _factory.UseServiceAsync<SwitchCommandAcknowledgementService, bool>(
            async service =>
            {
                await service.HandleAsync(ackTopic, acknowledgement);
                return true;
            });
    }

    private static Task<ScheduledRunDto?> GetRunAsync(Setup setup, long runId)
    {
        return setup.Client.GetFromJsonAsync<ScheduledRunDto>(
            $"/api/scheduledrun/{runId}");
    }

    [Fact]
    public async Task Create_SchedulesCheapestWindowWithBaselineAndCommands()
    {
        var setup = await CreateSetupAsync();

        var run = await ScheduleAsync(setup);

        var expectedStart = ApiTestHelpers.ViennaToUtc(
            setup.Date,
            new TimeOnly(13, 0));

        Assert.Equal("Scheduled", run.Status);
        Assert.Equal(expectedStart, run.StartUtc);
        Assert.Equal(expectedStart.AddHours(2), run.EndUtc);
        Assert.Equal(setup.Plug.Id, run.SmartPlugId);

        Assert.Equal(0.08m, run.EstimatedCostEur);
        Assert.Equal(0.8m, run.BaselineCostEur);
        Assert.Equal(0.72m, run.EstimatedSavingsEur);

        Assert.Equal(
            ApiTestHelpers.ViennaToUtc(setup.Date, new TimeOnly(18, 0)),
            run.BaselineStartUtc);

        Assert.Equal(2, run.SwitchCommands.Count);

        var on = run.SwitchCommands.Single(c => c.Action == "On");
        var off = run.SwitchCommands.Single(c => c.Action == "Off");

        Assert.Equal(run.StartUtc, on.DueAtUtc);
        Assert.Equal(run.EndUtc, off.DueAtUtc);
        Assert.All(run.SwitchCommands, c => Assert.Equal("Pending", c.Status));
    }

    [Fact]
    public async Task Create_Twice_ReturnsConflict()
    {
        var setup = await CreateSetupAsync();

        await ScheduleAsync(setup);

        var response = await setup.Client.PostAsJsonAsync(
            "/api/scheduledrun",
            new CreateScheduledRunDto
            {
                ApplianceId = setup.Appliance.Id,
                Date = setup.Date
            });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Create_ForApplianceWithoutPlug_ReturnsConflict()
    {
        var client = await _factory.CreateUserClientAsync();
        var appliance = await client.CreateApplianceAsync(null);

        var response = await client.PostAsJsonAsync(
            "/api/scheduledrun",
            new CreateScheduledRunDto
            {
                ApplianceId = appliance.Id,
                Date = ApiTestHelpers.TomorrowInVienna()
            });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("smart plug", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Create_ForOtherUsersAppliance_ReturnsNotFound()
    {
        var setup = await CreateSetupAsync();
        var stranger = await _factory.CreateUserClientAsync();

        var response = await stranger.PostAsJsonAsync(
            "/api/scheduledrun",
            new CreateScheduledRunDto
            {
                ApplianceId = setup.Appliance.Id,
                Date = setup.Date
            });

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Create_WithoutPrices_ReturnsConflict()
    {
        var setup = await CreateSetupAsync();

        await _factory.ReplacePricesAsync([]);

        var response = await setup.Client.PostAsJsonAsync(
            "/api/scheduledrun",
            new CreateScheduledRunDto
            {
                ApplianceId = setup.Appliance.Id,
                Date = setup.Date
            });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Cancel_CancelsRunAndCommands()
    {
        var setup = await CreateSetupAsync();
        var run = await ScheduleAsync(setup);

        var response = await setup.Client.PostAsync(
            $"/api/scheduledrun/{run.Id}/cancel",
            null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var cancelled = await response.Content
            .ReadFromJsonAsync<ScheduledRunDto>();

        Assert.Equal("Cancelled", cancelled!.Status);
        Assert.All(cancelled.SwitchCommands, c => Assert.Equal("Cancelled", c.Status));

        var again = await setup.Client.PostAsync(
            $"/api/scheduledrun/{run.Id}/cancel",
            null);

        Assert.Equal(HttpStatusCode.OK, again.StatusCode);

        var rescheduled = await ScheduleAsync(setup);

        Assert.NotEqual(run.Id, rescheduled.Id);
    }

    [Fact]
    public async Task Cancel_AfterStart_ReturnsConflict()
    {
        var setup = await CreateSetupAsync();
        var run = await ScheduleAsync(setup);

        await StartRunNowAsync(run.Id);

        var response = await setup.Client.PostAsync(
            $"/api/scheduledrun/{run.Id}/cancel",
            null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
    }

    [Fact]
    public async Task Cancel_ByOtherUser_ReturnsNotFound()
    {
        var setup = await CreateSetupAsync();
        var run = await ScheduleAsync(setup);

        var stranger = await _factory.CreateUserClientAsync();

        var response = await stranger.PostAsync(
            $"/api/scheduledrun/{run.Id}/cancel",
            null);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("Scheduled", (await GetRunAsync(setup, run.Id))!.Status);
    }

    [Fact]
    public async Task ManualSwitch_WithActiveRun_ReturnsConflict()
    {
        var setup = await CreateSetupAsync();
        await ScheduleAsync(setup);

        var response = await setup.Client.PostAsync(
            $"/api/smartplug/{setup.Plug.Id}/on",
            null);

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Contains("active scheduled run", await response.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Claim_BeforeDueTime_ReturnsNothing()
    {
        var setup = await CreateSetupAsync();
        var run = await ScheduleAsync(setup);

        Assert.Null(await ClaimAsync(run.Id));
    }

    [Fact]
    public async Task FullRun_CompletesAndShowsUpInSavingsStatisticsAndAchievements()
    {
        var setup = await CreateSetupAsync();
        var run = await ScheduleAsync(setup);

        await StartRunNowAsync(run.Id);

        var on = await ClaimAsync(run.Id);

        Assert.NotNull(on);
        Assert.Equal("ON", on!.Payload);
        Assert.Equal(1, on.AttemptNumber);
        Assert.Equal(setup.Plug.CommandTopic, on.Topic);
        Assert.NotNull(on.ExpiresAtUtc);

        await AcknowledgeAsync(setup.Plug, on);

        var running = await GetRunAsync(setup, run.Id);

        Assert.Equal("Running", running!.Status);
        Assert.NotNull(running.ActualStartUtc);
        Assert.Equal(
            "Acknowledged",
            running.SwitchCommands.Single(c => c.Action == "On").Status);

        await EndRunNowAsync(run.Id);

        var off = await ClaimAsync(run.Id);

        Assert.NotNull(off);
        Assert.Equal("OFF", off!.Payload);
        Assert.Null(off.ExpiresAtUtc);

        await AcknowledgeAsync(setup.Plug, off);

        var completed = await GetRunAsync(setup, run.Id);

        Assert.Equal("Completed", completed!.Status);
        Assert.NotNull(completed.ActualEndUtc);
        Assert.All(completed.SwitchCommands, c => Assert.Equal("Acknowledged", c.Status));

        var local = TimeZoneInfo.ConvertTimeFromUtc(
            completed.StartUtc,
            ApiTestHelpers.Vienna);

        var savings = await setup.Client.GetFromJsonAsync<SavingsDto>(
            $"/api/savings/monthly?year={local.Year}&month={local.Month}");

        Assert.Equal(1, savings!.CompletedRuns);
        Assert.Equal(0.72m, savings.TotalEstimatedSavingsEur);
        Assert.Equal(4m, savings.TotalEstimatedEnergyKwh);
        Assert.Equal(run.Id, savings.Runs.Single().RunId);

        // The chart's history: oldest month first, the requested month last with the same figures.
        var history = await setup.Client.GetFromJsonAsync<List<SavingsDto>>(
            $"/api/savings/history?year={local.Year}&month={local.Month}&months=3");
        var previous = new DateOnly(local.Year, local.Month, 1).AddMonths(-1);
        Assert.Equal(3, history!.Count);
        Assert.Equal((previous.Year, previous.Month), (history[1].Year, history[1].Month));
        Assert.Equal(0.72m, history[2].TotalEstimatedSavingsEur);
        Assert.Equal(0m, history[0].TotalEstimatedSavingsEur);
        Assert.Equal(
            HttpStatusCode.BadRequest,
            (await setup.Client.GetAsync($"/api/savings/history?year={local.Year}&month={local.Month}&months=25")).StatusCode);

        var statistics = await setup.Client.GetFromJsonAsync<StatisticsDto>(
            $"/api/statistics/monthly?year={local.Year}&month={local.Month}");

        Assert.Equal(1, statistics!.TotalRuns);
        Assert.Equal(1, statistics.CompletedRuns);
        Assert.Equal(setup.Appliance.Id, statistics.Appliances.Single().ApplianceId);

        var awarded = await _factory.UseServiceAsync<AchievementService, int>(
            service => service.EvaluateAllUsersAsync());

        Assert.True(awarded >= 1);

        var achievements = await setup.Client
            .GetFromJsonAsync<AchievementSummaryDto>("/api/achievement");

        var firstSpark = achievements!.Achievements
            .Single(a => a.Code == "FIRST_SPARK");

        Assert.True(firstSpark.IsUnlocked);
        Assert.NotNull(firstSpark.AwardedAtUtc);
        Assert.False(achievements.Achievements
            .Single(a => a.Code == "SMART_SCHEDULER")
            .IsUnlocked);

        var me = await setup.Client.GetFromJsonAsync<UserDto>("/api/auth/me");

        var secondEvaluation = await _factory.UseServiceAsync<AchievementService, int>(
            service => service.EvaluateUserAsync(me!.Id));

        Assert.Equal(0, secondEvaluation);
    }

    [Fact]
    public async Task RejectedAcknowledgement_SchedulesRetry()
    {
        var setup = await CreateSetupAsync();
        var run = await ScheduleAsync(setup);

        await StartRunNowAsync(run.Id);

        var on = await ClaimAsync(run.Id);

        await AcknowledgeAsync(
            setup.Plug,
            on!,
            success: false,
            isOn: false,
            error: "Relay stuck.");

        var current = await GetRunAsync(setup, run.Id);
        var command = current!.SwitchCommands.Single(c => c.Action == "On");

        Assert.Equal("Scheduled", current.Status);
        Assert.Equal("RetryPending", command.Status);
        Assert.Equal("Relay stuck.", command.LastError);
        Assert.True(command.NextAttemptAtUtc > DateTime.UtcNow);
    }

    [Fact]
    public async Task StaleAcknowledgement_IsIgnored()
    {
        var setup = await CreateSetupAsync();
        var run = await ScheduleAsync(setup);

        await StartRunNowAsync(run.Id);

        var on = await ClaimAsync(run.Id);

        await AcknowledgeAsync(
            setup.Plug,
            on! with { AttemptNumber = on.AttemptNumber + 1 });

        var current = await GetRunAsync(setup, run.Id);

        Assert.Equal("Scheduled", current!.Status);
        Assert.Equal(
            "Published",
            current.SwitchCommands.Single(c => c.Action == "On").Status);
    }

    [Fact]
    public async Task AcknowledgementOnWrongTopic_IsIgnored()
    {
        var setup = await CreateSetupAsync();
        var run = await ScheduleAsync(setup);

        await StartRunNowAsync(run.Id);

        var on = await ClaimAsync(run.Id);

        await _factory.UseServiceAsync<SwitchCommandAcknowledgementService, bool>(
            async service =>
            {
                await service.HandleAsync(
                    "wattwindow/plugs/0/ack",
                    new MqttSwitchAcknowledgement(
                        on!.CommandId,
                        on.AttemptNumber,
                        "ON",
                        true,
                        true,
                        null));

                return true;
            });

        Assert.Equal("Scheduled", (await GetRunAsync(setup, run.Id))!.Status);
    }

    [Fact]
    public async Task PublishFailure_IsRecordedForRetry()
    {
        var setup = await CreateSetupAsync();
        var run = await ScheduleAsync(setup);

        await StartRunNowAsync(run.Id);

        var on = await ClaimAsync(run.Id);

        await _factory.UseServiceAsync<SwitchCommandService, bool>(
            async service =>
            {
                await service.RecordPublishFailureAsync(
                    on!.CommandId,
                    on.AttemptNumber,
                    "Broker unreachable.");

                return true;
            });

        var command = (await GetRunAsync(setup, run.Id))!
            .SwitchCommands
            .Single(c => c.Action == "On");

        Assert.Equal("RetryPending", command.Status);
        Assert.Equal("Broker unreachable.", command.LastError);
        Assert.Equal(1, command.AttemptCount);
    }

    [Fact]
    public async Task OnCommand_GivesUpAfterThreeAttempts()
    {
        var setup = await CreateSetupAsync();
        var run = await ScheduleAsync(setup);

        await StartRunNowAsync(run.Id);

        for (var attempt = 1; attempt <= 3; attempt++)
        {
            var dispatch = await ClaimAsync(run.Id);

            Assert.Equal(attempt, dispatch!.AttemptNumber);

            await _factory.UseDbAsync(context =>
                context.SwitchCommands
                    .Where(c => c.Id == dispatch.CommandId)
                    .ExecuteUpdateAsync(s => s.SetProperty(
                        c => c.NextAttemptAtUtc,
                        (DateTime?)DateTime.UtcNow.AddSeconds(-1))));
        }

        Assert.Null(await ClaimAsync(run.Id));

        var command = (await GetRunAsync(setup, run.Id))!
            .SwitchCommands
            .Single(c => c.Action == "On");

        Assert.Equal("Failed", command.Status);
        Assert.Equal("ON retry limit reached.", command.LastError);
    }

    [Fact]
    public async Task RunWithoutActivation_FailsWhenEndIsReached()
    {
        var setup = await CreateSetupAsync();
        var run = await ScheduleAsync(setup);

        await StartRunNowAsync(run.Id);
        await EndRunNowAsync(run.Id);

        Assert.Null(await ClaimAsync(run.Id));

        var current = await GetRunAsync(setup, run.Id);

        Assert.Equal("Failed", current!.Status);
        Assert.Equal(
            "Failed",
            current.SwitchCommands.Single(c => c.Action == "On").Status);
        Assert.Equal(
            "Cancelled",
            current.SwitchCommands.Single(c => c.Action == "Off").Status);
    }

    [Fact]
    public async Task UnconfirmedActivation_FailsRunAfterDeactivation()
    {
        var setup = await CreateSetupAsync();
        var run = await ScheduleAsync(setup);

        await StartRunNowAsync(run.Id);

        await ClaimAsync(run.Id);

        await EndRunNowAsync(run.Id);

        var off = await ClaimAsync(run.Id);

        Assert.Equal("OFF", off!.Payload);

        await AcknowledgeAsync(setup.Plug, off);

        var current = await GetRunAsync(setup, run.Id);

        Assert.Equal("Failed", current!.Status);
        Assert.Equal(
            "Failed",
            current.SwitchCommands.Single(c => c.Action == "On").Status);
        Assert.Equal(
            "Acknowledged",
            current.SwitchCommands.Single(c => c.Action == "Off").Status);
    }

    [Fact]
    public async Task DisabledAppliance_PreventsActivation()
    {
        var setup = await CreateSetupAsync();
        var run = await ScheduleAsync(setup);

        await _factory.UseDbAsync(context =>
            context.Appliances
                .Where(a => a.Id == setup.Appliance.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(a => a.IsEnabled, false)));

        await StartRunNowAsync(run.Id);

        Assert.Null(await ClaimAsync(run.Id));

        var command = (await GetRunAsync(setup, run.Id))!
            .SwitchCommands
            .Single(c => c.Action == "On");

        Assert.Equal("Failed", command.Status);
        Assert.Contains("no longer permits activation", command.LastError);
    }

    [Fact]
    public async Task ScheduledRuns_AreListedNewestFirstForOwnerOnly()
    {
        var setup = await CreateSetupAsync();
        var first = await ScheduleAsync(setup);

        await setup.Client.PostAsync($"/api/scheduledrun/{first.Id}/cancel", null);

        var nextDay = setup with { Date = setup.Date.AddDays(1) };

        await _factory.ReplacePricesAsync(
            ApiTestHelpers.HourlyPrices(setup.Date, 200m, (13, 20m), (14, 20m))
                .Concat(ApiTestHelpers.HourlyPrices(nextDay.Date, 200m, (13, 20m), (14, 20m)))
                .GroupBy(p => p.StartUtc)
                .Select(g => g.Last()));

        var second = await ScheduleAsync(nextDay);

        var runs = await setup.Client.GetFromJsonAsync<List<ScheduledRunDto>>(
            "/api/scheduledrun");

        Assert.Equal([second.Id, first.Id], runs!.Select(r => r.Id));

        var stranger = await _factory.CreateUserClientAsync();

        var foreign = await stranger.GetFromJsonAsync<List<ScheduledRunDto>>(
            "/api/scheduledrun");

        Assert.Empty(foreign!);
    }
}
