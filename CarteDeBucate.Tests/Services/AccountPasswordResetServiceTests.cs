using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.Logging.Abstractions;
using System.Security.Cryptography;

public sealed class AccountPasswordResetServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task RequestAsync_WhenIssued_ShouldEmailALinkWhoseTokenMatchesTheStoredHash()
    {
        RecordingAccountRepository repository = new();
        FakeEmailSender sender = new();
        AccountPasswordResetService service = CreateService(repository, sender);

        AccountPasswordResetRequestResult result = await service.RequestAsync(
            new AccountPasswordResetRequestInput(" Anca@Example.com ", "en-US"));

        Assert.Equal(AccountPasswordResetRequestResultCode.Sent, result.Code);
        PasswordResetRequest request = Assert.IsType<PasswordResetRequest>(repository.ResetRequest);
        Assert.Equal("anca@example.com", request.Email);
        Assert.Equal(EmailTokenPurpose.PasswordReset, request.Token.Purpose);
        Assert.Equal("en-US", request.Token.Culture);
        Assert.Equal(Now.UtcDateTime, request.Token.CreatedAtUtc);
        Assert.Equal(Now.UtcDateTime.AddHours(1), request.Token.ExpiresAtUtc);

        EmailMessage message = Assert.Single(sender.SentMessages);
        Assert.Equal("anca@example.com", message.Recipient);
        Assert.Equal("Reset your CarteDeBucate password", message.Subject);
        Assert.Equal(
            $"password-reset-{Convert.ToHexString(request.Token.TokenHash)}",
            message.IdempotencyKey);

        string link = ReadResetLink(message.PlainTextBody);
        Assert.StartsWith("https://recipes.example.com/Account/ResetPassword?token=", link);
        string rawToken = Uri.UnescapeDataString(link[(link.IndexOf('=') + 1)..]);
        Assert.Equal(
            SHA256.HashData(WebEncoders.Base64UrlDecode(rawToken)),
            request.Token.TokenHash);
    }

    [Theory]
    [InlineData(PasswordResetRequestResultCode.NotEligible, AccountPasswordResetRequestResultCode.NotEligible)]
    [InlineData(PasswordResetRequestResultCode.Cooldown, AccountPasswordResetRequestResultCode.Cooldown)]
    [InlineData(PasswordResetRequestResultCode.DailyLimit, AccountPasswordResetRequestResultCode.DailyLimit)]
    public async Task RequestAsync_WhenNotIssued_ShouldSendNothing(
        PasswordResetRequestResultCode repositoryCode,
        AccountPasswordResetRequestResultCode expectedCode)
    {
        RecordingAccountRepository repository = new()
        {
            RequestResult = new PasswordResetRequestResult(repositoryCode)
        };
        FakeEmailSender sender = new();
        AccountPasswordResetService service = CreateService(repository, sender);

        AccountPasswordResetRequestResult result = await service.RequestAsync(
            new AccountPasswordResetRequestInput("anca@example.com", "en-US"));

        Assert.Equal(expectedCode, result.Code);
        Assert.Empty(sender.SentMessages);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-an-email")]
    public async Task RequestAsync_WithInvalidEmail_ShouldNotCallTheRepository(string? email)
    {
        RecordingAccountRepository repository = new();
        FakeEmailSender sender = new();
        AccountPasswordResetService service = CreateService(repository, sender);

        AccountPasswordResetRequestResult result = await service.RequestAsync(
            new AccountPasswordResetRequestInput(email, "en-US"));

        Assert.Equal(AccountPasswordResetRequestResultCode.InvalidEmail, result.Code);
        Assert.Null(repository.ResetRequest);
        Assert.Empty(sender.SentMessages);
    }

    [Fact]
    public async Task RequestAsync_WhenDeliveryFails_ShouldReturnDeliveryFailed()
    {
        RecordingAccountRepository repository = new();
        AccountPasswordResetService service = CreateService(repository, new ThrowingEmailSender());

        AccountPasswordResetRequestResult result = await service.RequestAsync(
            new AccountPasswordResetRequestInput("anca@example.com", "en-US"));

        Assert.Equal(AccountPasswordResetRequestResultCode.DeliveryFailed, result.Code);
        Assert.NotNull(repository.ResetRequest);
    }

    [Theory]
    [InlineData(PasswordResetReviewResultCode.Valid, AccountPasswordResetReviewResultCode.Valid)]
    [InlineData(PasswordResetReviewResultCode.InvalidToken, AccountPasswordResetReviewResultCode.InvalidToken)]
    [InlineData(PasswordResetReviewResultCode.ExpiredToken, AccountPasswordResetReviewResultCode.ExpiredToken)]
    public void Review_ShouldHashTheTokenAndReturnTheRepositoryResult(
        PasswordResetReviewResultCode repositoryCode,
        AccountPasswordResetReviewResultCode expectedCode)
    {
        RecordingAccountRepository repository = new()
        {
            ReviewResult = new PasswordResetReviewResult(repositoryCode)
        };
        AccountPasswordResetService service = CreateService(repository, new FakeEmailSender());

        AccountPasswordResetReviewResult result = service.Review(CreateToken(7));

        Assert.Equal(expectedCode, result.Code);
        Assert.Equal(HashToken(7), repository.ReviewedTokenHash);
    }

    [Fact]
    public void Review_WithMalformedToken_ShouldNotCallTheRepository()
    {
        RecordingAccountRepository repository = new();
        AccountPasswordResetService service = CreateService(repository, new FakeEmailSender());

        AccountPasswordResetReviewResult result = service.Review("not-a-token");

        Assert.Equal(AccountPasswordResetReviewResultCode.InvalidToken, result.Code);
        Assert.Null(repository.ReviewedTokenHash);
    }

    [Theory]
    [InlineData(null, null, AccountPasswordResetConfirmationResultCode.PasswordRequired)]
    [InlineData("short", "short", AccountPasswordResetConfirmationResultCode.PasswordTooShort)]
    [InlineData("a-secure-password", null, AccountPasswordResetConfirmationResultCode.PasswordConfirmationRequired)]
    [InlineData("a-secure-password", "another-password", AccountPasswordResetConfirmationResultCode.PasswordConfirmationMismatch)]
    public async Task ConfirmAsync_WithInvalidPassword_ShouldLeaveTheTokenUntouched(
        string? password,
        string? confirmation,
        AccountPasswordResetConfirmationResultCode expectedCode)
    {
        RecordingAccountRepository repository = new();
        FakeEmailSender sender = new();
        AccountPasswordResetService service = CreateService(repository, sender);

        AccountPasswordResetConfirmationResult result = await service.ConfirmAsync(
            new AccountPasswordResetConfirmationInput("not-a-token", password, confirmation));

        Assert.Equal(expectedCode, result.Code);
        Assert.Null(repository.Confirmation);
        Assert.Empty(sender.SentMessages);
    }

    [Fact]
    public async Task ConfirmAsync_WithMalformedToken_ShouldNotCallTheRepository()
    {
        RecordingAccountRepository repository = new();
        AccountPasswordResetService service = CreateService(repository, new FakeEmailSender());

        AccountPasswordResetConfirmationResult result = await service.ConfirmAsync(
            ValidConfirmation("not-a-token"));

        Assert.Equal(AccountPasswordResetConfirmationResultCode.InvalidToken, result.Code);
        Assert.Null(repository.Confirmation);
    }

    [Fact]
    public async Task ConfirmAsync_WhenItSucceeds_ShouldSaveTheNewPasswordAndNotifyTheUser()
    {
        RecordingAccountRepository repository = new();
        FakeEmailSender sender = new();
        AccountPasswordResetService service = CreateService(repository, sender);

        AccountPasswordResetConfirmationResult result = await service.ConfirmAsync(
            ValidConfirmation(CreateToken(7)));

        Assert.Equal(AccountPasswordResetConfirmationResultCode.Success, result.Code);
        PasswordResetConfirmation confirmation =
            Assert.IsType<PasswordResetConfirmation>(repository.Confirmation);
        Assert.Equal(HashToken(7), confirmation.TokenHash);
        Assert.Equal(Now.UtcDateTime, confirmation.ConfirmedAtUtc);
        Assert.True(new PasswordHasher().VerifyPassword(
            "a-secure-password",
            confirmation.PasswordHash,
            confirmation.PasswordSalt));

        EmailMessage notification = Assert.Single(sender.SentMessages);
        Assert.Equal("anca@example.com", notification.Recipient);
        Assert.Equal("Your CarteDeBucate password changed", notification.Subject);
        Assert.DoesNotContain("a-secure-password", notification.PlainTextBody);
        Assert.DoesNotContain(CreateToken(7), notification.HtmlBody);
    }

    [Theory]
    [InlineData(PasswordResetConfirmationResultCode.InvalidToken, AccountPasswordResetConfirmationResultCode.InvalidToken)]
    [InlineData(PasswordResetConfirmationResultCode.ExpiredToken, AccountPasswordResetConfirmationResultCode.ExpiredToken)]
    public async Task ConfirmAsync_WhenTheTokenIsRejected_ShouldSendNothing(
        PasswordResetConfirmationResultCode repositoryCode,
        AccountPasswordResetConfirmationResultCode expectedCode)
    {
        RecordingAccountRepository repository = new()
        {
            ConfirmationResult = new PasswordResetConfirmationResult(repositoryCode)
        };
        FakeEmailSender sender = new();
        AccountPasswordResetService service = CreateService(repository, sender);

        AccountPasswordResetConfirmationResult result = await service.ConfirmAsync(
            ValidConfirmation(CreateToken(7)));

        Assert.Equal(expectedCode, result.Code);
        Assert.Empty(sender.SentMessages);
    }

    [Fact]
    public async Task ConfirmAsync_WhenTheNotificationFails_ShouldStillSucceed()
    {
        RecordingAccountRepository repository = new();
        AccountPasswordResetService service = CreateService(repository, new ThrowingEmailSender());

        AccountPasswordResetConfirmationResult result = await service.ConfirmAsync(
            ValidConfirmation(CreateToken(7)));

        Assert.Equal(AccountPasswordResetConfirmationResultCode.Success, result.Code);
        Assert.NotNull(repository.Confirmation);
    }

    private static AccountPasswordResetService CreateService(
        IAccountRepository repository,
        IEmailSender emailSender)
    {
        return new AccountPasswordResetService(
            repository,
            new PasswordHasher(),
            new AccountLinkBuilder(new ApplicationOptions
            {
                PublicBaseUrl = "https://recipes.example.com"
            }),
            new EmailTemplateRenderer(),
            emailSender,
            new FixedTimeProvider(Now),
            NullLogger<AccountPasswordResetService>.Instance);
    }

    private static AccountPasswordResetConfirmationInput ValidConfirmation(string token)
    {
        return new AccountPasswordResetConfirmationInput(
            token,
            "a-secure-password",
            "a-secure-password");
    }

    private static string CreateToken(byte marker)
    {
        return WebEncoders.Base64UrlEncode(Enumerable.Repeat(marker, 32).ToArray());
    }

    private static byte[] HashToken(byte marker)
    {
        return SHA256.HashData(Enumerable.Repeat(marker, 32).ToArray());
    }

    private static string ReadResetLink(string plainTextBody)
    {
        return plainTextBody
            .Split('\n')
            .Single(line => line.StartsWith("https://", StringComparison.Ordinal))
            .Trim();
    }

    private sealed class RecordingAccountRepository : IAccountRepository
    {
        public PasswordResetRequestResult RequestResult { get; init; } =
            new(PasswordResetRequestResultCode.Issued);

        public PasswordResetReviewResult ReviewResult { get; init; } =
            new(PasswordResetReviewResultCode.Valid);

        public PasswordResetConfirmationResult ConfirmationResult { get; init; } =
            new(PasswordResetConfirmationResultCode.Success, "anca@example.com", "en-US");

        public PasswordResetRequest? ResetRequest { get; private set; }

        public byte[]? ReviewedTokenHash { get; private set; }

        public PasswordResetConfirmation? Confirmation { get; private set; }

        public PasswordResetRequestResult RequestPasswordReset(PasswordResetRequest request)
        {
            ResetRequest = request;
            return RequestResult;
        }

        public PasswordResetReviewResult ReviewPasswordReset(byte[] tokenHash, DateTime reviewedAtUtc)
        {
            ReviewedTokenHash = tokenHash;
            return ReviewResult;
        }

        public PasswordResetConfirmationResult ConfirmPasswordReset(
            PasswordResetConfirmation confirmation)
        {
            Confirmation = confirmation;
            return ConfirmationResult;
        }

        public AccountRegistrationResult Register(AccountRegistrationRequest request) =>
            throw new NotSupportedException();

        public EmailTokenReplacementResult ReplaceEmailToken(int userId, EmailTokenIssuance token) =>
            throw new NotSupportedException();

        public AccountRegistrationResendResult ResendRegistrationEmail(
            AccountRegistrationResendRequest request) => throw new NotSupportedException();

        public EmailVerificationReviewResult ReviewRegistrationEmail(
            byte[] tokenHash,
            DateTime reviewedAtUtc) => throw new NotSupportedException();

        public EmailVerificationResult ConfirmRegistrationEmail(
            byte[] tokenHash,
            DateTime confirmedAtUtc) => throw new NotSupportedException();

        public EmailChangeRequestResult RequestEmailChange(int userId, EmailTokenIssuance token) =>
            throw new NotSupportedException();

        public EmailChangeResendResult ResendEmailChange(
            int userId,
            EmailChangeResendIssuance issuance) => throw new NotSupportedException();

        public EmailChangeReviewResult ReviewEmailChange(
            int userId,
            byte[] tokenHash,
            DateTime reviewedAtUtc) => throw new NotSupportedException();

        public EmailChangeConfirmationResult ConfirmEmailChange(
            int userId,
            byte[] tokenHash,
            DateTime confirmedAtUtc) => throw new NotSupportedException();
    }

    private sealed class ThrowingEmailSender : IEmailSender
    {
        public Task SendAsync(EmailMessage message, CancellationToken cancellationToken = default)
        {
            throw new EmailDeliveryException(EmailDeliveryFailureCode.ProviderFailure);
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
