namespace Domain.model;

public class UserAchievement
{
    public long UserId { get; set; }
    public long AchievementId { get; set; }

    public DateTime AwardedAtUtc { get; set; } = DateTime.UtcNow;

    public User User { get; set; } = null!;
    public Achievement Achievement { get; set; } = null!;
}