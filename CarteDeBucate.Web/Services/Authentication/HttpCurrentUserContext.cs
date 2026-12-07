using System.Security.Claims;

namespace CarteDeBucate.Web.Services.Authentication;

public class HttpCurrentUserContext : ICurrentUserContext
{
    private readonly IHttpContextAccessor _httpContextAccessor;
    private User? _currentRequestUser;

    public HttpCurrentUserContext(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    public bool IsAuthenticated =>
        _httpContextAccessor.HttpContext?.User.Identity?.IsAuthenticated == true
            || _currentRequestUser is not null;

    public int? UserId
    {
        get
        {
            string? userIdClaim = _httpContextAccessor.HttpContext?.User
                .FindFirstValue(ClaimTypes.NameIdentifier);

            if (int.TryParse(userIdClaim, out int userId))
            {
                return userId;
            }

            return _currentRequestUser?.Id;
        }
    }

    public Guid? AccountUuid
    {
        get
        {
            ClaimsPrincipal? principal = _httpContextAccessor.HttpContext?.User;

            if (principal?.Identity?.IsAuthenticated == true)
            {
                return AccountUuidClaim.TryRead(principal, out Guid accountUuid) ? accountUuid : null;
            }

            return _currentRequestUser?.AccountUuid;
        }
    }

    public string? Email =>
        _httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.Email)
        ?? _httpContextAccessor.HttpContext?.User.FindFirstValue(ClaimTypes.Name)
        ?? _currentRequestUser?.Email;

    public void SetCurrentUser(User user)
    {
        _currentRequestUser = user;
    }

    public void Clear()
    {
        _currentRequestUser = null;
    }
}
