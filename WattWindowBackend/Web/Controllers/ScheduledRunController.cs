using Domain.model.enums;
using Web.Dtos;

public async Task<ScheduledRunDto?> CancelAsync(
    long userId,
    long id,
    CancellationToken cancellationToken = default)
{
    await using var transaction =
        await _context.Database.BeginTransactionAsync(
            IsolationLevel.Serializable,
            cancellationToken);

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

    await transaction.CommitAsync(cancellationToken);

    return run.Adapt<ScheduledRunDto>();
}