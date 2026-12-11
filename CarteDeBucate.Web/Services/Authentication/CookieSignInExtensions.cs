using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;

namespace CarteDeBucate.Web.Services.Authentication;

internal static class CookieSignInExtensions
{
    public static Task SignInUserAsync(
        this HttpContext context,
        int userId,
        string email,
        long securityVersion)
    {
        List<Claim> claims =
        [
            new Claim(ClaimTypes.NameIdentifier, userId.ToString(CultureInfo.InvariantCulture)),
            new Claim(ClaimTypes.Name, email),
            new Claim(ClaimTypes.Email, email),
            new Claim(
                AuthenticationClaimTypes.SecurityVersion,
                securityVersion.ToString(CultureInfo.InvariantCulture))
        ];
        ClaimsIdentity identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        ClaimsPrincipal principal = new ClaimsPrincipal(identity);

        return context.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal);
    }
}
