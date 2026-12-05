using System.ComponentModel.DataAnnotations;

namespace Web.Dtos;

public class LoginDto
{
    [Required]
    [MaxLength(50)]
    public string Username { get; set; } = string.Empty;

    [Required]
    [MaxLength(128)]
    public string Password { get; set; } = string.Empty;
}