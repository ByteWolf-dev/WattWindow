using System.ComponentModel.DataAnnotations;

namespace Web.Dtos;

public class UpdateSmartPlugDto
{
    [Required]
    [MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    public bool IsEnabled { get; set; }
}