public interface IUserRepository
{
    void Add(User user);
    User? GetByEmail(string email);
    User? GetById(int userId);
    long? GetSecurityVersion(int userId, Guid accountUuid);
    bool IncrementSecurityVersion(int userId);
    bool UpdatePassword(UserPasswordUpdate update);
    bool UpdatePreferredCulture(int userId, string preferredCulture);
}
