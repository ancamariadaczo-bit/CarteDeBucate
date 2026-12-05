public interface IAccountPasswordResetService
{
    Task<AccountPasswordResetRequestResult> RequestAsync(
        AccountPasswordResetRequestInput input,
        CancellationToken cancellationToken = default);

    AccountPasswordResetReviewResult Review(string? token);

    Task<AccountPasswordResetConfirmationResult> ConfirmAsync(
        AccountPasswordResetConfirmationInput input,
        CancellationToken cancellationToken = default);
}
