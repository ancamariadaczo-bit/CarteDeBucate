using System.ComponentModel.DataAnnotations;

namespace CarteDeBucate.Web.Models;

public sealed class ResetPasswordViewModel
{
    [Required]
    public string Token { get; set; } = string.Empty;

    [Required(
        ErrorMessageResourceType = typeof(Resources.ValidationMessages),
        ErrorMessageResourceName = nameof(Resources.ValidationMessages.PasswordRequired))]
    [MinLength(PasswordPolicy.MinimumLength,
        ErrorMessageResourceType = typeof(Resources.ValidationMessages),
        ErrorMessageResourceName = nameof(Resources.ValidationMessages.RegistrationPasswordLength))]
    [DataType(DataType.Password)]
    public string Password { get; set; } = string.Empty;

    [Required(
        ErrorMessageResourceType = typeof(Resources.ValidationMessages),
        ErrorMessageResourceName = nameof(Resources.ValidationMessages.ConfirmPasswordRequired))]
    [DataType(DataType.Password)]
    [Compare(nameof(Password),
        ErrorMessageResourceType = typeof(Resources.ValidationMessages),
        ErrorMessageResourceName = nameof(Resources.ValidationMessages.PasswordMismatch))]
    public string ConfirmPassword { get; set; } = string.Empty;
}
