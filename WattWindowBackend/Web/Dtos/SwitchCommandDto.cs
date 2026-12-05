namespace Web.Dtos;

public class SwitchCommandDto
{
    public long Id { get; set; }

    public long ScheduledRunId { get; set; }

    public string Action { get; set; } = string.Empty;

    public DateTime DueAtUtc { get; set; }

    public string Status { get; set; } = string.Empty;

    public int AttemptCount { get; set; }

    public DateTime? NextAttemptAtUtc { get; set; }

    public DateTime? LastAttemptAtUtc { get; set; }

    public DateTime? AcknowledgedAtUtc { get; set; }

    public string? LastError { get; set; }
}