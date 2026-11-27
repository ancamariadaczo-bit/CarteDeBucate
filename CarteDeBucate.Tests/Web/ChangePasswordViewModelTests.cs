using System.ComponentModel.DataAnnotations;
using CarteDeBucate.Web.Models;
using CarteDeBucate.Web.Resources;

public sealed class ChangePasswordViewModelTests
{
    [Fact]
    public void CurrentPassword_WhenEmpty_ShouldReturnRequiredValidationError()
    {
        ChangePasswordViewModel model = CreateValidModel();
        model.CurrentPassword = string.Empty;

        Assert.Contains(
            Validate(model),
            result => HasError(
                result,
                nameof(ChangePasswordViewModel.CurrentPassword),
                ValidationMessages.ChangePasswordCurrentPasswordRequired));
    }

    [Fact]
    public void NewPassword_WhenEmpty_ShouldReturnRequiredValidationError()
    {
        ChangePasswordViewModel model = CreateValidModel();
        model.NewPassword = string.Empty;

        Assert.Contains(
            Validate(model),
            result => HasError(
                result,
                nameof(ChangePasswordViewModel.NewPassword),
                ValidationMessages.ChangePasswordNewPasswordRequired));
    }

    [Fact]
    public void NewPassword_WhenShorterThanThePolicy_ShouldReturnLengthValidationError()
    {
        ChangePasswordViewModel model = CreateValidModel();
        model.NewPassword = new string('a', PasswordPolicy.MinimumLength - 1);
        model.ConfirmNewPassword = model.NewPassword;

        Assert.Contains(
            Validate(model),
            result => HasError(
                result,
                nameof(ChangePasswordViewModel.NewPassword),
                ValidationMessages.ChangePasswordNewPasswordLength));
    }

    [Fact]
    public void Confirmation_WhenEmpty_ShouldReturnRequiredValidationError()
    {
        ChangePasswordViewModel model = CreateValidModel();
        model.ConfirmNewPassword = string.Empty;

        Assert.Contains(
            Validate(model),
            result => HasError(
                result,
                nameof(ChangePasswordViewModel.ConfirmNewPassword),
                ValidationMessages.ChangePasswordConfirmationRequired));
    }

    [Fact]
    public void Confirmation_WhenDifferent_ShouldReturnCompareValidationError()
    {
        ChangePasswordViewModel model = CreateValidModel();
        model.ConfirmNewPassword = "different-password";

        Assert.Contains(
            Validate(model),
            result => HasError(
                result,
                nameof(ChangePasswordViewModel.ConfirmNewPassword),
                ValidationMessages.ChangePasswordConfirmationMismatch));
    }

    [Fact]
    public void ValidModel_ShouldPassValidation()
    {
        Assert.Empty(Validate(CreateValidModel()));
    }

    private static ChangePasswordViewModel CreateValidModel()
    {
        return new ChangePasswordViewModel
        {
            CurrentPassword = "current-password",
            NewPassword = "replacement-password",
            ConfirmNewPassword = "replacement-password"
        };
    }

    private static List<ValidationResult> Validate(ChangePasswordViewModel model)
    {
        ValidationContext context = new(model);
        List<ValidationResult> results = [];

        Validator.TryValidateObject(
            model,
            context,
            results,
            validateAllProperties: true);

        return results;
    }

    private static bool HasError(
        ValidationResult result,
        string memberName,
        string errorMessage)
    {
        return result.ErrorMessage == errorMessage &&
            result.MemberNames.Contains(memberName);
    }
}
