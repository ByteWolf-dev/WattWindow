using Domain.enums;
using Domain.model.enums;
using Web.Dtos;

namespace Web.Services;

public sealed class StatisticsService
{
    private readonly SavingsService _savingsService;

    public StatisticsService(SavingsService savingsService)
    {
        _savingsService = savingsService;
    }

    public async Task<StatisticsDto> GetMonthlyAsync(
        long userId,
        int year,
        int month,
        CancellationToken cancellationToken = default)
    {
        var runs = await _savingsService.GetMonthlyRunsAsync(
            userId,
            year,
            month,
            cancellationToken);

        var completed = runs
            .Where(r => r.Status == ScheduledRunStatus.Completed)
            .ToList();

        var appliances = completed
            .GroupBy(r => new
            {
                r.ApplianceId,
                r.ApplianceName
            })
            .Select(group => new ApplianceStatisticsDto(
                group.Key.ApplianceId,
                group.Key.ApplianceName,
                group.Count(),
                group.Sum(r => r.EstimatedEnergyKwh),
                group.Sum(r => r.BaselineCostEur),
                group.Sum(r => r.EstimatedCostEur),
                group.Sum(r => r.EstimatedSavingsEur)))
            .OrderByDescending(a => a.EstimatedSavingsEur)
            .ThenBy(a => a.ApplianceId)
            .ToList();

        return new StatisticsDto(
            year,
            month,
            runs.Count,
            completed.Count,
            runs.Count(r =>
                r.Status == ScheduledRunStatus.Failed),
            runs.Count(r =>
                r.Status == ScheduledRunStatus.Cancelled),
            runs.Count(r =>
                r.Status == ScheduledRunStatus.Pending),
            runs.Count(r =>
                r.Status == ScheduledRunStatus.Scheduled),
            runs.Count(r =>
                r.Status == ScheduledRunStatus.Running),
            completed.Sum(r => r.EstimatedEnergyKwh),
            completed.Sum(r => r.BaselineCostEur),
            completed.Sum(r => r.EstimatedCostEur),
            completed.Sum(r => r.EstimatedSavingsEur),
            appliances);
    }
}