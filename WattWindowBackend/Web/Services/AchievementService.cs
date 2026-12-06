using Domain;
using Domain.enums;
using Domain.model;
using Domain.model.enums;
using Microsoft.EntityFrameworkCore;
using Web.Dtos;

namespace Web.Services;

public sealed class AchievementService
{
    private readonly WattWindowDbContext _context;

    public AchievementService(WattWindowDbContext context)
    {
        _context = context;
    }

    public async Task<AchievementSummaryDto> GetProgressAsync(
        long userId,
        CancellationToken cancellationToken = default)
    {
        if (userId <= 0)
            throw new ArgumentOutOfRangeException(nameof(userId));

        var metrics = await GetMetricsAsync(
            userId,
            cancellationToken);

        var unlocked = await _context.UserAchievements
            .AsNoTracking()
            .Where(a => a.UserId == userId)
            .Select(a => new
            {
                a.Achievement.Code,
                a.AwardedAtUtc
            })
            .ToDictionaryAsync(
                a => a.Code,
                a => a.AwardedAtUtc,
                cancellationToken);

        var achievements = AchievementCatalog.Rules
            .Select(rule =>
            {
                var currentValue = GetMetricValue(
                    metrics,
                    rule.Metric);

                var isUnlocked = unlocked.TryGetValue(
                    rule.Code,
                    out var awardedAtUtc);

                var progress = isUnlocked
                    ? 100m
                    : Math.Clamp(
                        currentValue / rule.RequiredValue * 100m,
                        0m,
                        100m);

                return new AchievementDto(
                    rule.Code,
                    rule.Name,
                    rule.Description,
                    rule.Unit,
                    currentValue,
                    rule.RequiredValue,
                    Math.Round(progress, 2),
                    isUnlocked,
                    isUnlocked ? awardedAtUtc : null);
            })
            .ToList();

        var unlockedCount = achievements.Count(
            a => a.IsUnlocked);

        var completionPercentage = achievements.Count == 0
            ? 0m
            : unlockedCount / (decimal)achievements.Count * 100m;

        return new AchievementSummaryDto(
            achievements.Count,
            unlockedCount,
            Math.Round(completionPercentage, 2),
            achievements);
    }

    public async Task EnsureCatalogAsync(
        CancellationToken cancellationToken = default)
    {
        foreach (var rule in AchievementCatalog.Rules)
        {
            await _context.Database
                .ExecuteSqlInterpolatedAsync(
                    $"""
                    INSERT INTO "Achievements"
                    (
                        "Code",
                        "Name",
                        "Description"
                    )
                    VALUES
                    (
                        {rule.Code},
                        {rule.Name},
                        {rule.Description}
                    )
                    ON CONFLICT ("Code") DO NOTHING;
                    """,
                    cancellationToken);
        }
    }

    public async Task<int> EvaluateUserAsync(
        long userId,
        CancellationToken cancellationToken = default)
    {
        if (userId <= 0)
            throw new ArgumentOutOfRangeException(nameof(userId));

        var metrics = await GetMetricsAsync(
            userId,
            cancellationToken);

        var existingCodes = await _context.UserAchievements
            .AsNoTracking()
            .Where(a => a.UserId == userId)
            .Select(a => a.Achievement.Code)
            .ToListAsync(cancellationToken);

        return await AwardAsync(
            metrics,
            existingCodes,
            cancellationToken);
    }

    public async Task<int> EvaluateAllUsersAsync(
        CancellationToken cancellationToken = default)
    {
        await EnsureCatalogAsync(cancellationToken);

        // Two queries for all users per run, instead of two per user.
        var allMetrics = await MetricsByUser(
                _context.ScheduledRuns)
            .ToListAsync(cancellationToken);

        var existingCodes = (await _context.UserAchievements
                .AsNoTracking()
                .Select(a => new
                {
                    a.UserId,
                    a.Achievement.Code
                })
                .ToListAsync(cancellationToken))
            .ToLookup(a => a.UserId, a => a.Code);

        var awardedCount = 0;

        foreach (var metrics in allMetrics)
        {
            cancellationToken.ThrowIfCancellationRequested();

            awardedCount += await AwardAsync(
                metrics,
                existingCodes[metrics.UserId],
                cancellationToken);
        }

        return awardedCount;
    }

    private async Task<int> AwardAsync(
        AchievementMetrics metrics,
        IEnumerable<string> existingCodes,
        CancellationToken cancellationToken)
    {
        var userId = metrics.UserId;

        var unlocked = existingCodes.ToHashSet(
            StringComparer.Ordinal);

        var awardedCount = 0;

        foreach (var rule in AchievementCatalog.Rules)
        {
            if (unlocked.Contains(rule.Code))
                continue;

            var currentValue = GetMetricValue(
                metrics,
                rule.Metric);

            if (currentValue < rule.RequiredValue)
                continue;

            var affected = await _context.Database
                .ExecuteSqlInterpolatedAsync(
                    $"""
                    INSERT INTO "UserAchievements"
                    (
                        "UserId",
                        "AchievementId",
                        "AwardedAtUtc"
                    )
                    SELECT
                        {userId},
                        a."Id",
                        {DateTime.UtcNow}
                    FROM "Achievements" AS a
                    WHERE a."Code" = {rule.Code}
                    ON CONFLICT
                    (
                        "UserId",
                        "AchievementId"
                    )
                    DO NOTHING;
                    """,
                    cancellationToken);

            awardedCount += affected;
        }

        return awardedCount;
    }

    private async Task<AchievementMetrics> GetMetricsAsync(
        long userId,
        CancellationToken cancellationToken)
    {
        var metrics = await MetricsByUser(
                _context.ScheduledRuns.Where(r =>
                    r.Appliance.UserId == userId))
            .SingleOrDefaultAsync(cancellationToken);

        return metrics ?? new AchievementMetrics(
            userId,
            0,
            0m,
            0m);
    }

    private static IQueryable<AchievementMetrics> MetricsByUser(
        IQueryable<ScheduledRun> runs)
    {
        return runs
            .AsNoTracking()
            .Where(r =>
                r.Status == ScheduledRunStatus.Completed)
            .GroupBy(r => r.Appliance.UserId)
            .Select(group => new AchievementMetrics(
                group.Key,
                group.Count(),
                group.Sum(r =>
                    r.BaselineCostEur -
                    r.EstimatedCostEur),
                group.Sum(r =>
                    (decimal)r.PowerWatts *
                    r.RuntimeMinutes) / 60000m));
    }

    private static decimal GetMetricValue(
        AchievementMetrics metrics,
        AchievementMetric metric)
    {
        return metric switch
        {
            AchievementMetric.CompletedRuns =>
                metrics.CompletedRuns,

            AchievementMetric.EstimatedSavingsEur =>
                metrics.EstimatedSavingsEur,

            AchievementMetric.EstimatedEnergyKwh =>
                metrics.EstimatedEnergyKwh,

            _ => throw new ArgumentOutOfRangeException(
                nameof(metric))
        };
    }

    private sealed record AchievementMetrics(
        long UserId,
        int CompletedRuns,
        decimal EstimatedSavingsEur,
        decimal EstimatedEnergyKwh);
}