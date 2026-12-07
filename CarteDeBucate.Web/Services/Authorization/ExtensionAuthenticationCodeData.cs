
public class ExtensionAuthenticationCodeData
{
    public required int UserId { get; init; }

    public required Guid AccountUuid { get; init; }

    public required long SecurityVersion { get; init; }

    public required DateTimeOffset ExpiresAt { get; init; }
}
