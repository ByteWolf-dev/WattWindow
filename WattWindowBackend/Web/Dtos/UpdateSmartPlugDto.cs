using System.ComponentModel.DataAnnotations;
using Web.Validation;

namespace Web.Dtos;

public class UpdateSmartPlugDto
{
    [Required]
    [MaxLength(100)]
    [CleanName]
    public string Name { get; set; } = string.Empty;

    public bool IsEnabled { get; set; }
}