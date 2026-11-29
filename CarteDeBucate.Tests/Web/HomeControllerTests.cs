using System.Security.Claims;
using CarteDeBucate.Web.Controllers;
using CarteDeBucate.Web.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;

public class HomeControllerTests
{
    [Fact]
    public void Index_WhenSignedIn_ShouldRedirectToRecipes()
    {
        HomeController controller = CreateController(new ClaimsPrincipal(
            new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "7")], "Test")));

        IActionResult result = controller.Index();

        RedirectToActionResult redirect = Assert.IsType<RedirectToActionResult>(result);
        Assert.Equal("Index", redirect.ActionName);
        Assert.Equal("Recipes", redirect.ControllerName);
    }

    [Fact]
    public void Index_WhenAnonymous_ShouldShowTheLandingPage()
    {
        HomeController controller = CreateController(new ClaimsPrincipal(new ClaimsIdentity()));

        IActionResult result = controller.Index();

        Assert.IsType<ViewResult>(result);
    }

    [Fact]
    public void Error_ShouldShowTheRequestTraceIdentifier()
    {
        HomeController controller = CreateController(new ClaimsPrincipal(new ClaimsIdentity()));
        controller.HttpContext.TraceIdentifier = "trace-42";

        IActionResult result = controller.Error();

        ViewResult viewResult = Assert.IsType<ViewResult>(result);
        ErrorViewModel model = Assert.IsType<ErrorViewModel>(viewResult.Model);
        Assert.Equal("trace-42", model.RequestId);
    }

    private static HomeController CreateController(ClaimsPrincipal user)
    {
        return new HomeController(NullLogger<HomeController>.Instance)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = user }
            }
        };
    }
}
