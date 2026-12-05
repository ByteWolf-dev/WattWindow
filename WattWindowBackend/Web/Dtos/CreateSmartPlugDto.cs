using System.ComponentModel.DataAnnotations;

namespace Web.Dtos;

public class CreateSmartPlugDto
{
    [Required]
    [MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    [Range(1, int.MaxValue)]
    public int DeviceNumber { get; set; }
}