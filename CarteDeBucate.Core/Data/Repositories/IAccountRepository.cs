public interface IAccountRepository
{
    AccountRegistrationResult Register(AccountRegistrationRequest request);

    EmailTokenReplacementResult ReplaceEmailToken(int userId, EmailTokenIssuance token);

    AccountRegistrationResendResult ResendRegistrationEmail(
        AccountRegistrationResendRequest request);

    EmailVerificationReviewResult ReviewRegistrationEmail(
        byte[] tokenHash,
        DateTime reviewedAtUtc);

    EmailVerificationResult ConfirmRegistrationEmail(byte[] tokenHash, DateTime confirmedAtUtc);

    EmailChangeRequestResult RequestEmailChange(int userId, EmailTokenIssuance token);

    EmailChangeResendResult ResendEmailChange(
        int userId,
        EmailChangeResendIssuance issuance);

    EmailChangeReviewResult ReviewEmailChange(
        int userId,
        byte[] tokenHash,
        DateTime reviewedAtUtc);

    EmailChangeConfirmationResult ConfirmEmailChange(
        int userId,
        byte[] tokenHash,
        DateTime confirmedAtUtc);

    PasswordResetRequestResult RequestPasswordReset(PasswordResetRequest request);

    PasswordResetReviewResult ReviewPasswordReset(byte[] tokenHash, DateTime reviewedAtUtc);

    PasswordResetConfirmationResult ConfirmPasswordReset(PasswordResetConfirmation confirmation);
}
