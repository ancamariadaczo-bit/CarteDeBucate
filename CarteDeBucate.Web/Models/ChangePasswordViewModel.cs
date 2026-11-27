using System.ComponentModel.DataAnnotations;

namespace CarteDeBucate.Web.Models;

public sealed class ChangePasswordViewModel
{
    [Required(
        ErrorMessageResourceType = typeof(Resources.ValidationMessages),
        ErrorMessageResourceName = nameof(Resources.ValidationMessages.ChangePasswordCurrentPasswordRequired))]
    [DataType(DataType.Password)]
    public string CurrentPassword { get; set; } = string.Empty;

    [Required(
        ErrorMessageResourceType = typeof(Resources.ValidationMessages),
        ErrorMessageResourceName = nameof(Resources.ValidationMessages.ChangePasswordNewPasswordRequired))]
    [MinLength(
        PasswordPolicy.MinimumLength,
        ErrorMessageResourceType = typeof(Resources.ValidationMessages),
        ErrorMessageResourceName = nameof(Resources.ValidationMessages.ChangePasswordNewPasswordLength))]
    [DataType(DataType.Password)]
    public string NewPassword { get; set; } = string.Empty;

    [Required(
        ErrorMessageResourceType = typeof(Resources.ValidationMessages),
        ErrorMessageResourceName = nameof(Resources.ValidationMessages.ChangePasswordConfirmationRequired))]
    [DataType(DataType.Password)]
    [Compare(
        nameof(NewPassword),
        ErrorMessageResourceType = typeof(Resources.ValidationMessages),
        ErrorMessageResourceName = nameof(Resources.ValidationMessages.ChangePasswordConfirmationMismatch))]
    public string ConfirmNewPassword { get; set; } = string.Empty;
}
