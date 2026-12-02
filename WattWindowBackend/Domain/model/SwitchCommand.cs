using Domain.enums;
using Domain.model.enums;

namespace Domain.model;

public class SwitchCommand
{
    public long Id { get; set; }

    public long ScheduledRunId { get; set; }

    public SwitchAction Action { get; set; }

    public DateTime DueAtUtc { get; set; }

    public SwitchCommandStatus Status { get; set; } = SwitchCommandStatus.Pending;

    public int AttemptCount { get; set; }

    public DateTime? NextAttemptAtUtc { get; set; }
    public DateTime? LastAttemptAtUtc { get; set; }
    public DateTime? AcknowledgedAtUtc { get; set; }

    public string? LastError { get; set; }

    public ScheduledRun ScheduledRun { get; set; } = null!;
}