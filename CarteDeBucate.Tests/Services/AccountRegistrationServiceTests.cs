using Microsoft.AspNetCore.WebUtilities;
using System.Security.Cryptography;

public class AccountRegistrationServiceTests
{
    private static readonly DateTimeOffset IssuedAt =
        new(2026, 11, 23, 10, 30, 0, TimeSpan.Zero);

    [Fact]
    public async Task RegisterAsync_WithValidInput_ShouldPersistThenSendVerificationEmail()
    {
        RecordingAccountRepository repository = new();
        RecordingLinkBuilder linkBuilder = new();
        RecordingTemplateRenderer renderer = new();
        FakeEmailSender emailSender = new();
        AccountRegistrationService service = CreateService(
            repository,
            linkBuilder,
            renderer,
            emailSender);

        AccountRegistrationServiceResult result = await service.RegisterAsync(
            new AccountRegistrationInput(
                "  Anca@Example.com  ",
                "a-secure-password",
                "a-secure-password",
                "ro-RO"));

        Assert.Equal(AccountRegistrationServiceResultCode.Success, result.Code);
        Assert.True(result.IsSuccess);
        Assert.True(result.RegistrationWasPersisted);

        AccountRegistrationRequest persistedRequest =
            Assert.IsType<AccountRegistrationRequest>(repository.RegistrationRequest);
        Assert.Equal("anca@example.com", persistedRequest.Email);
        Assert.Equal(IssuedAt.UtcDateTime, persistedRequest.CreatedAt);
        Assert.Null(persistedRequest.PreferredCulture);
        Assert.NotEqual("a-secure-password", persistedRequest.PasswordHash);
        Assert.NotEqual("a-secure-password", persistedRequest.PasswordSalt);
        Assert.True(new PasswordHasher().VerifyPassword(
            "a-secure-password",
            persistedRequest.PasswordHash,
            persistedRequest.PasswordSalt));
        Assert.Equal(
            EmailTokenPurpose.RegistrationVerification,
            persistedRequest.VerificationToken.Purpose);
        Assert.Equal("anca@example.com", persistedRequest.VerificationToken.TargetEmail);
        Assert.Equal("ro-RO", persistedRequest.VerificationToken.Culture);
        Assert.Equal(IssuedAt.UtcDateTime, persistedRequest.VerificationToken.CreatedAtUtc);
        Assert.Equal(
            IssuedAt.UtcDateTime.AddHours(24),
            persistedRequest.VerificationToken.ExpiresAtUtc);

        string rawToken = Assert.IsType<string>(linkBuilder.Token);
        byte[] rawTokenBytes = WebEncoders.Base64UrlDecode(rawToken);
        Assert.Equal(32, rawTokenBytes.Length);
        Assert.Equal(
            SHA256.HashData(rawTokenBytes),
            persistedRequest.VerificationToken.TokenHash);
        Assert.Equal("/Account/VerifyEmail", linkBuilder.RelativePath);

        EmailTemplateRenderRequest renderRequest =
            Assert.IsType<EmailTemplateRenderRequest>(renderer.Request);
        Assert.Equal(EmailTemplateId.RegistrationVerification, renderRequest.TemplateId);
        Assert.Equal("ro-RO", renderRequest.Culture);
        Assert.Equal(linkBuilder.ConfirmationUrl, renderRequest.ConfirmationUrl);

        EmailMessage message = Assert.Single(emailSender.SentMessages);
        Assert.Equal("anca@example.com", message.Recipient);
        Assert.Contains(linkBuilder.ConfirmationUrl, message.HtmlBody);
        Assert.Contains(linkBuilder.ConfirmationUrl, message.PlainTextBody);
        Assert.DoesNotContain(rawToken, message.IdempotencyKey);
    }

    [Fact]
    public async Task RegisterAsync_WithDuplicateEmail_ShouldNotRenderOrSendEmail()
    {
        RecordingAccountRepository repository = new()
        {
            RegistrationResult = new AccountRegistrationResult(
                AccountRegistrationResultCode.DuplicateEmail,
                null)
        };
        RecordingLinkBuilder linkBuilder = new();
        RecordingTemplateRenderer renderer = new();
        FakeEmailSender emailSender = new();
        AccountRegistrationService service = CreateService(
            repository,
            linkBuilder,
            renderer,
            emailSender);

        AccountRegistrationServiceResult result = await service.RegisterAsync(
            ValidInput());

        Assert.Equal(AccountRegistrationServiceResultCode.DuplicateEmail, result.Code);
        Assert.False(result.RegistrationWasPersisted);
        Assert.Null(linkBuilder.Token);
        Assert.Null(renderer.Request);
        Assert.Empty(emailSender.SentMessages);
    }

    [Fact]
    public async Task RegisterAsync_WhenDeliveryFails_ShouldKeepRecoverableRegistrationState()
    {
        RecordingAccountRepository repository = new();
        ThrowingEmailSender emailSender = new();
        AccountRegistrationService service = CreateService(
            repository,
            new RecordingLinkBuilder(),
            new RecordingTemplateRenderer(),
            emailSender);

        AccountRegistrationServiceResult result = await service.RegisterAsync(
            ValidInput());

        Assert.Equal(AccountRegistrationServiceResultCode.DeliveryFailed, result.Code);
        Assert.False(result.IsSuccess);
        Assert.True(result.RegistrationWasPersisted);
        Assert.NotNull(repository.RegistrationRequest);
        Assert.Equal(1, emailSender.SendAttempts);
    }

    [Theory]
    [InlineData("not-an-email", "a-secure-password", "a-secure-password", AccountRegistrationServiceResultCode.InvalidEmail)]
    [InlineData("anca@example.com", "a-secure-password", "different-password", AccountRegistrationServiceResultCode.PasswordConfirmationMismatch)]
    public async Task RegisterAsync_WithInvalidInput_ShouldRejectBeforePersistence(
        string email,
        string password,
        string passwordConfirmation,
        AccountRegistrationServiceResultCode expectedCode)
    {
        RecordingAccountRepository repository = new();
        FakeEmailSender emailSender = new();
        AccountRegistrationService service = CreateService(
            repository,
            new RecordingLinkBuilder(),
            new RecordingTemplateRenderer(),
            emailSender);

        AccountRegistrationServiceResult result = await service.RegisterAsync(
            new AccountRegistrationInput(
                email,
                password,
                passwordConfirmation,
                "en-US"));

        Assert.Equal(expectedCode, result.Code);
        Assert.Null(repository.RegistrationRequest);
        Assert.Empty(emailSender.SentMessages);
    }

    [Fact]
    public async Task RegisterAsync_WhenPasswordIsShorterThanThePolicy_ShouldRejectBeforePersistence()
    {
        string password = new('a', PasswordPolicy.MinimumLength - 1);
        RecordingAccountRepository repository = new();
        FakeEmailSender emailSender = new();
        AccountRegistrationService service = CreateService(
            repository,
            new RecordingLinkBuilder(),
            new RecordingTemplateRenderer(),
            emailSender);

        AccountRegistrationServiceResult result = await service.RegisterAsync(
            new AccountRegistrationInput(
                "anca@example.com",
                password,
                password,
                "en-US"));

        Assert.Equal(AccountRegistrationServiceResultCode.PasswordTooShort, result.Code);
        Assert.Null(repository.RegistrationRequest);
        Assert.Empty(emailSender.SentMessages);
    }

    [Fact]
    public async Task RegisterAsync_WhenPasswordMeetsThePolicyExactly_ShouldRegister()
    {
        string password = new('a', PasswordPolicy.MinimumLength);
        RecordingAccountRepository repository = new();
        AccountRegistrationService service = CreateService(
            repository,
            new RecordingLinkBuilder(),
            new RecordingTemplateRenderer(),
            new FakeEmailSender());

        AccountRegistrationServiceResult result = await service.RegisterAsync(
            new AccountRegistrationInput(
                "anca@example.com",
                password,
                password,
                "en-US"));

        Assert.Equal(AccountRegistrationServiceResultCode.Success, result.Code);
        Assert.NotNull(repository.RegistrationRequest);
    }

    [Fact]
    public void ReviewEmailVerification_WithValidToken_ShouldHashWithoutConsumingIt()
    {
        RecordingAccountRepository repository = new();
        AccountRegistrationService service = CreateService(
            repository,
            new RecordingLinkBuilder(),
            new RecordingTemplateRenderer(),
            new FakeEmailSender());
        string rawToken = CreateVerificationToken(7);

        AccountEmailVerificationReviewResult result =
            service.ReviewEmailVerification(rawToken);

        Assert.Equal(AccountEmailVerificationReviewResultCode.Valid, result.Code);
        Assert.Equal(
            SHA256.HashData(WebEncoders.Base64UrlDecode(rawToken)),
            repository.ReviewedTokenHash);
        Assert.Equal(IssuedAt.UtcDateTime, repository.ReviewedAtUtc);
        Assert.Null(repository.ConfirmedTokenHash);
    }

    [Fact]
    public void ReviewEmailVerification_WithExpiredToken_ShouldReturnExpired()
    {
        RecordingAccountRepository repository = new()
        {
            ReviewResult = new EmailVerificationReviewResult(
                EmailVerificationReviewResultCode.ExpiredToken)
        };
        AccountRegistrationService service = CreateService(
            repository,
            new RecordingLinkBuilder(),
            new RecordingTemplateRenderer(),
            new FakeEmailSender());

        AccountEmailVerificationReviewResult result =
            service.ReviewEmailVerification(CreateVerificationToken(8));

        Assert.Equal(
            AccountEmailVerificationReviewResultCode.ExpiredToken,
            result.Code);
    }

    [Fact]
    public void ConfirmEmailVerification_WithValidToken_ShouldCallAtomicConsumption()
    {
        RecordingAccountRepository repository = new();
        AccountRegistrationService service = CreateService(
            repository,
            new RecordingLinkBuilder(),
            new RecordingTemplateRenderer(),
            new FakeEmailSender());
        string rawToken = CreateVerificationToken(9);

        AccountEmailVerificationResult result =
            service.ConfirmEmailVerification(rawToken);

        Assert.Equal(AccountEmailVerificationResultCode.Success, result.Code);
        Assert.Equal(
            SHA256.HashData(WebEncoders.Base64UrlDecode(rawToken)),
            repository.ConfirmedTokenHash);
        Assert.Equal(IssuedAt.UtcDateTime, repository.ConfirmedAtUtc);
    }

    [Fact]
    public void ConfirmEmailVerification_WithMalformedToken_ShouldNotCallRepository()
    {
        RecordingAccountRepository repository = new();
        AccountRegistrationService service = CreateService(
            repository,
            new RecordingLinkBuilder(),
            new RecordingTemplateRenderer(),
            new FakeEmailSender());

        AccountEmailVerificationResult result =
            service.ConfirmEmailVerification("not-a-token");

        Assert.Equal(AccountEmailVerificationResultCode.InvalidToken, result.Code);
        Assert.Null(repository.ConfirmedTokenHash);
        Assert.Null(repository.ReviewedTokenHash);
    }

    [Fact]
    public async Task ResendVerificationAsync_ForEligibleAccount_ShouldReplaceThenSend()
    {
        RecordingAccountRepository repository = new();
        RecordingLinkBuilder linkBuilder = new();
        RecordingTemplateRenderer renderer = new();
        FakeEmailSender emailSender = new();
        AccountRegistrationService service = CreateService(
            repository,
            linkBuilder,
            renderer,
            emailSender);

        AccountRegistrationResendServiceResult result =
            await service.ResendVerificationAsync(
                new AccountRegistrationResendInput("Anca@Example.com", "ro-RO"));

        Assert.Equal(AccountRegistrationResendServiceResultCode.Sent, result.Code);
        Assert.True(result.TokenWasPersisted);
        AccountRegistrationResendRequest request =
            Assert.IsType<AccountRegistrationResendRequest>(repository.ResendRequest);
        Assert.Equal("anca@example.com", request.Email);
        Assert.Equal("anca@example.com", request.VerificationToken.TargetEmail);
        Assert.Equal("ro-RO", request.VerificationToken.Culture);
        Assert.Equal(IssuedAt.UtcDateTime, request.VerificationToken.CreatedAtUtc);
        Assert.Equal(
            IssuedAt.UtcDateTime.AddHours(24),
            request.VerificationToken.ExpiresAtUtc);
        Assert.Equal(
            SHA256.HashData(WebEncoders.Base64UrlDecode(linkBuilder.Token!)),
            request.VerificationToken.TokenHash);
        Assert.Single(emailSender.SentMessages);
    }

    [Theory]
    [InlineData(AccountRegistrationResendResultCode.NotEligible, AccountRegistrationResendServiceResultCode.NotEligible)]
    [InlineData(AccountRegistrationResendResultCode.Cooldown, AccountRegistrationResendServiceResultCode.Cooldown)]
    [InlineData(AccountRegistrationResendResultCode.DailyLimit, AccountRegistrationResendServiceResultCode.DailyLimit)]
    public async Task ResendVerificationAsync_WhenTokenIsNotIssued_ShouldNotSend(
        AccountRegistrationResendResultCode persistenceCode,
        AccountRegistrationResendServiceResultCode expectedCode)
    {
        RecordingAccountRepository repository = new()
        {
            ResendResult = new AccountRegistrationResendResult(persistenceCode)
        };
        RecordingLinkBuilder linkBuilder = new();
        RecordingTemplateRenderer renderer = new();
        FakeEmailSender emailSender = new();
        AccountRegistrationService service = CreateService(
            repository,
            linkBuilder,
            renderer,
            emailSender);

        AccountRegistrationResendServiceResult result =
            await service.ResendVerificationAsync(
                new AccountRegistrationResendInput("anca@example.com", "en-US"));

        Assert.Equal(expectedCode, result.Code);
        Assert.False(result.TokenWasPersisted);
        Assert.NotNull(repository.ResendRequest);
        Assert.Null(linkBuilder.Token);
        Assert.Null(renderer.Request);
        Assert.Empty(emailSender.SentMessages);
    }

    [Fact]
    public async Task ResendVerificationAsync_WhenDeliveryFails_ShouldKeepTheNewToken()
    {
        RecordingAccountRepository repository = new();
        ThrowingEmailSender emailSender = new();
        AccountRegistrationService service = CreateService(
            repository,
            new RecordingLinkBuilder(),
            new RecordingTemplateRenderer(),
            emailSender);

        AccountRegistrationResendServiceResult result =
            await service.ResendVerificationAsync(
                new AccountRegistrationResendInput("anca@example.com", "en-US"));

        Assert.Equal(AccountRegistrationResendServiceResultCode.DeliveryFailed, result.Code);
        Assert.True(result.TokenWasPersisted);
        Assert.NotNull(repository.ResendRequest);
        Assert.Equal(1, emailSender.SendAttempts);
    }

    private static AccountRegistrationService CreateService(
        IAccountRepository repository,
        IAccountLinkBuilder linkBuilder,
        IEmailTemplateRenderer renderer,
        IEmailSender emailSender)
    {
        return new AccountRegistrationService(
            repository,
            new PasswordHasher(),
            linkBuilder,
            renderer,
            emailSender,
            new FixedTimeProvider(IssuedAt));
    }

    private static AccountRegistrationInput ValidInput()
    {
        return new AccountRegistrationInput(
            "anca@example.com",
            "a-secure-password",
            "a-secure-password",
            "en-US");
    }

    private static string CreateVerificationToken(byte marker)
    {
        return WebEncoders.Base64UrlEncode(
            Enumerable.Repeat(marker, 32).ToArray());
    }

    private sealed class RecordingAccountRepository : IAccountRepository
    {
        public AccountRegistrationRequest? RegistrationRequest { get; private set; }

        public AccountRegistrationResult RegistrationResult { get; init; } =
            new(AccountRegistrationResultCode.Success, 42);

        public AccountRegistrationResendRequest? ResendRequest { get; private set; }

        public AccountRegistrationResendResult ResendResult { get; init; } =
            new(AccountRegistrationResendResultCode.Issued);

        public EmailVerificationReviewResult ReviewResult { get; init; } =
            new(EmailVerificationReviewResultCode.Valid);

        public byte[]? ReviewedTokenHash { get; private set; }

        public DateTime? ReviewedAtUtc { get; private set; }

        public EmailVerificationResult ConfirmationResult { get; init; } =
            new(EmailVerificationResultCode.Success);

        public byte[]? ConfirmedTokenHash { get; private set; }

        public DateTime? ConfirmedAtUtc { get; private set; }

        public AccountRegistrationResult Register(AccountRegistrationRequest request)
        {
            RegistrationRequest = request;
            return RegistrationResult;
        }

        public EmailVerificationReviewResult ReviewRegistrationEmail(
            byte[] tokenHash,
            DateTime reviewedAtUtc)
        {
            ReviewedTokenHash = tokenHash.ToArray();
            ReviewedAtUtc = reviewedAtUtc;
            return ReviewResult;
        }

        public AccountRegistrationResendResult ResendRegistrationEmail(
            AccountRegistrationResendRequest request)
        {
            ResendRequest = request;
            return ResendResult;
        }

        public EmailTokenReplacementResult ReplaceEmailToken(
            int userId,
            EmailTokenIssuance token) => throw new NotSupportedException();

        public EmailVerificationResult ConfirmRegistrationEmail(
            byte[] tokenHash,
            DateTime confirmedAtUtc)
        {
            ConfirmedTokenHash = tokenHash.ToArray();
            ConfirmedAtUtc = confirmedAtUtc;
            return ConfirmationResult;
        }

        public EmailChangeRequestResult RequestEmailChange(
            int userId,
            EmailTokenIssuance token) => throw new NotSupportedException();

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

        public PasswordResetRequestResult RequestPasswordReset(PasswordResetRequest request) =>
            throw new NotSupportedException();

        public PasswordResetReviewResult ReviewPasswordReset(
            byte[] tokenHash,
            DateTime reviewedAtUtc) => throw new NotSupportedException();

        public PasswordResetConfirmationResult ConfirmPasswordReset(
            PasswordResetConfirmation confirmation) => throw new NotSupportedException();
    }

    private sealed class RecordingLinkBuilder : IAccountLinkBuilder
    {
        public string? RelativePath { get; private set; }

        public string? Token { get; private set; }

        public string ConfirmationUrl { get; } =
            "https://recipes.example.com/Account/VerifyEmail?token=raw-token";

        public string BuildConfirmationUrl(string relativePath, string token)
        {
            RelativePath = relativePath;
            Token = token;
            return ConfirmationUrl;
        }
    }

    private sealed class RecordingTemplateRenderer : IEmailTemplateRenderer
    {
        public EmailTemplateRenderRequest? Request { get; private set; }

        public RenderedEmailTemplate Render(EmailTemplateRenderRequest request)
        {
            Request = request;
            return new RenderedEmailTemplate(
                "Verify your email",
                $"<a href=\"{request.ConfirmationUrl}\">Verify</a>",
                $"Verify: {request.ConfirmationUrl}");
        }
    }

    private sealed class ThrowingEmailSender : IEmailSender
    {
        public int SendAttempts { get; private set; }

        public Task SendAsync(
            EmailMessage message,
            CancellationToken cancellationToken = default)
        {
            SendAttempts++;
            throw new EmailDeliveryException(
                EmailDeliveryFailureCode.ProviderFailure);
        }
    }

    private sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => utcNow;
    }
}
