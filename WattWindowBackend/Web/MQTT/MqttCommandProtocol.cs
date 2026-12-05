using System.Text.Json;

namespace Web.MQTT;

public static class MqttCommandProtocol
{
    public static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web);
}