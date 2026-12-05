namespace Web.Dtos;

public class ScheduledRunDto
{
    public long Id { get; set; }

    public long ApplianceId { get; set; }

    public long? SmartPlugId { get; set; }

    public DateTime StartUtc { get; set; }

    public DateTime EndUtc { get; set; }

    public string Status { get; set; } = string.Empty;

    public int RuntimeMinutes { get; set; }

    public int PowerWatts { get; set; }

    public decimal EstimatedCostEur { get; set; }

    public decimal BaselineCostEur { get; set; }

    public decimal EstimatedSavingsEur { get; set; }

    public DateTime BaselineStartUtc { get; set; }

    public DateTime? ActualStartUtc { get; set; }

    public DateTime? ActualEndUtc { get; set; }

    public DateTime CreatedAtUtc { get; set; }

    public List<SwitchCommandDto> SwitchCommands { get; set; } = [];
}