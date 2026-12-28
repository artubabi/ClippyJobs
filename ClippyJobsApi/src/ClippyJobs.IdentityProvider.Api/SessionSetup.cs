using System.Security.Claims;
using ClippyJobs.IdentityProvider.Application.Sessions;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Options;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace ClippyJobs.IdentityProvider.Api;

public class SignInOptions
{
    /// <summary>Where users enter their password: a page of the application on the same origin.</summary>
    public string PageUrl { get; set; } = "/login";

    /// <summary>The path under which the browser sees this host, e.g. <c>/idp</c>. The reverse proxy removes it, so the host cannot know it.</summary>
    public string PublicPrefix { get; set; } = string.Empty;

    /// <summary>The sign-in page, which sends the browser back to <paramref name="request"/> afterwards.</summary>
    public string PageFor(HttpRequest request) =>
        QueryHelpers.AddQueryString(PageUrl, "returnUrl", $"{PublicPrefix}{request.Path}{request.QueryString}");
}

/// <summary>The session of a user in this host: an encrypted cookie with the id and the roles of the user.</summary>
public static class SessionSetup
{
    public const string Scheme = "Session";
    public const string CookieName = "idp-session";

    public static IServiceCollection AddIdpSession(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<SignInOptions>(configuration.GetSection("Idp:SignIn"));
        services.AddAuthentication().AddCookie(Scheme);
        services.AddOptions<CookieAuthenticationOptions>(Scheme).Configure<IOptions<SignInOptions>>((cookie, signIn) =>
        {
            cookie.Cookie.Name = CookieName;
            cookie.Cookie.HttpOnly = true;
            cookie.Cookie.SameSite = SameSiteMode.Strict;
            // Not "SameAsRequest": the cookie must not depend on what a proxy reports
            cookie.Cookie.SecurePolicy = CookieSecurePolicy.Always;
            // Cookies ignore the port, so without the path every service on this host name would get it
            cookie.Cookie.Path = signIn.Value.PublicPrefix.Length > 0 ? signIn.Value.PublicPrefix : "/";
            cookie.SlidingExpiration = false;
        });
        return services;
    }

    public static Task StartSessionAsync(this HttpContext context, UserSession session)
    {
        var identity = new ClaimsIdentity(Scheme, Claims.Subject, Claims.Role);
        identity.AddClaim(new Claim(Claims.Subject, session.Subject));
        identity.AddClaims(session.Roles.Select(role => new Claim(Claims.Role, role)));
        return context.SignInAsync(Scheme, new ClaimsPrincipal(identity), new AuthenticationProperties { ExpiresUtc = session.ExpiresAt });
    }

    /// <summary>The session of the browser, or null when there is none or it has ended.</summary>
    public static async Task<UserSession?> ReadSessionAsync(this HttpContext context)
    {
        var result = await context.AuthenticateAsync(Scheme);
        return result is { Succeeded: true, Properties.ExpiresUtc: { } expiresAt } && result.Principal.FindFirstValue(Claims.Subject) is { } subject
            ? new UserSession(subject, [.. result.Principal.FindAll(Claims.Role).Select(claim => claim.Value)], expiresAt)
            : null;
    }
}
