using System.Net;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

public class FallbackAuthorizationTests
    : IClassFixture<AuthenticationApiWebApplicationFactory>
{
    private readonly AuthenticationApiWebApplicationFactory _factory;

    public FallbackAuthorizationTests(AuthenticationApiWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Theory]
    [InlineData("/authorization-probe", HttpStatusCode.Redirect)]
    [InlineData("/api/authorization-probe", HttpStatusCode.Unauthorized)]
    public async Task EndpointWithoutAuthorizationAttribute_WhenSignedOut_ShouldRequireSignIn(
        string path,
        HttpStatusCode expectedStatus)
    {
        using AuthenticationApiWebApplicationFactory app = new();
        using WebApplicationFactory<Program> factory = app.WithWebHostBuilder(builder =>
            builder.ConfigureTestServices(services =>
                services.AddControllers()
                    .AddApplicationPart(typeof(AuthorizationProbeController).Assembly)));
        using HttpClient client = CreateClient(factory);

        using HttpResponseMessage response = await client.GetAsync(path);

        Assert.Equal(expectedStatus, response.StatusCode);
        if (expectedStatus == HttpStatusCode.Redirect)
        {
            Assert.Equal("/Account/Login", response.Headers.Location?.AbsolutePath);
        }
    }

    [Theory]
    [InlineData("/")]
    [InlineData("/Home/Privacy")]
    [InlineData("/Home/Error")]
    [InlineData("/Account/AccessDenied")]
    [InlineData("/Account/Login")]
    [InlineData("/Account/Register")]
    [InlineData("/Account/ForgotPassword")]
    [InlineData("/css/site.css")]
    [InlineData("/css/public.css")]
    [InlineData("/js/public-auth.js")]
    public async Task PublicEndpoint_WhenSignedOut_ShouldBeAccessible(string path)
    {
        using HttpClient client = CreateClient(_factory);

        using HttpResponseMessage response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Theory]
    [InlineData("/Account/VerifyEmail", "/Account/EmailVerificationInvalid")]
    [InlineData("/Account/ResetPassword", "/Account/PasswordResetInvalid")]
    public async Task PublicAccountLink_WithoutToken_ShouldRedirectToTheInvalidLinkPage(
        string path,
        string invalidLinkPath)
    {
        using HttpClient client = CreateClient(_factory);

        using HttpResponseMessage response = await client.GetAsync(path);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(invalidLinkPath, response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Logout_WhenSignedOut_ShouldRedirectToSignIn()
    {
        using HttpClient client = CreateClient(_factory);

        using HttpResponseMessage response = await client.PostAsync("/Account/Logout", content: null);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/Account/Login", response.Headers.Location?.AbsolutePath);
    }

    [Fact]
    public async Task MissingEndpoint_WhenSignedOut_ShouldReturnNotFound()
    {
        using HttpClient client = CreateClient(_factory);

        using HttpResponseMessage response = await client.GetAsync("/missing-endpoint");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    private static HttpClient CreateClient(WebApplicationFactory<Program> factory)
    {
        return factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });
    }
}

public class AuthorizationProbeController : Controller
{
    [HttpGet("/authorization-probe")]
    public IActionResult Get() => Ok();
}

[ApiController]
public class ApiAuthorizationProbeController : ControllerBase
{
    [HttpGet("/api/authorization-probe")]
    public IActionResult Get() => Ok(new { });
}
