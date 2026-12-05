using Domain;
using Domain.enums;
using Domain.model.enums;
using Microsoft.EntityFrameworkCore;
using Web.Dtos;

namespace Web.Services;

public sealed class SavingsService
{
    private readonly WattWindowDbContext _context;

    public SavingsService(WattWindowDbContext context)
    {
        _context = context;
    }

    public async Task<SavingsDto> GetMonthlyAsync(
        long userId,
        int year,
        int month,
        CancellationToken cancellationToken = default)
    {
        var runs = await GetMonthlyRunsAsync(
            userId,
            year,
            month,
            cancellationToken);

        var completed = runs
            .Where(r => r.Status == ScheduledRunStatus.Completed)
            .Select(r => new RunSavingsDto(
                r.RunId,
                r.ApplianceId,
                r.ApplianceName,
                r.StartUtc,
                r.RuntimeMinutes,
                r.PowerWatts,
                r.EstimatedEnergyKwh,
                r.BaselineCostEur,
                r.EstimatedCostEur,
                r.EstimatedSavingsEur))
            .ToList();

        return new SavingsDto(
            year,
            month,
            completed.Count,
            completed.Sum(r => r.EstimatedEnergyKwh),
            completed.Sum(r => r.BaselineCostEur),
            completed.Sum(r => r.EstimatedCostEur),
            completed.Sum(r => r.EstimatedSavingsEur),
            completed);
    }

    internal async Task<List<MonthlyRun>> GetMonthlyRunsAsync(
        long userId,
        int year,
        int month,
        CancellationToken cancellationToken = default)
    {
        if (userId <= 0)
            throw new ArgumentOutOfRangeException(nameof(userId));

        if (year is < 2000 or > 9998)
            throw new ArgumentOutOfRangeException(nameof(year));

        if (month is < 1 or > 12)
            throw new ArgumentOutOfRangeException(nameof(month));

        var zone = GetAustriaTimeZone();

        var localStart = new DateTime(
            year,
            month,
            1,
            0,
            0,
            0,
            DateTimeKind.Unspecified);

        var localEnd = localStart.AddMonths(1);

        var startUtc = TimeZoneInfo.ConvertTimeToUtc(
            localStart,
            zone);

        var endUtc = TimeZoneInfo.ConvertTimeToUtc(
            localEnd,
            zone);

        return await _context.ScheduledRuns
            .AsNoTracking()
            .Where(r =>
                r.Appliance.UserId == userId &&
                r.StartUtc >= startUtc &&
                r.StartUtc < endUtc)
            .OrderByDescending(r => r.StartUtc)
            .ThenByDescending(r => r.Id)
            .Select(r => new MonthlyRun(
                r.Id,
                r.ApplianceId,
                r.Appliance.Name,
                r.StartUtc,
                r.Status,
                r.RuntimeMinutes,
                r.PowerWatts,
                r.BaselineCostEur,
                r.EstimatedCostEur))
            .ToListAsync(cancellationToken);
    }

    private static TimeZoneInfo GetAustriaTimeZone()
    {
        try
        {
            return TimeZoneInfo.FindSystemTimeZoneById(
                "Europe/Vienna");
        }
        catch (TimeZoneNotFoundException)
        {
            return TimeZoneInfo.FindSystemTimeZoneById(
                "W. Europe Standard Time");
        }
    }

    internal sealed record MonthlyRun(
        long RunId,
        long ApplianceId,
        string ApplianceName,
        DateTime StartUtc,
        ScheduledRunStatus Status,
        int RuntimeMinutes,
        int PowerWatts,
        decimal BaselineCostEur,
        decimal EstimatedCostEur)
    {
        public decimal EstimatedEnergyKwh =>
            PowerWatts / 1000m * RuntimeMinutes / 60m;

        public decimal EstimatedSavingsEur =>
            BaselineCostEur - EstimatedCostEur;
    }
}