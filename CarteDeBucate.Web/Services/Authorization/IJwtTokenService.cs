
public interface IJwtTokenService
{
    string CreateToken(string userId, string email, long securityVersion, Guid accountUuid);
}
