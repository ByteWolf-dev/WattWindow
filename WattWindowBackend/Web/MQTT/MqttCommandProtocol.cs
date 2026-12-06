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
}