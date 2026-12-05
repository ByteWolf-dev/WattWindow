namespace Web.Services;

public sealed record SwitchCommandDispatch(
    long CommandId,
    int AttemptNumber,
    string Topic,
    string Payload,
    DateTime? ExpiresAtUtc);