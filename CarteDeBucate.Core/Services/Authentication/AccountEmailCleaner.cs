namespace CarteDeBucate.Core.Services.Authentication;

public static class AccountEmailCleaner
{
    public static string Clean(string email)
    {
        try
        {
            return email.Trim().ToLower();
        }
        catch (Exception)
        {
            return "";
        }
    }
}
