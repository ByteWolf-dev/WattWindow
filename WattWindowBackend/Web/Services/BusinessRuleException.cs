namespace Web.Services;

/// <summary>
/// A rule the user's request broke (shown as 409 Conflict). Its message is written for the user and safe to return;
/// any other InvalidOperationException (EF Core, Npgsql, MQTTnet) can contain internals and must not reach the client.
/// </summary>
public sealed class BusinessRuleException(string message)
    : InvalidOperationException(message);
