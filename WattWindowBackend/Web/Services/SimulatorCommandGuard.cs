using Domain;
using Domain.enums;
using Domain.model.enums;
using Microsoft.EntityFrameworkCore;
using Web.MQTT;

namespace Web.Services;

public sealed class SimulatorCommandGuard
{
    private readonly WattWindowDbContext _context;

    public SimulatorCommandGuard(WattWindowDbContext context)
    {
        _context = context;
    }

    public Task<bool> HasActiveRunAsync(
        long plugId,
        CancellationToken cancellationToken = default)
    {
        return _context.ScheduledRuns.AnyAsync(r =>
            r.SmartPlugId == plugId &&
            (r.Status == ScheduledRunStatus.Pending ||
             r.Status == ScheduledRunStatus.Scheduled ||
             r.Status == ScheduledRunStatus.Running),
            cancellationToken);
    }

    public async Task<string?> ValidateScheduledAsync(
        long plugId,
        long plugUserId,
        MqttSwitchRequest request,
        CancellationToken cancellationToken = default)
    {
        var command = await _context.SwitchCommands
            .AsTracking()
            .Include(c => c.ScheduledRun)
            .ThenInclude(r => r.Appliance)
            .Include(c => c.ScheduledRun)
            .ThenInclude(r => r.SwitchCommands)
            .FirstOrDefaultAsync(
                c => c.Id == request.CommandId,
                cancellationToken);

        if (command == null)
            return "Unknown scheduled command.";

        var run = command.ScheduledRun;
        var now = DateTime.UtcNow;

        if (run.SmartPlugId != plugId ||
            run.Appliance.UserId != plugUserId)
            return "Command does not belong to this plug.";

        if (run.Status != ScheduledRunStatus.Scheduled &&
            run.Status != ScheduledRunStatus.Running)
            return "Scheduled run is no longer active.";

        if (command.Status != SwitchCommandStatus.Published ||
            command.AttemptCount != request.AttemptNumber ||
            !command.LastAttemptAtUtc.HasValue)
            return "Command is stale or has not been claimed.";

        if (command.DueAtUtc > now)
            return "Command is not due yet.";

        var action = command.Action == SwitchAction.On ? "ON" : "OFF";

        if (!string.Equals(action, request.Action, StringComparison.Ordinal))
            return "Requested action does not match the stored command.";

        if (command.Action == SwitchAction.On)
        {
            var off = run.SwitchCommands
                .Single(c => c.Action == SwitchAction.Off);

            if (off.AttemptCount > 0 || run.EndUtc <= now)
                return "The activation phase has ended.";

            if (!run.Appliance.IsEnabled ||
                run.Appliance.SmartPlugId != plugId)
                return "Appliance configuration no longer permits activation.";

            if (request.ExpiresAtUtc != run.EndUtc)
                return "ON expiration does not match the scheduled run.";
        }
        else
        {
            var on = run.SwitchCommands
                .Single(c => c.Action == SwitchAction.On);

            if (on.AttemptCount == 0)
                return "Activation was never attempted.";
        }

        return null;
    }
}
