using System.Security.Claims;
using CarteDeBucate.Web.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.RateLimiting;
using CarteDeBucate.Web.Resources;
using System.Globalization;

namespace CarteDeBucate.Web.Controllers;

public class AccountController : Controller
{
    private readonly IAuthenticationService _authenticationService;
    private readonly IAccountRegistrationService _accountRegistrationService;
    private readonly IAccountPasswordResetService _accountPasswordResetService;
    private readonly IGlobalSessionInvalidationService _globalSessionInvalidationService;
    private readonly ILogger<AccountController> _logger;

    public AccountController(
        IAuthenticationService authenticationService,
        IAccountRegistrationService accountRegistrationService,
        IAccountPasswordResetService accountPasswordResetService,
        IGlobalSessionInvalidationService globalSessionInvalidationService,
        ILogger<AccountController> logger)
    {
        _authenticationService = authenticationService;
        _accountRegistrationService = accountRegistrationService;
        _accountPasswordResetService = accountPasswordResetService;
        _globalSessionInvalidationService = globalSessionInvalidationService;
        _logger = logger;
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult Login(string? returnUrl = null)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectAfterAuthentication(returnUrl);
        }

        return View(new LoginViewModel
        {
            ReturnUrl = returnUrl
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(AuthenticationRateLimitPolicies.Login)]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        AuthenticationResult result =
            _authenticationService.Login(model.Email, model.Password);

        if (!result.IsSuccess || result.User == null)
        {
            _logger.LogWarning("User login failed");

            ModelState.AddModelError("", SharedMessages.AuthInvalidCredentials);

            return View(model);
        }

        await SignInUser(result.User);

        _logger.LogInformation(
            "User login succeeded. User identifier: {UserId}",
            result.User.Id);

        return RedirectAfterAuthentication(model.ReturnUrl);
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult Register()
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToAction(nameof(RecipesController.Index), "Recipes");
        }

        return View(new RegisterViewModel());
    }

    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(AuthenticationRateLimitPolicies.Registration)]
    public async Task<IActionResult> Register(RegisterViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        AccountRegistrationServiceResult result =
            await _accountRegistrationService.RegisterAsync(
                new AccountRegistrationInput(
                    model.Email,
                    model.Password,
                    model.ConfirmPassword,
                    CultureInfo.CurrentUICulture.Name),
                HttpContext.RequestAborted);

        if (result.Code is AccountRegistrationServiceResultCode.Success
            or AccountRegistrationServiceResultCode.DuplicateEmail
            or AccountRegistrationServiceResultCode.DeliveryFailed)
        {
            if (result.Code == AccountRegistrationServiceResultCode.DeliveryFailed)
            {
                _logger.LogWarning(
                    "Registration was persisted, but verification email delivery failed");
            }
            else
            {
                _logger.LogInformation("Registration request completed");
            }

            return RedirectToAction(nameof(CheckEmail));
        }

        AddRegistrationValidationError(result.Code);
        return View(model);
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult CheckEmail()
    {
        return View();
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult ResendVerification()
    {
        return View(new ResendVerificationViewModel());
    }

    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(AuthenticationRateLimitPolicies.ResendVerification)]
    public async Task<IActionResult> ResendVerification(
        ResendVerificationViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        await _accountRegistrationService.ResendVerificationAsync(
            new AccountRegistrationResendInput(
                model.Email,
                CultureInfo.CurrentUICulture.Name),
            HttpContext.RequestAborted);

        _logger.LogInformation("Verification resend request completed");

        return RedirectToAction(nameof(ResendVerificationSent));
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult ResendVerificationSent()
    {
        return View();
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult VerifyEmail(string? token)
    {
        Response.Headers["Referrer-Policy"] = "no-referrer";

        AccountEmailVerificationReviewResult result =
            _accountRegistrationService.ReviewEmailVerification(token);

        return result.Code switch
        {
            AccountEmailVerificationReviewResultCode.Valid =>
                View(new VerifyEmailViewModel { Token = token! }),
            AccountEmailVerificationReviewResultCode.ExpiredToken =>
                RedirectToAction(nameof(EmailVerificationExpired)),
            AccountEmailVerificationReviewResultCode.InvalidToken =>
                RedirectToAction(nameof(EmailVerificationInvalid)),
            _ => throw new InvalidOperationException(
                $"Unexpected email verification review result: {result.Code}.")
        };
    }

    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(AuthenticationRateLimitPolicies.EmailVerification)]
    public IActionResult VerifyEmail(VerifyEmailViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return RedirectToAction(nameof(EmailVerificationInvalid));
        }

        AccountEmailVerificationResult result =
            _accountRegistrationService.ConfirmEmailVerification(model.Token);

        return result.Code switch
        {
            AccountEmailVerificationResultCode.Success =>
                RedirectToAction(nameof(EmailVerified)),
            AccountEmailVerificationResultCode.ExpiredToken =>
                RedirectToAction(nameof(EmailVerificationExpired)),
            AccountEmailVerificationResultCode.InvalidToken =>
                RedirectToAction(nameof(EmailVerificationInvalid)),
            _ => throw new InvalidOperationException(
                $"Unexpected email verification result: {result.Code}.")
        };
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult EmailVerified()
    {
        return View();
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult EmailVerificationInvalid()
    {
        return View();
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult EmailVerificationExpired()
    {
        return View();
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult EmailChanged()
    {
        return View();
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult ForgotPassword()
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return RedirectToAction(nameof(RecipesController.Index), "Recipes");
        }

        return View(new ForgotPasswordViewModel());
    }

    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(AuthenticationRateLimitPolicies.PasswordResetRequest)]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return View(model);
        }

        AccountPasswordResetRequestResult result = await _accountPasswordResetService.RequestAsync(
            new AccountPasswordResetRequestInput(model.Email, CultureInfo.CurrentUICulture.Name),
            HttpContext.RequestAborted);

        if (result.Code == AccountPasswordResetRequestResultCode.DeliveryFailed)
        {
            _logger.LogWarning("Password reset link was issued, but email delivery failed");
        }
        else
        {
            _logger.LogInformation("Password reset request completed");
        }

        // Every outcome looks the same, so the page never reveals whether an account exists.
        return RedirectToAction(nameof(ForgotPasswordSent));
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult ForgotPasswordSent()
    {
        return View();
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult ResetPassword(string? token)
    {
        SetResetPasswordPageHeaders();

        AccountPasswordResetReviewResult result = _accountPasswordResetService.Review(token);

        return result.Code switch
        {
            AccountPasswordResetReviewResultCode.Valid =>
                View(new ResetPasswordViewModel { Token = token! }),
            AccountPasswordResetReviewResultCode.ExpiredToken =>
                RedirectToAction(nameof(PasswordResetExpired)),
            AccountPasswordResetReviewResultCode.InvalidToken =>
                RedirectToAction(nameof(PasswordResetInvalid)),
            _ => throw new InvalidOperationException(
                $"Unexpected password reset review result: {result.Code}.")
        };
    }

    [AllowAnonymous]
    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(AuthenticationRateLimitPolicies.PasswordResetConfirmation)]
    public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model)
    {
        if (string.IsNullOrWhiteSpace(model.Token))
        {
            return RedirectToAction(nameof(PasswordResetInvalid));
        }

        if (!ModelState.IsValid)
        {
            SetResetPasswordPageHeaders();
            return View(model);
        }

        AccountPasswordResetConfirmationResult result = await _accountPasswordResetService.ConfirmAsync(
            new AccountPasswordResetConfirmationInput(
                model.Token,
                model.Password,
                model.ConfirmPassword),
            HttpContext.RequestAborted);

        switch (result.Code)
        {
            case AccountPasswordResetConfirmationResultCode.Success:
                _logger.LogInformation("Password reset completed");
                return RedirectToAction(nameof(PasswordResetDone));
            case AccountPasswordResetConfirmationResultCode.ExpiredToken:
                return RedirectToAction(nameof(PasswordResetExpired));
            case AccountPasswordResetConfirmationResultCode.InvalidToken:
                return RedirectToAction(nameof(PasswordResetInvalid));
            default:
                AddResetPasswordValidationError(result.Code);
                SetResetPasswordPageHeaders();
                return View(model);
        }
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult PasswordResetDone()
    {
        return View();
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult PasswordResetExpired()
    {
        return View();
    }

    [AllowAnonymous]
    [HttpGet]
    public IActionResult PasswordResetInvalid()
    {
        return View();
    }

    // The page URL carries the reset token, so it must not leak through referrers, caches or search engines.
    private void SetResetPasswordPageHeaders()
    {
        Response.Headers["Referrer-Policy"] = "no-referrer";
        Response.Headers.CacheControl = "no-cache, no-store";
        Response.Headers.Pragma = "no-cache";
        Response.Headers["X-Robots-Tag"] = "noindex, nofollow";
    }

    private void AddResetPasswordValidationError(
        AccountPasswordResetConfirmationResultCode resultCode)
    {
        (string field, string message) = resultCode switch
        {
            AccountPasswordResetConfirmationResultCode.PasswordRequired =>
                (nameof(ResetPasswordViewModel.Password), ValidationMessages.PasswordRequired),
            AccountPasswordResetConfirmationResultCode.PasswordTooShort =>
                (nameof(ResetPasswordViewModel.Password),
                    ValidationMessages.RegistrationPasswordLength),
            AccountPasswordResetConfirmationResultCode.PasswordConfirmationRequired =>
                (nameof(ResetPasswordViewModel.ConfirmPassword),
                    ValidationMessages.ConfirmPasswordRequired),
            AccountPasswordResetConfirmationResultCode.PasswordConfirmationMismatch =>
                (nameof(ResetPasswordViewModel.ConfirmPassword),
                    ValidationMessages.PasswordMismatch),
            _ => throw new InvalidOperationException(
                $"Unexpected password reset result: {resultCode}.")
        };

        ModelState.AddModelError(field, message);
    }

    private void AddRegistrationValidationError(
        AccountRegistrationServiceResultCode resultCode)
    {
        (string field, string message) = resultCode switch
        {
            AccountRegistrationServiceResultCode.InvalidEmail =>
                (nameof(RegisterViewModel.Email), ValidationMessages.EmailInvalid),
            AccountRegistrationServiceResultCode.PasswordRequired =>
                (nameof(RegisterViewModel.Password), ValidationMessages.PasswordRequired),
            AccountRegistrationServiceResultCode.PasswordTooShort =>
                (nameof(RegisterViewModel.Password),
                    ValidationMessages.RegistrationPasswordLength),
            AccountRegistrationServiceResultCode.PasswordConfirmationRequired =>
                (nameof(RegisterViewModel.ConfirmPassword),
                    ValidationMessages.ConfirmPasswordRequired),
            AccountRegistrationServiceResultCode.PasswordConfirmationMismatch =>
                (nameof(RegisterViewModel.ConfirmPassword),
                    ValidationMessages.PasswordMismatch),
            _ => throw new InvalidOperationException(
                $"Unexpected registration result: {resultCode}.")
        };

        ModelState.AddModelError(field, message);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        string? userId = User.FindFirstValue(ClaimTypes.NameIdentifier);

        _authenticationService.Logout();
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

        _logger.LogInformation(
            "User logout succeeded. User identifier: {UserId}",
            userId);

        return RedirectToAction(nameof(Login));
    }

    [Authorize]
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SignOutFromAllDevices()
    {
        Claim[] userIdClaims = User.FindAll(ClaimTypes.NameIdentifier).ToArray();

        if (userIdClaims.Length != 1
            || !int.TryParse(
                userIdClaims[0].Value,
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out int userId)
            || userId <= 0)
        {
            return Forbid();
        }

        if (!_globalSessionInvalidationService.InvalidateAllSessions(userId))
        {
            TempData["ErrorMessage"] = SharedMessages.AuthSessionInvalidationFailed;

            _logger.LogWarning(
                "Global session invalidation failed. User identifier: {UserId}",
                userId);

            return RedirectToAction(nameof(SettingsController.Index), "Settings");
        }

        _authenticationService.Logout();
        await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

        _logger.LogInformation(
            "Global session invalidation succeeded. User identifier: {UserId}",
            userId);

        return RedirectToAction(nameof(Login));
    }

    public IActionResult AccessDenied()
    {
        _logger.LogWarning(
            "Access denied for user {UserId}",
            User.FindFirstValue(ClaimTypes.NameIdentifier));

        return View();
    }

    private async Task SignInUser(User user)
    {
        List<Claim> claims =
        [
            new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new Claim(ClaimTypes.Name, user.Email),
            new Claim(ClaimTypes.Email, user.Email),
            new Claim(AuthenticationClaimTypes.AccountUuid, user.AccountUuid.ToString("D")),
            new Claim(
                AuthenticationClaimTypes.SecurityVersion,
                user.SecurityVersion.ToString(CultureInfo.InvariantCulture))
        ];
        ClaimsIdentity identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        ClaimsPrincipal principal = new ClaimsPrincipal(identity);

        await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, principal);
    }

    private IActionResult RedirectAfterAuthentication(string? returnUrl)
    {
        if (!string.IsNullOrWhiteSpace(returnUrl) && Url?.IsLocalUrl(returnUrl) == true)
        {
            return LocalRedirect(returnUrl);
        }

        return RedirectToAction(nameof(RecipesController.Index), "Recipes");
    }
}
