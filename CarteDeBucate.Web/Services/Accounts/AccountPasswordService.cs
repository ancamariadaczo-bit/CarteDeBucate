using System.Security.Cryptography;

public sealed class AccountPasswordService : IAccountPasswordService
{
    private readonly IUserRepository _userRepository;
    private readonly PasswordHasher _passwordHasher;
    private readonly IEmailTemplateRenderer _templateRenderer;
    private readonly IEmailSender _emailSender;
    private readonly ILogger<AccountPasswordService> _logger;

    public AccountPasswordService(
        IUserRepository userRepository,
        PasswordHasher passwordHasher,
        IEmailTemplateRenderer templateRenderer,
        IEmailSender emailSender,
        ILogger<AccountPasswordService> logger)
    {
        ArgumentNullException.ThrowIfNull(userRepository);
        ArgumentNullException.ThrowIfNull(passwordHasher);
        ArgumentNullException.ThrowIfNull(templateRenderer);
        ArgumentNullException.ThrowIfNull(emailSender);
        ArgumentNullException.ThrowIfNull(logger);

        _userRepository = userRepository;
        _passwordHasher = passwordHasher;
        _templateRenderer = templateRenderer;
        _emailSender = emailSender;
        _logger = logger;
    }

    public async Task<AccountPasswordChangeResult> ChangePasswordAsync(
        AccountPasswordChangeInput input,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        cancellationToken.ThrowIfCancellationRequested();

        AccountPasswordChangeResult? validationResult = Validate(input);

        if (validationResult is not null)
        {
            return validationResult;
        }

        User? user = _userRepository.GetById(input.UserId);

        if (user is null)
        {
            return new AccountPasswordChangeResult(AccountPasswordChangeResultCode.UserNotFound);
        }

        bool currentPasswordIsValid;

        try
        {
            currentPasswordIsValid = _passwordHasher.VerifyPassword(
                input.CurrentPassword!,
                user.PasswordHash,
                user.PasswordSalt);
        }
        catch (FormatException)
        {
            _logger.LogWarning(
                "Stored password credential data is malformed for user {UserId}",
                user.Id);
            return new AccountPasswordChangeResult(AccountPasswordChangeResultCode.InvalidCurrentPassword);
        }

        if (!currentPasswordIsValid)
        {
            return new AccountPasswordChangeResult(AccountPasswordChangeResultCode.InvalidCurrentPassword);
        }

        if (string.Equals(input.NewPassword, input.CurrentPassword, StringComparison.Ordinal))
        {
            return new AccountPasswordChangeResult(AccountPasswordChangeResultCode.NewPasswordMatchesCurrent);
        }

        (string passwordHash, string passwordSalt) = _passwordHasher.HashPassword(input.NewPassword!);
        long? securityVersion = _userRepository.UpdatePassword(new UserPasswordUpdate(
            user.Id,
            user.PasswordHash,
            user.PasswordSalt,
            passwordHash,
            passwordSalt));

        if (securityVersion is null)
        {
            return new AccountPasswordChangeResult(AccountPasswordChangeResultCode.ConcurrentCredentialChange);
        }

        _logger.LogInformation("Password credentials updated for user {UserId}", user.Id);

        string culture = ResolveNotificationCulture(user.PreferredCulture, input.Culture);

        try
        {
            RenderedEmailTemplate notification = _templateRenderer.Render(
                new EmailTemplateRenderRequest(
                    EmailTemplateId.PasswordChangedNotification,
                    culture));
            await _emailSender.SendAsync(
                new EmailMessage(
                    user.Email,
                    notification.Subject,
                    notification.HtmlBody,
                    notification.PlainTextBody,
                    CreateIdempotencyKey(user.Id)),
                CancellationToken.None);
        }
        catch (EmailDeliveryException)
        {
            _logger.LogWarning(
                "Password-change notification delivery failed after credentials were updated for user {UserId}",
                user.Id);
            return new AccountPasswordChangeResult(
                AccountPasswordChangeResultCode.SuccessNotificationFailed,
                securityVersion);
        }

        return new AccountPasswordChangeResult(
            AccountPasswordChangeResultCode.Success,
            securityVersion);
    }

    private static AccountPasswordChangeResult? Validate(AccountPasswordChangeInput input)
    {
        if (input.UserId <= 0)
        {
            return new AccountPasswordChangeResult(AccountPasswordChangeResultCode.UserNotFound);
        }

        if (string.IsNullOrWhiteSpace(input.CurrentPassword))
        {
            return new AccountPasswordChangeResult(AccountPasswordChangeResultCode.CurrentPasswordRequired);
        }

        if (string.IsNullOrWhiteSpace(input.NewPassword))
        {
            return new AccountPasswordChangeResult(AccountPasswordChangeResultCode.NewPasswordRequired);
        }

        if (!PasswordPolicy.MeetsRequirements(input.NewPassword))
        {
            return new AccountPasswordChangeResult(AccountPasswordChangeResultCode.NewPasswordTooShort);
        }

        if (string.IsNullOrWhiteSpace(input.NewPasswordConfirmation))
        {
            return new AccountPasswordChangeResult(AccountPasswordChangeResultCode.NewPasswordConfirmationRequired);
        }

        if (!string.Equals(input.NewPassword, input.NewPasswordConfirmation, StringComparison.Ordinal))
        {
            return new AccountPasswordChangeResult(AccountPasswordChangeResultCode.NewPasswordConfirmationMismatch);
        }

        return null;
    }

    private static string ResolveNotificationCulture(string? preferredCulture, string? requestCulture)
    {
        return ApplicationLocalization.TryNormalizeSupportedCulture(
            preferredCulture,
            out string storedCulture)
            ? storedCulture
            : ApplicationLocalization.GetSupportedCultureOrFallback(requestCulture).Name;
    }

    private static string CreateIdempotencyKey(int userId)
    {
        return $"password-change-{userId}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(16))}";
    }
}
