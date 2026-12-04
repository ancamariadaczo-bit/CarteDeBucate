public sealed class FakeAccountPasswordResetService : IAccountPasswordResetService
{
    public AccountPasswordResetRequestInput? RequestInput { get; private set; }

    public AccountPasswordResetRequestResult RequestResult { get; set; } =
        new(AccountPasswordResetRequestResultCode.Sent);

    public string? ReviewedToken { get; private set; }

    public AccountPasswordResetReviewResult ReviewResult { get; set; } =
        new(AccountPasswordResetReviewResultCode.Valid);

    public AccountPasswordResetConfirmationInput? ConfirmationInput { get; private set; }

    public AccountPasswordResetConfirmationResult ConfirmationResult { get; set; } =
        new(AccountPasswordResetConfirmationResultCode.Success);

    public Task<AccountPasswordResetRequestResult> RequestAsync(
        AccountPasswordResetRequestInput input,
        CancellationToken cancellationToken = default)
    {
        RequestInput = input;
        return Task.FromResult(RequestResult);
    }

    public AccountPasswordResetReviewResult Review(string? token)
    {
        ReviewedToken = token;
        return ReviewResult;
    }

    public Task<AccountPasswordResetConfirmationResult> ConfirmAsync(
        AccountPasswordResetConfirmationInput input,
        CancellationToken cancellationToken = default)
    {
        ConfirmationInput = input;
        return Task.FromResult(ConfirmationResult);
    }
}
