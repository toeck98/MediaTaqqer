using System.Security.Claims;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;

namespace MediaTaqqer.Services.Access;

/// <summary>Zugang ist erlaubt, wenn die Anmeldung abgeschaltet ist oder die Anfrage angemeldet ist.</summary>
public sealed class AccessRequirement : IAuthorizationRequirement;

public sealed class AccessRequirementHandler(AccessPassword password) : AuthorizationHandler<AccessRequirement>
{
    protected override Task HandleRequirementAsync(AuthorizationHandlerContext context, AccessRequirement requirement)
    {
        if (!password.IsSet || context.User.Identity?.IsAuthenticated == true) context.Succeed(requirement);
        return Task.CompletedTask;
    }
}

public static class AccessSetup
{
    public const string LoginPath = "/login";
    public const string LogoutPath = "/logout";
    private const string StampClaim = "stamp";

    /// <summary>Schützt alle Adressen, auch die Verbindung der Oberfläche. Ausnahmen sind ausdrücklich freigegeben.</summary>
    public static IServiceCollection AddAccessControl(this IServiceCollection services, string dataDirectory)
    {
        services.AddSingleton(provider => new AccessPassword(
            Path.Combine(dataDirectory, AccessPassword.FileName), provider.GetRequiredService<ILogger<AccessPassword>>()));
        services.AddSingleton<LoginGuard>();
        services.AddSingleton<IAuthorizationHandler, AccessRequirementHandler>();

        // Im Datenordner, damit Anmeldungen einen Neustart oder ein neues Docker-Image überstehen
        services.AddDataProtection()
            .SetApplicationName("MediaTaqqer")
            .PersistKeysToFileSystem(CreatePrivateDirectory(Path.Combine(dataDirectory, "keys")));

        services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme).AddCookie(options =>
        {
            options.Cookie.Name = "MediaTaqqer.Session";
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.ExpireTimeSpan = TimeSpan.FromDays(30);
            options.SlidingExpiration = true;
            options.LoginPath = LoginPath;
            options.ReturnUrlParameter = "returnUrl";
            options.Events.OnValidatePrincipal = ValidateStampAsync;
            options.Events.OnRedirectToLogin = context =>
            {
                // Die Verbindung der Oberfläche kann mit einer Anmeldeseite nichts anfangen
                if (context.Request.Path.StartsWithSegments("/_blazor"))
                {
                    context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                }
                else
                {
                    context.Response.Redirect(context.RedirectUri);
                }

                return Task.CompletedTask;
            };
        });
        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().AddRequirements(new AccessRequirement()).Build());

        services.AddHealthChecks().AddCheck<DatabaseHealthCheck>("database");
        return services;
    }

    public static void MapAccessEndpoints(this IEndpointRouteBuilder endpoints)
    {
        // Antwortet nur mit „Healthy“ oder „Unhealthy“, deshalb ohne Anmeldung
        endpoints.MapHealthChecks("/health").AllowAnonymous();

        endpoints.MapPost(LogoutPath, async (HttpContext context, IAntiforgery antiforgery) =>
        {
            if (!await antiforgery.IsRequestValidAsync(context)) return Results.BadRequest();

            await context.SignOutAsync();
            return Results.LocalRedirect(LoginPath);
        });
    }

    public static Task SignInAsync(HttpContext context, AccessPassword password)
    {
        var identity = new ClaimsIdentity([new Claim(StampClaim, password.Stamp!)], CookieAuthenticationDefaults.AuthenticationScheme);
        return context.SignInAsync(new ClaimsPrincipal(identity), new AuthenticationProperties { IsPersistent = true });
    }

    /// <summary>Nur Ziele innerhalb von MediaTaqqer, sonst ließe sich die Anmeldung zum Weiterleiten auf fremde Seiten missbrauchen.</summary>
    public static string GetSafeReturnUrl(string? returnUrl) =>
        returnUrl is ['/', ..] && returnUrl is not ['/', '/' or '\\', ..] && !returnUrl.Any(char.IsControl) ? returnUrl : "/";

    /// <summary>Mit den Schlüsseln ließen sich Anmeldungen fälschen, deshalb unter Linux nur für den eigenen Benutzer lesbar.</summary>
    private static DirectoryInfo CreatePrivateDirectory(string path) => OperatingSystem.IsWindows()
        ? Directory.CreateDirectory(path)
        : Directory.CreateDirectory(path, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);

    private static async Task ValidateStampAsync(CookieValidatePrincipalContext context)
    {
        var password = context.HttpContext.RequestServices.GetRequiredService<AccessPassword>();
        if (password.IsSet && context.Principal?.FindFirstValue(StampClaim) == password.Stamp) return;

        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync();
    }
}
