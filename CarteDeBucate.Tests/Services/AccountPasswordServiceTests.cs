using Microsoft.Extensions.Logging.Abstractions;

public sealed class AccountPasswordServiceTests
{
    [Theory]
    [MemberData(nameof(InvalidInputs))]
    public async Task ChangePasswordAsync_WithInvalidInput_ShouldRejectBeforeReadingOrWriting(
        AccountPasswordChangeInput input,
        AccountPasswordChangeResultCode expectedCode)
    {
        RecordingUserRepository users = CreateUserRepository();
        RecordingEmailSender sender = new();
        AccountPasswordService service = CreateService(users, sender);

        AccountPasswordChangeResult result = await service.ChangePasswordAsync(input);

        Assert.Equal(expectedCode, result.Code);
        Assert.Equal(0, users.GetByIdCalls);
        Assert.Equal(0, users.UpdateAttempts);
        Assert.Empty(sender.Messages);
    }

    [Fact]
    public async Task ChangePasswordAsync_WithValidCredentials_ShouldPersistThenSendASecretFreeNotification()
    {
        RecordingUserRepository users = CreateUserRepository();
        User user = Assert.IsType<User>(users.User);
        string oldHash = user.PasswordHash;
        string oldSalt = user.PasswordSalt;
        RecordingTemplateRenderer renderer = new();
        RecordingEmailSender sender = new(() => Assert.Equal(1, users.UpdateAttempts));
        AccountPasswordService service = CreateService(users, sender, renderer);

        AccountPasswordChangeResult result = await service.ChangePasswordAsync(ValidInput(
            culture: "en-US"));

        Assert.Equal(AccountPasswordChangeResultCode.Success, result.Code);
        Assert.True(result.PasswordWasChanged);
        UserPasswordUpdate update = Assert.IsType<UserPasswordUpdate>(users.LastUpdate);
        Assert.Equal(oldHash, update.ExpectedPasswordHash);
        Assert.Equal(oldSalt, update.ExpectedPasswordSalt);
        Assert.NotEqual(oldHash, user.PasswordHash);
        Assert.NotEqual(oldSalt, user.PasswordSalt);
        PasswordHasher hasher = new();
        Assert.False(hasher.VerifyPassword("current-password", user.PasswordHash, user.PasswordSalt));
        Assert.True(hasher.VerifyPassword("replacement-password", user.PasswordHash, user.PasswordSalt));
        Assert.Equal(
            EmailTemplateId.PasswordChangedNotification,
            renderer.LastRequest?.TemplateId);
        Assert.Equal("ro-RO", renderer.LastRequest?.Culture);
        Assert.Null(renderer.LastRequest?.ConfirmationUrl);
        EmailMessage message = Assert.Single(sender.Messages);
        string messageContent = string.Join(
            " ",
            message.Subject,
            message.HtmlBody,
            message.PlainTextBody,
            message.IdempotencyKey);
        Assert.Equal("anca@example.com", message.Recipient);
        Assert.StartsWith("password-change-7-", message.IdempotencyKey);
        Assert.DoesNotContain("current-password", messageContent);
        Assert.DoesNotContain("replacement-password", messageContent);
        Assert.DoesNotContain(oldHash, messageContent);
        Assert.DoesNotContain(oldSalt, messageContent);
        Assert.DoesNotContain(user.PasswordHash, messageContent);
        Assert.DoesNotContain(user.PasswordSalt, messageContent);
        Assert.False(sender.CancellationToken.CanBeCanceled);
    }

    [Fact]
    public async Task ChangePasswordAsync_WhenTheCurrentPasswordIsInvalid_ShouldNotUpdateOrSend()
    {
        RecordingUserRepository users = CreateUserRepository();
        RecordingEmailSender sender = new();
        AccountPasswordService service = CreateService(users, sender);

        AccountPasswordChangeResult result = await service.ChangePasswordAsync(ValidInput(
            currentPassword: "incorrect-password"));

        Assert.Equal(AccountPasswordChangeResultCode.InvalidCurrentPassword, result.Code);
        Assert.Equal(0, users.UpdateAttempts);
        Assert.Empty(sender.Messages);
    }

    [Fact]
    public async Task ChangePasswordAsync_WhenStoredCredentialsAreMalformed_ShouldReturnInvalidCurrentPassword()
    {
        RecordingUserRepository users = CreateUserRepository();
        User user = Assert.IsType<User>(users.User);
        user.PasswordHash = "not-base64";
        user.PasswordSalt = "not-base64";
        AccountPasswordService service = CreateService(users, new RecordingEmailSender());

        AccountPasswordChangeResult result = await service.ChangePasswordAsync(ValidInput());

        Assert.Equal(AccountPasswordChangeResultCode.InvalidCurrentPassword, result.Code);
        Assert.Equal(0, users.UpdateAttempts);
    }

    [Fact]
    public async Task ChangePasswordAsync_WhenTheUserDoesNotExist_ShouldNotUpdateOrSend()
    {
        RecordingUserRepository users = new();
        RecordingEmailSender sender = new();
        AccountPasswordService service = CreateService(users, sender);

        AccountPasswordChangeResult result = await service.ChangePasswordAsync(ValidInput());

        Assert.Equal(AccountPasswordChangeResultCode.UserNotFound, result.Code);
        Assert.Equal(0, users.UpdateAttempts);
        Assert.Empty(sender.Messages);
    }

    [Fact]
    public async Task ChangePasswordAsync_WhenTheNewPasswordMatchesTheCurrentPassword_ShouldNotUpdateOrSend()
    {
        RecordingUserRepository users = CreateUserRepository();
        RecordingEmailSender sender = new();
        AccountPasswordService service = CreateService(users, sender);

        AccountPasswordChangeResult result = await service.ChangePasswordAsync(ValidInput(
            newPassword: "current-password",
            confirmation: "current-password"));

        Assert.Equal(AccountPasswordChangeResultCode.NewPasswordMatchesCurrent, result.Code);
        Assert.Equal(0, users.UpdateAttempts);
        Assert.Empty(sender.Messages);
    }

    [Fact]
    public async Task ChangePasswordAsync_WhenCredentialsChangeConcurrently_ShouldNotSendANotification()
    {
        RecordingUserRepository users = CreateUserRepository();
        users.UpdateSucceeds = false;
        RecordingEmailSender sender = new();
        AccountPasswordService service = CreateService(users, sender);

        AccountPasswordChangeResult result = await service.ChangePasswordAsync(ValidInput());

        Assert.Equal(AccountPasswordChangeResultCode.ConcurrentCredentialChange, result.Code);
        Assert.False(result.PasswordWasChanged);
        Assert.Equal(1, users.UpdateAttempts);
        Assert.Empty(sender.Messages);
    }

    [Fact]
    public async Task ChangePasswordAsync_WhenNotificationDeliveryFails_ShouldKeepTheNewCredentials()
    {
        RecordingUserRepository users = CreateUserRepository();
        User user = Assert.IsType<User>(users.User);
        AccountPasswordService service = CreateService(users, new ThrowingEmailSender());

        AccountPasswordChangeResult result = await service.ChangePasswordAsync(ValidInput());

        Assert.Equal(AccountPasswordChangeResultCode.SuccessNotificationFailed, result.Code);
        Assert.True(result.PasswordWasChanged);
        Assert.True(new PasswordHasher().VerifyPassword(
            "replacement-password",
            user.PasswordHash,
            user.PasswordSalt));
    }

    [Fact]
    public async Task ChangePasswordAsync_WhenPersistenceThrows_ShouldNotSendANotification()
    {
        RecordingUserRepository users = CreateUserRepository();
        users.UpdateException = new InvalidOperationException("The database is unavailable.");
        RecordingEmailSender sender = new();
        AccountPasswordService service = CreateService(users, sender);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.ChangePasswordAsync(ValidInput()));

        Assert.Empty(sender.Messages);
    }

    [Fact]
    public async Task ChangePasswordAsync_ShouldObserveCancellationBeforeReadingTheUser()
    {
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();
        RecordingUserRepository users = CreateUserRepository();
        AccountPasswordService service = CreateService(users, new RecordingEmailSender());

        await Assert.ThrowsAsync<OperationCanceledException>(() =>
            service.ChangePasswordAsync(ValidInput(), cancellation.Token));

        Assert.Equal(0, users.GetByIdCalls);
        Assert.Equal(0, users.UpdateAttempts);
    }

    public static IEnumerable<object[]> InvalidInputs()
    {
        yield return
        [
            new AccountPasswordChangeInput(
                7,
                null,
                "replacement-password",
                "replacement-password",
                "en-US"),
            AccountPasswordChangeResultCode.CurrentPasswordRequired
        ];
        yield return
        [
            new AccountPasswordChangeInput(7, "current-password", null, null, "en-US"),
            AccountPasswordChangeResultCode.NewPasswordRequired
        ];
        yield return
        [
            new AccountPasswordChangeInput(
                7,
                "current-password",
                new string('a', PasswordPolicy.MinimumLength - 1),
                new string('a', PasswordPolicy.MinimumLength - 1),
                "en-US"),
            AccountPasswordChangeResultCode.NewPasswordTooShort
        ];
        yield return
        [
            new AccountPasswordChangeInput(
                7,
                "current-password",
                "replacement-password",
                null,
                "en-US"),
            AccountPasswordChangeResultCode.NewPasswordConfirmationRequired
        ];
        yield return
        [
            new AccountPasswordChangeInput(
                7,
                "current-password",
                "replacement-password",
                "different-password",
                "en-US"),
            AccountPasswordChangeResultCode.NewPasswordConfirmationMismatch
        ];
        yield return
        [
            new AccountPasswordChangeInput(
                0,
                "current-password",
                "replacement-password",
                "replacement-password",
                "en-US"),
            AccountPasswordChangeResultCode.UserNotFound
        ];
    }

    private static AccountPasswordService CreateService(
        RecordingUserRepository users,
        IEmailSender sender,
        RecordingTemplateRenderer? renderer = null)
    {
        return new AccountPasswordService(
            users,
            new PasswordHasher(),
            renderer ?? new RecordingTemplateRenderer(),
            sender,
            NullLogger<AccountPasswordService>.Instance);
    }

    private static RecordingUserRepository CreateUserRepository()
    {
        PasswordHasher hasher = new();
        (string hash, string salt) = hasher.HashPassword("current-password");

        return new RecordingUserRepository
        {
            User = new User
            {
                Id = 7,
                Email = "anca@example.com",
                PasswordHash = hash,
                PasswordSalt = salt,
                PreferredCulture = "ro-RO"
            }
        };
    }

    private static AccountPasswordChangeInput ValidInput(
        string currentPassword = "current-password",
        string newPassword = "replacement-password",
        string confirmation = "replacement-password",
        string culture = "en-US")
    {
        return new AccountPasswordChangeInput(
            7,
            currentPassword,
            newPassword,
            confirmation,
            culture);
    }

    private sealed class RecordingUserRepository : IUserRepository
    {
        public User? User { get; init; }

        public int GetByIdCalls { get; private set; }

        public int UpdateAttempts { get; private set; }

        public UserPasswordUpdate? LastUpdate { get; private set; }

        public bool UpdateSucceeds { get; set; } = true;

        public Exception? UpdateException { get; set; }

        public void Add(User user) => throw new NotSupportedException();

        public User? GetByEmail(string email) => throw new NotSupportedException();

        public User? GetById(int userId)
        {
            GetByIdCalls++;
            return User?.Id == userId ? User : null;
        }

        public long? GetSecurityVersion(int userId) => throw new NotSupportedException();

        public bool IncrementSecurityVersion(int userId) => throw new NotSupportedException();

        public long? UpdatePassword(UserPasswordUpdate update)
        {
            UpdateAttempts++;
            LastUpdate = update;

            if (UpdateException is not null)
            {
                throw UpdateException;
            }

            if (!UpdateSucceeds || User?.Id != update.UserId ||
                !string.Equals(
                    User.PasswordHash,
                    update.ExpectedPasswordHash,
                    StringComparison.Ordinal) ||
                !string.Equals(
                    User.PasswordSalt,
                    update.ExpectedPasswordSalt,
                    StringComparison.Ordinal))
            {
                return null;
            }

            User.PasswordHash = update.ReplacementPasswordHash;
            User.PasswordSalt = update.ReplacementPasswordSalt;
            return ++User.SecurityVersion;
        }

        public bool UpdatePreferredCulture(int userId, string preferredCulture) =>
            throw new NotSupportedException();
    }

    private sealed class RecordingTemplateRenderer : IEmailTemplateRenderer
    {
        public EmailTemplateRenderRequest? LastRequest { get; private set; }

        public RenderedEmailTemplate Render(EmailTemplateRenderRequest request)
        {
            LastRequest = request;
            return new RenderedEmailTemplate(
                "Password changed",
                "A password changed.",
                "A password changed.");
        }
    }

    private sealed class RecordingEmailSender(Action? beforeRecording = null) : IEmailSender
    {
        public List<EmailMessage> Messages { get; } = [];

        public CancellationToken CancellationToken { get; private set; }

        public Task SendAsync(
            EmailMessage message,
            CancellationToken cancellationToken = default)
        {
            beforeRecording?.Invoke();
            CancellationToken = cancellationToken;
            Messages.Add(message);
            return Task.CompletedTask;
        }
    }

    private sealed class ThrowingEmailSender : IEmailSender
    {
        public Task SendAsync(
            EmailMessage message,
            CancellationToken cancellationToken = default)
        {
            throw new EmailDeliveryException(EmailDeliveryFailureCode.ProviderFailure);
        }
    }
}
