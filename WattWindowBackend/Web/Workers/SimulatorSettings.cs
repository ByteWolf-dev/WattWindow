namespace Web.Workers;

/// <summary>
/// Simulated plugs (the plug management API and <see cref="SimulatedSmartPlugWorker"/>) run in development,
/// and in production only when <c>Simulator:Enabled</c> is true, as on the public demo.
/// </summary>
public static class SimulatorSettings
{
    public static bool IsEnabled(IConfiguration configuration, IHostEnvironment environment) =>
        configuration.GetValue("Simulator:Enabled", environment.IsDevelopment());
}
