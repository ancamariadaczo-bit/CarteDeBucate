using System.Net.Mail;

public static class AccountEmailAddress
{
    public static bool TryNormalizeValid(string? email, out string normalizedEmail)
    {
        return EmailNormalizer.TryNormalize(email, out normalizedEmail) &&
            MailAddress.TryCreate(normalizedEmail, out MailAddress? mailAddress) &&
            string.Equals(
                mailAddress.Address,
                normalizedEmail,
                StringComparison.OrdinalIgnoreCase);
    }
}
