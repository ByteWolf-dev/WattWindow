namespace Domain.model;

public class User
{
    public long Id { get; set; }
    public string Username { get; set; } = string.Empty;
    public string PasswordHash { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public ICollection<Appliance> Appliances { get; set; } = [];
    public ICollection<SmartPlug> SmartPlugs { get; set; } = [];
    public ICollection<UserAchievement> UserAchievements { get; set; } = [];
}