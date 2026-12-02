namespace Domain.model;

public class Appliance
{
    public long Id { get; set; }

    public long UserId { get; set; }
    public long? SmartPlugId { get; set; }

    public string Name { get; set; } = string.Empty;

    public int RuntimeMinutes { get; set; }
    public int PowerWatts { get; set; }

    public TimeOnly EarliestStartLocal { get; set; }
    public TimeOnly LatestEndLocal { get; set; }
    public TimeOnly BaselineStartLocal { get; set; }

    public bool IsEnabled { get; set; } = true;

    public User User { get; set; } = null!;
    public SmartPlug? SmartPlug { get; set; }

    public ICollection<ScheduledRun> ScheduledRuns { get; set; } = [];
}