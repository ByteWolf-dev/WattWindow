namespace Web.Dtos;

public sealed record AchievementDto(
    string Code,
    string Name,
    string Description,
    string Unit,
    decimal CurrentValue,
    decimal RequiredValue,
    decimal ProgressPercentage,
    bool IsUnlocked,
    DateTime? AwardedAtUtc);

public sealed record AchievementSummaryDto(
    int TotalAchievements,
    int UnlockedAchievements,
    decimal CompletionPercentage,
    IReadOnlyList<AchievementDto> Achievements);