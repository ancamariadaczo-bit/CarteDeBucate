public static class PasswordPolicy
{
    public const int MinimumLength = 12;

    public static bool MeetsRequirements(string? password)
    {
        return password is { Length: >= MinimumLength };
    }
}
