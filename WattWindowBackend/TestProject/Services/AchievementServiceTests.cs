using Domain;
using Domain.model;
using Domain.model.enums;
using TestProject.Helpers;
using Web.Services;

namespace TestProject.Services;

public class AchievementServiceTests : IDisposable
{
    private readonly WattWindowDbContext _context = TestDb.Create();
    private readonly AchievementService _service;

    private readonly User _user = new() { Username = "anna" };
    private readonly Appliance _appliance;

    public AchievementServiceTests()
    {
        _context.Users.Add(_user);
        _context.SaveChanges();

        _appliance = new Appliance
        {
            UserId = _user.Id,
            Name = "Dishwasher",
            RuntimeMinutes = 60,
            PowerWatts = 1000
        };

        _context.Appliances.Add(_appliance);
        _context.SaveChanges();

        _service = new AchievementService(_context);
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private void AddRuns(
        int count,
        ScheduledRunStatus status,
        decimal savingsPerRun = 0m,
        int powerWatts = 1000,
        int runtimeMinutes = 60)
    {
        for (var i = 0; i < count; i++)
        {
            var start = DateTime.UtcNow.AddDays(-i - 1);

            _context.ScheduledRuns.Add(new ScheduledRun
            {
                ApplianceId = _appliance.Id,
                StartUtc = start,
                EndUtc = start.AddMinutes(runtimeMinutes),
                Status = status,
                RuntimeMinutes = runtimeMinutes,
                PowerWatts = powerWatts,
                BaselineCostEur = savingsPerRun,
                EstimatedCostEur = 0m
            });
        }

        _context.SaveChanges();
    }

    [Fact]
    public async Task GetProgressAsync_WithoutRuns_ReturnsEmptyProgress()
    {
        var result = await _service.GetProgressAsync(_user.Id);

        Assert.Equal(7, result.TotalAchievements);
        Assert.Equal(0, result.UnlockedAchievements);
        Assert.Equal(0m, result.CompletionPercentage);

        Assert.All(result.Achievements, a =>
        {
            Assert.False(a.IsUnlocked);
            Assert.Equal(0m, a.CurrentValue);
            Assert.Equal(0m, a.ProgressPercentage);
            Assert.Null(a.AwardedAtUtc);
        });
    }

    [Fact]
    public async Task GetProgressAsync_CalculatesProgressFromCompletedRuns()
    {
        AddRuns(5, ScheduledRunStatus.Completed, 0.5m);
        AddRuns(3, ScheduledRunStatus.Failed, 10m);

        var result = await _service.GetProgressAsync(_user.Id);

        var achievements = result.Achievements
            .ToDictionary(a => a.Code);

        Assert.Equal(5m, achievements["SMART_SCHEDULER"].CurrentValue);
        Assert.Equal(50m, achievements["SMART_SCHEDULER"].ProgressPercentage);
        Assert.Equal(5m, achievements["AUTOMATION_MASTER"].ProgressPercentage);

        Assert.Equal(2.5m, achievements["FIRST_SAVINGS"].CurrentValue);
        Assert.Equal(25m, achievements["BUDGET_OPTIMIZER"].ProgressPercentage);

        Assert.Equal(5m, achievements["POWER_PLANNER"].CurrentValue);
    }

    [Fact]
    public async Task GetProgressAsync_CapsProgressAtHundredPercent()
    {
        AddRuns(3, ScheduledRunStatus.Completed);

        var result = await _service.GetProgressAsync(_user.Id);

        var firstSpark = result.Achievements
            .Single(a => a.Code == "FIRST_SPARK");

        Assert.Equal(100m, firstSpark.ProgressPercentage);
        Assert.False(firstSpark.IsUnlocked);
    }

    [Fact]
    public async Task GetProgressAsync_WithNegativeSavings_ProgressIsZero()
    {
        _context.ScheduledRuns.Add(new ScheduledRun
        {
            ApplianceId = _appliance.Id,
            StartUtc = DateTime.UtcNow.AddDays(-1),
            EndUtc = DateTime.UtcNow.AddDays(-1).AddHours(1),
            Status = ScheduledRunStatus.Completed,
            RuntimeMinutes = 60,
            PowerWatts = 1000,
            BaselineCostEur = 0.1m,
            EstimatedCostEur = 0.5m
        });

        await _context.SaveChangesAsync();

        var result = await _service.GetProgressAsync(_user.Id);

        var firstSavings = result.Achievements
            .Single(a => a.Code == "FIRST_SAVINGS");

        Assert.Equal(-0.4m, firstSavings.CurrentValue);
        Assert.Equal(0m, firstSavings.ProgressPercentage);
    }

    [Fact]
    public async Task GetProgressAsync_MarksAwardedAchievements()
    {
        var achievement = new Achievement
        {
            Code = "FIRST_SPARK",
            Name = "First Spark",
            Description = "Complete your first scheduled run."
        };

        _context.Achievements.Add(achievement);
        _context.SaveChanges();

        var awardedAt = new DateTime(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

        _context.UserAchievements.Add(new UserAchievement
        {
            UserId = _user.Id,
            AchievementId = achievement.Id,
            AwardedAtUtc = awardedAt
        });

        await _context.SaveChangesAsync();

        var result = await _service.GetProgressAsync(_user.Id);

        var firstSpark = result.Achievements
            .Single(a => a.Code == "FIRST_SPARK");

        Assert.True(firstSpark.IsUnlocked);
        Assert.Equal(100m, firstSpark.ProgressPercentage);
        Assert.Equal(awardedAt, firstSpark.AwardedAtUtc);

        Assert.Equal(1, result.UnlockedAchievements);
        Assert.Equal(14.29m, result.CompletionPercentage);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public async Task GetProgressAsync_WithInvalidUser_Throws(long userId)
    {
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            _service.GetProgressAsync(userId));
    }
}
