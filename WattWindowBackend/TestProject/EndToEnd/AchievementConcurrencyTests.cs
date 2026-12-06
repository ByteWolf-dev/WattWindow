using System.Net.Http.Json;
using Domain.model;
using Domain.model.enums;
using Microsoft.EntityFrameworkCore;
using Web.Dtos;
using Web.Services;

namespace TestProject.EndToEnd;

[Collection(ApiCollection.Name)]
public class AchievementConcurrencyTests
{
    private const int Parallelism = 8;

    private readonly WattWindowApiFactory _factory;

    public AchievementConcurrencyTests(WattWindowApiFactory factory)
    {
        _factory = factory;
    }

    private async Task<(long UserId, long ApplianceId)> CreateUserAsync()
    {
        var client = await _factory.CreateUserClientAsync();
        var plug = await client.CreatePlugAsync();
        var appliance = await client.CreateApplianceAsync(plug.Id);
        var me = await client.GetFromJsonAsync<UserDto>("/api/auth/me");

        return (me!.Id, appliance.Id);
    }

    // 1 kWh and 1 EUR savings per run.
    private Task AddCompletedRunsAsync(long applianceId, int count)
    {
        return _factory.UseDbAsync(async context =>
        {
            for (var i = 0; i < count; i++)
            {
                var start = DateTime.UtcNow.AddDays(-i - 1);

                context.ScheduledRuns.Add(new ScheduledRun
                {
                    ApplianceId = applianceId,
                    StartUtc = start,
                    EndUtc = start.AddHours(1),
                    Status = ScheduledRunStatus.Completed,
                    RuntimeMinutes = 60,
                    PowerWatts = 1000,
                    BaselineCostEur = 1.5m,
                    EstimatedCostEur = 0.5m,
                    BaselineStartUtc = start
                });
            }

            await context.SaveChangesAsync();
        });
    }

    // Every call gets its own scope, so its own DbContext and connection.
    private Task<T[]> RunTogetherAsync<T>(Func<AchievementService, Task<T>> action)
    {
        var gate = new TaskCompletionSource(
            TaskCreationOptions.RunContinuationsAsynchronously);

        var tasks = Enumerable.Range(0, Parallelism)
            .Select(_ => Task.Run(async () =>
            {
                await gate.Task;
                return await _factory.UseServiceAsync(action);
            }))
            .ToList();

        gate.SetResult();

        return Task.WhenAll(tasks);
    }

    private Task<Dictionary<string, DateTime>> GetAwardsAsync(long userId)
    {
        return _factory.UseDbAsync(context =>
            context.UserAchievements
                .Where(a => a.UserId == userId)
                .Select(a => new { a.Achievement.Code, a.AwardedAtUtc })
                .ToDictionaryAsync(a => a.Code, a => a.AwardedAtUtc));
    }

    private Task EnsureCatalogAsync()
    {
        return _factory.UseServiceAsync<AchievementService, bool>(async service =>
        {
            await service.EnsureCatalogAsync();
            return true;
        });
    }

    [Fact]
    public async Task ConcurrentCatalogSeeding_IsIdempotent()
    {
        await EnsureCatalogAsync();

        var before = await _factory.UseDbAsync(context =>
            context.Achievements.OrderBy(a => a.Id).ToListAsync());

        await RunTogetherAsync(async service =>
        {
            await service.EnsureCatalogAsync();
            return true;
        });

        var after = await _factory.UseDbAsync(context =>
            context.Achievements.OrderBy(a => a.Id).ToListAsync());

        Assert.Equal(7, after.Count);
        Assert.Equal(
            before.Select(a => (a.Id, a.Code)),
            after.Select(a => (a.Id, a.Code)));
    }

    [Fact]
    public async Task ConcurrentUserEvaluation_AwardsEachAchievementOnce()
    {
        await EnsureCatalogAsync();

        var (userId, applianceId) = await CreateUserAsync();
        await AddCompletedRunsAsync(applianceId, 10);

        var awarded = await RunTogetherAsync(
            service => service.EvaluateUserAsync(userId));

        // FIRST_SPARK, SMART_SCHEDULER, FIRST_SAVINGS, BUDGET_OPTIMIZER
        var expected = new[]
        {
            "BUDGET_OPTIMIZER", "FIRST_SAVINGS", "FIRST_SPARK", "SMART_SCHEDULER"
        };

        Assert.Equal(expected.Length, awarded.Sum());
        Assert.Equal(expected, (await GetAwardsAsync(userId)).Keys.Order());
    }

    [Fact]
    public async Task ConcurrentEvaluationOfAllUsers_AwardsEveryUserOnce()
    {
        var (first, firstAppliance) = await CreateUserAsync();
        var (second, secondAppliance) = await CreateUserAsync();
        var (idle, _) = await CreateUserAsync();

        await AddCompletedRunsAsync(firstAppliance, 1);
        await AddCompletedRunsAsync(secondAppliance, 10);

        await RunTogetherAsync(service => service.EvaluateAllUsersAsync());

        Assert.Equal(
            ["FIRST_SAVINGS", "FIRST_SPARK"],
            (await GetAwardsAsync(first)).Keys.Order());

        Assert.Equal(4, (await GetAwardsAsync(second)).Count);
        Assert.Empty(await GetAwardsAsync(idle));

        // Everything is already awarded, so a second round awards nothing.
        await RunTogetherAsync(service => service.EvaluateUserAsync(first));
        await RunTogetherAsync(service => service.EvaluateUserAsync(second));

        Assert.Equal(2, (await GetAwardsAsync(first)).Count);
        Assert.Equal(4, (await GetAwardsAsync(second)).Count);
    }

    [Fact]
    public async Task Reevaluation_KeepsOriginalAwardTimestamps()
    {
        await EnsureCatalogAsync();

        var (userId, applianceId) = await CreateUserAsync();
        await AddCompletedRunsAsync(applianceId, 1);

        await RunTogetherAsync(service => service.EvaluateUserAsync(userId));

        var original = await GetAwardsAsync(userId);

        Assert.Equal(2, original.Count);

        await Task.Delay(50);

        await AddCompletedRunsAsync(applianceId, 9);

        await RunTogetherAsync(service => service.EvaluateUserAsync(userId));
        await RunTogetherAsync(service => service.EvaluateAllUsersAsync());

        var current = await GetAwardsAsync(userId);

        Assert.Equal(4, current.Count);

        foreach (var (code, awardedAt) in original)
            Assert.Equal(awardedAt, current[code]);

        Assert.All(
            current.Where(a => !original.ContainsKey(a.Key)),
            a => Assert.True(a.Value > original.Values.Max()));
    }
}
