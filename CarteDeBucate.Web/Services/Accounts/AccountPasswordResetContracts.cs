public sealed record AccountPasswordResetRequestInput(string? Email, string? Culture);

public enum AccountPasswordResetRequestResultCode
{
    Sent,
    InvalidEmail,
    NotEligible,
    Cooldown,
    DailyLimit,
    DeliveryFailed
}

public sealed record AccountPasswordResetRequestResult(AccountPasswordResetRequestResultCode Code);

public enum AccountPasswordResetReviewResultCode
{
    Valid,
    InvalidToken,
    ExpiredToken
}

public sealed record AccountPasswordResetReviewResult(AccountPasswordResetReviewResultCode Code);

public sealed record AccountPasswordResetConfirmationInput(
    string? Token,
    string? Password,
    string? PasswordConfirmation);

public enum AccountPasswordResetConfirmationResultCode
{
    Success,
    InvalidToken,
    ExpiredToken,
    PasswordRequired,
    PasswordTooShort,
    PasswordConfirmationRequired,
    PasswordConfirmationMismatch
}

public sealed record AccountPasswordResetConfirmationResult(
    AccountPasswordResetConfirmationResultCode Code);
