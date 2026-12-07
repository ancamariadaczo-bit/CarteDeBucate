using System.Security.Claims;

namespace CarteDeBucate.Web.Services.Authentication;

internal static class AccountUuidClaim
{
    internal static bool TryRead(ClaimsPrincipal principal, out Guid accountUuid)
    {
        accountUuid = Guid.Empty;
        Claim[] claims = principal.FindAll(AuthenticationClaimTypes.AccountUuid).ToArray();

        return claims.Length == 1
            && Guid.TryParseExact(claims[0].Value, "D", out accountUuid)
            && accountUuid != Guid.Empty
            && claims[0].Value == accountUuid.ToString("D");
    }
}
