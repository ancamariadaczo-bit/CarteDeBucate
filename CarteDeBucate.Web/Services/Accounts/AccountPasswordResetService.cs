public sealed class AccountPasswordResetService : IAccountPasswordResetService
{
    private const string ResetPath = "/Account/ResetPassword";
    private static readonly TimeSpan TokenLifetime = TimeSpan.FromHours(1);

    private readonly IAccountRepository _accountRepository;
    private readonly PasswordHasher _passwordHasher;
    private readonly IAccountLinkBuilder _linkBuilder;
    private readonly IEmailTemplateRenderer _templateRenderer;
    private readonly IEmailSender _emailSender;
    private readonly TimeProvider _timeProvider;
    private readonly ILogger<AccountPasswordResetService> _logger;

    public AccountPasswordResetService(
        IAccountRepository accountRepository,
        PasswordHasher passwordHasher,
        IAccountLinkBuilder linkBuilder,
        IEmailTemplateRenderer templateRenderer,
        IEmailSender emailSender,
        TimeProvider timeProvider,
        ILogger<AccountPasswordResetService> logger)
    {
        ArgumentNullException.ThrowIfNull(accountRepository);
        ArgumentNullException.ThrowIfNull(passwordHasher);
        ArgumentNullException.ThrowIfNull(linkBuilder);
        ArgumentNullException.ThrowIfNull(templateRenderer);
        ArgumentNullException.ThrowIfNull(emailSender);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);

        _accountRepository = accountRepository;
        _passwordHasher = passwordHasher;
        _linkBuilder = linkBuilder;
        _templateRenderer = templateRenderer;
        _emailSender = emailSender;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    public async Task<AccountPasswordResetRequestResult> RequestAsync(
        AccountPasswordResetRequestInput input,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        cancellationToken.ThrowIfCancellationRequested();

        if (!AccountEmailAddress.TryNormalizeValid(input.Email, out string normalizedEmail))
        {
            return new AccountPasswordResetRequestResult(
                AccountPasswordResetRequestResultCode.InvalidEmail);
        }

        string culture = ApplicationLocalization.GetSupportedCultureOrFallback(input.Culture).Name;
        DateTime issuedAtUtc = _timeProvider.GetUtcNow().UtcDateTime;
        (string rawToken, byte[] tokenHash) = AccountTokenCodec.CreateToken();
        EmailTokenIssuance token = new(
            EmailTokenPurpose.PasswordReset,
            tokenHash,
            normalizedEmail,
            culture,
            issuedAtUtc,
            issuedAtUtc.Add(TokenLifetime));

        PasswordResetRequestResult persistenceResult = _accountRepository.RequestPasswordReset(
            new PasswordResetRequest(normalizedEmail, token));

        if (persistenceResult.Code != PasswordResetRequestResultCode.Issued)
        {
            return new AccountPasswordResetRequestResult(
                persistenceResult.Code switch
                {
                    PasswordResetRequestResultCode.NotEligible =>
                        AccountPasswordResetRequestResultCode.NotEligible,
                    PasswordResetRequestResultCode.Cooldown =>
                        AccountPasswordResetRequestResultCode.Cooldown,
                    PasswordResetRequestResultCode.DailyLimit =>
                        AccountPasswordResetRequestResultCode.DailyLimit,
                    _ => throw new InvalidOperationException(
                        $"Unexpected password reset request result: {persistenceResult.Code}.")
                });
        }

        string resetUrl = _linkBuilder.BuildConfirmationUrl(ResetPath, rawToken);
        RenderedEmailTemplate template = _templateRenderer.Render(
            new EmailTemplateRenderRequest(EmailTemplateId.PasswordReset, culture, resetUrl));
        EmailMessage message = new(
            normalizedEmail,
            template.Subject,
            template.HtmlBody,
            template.PlainTextBody,
            $"password-reset-{Convert.ToHexString(tokenHash)}");

        try
        {
            await _emailSender.SendAsync(message, cancellationToken);
        }
        catch (EmailDeliveryException)
        {
            return new AccountPasswordResetRequestResult(
                AccountPasswordResetRequestResultCode.DeliveryFailed);
        }

        return new AccountPasswordResetRequestResult(AccountPasswordResetRequestResultCode.Sent);
    }

    public AccountPasswordResetReviewResult Review(string? token)
    {
        if (!AccountTokenCodec.TryHashToken(token, out byte[] tokenHash))
        {
            return new AccountPasswordResetReviewResult(
                AccountPasswordResetReviewResultCode.InvalidToken);
        }

        PasswordResetReviewResult result = _accountRepository.ReviewPasswordReset(
            tokenHash,
            _timeProvider.GetUtcNow().UtcDateTime);

        return new AccountPasswordResetReviewResult(result.Code switch
        {
            PasswordResetReviewResultCode.Valid => AccountPasswordResetReviewResultCode.Valid,
            PasswordResetReviewResultCode.InvalidToken =>
                AccountPasswordResetReviewResultCode.InvalidToken,
            PasswordResetReviewResultCode.ExpiredToken =>
                AccountPasswordResetReviewResultCode.ExpiredToken,
            _ => throw new InvalidOperationException(
                $"Unexpected password reset review result: {result.Code}.")
        });
    }

    public async Task<AccountPasswordResetConfirmationResult> ConfirmAsync(
        AccountPasswordResetConfirmationInput input,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        cancellationToken.ThrowIfCancellationRequested();

        AccountPasswordResetConfirmationResultCode? validationError = ValidatePassword(input);

        if (validationError is not null)
        {
            return new AccountPasswordResetConfirmationResult(validationError.Value);
        }

        if (!AccountTokenCodec.TryHashToken(input.Token, out byte[] tokenHash))
        {
            return new AccountPasswordResetConfirmationResult(
                AccountPasswordResetConfirmationResultCode.InvalidToken);
        }

        (string passwordHash, string passwordSalt) = _passwordHasher.HashPassword(input.Password!);
        PasswordResetConfirmationResult result = _accountRepository.ConfirmPasswordReset(
            new PasswordResetConfirmation(
                tokenHash,
                passwordHash,
                passwordSalt,
                _timeProvider.GetUtcNow().UtcDateTime));

        switch (result.Code)
        {
            case PasswordResetConfirmationResultCode.InvalidToken:
                return new AccountPasswordResetConfirmationResult(
                    AccountPasswordResetConfirmationResultCode.InvalidToken);
            case PasswordResetConfirmationResultCode.ExpiredToken:
                return new AccountPasswordResetConfirmationResult(
                    AccountPasswordResetConfirmationResultCode.ExpiredToken);
            case PasswordResetConfirmationResultCode.Success:
                await SendPasswordChangedNotificationAsync(result, tokenHash);
                return new AccountPasswordResetConfirmationResult(
                    AccountPasswordResetConfirmationResultCode.Success);
            default:
                throw new InvalidOperationException(
                    $"Unexpected password reset confirmation result: {result.Code}.");
        }
    }

    private static AccountPasswordResetConfirmationResultCode? ValidatePassword(
        AccountPasswordResetConfirmationInput input)
    {
        if (string.IsNullOrWhiteSpace(input.Password))
        {
            return AccountPasswordResetConfirmationResultCode.PasswordRequired;
        }

        if (!PasswordPolicy.MeetsRequirements(input.Password))
        {
            return AccountPasswordResetConfirmationResultCode.PasswordTooShort;
        }

        if (string.IsNullOrWhiteSpace(input.PasswordConfirmation))
        {
            return AccountPasswordResetConfirmationResultCode.PasswordConfirmationRequired;
        }

        if (!string.Equals(input.Password, input.PasswordConfirmation, StringComparison.Ordinal))
        {
            return AccountPasswordResetConfirmationResultCode.PasswordConfirmationMismatch;
        }

        return null;
    }

    // The password is already saved, so a failed notification must not undo the reset.
    private async Task SendPasswordChangedNotificationAsync(
        PasswordResetConfirmationResult result,
        byte[] tokenHash)
    {
        try
        {
            RenderedEmailTemplate notification = _templateRenderer.Render(
                new EmailTemplateRenderRequest(
                    EmailTemplateId.PasswordChangedNotification,
                    result.Culture));
            await _emailSender.SendAsync(
                new EmailMessage(
                    result.Email!,
                    notification.Subject,
                    notification.HtmlBody,
                    notification.PlainTextBody,
                    $"password-reset-done-{Convert.ToHexString(tokenHash)}"),
                CancellationToken.None);
        }
        catch (EmailDeliveryException)
        {
            _logger.LogWarning("Password-changed notification delivery failed after a password reset");
        }
    }
}
