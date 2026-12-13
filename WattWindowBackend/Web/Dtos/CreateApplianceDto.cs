using System.ComponentModel.DataAnnotations;
using Web.Validation;

namespace Web.Dtos;

public class CreateApplianceDto
{
    [Required]
    [MaxLength(100)]
    [CleanName]
    public string Name { get; set; } = string.Empty;

    [Range(typeof(long), "1", "9223372036854775807")]
    public long? SmartPlugId { get; set; }

    [Range(1, 1440)]
    public int RuntimeMinutes { get; set; }

    [Range(1, 100000)]
    public int PowerWatts { get; set; }

    public required TimeOnly EarliestStartLocal { get; set; }

    public required TimeOnly LatestEndLocal { get; set; }

    public required TimeOnly BaselineStartLocal { get; set; }

    public bool IsEnabled { get; set; } = true;
}