using System.Data;
using Domain;
using Domain.enums;
using Domain.model.enums;
using Microsoft.EntityFrameworkCore;

namespace Web.Services;

public class SwitchCommandService
{
    private readonly WattWindowDbContext _context;

    private static readonly TimeSpan RetryDelay =
        TimeSpan.FromSeconds(15);

    private const int MaxOnAttempts = 3;

    public SwitchCommandService(
        WattWindowDbContext context)
    {
        _context = context;
    }

    public async Task<SwitchCommandDispatch?> ClaimNextAsync(
        CancellationToken cancellationToken = default,
        long? onlyRunId = null)
    {
        await using var transaction =
            await _context.Database.BeginTransactionAsync(
                IsolationLevel.Serializable,
                cancellationToken);

        var now = DateTime.UtcNow;

        var command = await _context.SwitchCommands
            .Include(c => c.ScheduledRun)
                .ThenInclude(r => r.SmartPlug)
            .Include(c => c.ScheduledRun)
                .ThenInclude(r => r.Appliance)
            .Include(c => c.ScheduledRun)
                .ThenInclude(r => r.SwitchCommands)
            .Where(c =>
                onlyRunId == null ||
                c.ScheduledRunId == onlyRunId)
            .Where(c =>
                c.ScheduledRun.Status ==
                    ScheduledRunStatus.Scheduled ||
                c.ScheduledRun.Status ==
                    ScheduledRunStatus.Running)
            .Where(c =>
                c.Status == SwitchCommandStatus.Pending ||
                c.Status == SwitchCommandStatus.Published ||
                c.Status == SwitchCommandStatus.RetryPending)
            .Where(c =>
                c.DueAtUtc <= now &&
                (
                    !c.NextAttemptAtUtc.HasValue ||
                    c.NextAttemptAtUtc <= now
                ))
            .OrderBy(c =>
                c.Action == SwitchAction.Off ? 0 : 1)
            .ThenBy(c => c.DueAtUtc)
            .ThenBy(c => c.Id)
            .FirstOrDefaultAsync(cancellationToken);

        if (command == null)
            return null;

        var run = command.ScheduledRun;
        var plug = run.SmartPlug;
        var isOn = command.Action == SwitchAction.On;

        string? failure = null;

        if (isOn)
        {
            if (now >= run.EndUtc)
            {
                failure = "ON command expired.";
            }
            else if (command.AttemptCount >= MaxOnAttempts)
            {
                failure = "ON retry limit reached.";
            }
            else if (
                plug == null ||
                !plug.IsSimulated ||
                !plug.IsEnabled ||
                !run.Appliance.IsEnabled ||
                plug.UserId != run.Appliance.UserId ||
                run.Appliance.SmartPlugId != run.SmartPlugId)
            {
                failure =
                    "Appliance or simulated plug " +
                    "no longer permits activation.";
            }
            else if (run.SwitchCommands.Any(c =>
                         c.Action == SwitchAction.Off &&
                         c.AttemptCount > 0))
            {
                failure = "Deactivation already attempted.";
            }

            if (failure != null)
            {
                command.Status =
                    SwitchCommandStatus.Failed;

                command.LastError = failure;
                command.NextAttemptAtUtc = null;

                await _context.SaveChangesAsync(
                    cancellationToken);

                await transaction.CommitAsync(
                    cancellationToken);

                return null;
            }

            var unresolvedPrevious =
                await _context.ScheduledRuns.AnyAsync(
                    r =>
                        r.Id != run.Id &&
                        r.SmartPlugId == run.SmartPlugId &&
                        r.StartUtc < run.StartUtc &&
                        (
                            r.Status ==
                                ScheduledRunStatus.Scheduled ||
                            r.Status ==
                                ScheduledRunStatus.Running
                        ),
                    cancellationToken);

            if (unresolvedPrevious)
            {
                command.Status =
                    SwitchCommandStatus.RetryPending;

                command.LastError =
                    "An earlier run on this plug is unresolved.";

                command.NextAttemptAtUtc =
                    now + RetryDelay;

                await _context.SaveChangesAsync(
                    cancellationToken);

                await transaction.CommitAsync(
                    cancellationToken);

                return null;
            }
        }
        else
        {
            var onCommand = run.SwitchCommands.Single(
                c => c.Action == SwitchAction.On);

            if (onCommand.AttemptCount == 0)
            {
                onCommand.Status =
                    SwitchCommandStatus.Failed;

                onCommand.LastError =
                    "Activation never attempted before end.";

                onCommand.NextAttemptAtUtc = null;

                command.Status =
                    SwitchCommandStatus.Cancelled;

                command.LastError =
                    "No activation was attempted.";

                command.NextAttemptAtUtc = null;

                run.Status =
                    ScheduledRunStatus.Failed;

                await _context.SaveChangesAsync(
                    cancellationToken);

                await transaction.CommitAsync(
                    cancellationToken);

                return null;
            }

            if (onCommand.Status !=
                SwitchCommandStatus.Acknowledged)
            {
                onCommand.Status =
                    SwitchCommandStatus.Failed;

                onCommand.LastError =
                    "Activation was not confirmed " +
                    "before deactivation.";

                onCommand.NextAttemptAtUtc = null;
            }

            if (
                plug == null ||
                !plug.IsSimulated ||
                plug.UserId != run.Appliance.UserId)
            {
                command.Status =
                    SwitchCommandStatus.RetryPending;

                command.LastError =
                    "Simulated plug unavailable " +
                    "for deactivation.";

                command.NextAttemptAtUtc =
                    now + RetryDelay;

                await _context.SaveChangesAsync(
                    cancellationToken);

                await transaction.CommitAsync(
                    cancellationToken);

                return null;
            }
        }

        command.Status =
            SwitchCommandStatus.Published;

        command.AttemptCount++;
        command.LastAttemptAtUtc = now;
        command.NextAttemptAtUtc = now + RetryDelay;
        command.LastError = null;

        await _context.SaveChangesAsync(
            cancellationToken);

        await transaction.CommitAsync(
            cancellationToken);

        return new SwitchCommandDispatch(
            command.Id,
            command.AttemptCount,
            plug!.CommandTopic,
            isOn ? "ON" : "OFF",
            isOn ? run.EndUtc : null);
    }

    public async Task RecordPublishFailureAsync(
        long commandId,
        int attemptNumber,
        string error,
        CancellationToken cancellationToken = default)
    {
        var retryAt = DateTime.UtcNow + RetryDelay;

        await _context.SwitchCommands
            .Where(c =>
                c.Id == commandId &&
                c.AttemptCount == attemptNumber &&
                c.Status == SwitchCommandStatus.Published)
            .ExecuteUpdateAsync(
                setters => setters
                    .SetProperty(
                        c => c.Status,
                        SwitchCommandStatus.RetryPending)
                    .SetProperty(
                        c => c.LastError,
                        error)
                    .SetProperty(
                        c => c.NextAttemptAtUtc,
                        (DateTime?)retryAt),
                cancellationToken);
    }
}