
public interface IExtensionAuthenticationCodeService
{
    string CreateCode(int userId, long securityVersion, Guid accountUuid);

    ExtensionAuthenticationCodeData? ConsumeCode(string code);
}
