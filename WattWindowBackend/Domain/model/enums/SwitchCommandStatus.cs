namespace Domain.model.enums;

public enum SwitchCommandStatus
{
    Pending = 0,
    Published = 1,
    Acknowledged = 2,
    RetryPending = 3,
    Failed = 4,
    Cancelled = 5
}