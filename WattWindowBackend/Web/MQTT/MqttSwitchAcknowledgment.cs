using System.Text.Json.Serialization;

namespace Web.MQTT;

public sealed record MqttSwitchAcknowledgement(
    [property: JsonRequired] long CommandId,
    [property: JsonRequired] int AttemptNumber,
    [property: JsonRequired] string Action,
    [property: JsonRequired] bool IsOn,
    [property: JsonRequired] bool Success,
    string? Error);