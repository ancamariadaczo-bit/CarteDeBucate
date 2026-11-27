public interface IAccountPasswordService
{
    Task<AccountPasswordChangeResult> ChangePasswordAsync(
        AccountPasswordChangeInput input,
        CancellationToken cancellationToken = default);
}
