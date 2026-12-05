namespace Web.Dtos;

public class SmartPlugDto
{
    public long Id { get; set; }

    public long UserId { get; set; }

    public string Name { get; set; } = string.Empty;

    public string CommandTopic { get; set; } = string.Empty;

    public string StateTopic { get; set; } = string.Empty;

    public bool IsSimulated { get; set; }

    public bool IsEnabled { get; set; }

    public bool? IsOn { get; set; }

    public DateTime? LastStateUpdateUtc { get; set; }
}