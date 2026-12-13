using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Web.Security;
using Web.Dtos;
using Web.Services;
using Web.Workers;

namespace Web.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class AuthController : ControllerBase
{
    private readonly AuthService _authService;
    private readonly IAntiforgery _antiforgery;
    private readonly IWebHostEnvironment _environment;
    private readonly IConfiguration _configuration;

    public AuthController(
        AuthService authService,
        IAntiforgery antiforgery,
        IWebHostEnvironment environment,
        IConfiguration configuration)
    {
        _authService = authService;
        _antiforgery = antiforgery;
        _environment = environment;
        _configuration = configuration;
    }

    private bool RegistrationOpen =>
        _configuration.GetValue("Auth:RegistrationEnabled", false);

    /// <summary>
    /// What the sign-in pages offer: registration (off on the public demo) and the shared demo login
    /// (only on the public demo, shown as a button).
    /// </summary>
    [AllowAnonymous]
    [HttpGet("options")]
    public ActionResult<AuthOptionsDto> Options()
    {
        var demo = _configuration.GetValue<bool>("Demo:Enabled")
            ? new LoginDto
            {
                Username = DemoAccountWorker.Username,
                Password = _configuration["Demo:Password"] ?? string.Empty
            }
            : null;

        return Ok(new AuthOptionsDto(RegistrationOpen, demo));
    }

    [AllowAnonymous]
    [EnableRateLimiting(SecuritySetup.AuthRateLimit)]
    [HttpPost("register")]
    public async Task<ActionResult<UserDto>> Register(
        [FromBody] RegisterDto request,
        CancellationToken cancellationToken)
    {
        if (!RegistrationOpen)
            return StatusCode(StatusCodes.Status403Forbidden, "Registration is closed.");

        var user = await _authService.RegisterAsync(
            request,
            cancellationToken);

        if (user == null)
            return Conflict("Username already exists.");

        return StatusCode(201, user);
    }

    [AllowAnonymous]
    [EnableRateLimiting(SecuritySetup.AuthRateLimit)]
    [HttpPost("login")]
    public async Task<ActionResult<UserDto>> Login(
        [FromBody] LoginDto request,
        CancellationToken cancellationToken)
    {
        var user = await _authService.LoginAsync(
            request,
            cancellationToken);

        if (user == null)
            return Unauthorized("Invalid username or password.");

        var claims = new List<Claim>
        {
            new(
                ClaimTypes.NameIdentifier,
                user.Id.ToString()),

            new(
                ClaimTypes.Name,
                user.Username),

            // Caps the session length even while sliding expiration keeps renewing the cookie.
            new(
                SecuritySetup.AuthTimeClaim,
                DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString())
        };

        var identity = new ClaimsIdentity(
            claims,
            CookieAuthenticationDefaults.AuthenticationScheme);

        var principal = new ClaimsPrincipal(identity);

        await HttpContext.SignInAsync(
            CookieAuthenticationDefaults.AuthenticationScheme,
            principal,
            new AuthenticationProperties
            {
                IsPersistent = false,
                AllowRefresh = true
            });

        return Ok(user);
    }

    [HttpPost("logout")]
    public async Task<IActionResult> Logout()
    {
        await HttpContext.SignOutAsync(
            CookieAuthenticationDefaults.AuthenticationScheme);

        Response.Cookies.Delete("XSRF-TOKEN");

        return NoContent();
    }

    [HttpGet("me")]
    public async Task<ActionResult<UserDto>> GetCurrentUser(
        CancellationToken cancellationToken)
    {
        var claim = User.FindFirstValue(
            ClaimTypes.NameIdentifier);

        if (!long.TryParse(claim, out var userId))
            return Unauthorized();

        var user = await _authService.GetUserAsync(
            userId,
            cancellationToken);

        if (user == null)
            return Unauthorized();

        return Ok(user);
    }

    [AllowAnonymous]
    [HttpGet("csrf")]
    public IActionResult GetCsrfToken()
    {
        var tokens = _antiforgery.GetAndStoreTokens(
            HttpContext);

        Response.Cookies.Append(
            "XSRF-TOKEN",
            tokens.RequestToken!,
            new CookieOptions
            {
                HttpOnly = false,
                Secure = !_environment.IsDevelopment()
                         || Request.IsHttps,
                SameSite = SameSiteMode.Strict,
                Path = "/"
            });

        return Ok(new
        {
            token = tokens.RequestToken
        });
    }
}