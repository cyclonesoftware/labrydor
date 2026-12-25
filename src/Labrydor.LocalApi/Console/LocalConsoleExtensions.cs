using Labrydor.Application.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc.ApplicationModels;

namespace Labrydor.LocalApi.Console;

public static class LocalConsoleExtensions
{
    public const string AuthenticationScheme = CookieAuthenticationDefaults.AuthenticationScheme;

    public static IServiceCollection AddLabrydorLocalConsole(this IServiceCollection services)
    {
        services
            .AddAuthentication(AuthenticationScheme)
            .AddCookie(options =>
            {
                options.Cookie.Name = "LabrydorConsole";
                options.Cookie.HttpOnly = true;
                options.Cookie.SameSite = SameSiteMode.Strict;
                options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
                options.LoginPath = "/console/login";
                options.LogoutPath = "/console/logout";
                options.AccessDeniedPath = "/console/denied";
                options.ExpireTimeSpan = TimeSpan.FromHours(8);
                options.SlidingExpiration = true;
                options.Events.OnValidatePrincipal = async context =>
                {
                    LocalPrincipal? principal = context.Principal is null
                        ? null
                        : ConsolePrincipal.FromClaims(context.Principal);
                    string? version = context.Principal?.FindFirst(ConsolePrincipal.CredentialVersionClaim)?.Value;
                    LocalCredentialService credentials = context.HttpContext.RequestServices
                        .GetRequiredService<LocalCredentialService>();

                    // Validate on every request: sliding renewal must never extend a revoked identity.
                    if (principal is null || !await credentials.IsConsoleSessionValidAsync(
                        principal, version, context.HttpContext.RequestAborted).ConfigureAwait(false))
                    {
                        context.RejectPrincipal();
                        await context.HttpContext.SignOutAsync(AuthenticationScheme).ConfigureAwait(false);
                    }
                };
            });

        services.AddAuthorization();
        services.AddAntiforgery(options =>
        {
            options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        });
        services.AddRazorPages(options =>
        {
            // Authorization backstop: every console page requires an authenticated user at the middleware
            // level, so a handler that forgets its explicit Require(...) permission check still fails closed
            // instead of serving anonymously. Granular per-permission checks remain in the page handlers via
            // ConsolePageModel.Require. Login and Denied must stay reachable without a session.
            options.Conventions.AuthorizeFolder("/Console");
            options.Conventions.AllowAnonymousToPage("/Console/Login");
            options.Conventions.AllowAnonymousToPage("/Console/Denied");
        });
        services.AddSingleton<ConsoleSettingsProvider>();
        return services;
    }

    public static WebApplication MapLabrydorLocalConsole(this WebApplication app)
    {
        bool hasModules = app.Services.GetService<ConsoleCustomization>() is { Areas.Count: > 0 };
        if (!hasModules)
        {
            app.UseStaticFiles();
        }

        app.UseAuthentication();
        if (hasModules)
        {
            // Module files are served only by MapStaticAssets below, after the access check and at their exact address.
            // UseStaticFiles also accepts other spellings, such as a double slash or a Windows short name, which the
            // check would not recognise. So does the fallback that MapStaticAssets adds to unpublished programs.
            app.Configuration["ReloadStaticAssetsAtRuntime"] = "false";
            app.UseMiddleware<ModuleAccessMiddleware>();
        }

        app.UseAuthorization();
        app.MapStaticAssets();
        app.MapRazorPages();
        app.MapGet("/", () => Results.Redirect("/console"));
        return app;
    }
}
