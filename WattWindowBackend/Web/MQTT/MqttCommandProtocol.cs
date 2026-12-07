using System.Text.Json;
using System.Text.Json.Serialization;

namespace Web.MQTT;

public static class MqttCommandProtocol
{
    public static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web)
        {
            NumberHandling = JsonNumberHandling.Strict
        };

    /// <summary>Commands, states and acknowledgements are tiny; anything bigger is dropped unread.</summary>
    public const int MaxPayloadBytes = 1024;

    /// <summary>
    /// Device-supplied text for a log line: shortened, control characters replaced,
    /// so a device can neither flood the log nor forge extra log lines.
    /// </summary>
    public static string ForLog(string? value)
    {
        if (string.IsNullOrEmpty(value))
            return string.Empty;

        var text = value.Length > 100 ? value[..100] + "…" : value;

        return string.Concat(text.Select(c => char.IsControl(c) ? '?' : c));
    }
}