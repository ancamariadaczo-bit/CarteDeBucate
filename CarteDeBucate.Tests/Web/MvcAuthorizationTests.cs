using CarteDeBucate.Web.Controllers;
using Microsoft.AspNetCore.Authorization;

public class MvcAuthorizationTests
{
    [Fact]
    public void RecipesController_ShouldRequireAuthorization()
    {
        AssertControllerRequiresAuthorization(typeof(RecipesController));
    }

    [Fact]
    public void RecipeBackupsController_ShouldRequireAuthorization()
    {
        AssertControllerRequiresAuthorization(typeof(RecipeBackupsController));
    }

    [Fact]
    public void SettingsController_ShouldRequireAuthorization()
    {
        AssertControllerRequiresAuthorization(typeof(SettingsController));
    }

    [Theory]
    [InlineData(nameof(AccountController.ForgotPassword))]
    [InlineData(nameof(AccountController.ForgotPasswordSent))]
    [InlineData(nameof(AccountController.ResetPassword))]
    [InlineData(nameof(AccountController.PasswordResetDone))]
    [InlineData(nameof(AccountController.PasswordResetExpired))]
    [InlineData(nameof(AccountController.PasswordResetInvalid))]
    public void PasswordResetActions_ShouldBeReachableWithoutSigningIn(string actionName)
    {
        System.Reflection.MethodInfo[] actions = typeof(AccountController)
            .GetMethods()
            .Where(method => method.Name == actionName)
            .ToArray();

        Assert.NotEmpty(actions);
        Assert.Empty(typeof(AccountController).GetCustomAttributes(typeof(AuthorizeAttribute), inherit: false));
        Assert.All(actions, action =>
        {
            Assert.Single(action.GetCustomAttributes(typeof(AllowAnonymousAttribute), inherit: false));
            Assert.Empty(action.GetCustomAttributes(typeof(AuthorizeAttribute), inherit: false));
        });
    }

    private static void AssertControllerRequiresAuthorization(Type controllerType)
    {
        AuthorizeAttribute? authorizeAttribute = controllerType
            .GetCustomAttributes(typeof(AuthorizeAttribute), inherit: false)
            .Cast<AuthorizeAttribute>()
            .SingleOrDefault();

        Assert.NotNull(authorizeAttribute);
    }
}
