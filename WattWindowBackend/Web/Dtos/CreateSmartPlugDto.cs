using System.ComponentModel.DataAnnotations;
using Web.Validation;

namespace Web.Dtos;

public class CreateSmartPlugDto
{
    [Required]
    [MaxLength(100)]
    [CleanName]
    public string Name { get; set; } = string.Empty;

    [Range(1, int.MaxValue)]
    public int DeviceNumber { get; set; }
}