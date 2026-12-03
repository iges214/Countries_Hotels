using Microsoft.Extensions.Options;
using NoName_Hotel.Application.Services.AuthServices;

namespace NoName_Hotel.api.Authentication;

// GIS JavaScript callback credentials are POSTed by our own SPA. Its random nonce
// is bound to an HttpOnly browser cookie and a single-use SQL attempt, with strict
// Origin + custom-header checks. We do not expose a cross-site Google POST receiver.
public sealed class GoogleBrowserProtection(IOptions<GoogleAuthenticationOptions> options)
{
    public const string CookieName = "__Host-iges.google";
    public bool Allows(HttpRequest request) => request.Headers["X-IGES-Google"] == "1"
        && request.Headers["Sec-Fetch-Site"].ToString() is "" or "same-origin"
        && options.Value.AllowedOrigins.Contains(request.Headers.Origin.ToString(), StringComparer.OrdinalIgnoreCase);

    public string Secret(HttpRequest request) => request.Cookies[CookieName] ?? "";
    public string SetBinding(HttpRequest request, HttpResponse response)
    {
        var existing = Secret(request);
        var secret = existing.Length == 43 ? existing : AuthenticationSecrets.Random();
        response.Cookies.Append(CookieName, secret, new CookieOptions
        {
            HttpOnly = true, Secure = true, SameSite = SameSiteMode.Strict, Path = "/", MaxAge = TimeSpan.FromMinutes(5)
        });
        return secret;
    }
}
