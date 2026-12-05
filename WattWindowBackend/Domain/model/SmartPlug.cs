namespace Domain.model;

public class SmartPlug
{
    public long Id { get; set; }

    public long UserId { get; set; }

    public string Name { get; set; } = string.Empty;

    public string CommandTopic { get; set; } = string.Empty;
    public string StateTopic { get; set; } = string.Empty;

    public bool IsSimulated { get; set; } = true;
    public bool IsEnabled { get; set; } = true;

    public User User { get; set; } = null!;

    public ICollection<Appliance> Appliances { get; set; } = [];
    public ICollection<ScheduledRun> ScheduledRuns { get; set; } = [];
    
    public bool? IsOn { get; set; }

    public DateTime? LastStateUpdateUtc { get; set; }
}