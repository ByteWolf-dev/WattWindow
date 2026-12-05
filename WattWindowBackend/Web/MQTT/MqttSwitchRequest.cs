namespace Web.MQTT;

public sealed record MqttSwitchRequest(
    long CommandId,
    int AttemptNumber,
    string Action,
    DateTime? ExpiresAtUtc);