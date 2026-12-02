using System.ComponentModel.DataAnnotations;

namespace Web.ExternalApis.Awattar.Dtos;

public class RecommendationRequestDto
{
    [Range(1, 1440)]
    public int RuntimeMinutes { get; set; }

    [Range(1, 100000)]
    public int PowerWatts { get; set; }

    [Required]
    public DateTimeOffset? EarliestStartUtc { get; set; }

    [Required]
    public DateTimeOffset? LatestEndUtc { get; set; }
}