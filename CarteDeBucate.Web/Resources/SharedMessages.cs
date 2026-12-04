namespace CarteDeBucate.Web.Resources
{
    public static class SharedMessages
    {
        private static readonly System.Resources.ResourceManager ResourceManager = new(
            "CarteDeBucate.Web.Resources.SharedResource",
            typeof(global::CarteDeBucate.Web.SharedResource).Assembly);

        public static string AuthInvalidCredentials => Get("Auth_InvalidCredentials");

        public static string AuthSessionInvalidationFailed =>
            Get("Auth_SessionInvalidationFailed");

        public static string PasswordChangeSuccess =>
            Get("Settings_PasswordChange_Success");

        public static string PasswordChangeNotificationWarning =>
            Get("Settings_PasswordChange_NotificationWarning");

        public static string PasswordChangeFailed =>
            Get("Settings_PasswordChange_Failed");

        private static string Get(string name) => ResourceManager.GetString(name) ?? name;
    }
}
