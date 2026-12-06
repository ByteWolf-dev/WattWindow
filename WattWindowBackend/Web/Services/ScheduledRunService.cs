using Core;
using Domain;
using Domain.enums;
using Domain.model;
using Domain.model.enums;
using Mapster;
using Microsoft.EntityFrameworkCore;
using Web.Dtos;

namespace Web.Services;

public class ScheduledRunService
{
    private readonly WattWindowDbContext _context;

    private readonly ApplianceRecommendationService
        _recommendationService;

    private readonly CheapestWindowCalculator _calculator;

    private static readonly TimeZoneInfo AustriaTimeZone =
        TimeZoneInfo.FindSystemTimeZoneById("Europe/Vienna");

    public ScheduledRunService(
        WattWindowDbContext context,
        ApplianceRecommendationService recommendationService,
        CheapestWindowCalculator calculator)
    {
        _context = context;
        _recommendationService = recommendationService;
        _calculator = calculator;
    }

    public async Task<List<ScheduledRunDto>> GetAllAsync(
        long userId,
        CancellationToken cancellationToken = default)
    {
        var runs = await _context.ScheduledRuns
            .AsNoTracking()
            .Include(r => r.SwitchCommands)
            .Where(r => r.Appliance.UserId == userId)
            .OrderByDescending(r => r.StartUtc)
            .ToListAsync(cancellationToken);

        return runs.Adapt<List<ScheduledRunDto>>();
    }

    public async Task<ScheduledRunDto?> GetByIdAsync(
        long userId,
        long id,
        CancellationToken cancellationToken = default)
    {
        var run = await _context.ScheduledRuns
            .AsNoTracking()
            .Include(r => r.SwitchCommands)
            .FirstOrDefaultAsync(
                r => r.Id == id &&
                     r.Appliance.UserId == userId,
                cancellationToken);

        return run?.Adapt<ScheduledRunDto>();
    }

    public Task<ScheduledRunDto> CreateAsync(
        long userId,
        long applianceId,
        DateOnly date,
        CancellationToken cancellationToken = default)
    {
        return SerializableTransaction.RunAsync(
            _context,
            () => CreateInTransactionAsync(
                userId, applianceId, date, cancellationToken),
            cancellationToken);
    }

    private async Task<ScheduledRunDto> CreateInTransactionAsync(
        long userId,
        long applianceId,
        DateOnly date,
        CancellationToken cancellationToken)
    {
        var appliance = await _context.Appliances
            .AsNoTracking()
            .Include(a => a.SmartPlug)
            .FirstOrDefaultAsync(
                a => a.Id == applianceId &&
                     a.UserId == userId,
                cancellationToken);

        if (appliance == null)
            throw new KeyNotFoundException(
                "Appliance not found.");

        if (!appliance.IsEnabled)
            throw new InvalidOperationException(
                "Appliance is disabled.");

        if (appliance.SmartPlug == null)
            throw new InvalidOperationException(
                "Appliance has no assigned smart plug.");

        if (appliance.SmartPlug.UserId != userId)
            throw new InvalidOperationException(
                "Smart plug is unavailable.");

        if (!appliance.SmartPlug.IsEnabled)
            throw new InvalidOperationException(
                "Smart plug is disabled.");

        if (!appliance.SmartPlug.IsSimulated)
            throw new InvalidOperationException(
                "Only simulated devices are supported.");

        var recommendation =
            await _recommendationService.RecommendAsync(
                appliance.Adapt<ApplianceDto>(),
                date,
                cancellationToken);

        if (recommendation == null)
            throw new InvalidOperationException(
                "No suitable operating window is available.");

        if (recommendation.StartUtc <= DateTime.UtcNow)
            throw new InvalidOperationException(
                "The recommended start time is no longer in the future.");

        var hasConflict = await _context.ScheduledRuns
            .AnyAsync(
                r =>
                    (r.ApplianceId == applianceId ||
                     r.SmartPlugId == appliance.SmartPlugId) &&
                    (r.Status == ScheduledRunStatus.Pending ||
                     r.Status == ScheduledRunStatus.Scheduled ||
                     r.Status == ScheduledRunStatus.Running) &&
                    r.StartUtc <= recommendation.EndUtc &&
                    r.EndUtc >= recommendation.StartUtc,
                cancellationToken);

        if (hasConflict)
            throw new InvalidOperationException(
                "The appliance or smart plug already has " +
                "a conflicting scheduled run.");

        var baselineStartLocal = date.ToDateTime(
            appliance.BaselineStartLocal);

        if (AustriaTimeZone.IsInvalidTime(baselineStartLocal) ||
            AustriaTimeZone.IsAmbiguousTime(baselineStartLocal))
        {
            throw new ArgumentException(
                "Baseline start time is invalid or ambiguous.");
        }

        var baselineStartUtc =
            TimeZoneInfo.ConvertTimeToUtc(
                baselineStartLocal,
                AustriaTimeZone);

        var baselineEndUtc = baselineStartUtc.AddMinutes(
            appliance.RuntimeMinutes);

        var baselinePrices = await _context.PriceSlots
            .AsNoTracking()
            .Where(p =>
                p.Market == "AT" &&
                p.StartUtc < baselineEndUtc &&
                p.EndUtc > baselineStartUtc)
            .OrderBy(p => p.StartUtc)
            .ToListAsync(cancellationToken);

        var baseline = _calculator.Calculate(
            baselinePrices,
            appliance.RuntimeMinutes,
            appliance.PowerWatts,
            baselineStartUtc,
            baselineEndUtc);

        if (baseline == null)
            throw new InvalidOperationException(
                "Electricity prices for the baseline " +
                "window are unavailable.");

        var run = new ScheduledRun
        {
            ApplianceId = appliance.Id,
            SmartPlugId = appliance.SmartPlugId,

            StartUtc = recommendation.StartUtc,
            EndUtc = recommendation.EndUtc,

            Status = ScheduledRunStatus.Scheduled,

            RuntimeMinutes = appliance.RuntimeMinutes,
            PowerWatts = appliance.PowerWatts,

            EstimatedCostEur =
                recommendation.EstimatedCostEur,

            BaselineCostEur =
                baseline.EstimatedCostEur,

            BaselineStartUtc = baselineStartUtc,

            CreatedAtUtc = DateTime.UtcNow
        };

        run.SwitchCommands.Add(new SwitchCommand
        {
            Action = SwitchAction.On,
            DueAtUtc = run.StartUtc,
            Status = SwitchCommandStatus.Pending,
            AttemptCount = 0
        });

        run.SwitchCommands.Add(new SwitchCommand
        {
            Action = SwitchAction.Off,
            DueAtUtc = run.EndUtc,
            Status = SwitchCommandStatus.Pending,
            AttemptCount = 0
        });

        _context.ScheduledRuns.Add(run);

        await _context.SaveChangesAsync(cancellationToken);

        return run.Adapt<ScheduledRunDto>();
    }
    
    public Task<ScheduledRunDto?> CancelAsync(
        long userId,
        long id,
        CancellationToken cancellationToken = default)
    {
        return SerializableTransaction.RunAsync(
            _context,
            () => CancelInTransactionAsync(
                userId, id, cancellationToken),
            cancellationToken);
    }

    private async Task<ScheduledRunDto?> CancelInTransactionAsync(
        long userId,
        long id,
        CancellationToken cancellationToken)
    {
        var run = await _context.ScheduledRuns
            .Include(r => r.SwitchCommands)
            .FirstOrDefaultAsync(
                r => r.Id == id &&
                     r.Appliance.UserId == userId,
                cancellationToken);

        if (run == null)
            return null;

        if (run.Status == ScheduledRunStatus.Cancelled)
            return run.Adapt<ScheduledRunDto>();

        if (run.Status != ScheduledRunStatus.Scheduled &&
            run.Status != ScheduledRunStatus.Pending)
        {
            throw new InvalidOperationException(
                "Only pending or scheduled runs can be cancelled.");
        }

        if (run.StartUtc <= DateTime.UtcNow)
        {
            throw new InvalidOperationException(
                "The scheduled start time has already been reached.");
        }

        if (run.SwitchCommands.Any(c =>
                c.Status != SwitchCommandStatus.Pending ||
                c.AttemptCount > 0))
        {
            throw new InvalidOperationException(
                "Command execution has already started.");
        }

        run.Status = ScheduledRunStatus.Cancelled;

        foreach (var command in run.SwitchCommands)
        {
            command.Status = SwitchCommandStatus.Cancelled;
            command.NextAttemptAtUtc = null;
        }

        await _context.SaveChangesAsync(cancellationToken);

        return run.Adapt<ScheduledRunDto>();
    }
}