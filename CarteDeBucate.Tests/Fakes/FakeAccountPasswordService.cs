public sealed class FakeAccountPasswordService : IAccountPasswordService
{
    public AccountPasswordChangeResult Result { get; set; } =
        new(AccountPasswordChangeResultCode.Success, SecurityVersion: 2);

    public bool ChangePasswordWasCalled { get; private set; }

    public AccountPasswordChangeInput? Input { get; private set; }

    public Task<AccountPasswordChangeResult> ChangePasswordAsync(
        AccountPasswordChangeInput input,
        CancellationToken cancellationToken = default)
    {
        ChangePasswordWasCalled = true;
        Input = input;
        return Task.FromResult(Result);
    }
}
