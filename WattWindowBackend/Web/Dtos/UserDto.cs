namespace Web.Dtos;

public class UserDto
{
    public long Id { get; set; }

    public string Username { get; set; } = string.Empty;

    public DateTime CreatedAtUtc { get; set; }
}