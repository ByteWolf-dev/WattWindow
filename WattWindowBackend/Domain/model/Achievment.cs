namespace Domain.model;

public class Achievement
{
    public long Id { get; set; }

    public string Code { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;

    public ICollection<UserAchievement> UserAchievements { get; set; } = [];
}