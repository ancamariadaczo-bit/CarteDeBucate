public sealed record AccountPasswordChangeInput(
    int UserId,
    string? CurrentPassword,
    string? NewPassword,
    string? NewPasswordConfirmation,
    string? Culture);

public enum AccountPasswordChangeResultCode
{
    Success,
    SuccessNotificationFailed,
    CurrentPasswordRequired,
    NewPasswordRequired,
    NewPasswordTooShort,
    NewPasswordConfirmationRequired,
    NewPasswordConfirmationMismatch,
    NewPasswordMatchesCurrent,
    InvalidCurrentPassword,
    UserNotFound,
    ConcurrentCredentialChange
}

public sealed record AccountPasswordChangeResult(
    AccountPasswordChangeResultCode Code,
    long? SecurityVersion = null)
{
    public bool PasswordWasChanged => Code is AccountPasswordChangeResultCode.Success
        or AccountPasswordChangeResultCode.SuccessNotificationFailed;
}
