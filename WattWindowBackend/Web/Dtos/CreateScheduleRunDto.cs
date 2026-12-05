using System.ComponentModel.DataAnnotations;

namespace Web.Dtos;

public class CreateScheduledRunDto
{
    [Range(typeof(long), "1", "9223372036854775807")]
    public long ApplianceId { get; set; }

    [Required]
    public DateOnly? Date { get; set; }
}