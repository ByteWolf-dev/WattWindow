namespace Web.Dtos;

/// <param name="RegistrationOpen">False on the public demo: only the demo account can be used.</param>
/// <param name="Demo">The shared demo login, or null outside the public demo.</param>
public sealed record AuthOptionsDto(bool RegistrationOpen, LoginDto? Demo);
