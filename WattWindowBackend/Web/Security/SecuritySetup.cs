using System.Net;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.HttpOverrides;

namespace Web.Security;

/// <summary>
/// Authentication, CSRF, rate limiting, request limits and security headers in one place.
/// CORS is deliberately not configured: the frontend is served from the same origin (see README),
/// so browsers block every cross-origin call to the API.
/// </summary>
public static class SecuritySetup
{
    public const string AuthRateLimit = "auth";

    /// <summary>Unix seconds of the login; the session ends a fixed time after it, however active it is.</summary>
    public const string AuthTimeClaim = "auth_time";

    public static void AddWattWindowSecurity(this WebApplicationBuilder builder)
    {
        var config = builder.Configuration;
        var isDevelopment = builder.Environment.IsDevelopment();

        // __Host- cookies are only accepted over HTTPS, for "/", without a Domain: no subdomain can set or read them.
        var cookiePrefix = isDevelopment ? "" : "__Host-";
        var securePolicy = isDevelopment
            ? CookieSecurePolicy.SameAsRequest
            : CookieSecurePolicy.Always;

        var maxSession = TimeSpan.FromHours(
            config.GetValue("Auth:MaxSessionHours", 7 * 24.0));

        builder.Services
            .AddAuthentication(
                CookieAuthenticationDefaults.AuthenticationScheme)
            .AddCookie(options =>
            {
                options.Cookie.Name = cookiePrefix + "WattWindow.Auth";
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Lax;
                options.Cookie.SecurePolicy = securePolicy;
                options.Cookie.Path = "/";

                // Idle timeout; renewed while the user is active, but never past maxSession.
                options.ExpireTimeSpan = TimeSpan.FromHours(
                    config.GetValue("Auth:IdleTimeoutHours", 8));
                options.SlidingExpiration = true;

                options.Events.OnValidatePrincipal = async context =>
                {
                    var loggedInAt = context.Principal?
                        .FindFirstValue(AuthTimeClaim);

                    if (long.TryParse(loggedInAt, out var seconds) &&
                        DateTimeOffset.UtcNow -
                        DateTimeOffset.FromUnixTimeSeconds(seconds) <= maxSession)
                    {
                        return;
                    }

                    context.RejectPrincipal();

                    await context.HttpContext.SignOutAsync(
                        CookieAuthenticationDefaults.AuthenticationScheme);
                };

                options.Events.OnRedirectToLogin = context =>
                {
                    context.Response.StatusCode =
                        StatusCodes.Status401Unauthorized;

                    return Task.CompletedTask;
                };

                options.Events.OnRedirectToAccessDenied = context =>
                {
                    context.Response.StatusCode =
                        StatusCodes.Status403Forbidden;

                    return Task.CompletedTask;
                };
            });

        // Every endpoint needs a signed-in user unless it says [AllowAnonymous].
        builder.Services.AddAuthorization(options =>
        {
            options.FallbackPolicy = new AuthorizationPolicyBuilder()
                .RequireAuthenticatedUser()
                .Build();
        });

        builder.Services.AddAntiforgery(options =>
        {
            options.HeaderName = "X-XSRF-TOKEN";
            options.Cookie.Name = cookiePrefix + "WattWindow.Antiforgery";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Strict;
            options.Cookie.SecurePolicy = securePolicy;
            options.Cookie.Path = "/";
        });

        var permitsPerMinute = config.GetValue(
            "RateLimiting:PermitsPerMinute", 120);

        var authPermitsPerMinute = config.GetValue(
            "RateLimiting:AuthPermitsPerMinute", 10);

        builder.Services.AddRateLimiter(options =>
        {
            options.RejectionStatusCode =
                StatusCodes.Status429TooManyRequests;

            options.OnRejected = (context, _) =>
            {
                if (context.Lease.TryGetMetadata(
                        MetadataName.RetryAfter, out var retryAfter))
                {
                    context.HttpContext.Response.Headers.RetryAfter =
                        ((int)Math.Ceiling(retryAfter.TotalSeconds)).ToString();
                }

                return ValueTask.CompletedTask;
            };

            // Everything: per signed-in user, otherwise per client IP.
            options.GlobalLimiter =
                PartitionedRateLimiter.Create<HttpContext, string>(
                    context => RateLimitPartition.GetFixedWindowLimiter(
                        context.User.FindFirstValue(
                            ClaimTypes.NameIdentifier) is { } userId
                            ? "user:" + userId
                            : "ip:" + context.Connection.RemoteIpAddress,
                        _ => Window(permitsPerMinute)));

            // Login and registration: per client IP, against password guessing and account spam.
            options.AddPolicy(AuthRateLimit, context =>
                RateLimitPartition.GetFixedWindowLimiter(
                    "ip:" + context.Connection.RemoteIpAddress,
                    _ => Window(authPermitsPerMinute)));
        });

        builder.WebHost.ConfigureKestrel(kestrel =>
        {
            // The API only takes small JSON bodies; the default is 30 MB.
            kestrel.Limits.MaxRequestBodySize =
                config.GetValue("Limits:MaxRequestBodyBytes", 64 * 1024);

            kestrel.AddServerHeader = false;
        });

        // Behind the reverse proxy, client IP (rate limits) and https come from X-Forwarded-*.
        // Only loopback, the proxies in ForwardedHeaders:KnownProxies and the networks in
        // ForwardedHeaders:KnownNetworks (e.g. the Docker network of the nginx container) are trusted.
        builder.Services.Configure<ForwardedHeadersOptions>(options =>
        {
            options.ForwardedHeaders =
                ForwardedHeaders.XForwardedFor |
                ForwardedHeaders.XForwardedProto;

            foreach (var proxy in config
                         .GetSection("ForwardedHeaders:KnownProxies")
                         .Get<string[]>() ?? [])
            {
                options.KnownProxies.Add(IPAddress.Parse(proxy));
            }

            foreach (var network in config
                         .GetSection("ForwardedHeaders:KnownNetworks")
                         .Get<string[]>() ?? [])
            {
                options.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
            }
        });
    }

    private static FixedWindowRateLimiterOptions Window(int permits) =>
        new()
        {
            PermitLimit = permits,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0
        };

    /// <summary>Runs first: trusted proxy headers, HSTS and security headers on every response.</summary>
    public static void UseWattWindowSecurityHeaders(this WebApplication app)
    {
        app.UseForwardedHeaders();

        var isDevelopment = app.Environment.IsDevelopment();

        if (!isDevelopment)
            app.UseHsts();

        app.Use((context, next) =>
        {
            var headers = context.Response.Headers;

            headers.XContentTypeOptions = "nosniff";
            headers.XFrameOptions = "DENY";
            headers["Referrer-Policy"] = "no-referrer";

            // The API serves JSON only. Swagger UI (Development) needs scripts, so it is left out there.
            if (!isDevelopment)
            {
                headers.ContentSecurityPolicy =
                    "default-src 'none'; frame-ancestors 'none'";
            }

            return next();
        });
    }
}
