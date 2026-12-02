using Domain.enums;
using Domain.model.enums;

namespace Domain.model;

public class ScheduledRun
{
    public long Id { get; set; }

    public long ApplianceId { get; set; }
    public long? SmartPlugId { get; set; }

    public DateTime StartUtc { get; set; }
    public DateTime EndUtc { get; set; }

    public ScheduledRunStatus Status { get; set; } = ScheduledRunStatus.Pending;

    public int RuntimeMinutes { get; set; }
    public int PowerWatts { get; set; }

    public decimal EstimatedCostEur { get; set; }
    public decimal BaselineCostEur { get; set; }

    public DateTime BaselineStartUtc { get; set; }

    public DateTime? ActualStartUtc { get; set; }
    public DateTime? ActualEndUtc { get; set; }

    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public Appliance Appliance { get; set; } = null!;
    public SmartPlug? SmartPlug { get; set; }

    public ICollection<SwitchCommand> SwitchCommands { get; set; } = [];
}