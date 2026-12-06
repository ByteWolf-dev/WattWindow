using Domain;
using Domain.model;
using Domain.model.enums;
using TestProject.Helpers;
using Web.Services;

namespace TestProject.Services;

public class SavingsAndStatisticsServiceTests : IDisposable
{
    private readonly WattWindowDbContext _context = TestDb.Create();
    private readonly SavingsService _savingsService;
    private readonly StatisticsService _statisticsService;

    private readonly User _user = new() { Username = "anna" };
    private readonly User _otherUser = new() { Username = "ben" };

    private readonly Appliance _dishwasher;
    private readonly Appliance _washer;
    private readonly Appliance _foreignAppliance;

    public SavingsAndStatisticsServiceTests()
    {
        _context.Users.AddRange(_user, _otherUser);
        _context.SaveChanges();

        _dishwasher = AddAppliance(_user, "Dishwasher");
        _washer = AddAppliance(_user, "Washer");
        _foreignAppliance = AddAppliance(_otherUser, "Dryer");

        _savingsService = new SavingsService(_context);
        _statisticsService = new StatisticsService(_savingsService);
    }

    public void Dispose()
    {
        _context.Dispose();
    }

    private Appliance AddAppliance(User user, string name)
    {
        var appliance = new Appliance
        {
            UserId = user.Id,
            Name = name,
            RuntimeMinutes = 60,
            PowerWatts = 1000
        };

        _context.Appliances.Add(appliance);
        _context.SaveChanges();

        return appliance;
    }

    private void AddRun(
        Appliance appliance,
        DateTime startUtc,
        ScheduledRunStatus status,
        decimal baselineCost,
        decimal estimatedCost,
        int runtimeMinutes = 60,
        int powerWatts = 1000)
    {
        _context.ScheduledRuns.Add(new ScheduledRun
        {
            ApplianceId = appliance.Id,
            StartUtc = startUtc,
            EndUtc = startUtc.AddMinutes(runtimeMinutes),
            Status = status,
            RuntimeMinutes = runtimeMinutes,
            PowerWatts = powerWatts,
            BaselineCostEur = baselineCost,
            EstimatedCostEur = estimatedCost
        });

        _context.SaveChanges();
    }

    private static DateTime Utc(int month, int day, int hour, int minute = 0)
    {
        return new DateTime(2026, month, day, hour, minute, 0, DateTimeKind.Utc);
    }

    [Fact]
    public async Task GetMonthlyAsync_SumsOnlyCompletedRuns()
    {
        AddRun(_dishwasher, Utc(12, 3, 10), ScheduledRunStatus.Completed, 0.50m, 0.20m);
        AddRun(_washer, Utc(12, 5, 10), ScheduledRunStatus.Completed, 1.00m, 0.40m, 120, 2000);
        AddRun(_washer, Utc(12, 6, 10), ScheduledRunStatus.Failed, 9m, 1m);
        AddRun(_washer, Utc(12, 7, 10), ScheduledRunStatus.Scheduled, 9m, 1m);

        var result = await _savingsService.GetMonthlyAsync(
            _user.Id,
            2026,
            12);

        Assert.Equal(2026, result.Year);
        Assert.Equal(12, result.Month);
        Assert.Equal(2, result.CompletedRuns);
        Assert.Equal(1.50m, result.TotalBaselineCostEur);
        Assert.Equal(0.60m, result.TotalEstimatedCostEur);
        Assert.Equal(0.90m, result.TotalEstimatedSavingsEur);
        Assert.Equal(5m, result.TotalEstimatedEnergyKwh);
        Assert.Equal(2, result.Runs.Count);
    }

    [Fact]
    public async Task GetMonthlyAsync_OrdersRunsNewestFirst()
    {
        AddRun(_dishwasher, Utc(12, 3, 10), ScheduledRunStatus.Completed, 0.5m, 0.2m);
        AddRun(_washer, Utc(12, 20, 10), ScheduledRunStatus.Completed, 0.5m, 0.2m);

        var result = await _savingsService.GetMonthlyAsync(
            _user.Id,
            2026,
            12);

        Assert.Equal("Washer", result.Runs[0].ApplianceName);
        Assert.Equal("Dishwasher", result.Runs[1].ApplianceName);
    }

    [Fact]
    public async Task GetMonthlyAsync_IgnoresOtherUsers()
    {
        AddRun(_foreignAppliance, Utc(12, 3, 10), ScheduledRunStatus.Completed, 5m, 1m);

        var result = await _savingsService.GetMonthlyAsync(
            _user.Id,
            2026,
            12);

        Assert.Equal(0, result.CompletedRuns);
        Assert.Equal(0m, result.TotalEstimatedSavingsEur);
        Assert.Empty(result.Runs);
    }

    [Fact]
    public async Task GetMonthlyAsync_UsesAustrianMonthBoundaries()
    {
        AddRun(_dishwasher, Utc(11, 30, 22, 30), ScheduledRunStatus.Completed, 1m, 0m);
        AddRun(_dishwasher, Utc(11, 30, 23, 30), ScheduledRunStatus.Completed, 2m, 0m);
        AddRun(_dishwasher, Utc(12, 31, 22, 30), ScheduledRunStatus.Completed, 4m, 0m);
        AddRun(_dishwasher, Utc(12, 31, 23, 30), ScheduledRunStatus.Completed, 8m, 0m);

        var december = await _savingsService.GetMonthlyAsync(
            _user.Id,
            2026,
            12);

        var november = await _savingsService.GetMonthlyAsync(
            _user.Id,
            2026,
            11);

        Assert.Equal(6m, december.TotalEstimatedSavingsEur);
        Assert.Equal(1m, november.TotalEstimatedSavingsEur);
    }

    [Fact]
    public async Task GetMonthlyAsync_CountsNegativeSavings()
    {
        AddRun(_dishwasher, Utc(12, 3, 10), ScheduledRunStatus.Completed, 0.10m, 0.30m);

        var result = await _savingsService.GetMonthlyAsync(
            _user.Id,
            2026,
            12);

        Assert.Equal(-0.20m, result.TotalEstimatedSavingsEur);
    }

    [Theory]
    [InlineData(0, 2026, 12, "userId")]
    [InlineData(1, 1999, 12, "year")]
    [InlineData(1, 9999, 12, "year")]
    [InlineData(1, 2026, 0, "month")]
    [InlineData(1, 2026, 13, "month")]
    public async Task GetMonthlyAsync_WithInvalidArguments_Throws(
        long userId,
        int year,
        int month,
        string parameter)
    {
        var exception = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() =>
            _savingsService.GetMonthlyAsync(userId, year, month));

        Assert.Equal(parameter, exception.ParamName);
    }

    [Fact]
    public async Task Statistics_CountsEveryStatus()
    {
        AddRun(_dishwasher, Utc(12, 1, 10), ScheduledRunStatus.Completed, 1m, 0.5m);
        AddRun(_dishwasher, Utc(12, 2, 10), ScheduledRunStatus.Failed, 1m, 0.5m);
        AddRun(_dishwasher, Utc(12, 3, 10), ScheduledRunStatus.Cancelled, 1m, 0.5m);
        AddRun(_dishwasher, Utc(12, 4, 10), ScheduledRunStatus.Pending, 1m, 0.5m);
        AddRun(_dishwasher, Utc(12, 5, 10), ScheduledRunStatus.Scheduled, 1m, 0.5m);
        AddRun(_dishwasher, Utc(12, 6, 10), ScheduledRunStatus.Running, 1m, 0.5m);

        var result = await _statisticsService.GetMonthlyAsync(
            _user.Id,
            2026,
            12);

        Assert.Equal(6, result.TotalRuns);
        Assert.Equal(1, result.CompletedRuns);
        Assert.Equal(1, result.FailedRuns);
        Assert.Equal(1, result.CancelledRuns);
        Assert.Equal(1, result.PendingRuns);
        Assert.Equal(1, result.ScheduledRuns);
        Assert.Equal(1, result.RunningRuns);
        Assert.Equal(0.5m, result.EstimatedSavingsEur);
    }

    [Fact]
    public async Task Statistics_GroupsAppliancesBySavings()
    {
        AddRun(_dishwasher, Utc(12, 1, 10), ScheduledRunStatus.Completed, 0.4m, 0.3m);
        AddRun(_washer, Utc(12, 2, 10), ScheduledRunStatus.Completed, 1.0m, 0.2m);
        AddRun(_washer, Utc(12, 3, 10), ScheduledRunStatus.Completed, 1.0m, 0.6m);
        AddRun(_washer, Utc(12, 4, 10), ScheduledRunStatus.Failed, 5m, 0m);

        var result = await _statisticsService.GetMonthlyAsync(
            _user.Id,
            2026,
            12);

        Assert.Equal(2, result.Appliances.Count);

        var washer = result.Appliances[0];
        Assert.Equal(_washer.Id, washer.ApplianceId);
        Assert.Equal("Washer", washer.ApplianceName);
        Assert.Equal(2, washer.CompletedRuns);
        Assert.Equal(1.2m, washer.EstimatedSavingsEur);
        Assert.Equal(2m, washer.EstimatedEnergyKwh);

        var dishwasher = result.Appliances[1];
        Assert.Equal(_dishwasher.Id, dishwasher.ApplianceId);
        Assert.Equal(0.1m, dishwasher.EstimatedSavingsEur);
    }

    [Fact]
    public async Task Statistics_WithoutRuns_ReturnsZeros()
    {
        var result = await _statisticsService.GetMonthlyAsync(
            _user.Id,
            2026,
            12);

        Assert.Equal(0, result.TotalRuns);
        Assert.Equal(0m, result.EstimatedEnergyKwh);
        Assert.Empty(result.Appliances);
    }
}
