using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using System.Text.RegularExpressions;
using CarteDeBucate.Web.Models.Api;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

public class AuthenticationPipelineTests
    : IClassFixture<AuthenticationApiWebApplicationFactory>
{
    private readonly AuthenticationApiWebApplicationFactory _factory;

    public AuthenticationPipelineTests(
        AuthenticationApiWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public void Services_WithoutRedisConnectionString_ShouldNotRegisterRecipeCache()
    {
        using IServiceScope scope = _factory.Services.CreateScope();

        IRecipeCacheService? recipeCacheService =
            scope.ServiceProvider.GetService<IRecipeCacheService>();

        Assert.Null(recipeCacheService);
    }

    [Fact]
    public void Services_InTestingEnvironment_ShouldUseNonDeliveringEmailSender()
    {
        IEmailSender emailSender =
            _factory.Services.GetRequiredService<IEmailSender>();

        Assert.IsType<InMemoryEmailSender>(emailSender);
        Assert.IsType<EmailTemplateRenderer>(
            _factory.Services.GetRequiredService<IEmailTemplateRenderer>());
        Assert.IsType<AccountLinkBuilder>(
            _factory.Services.GetRequiredService<IAccountLinkBuilder>());
    }

    [Fact]
    public void AuthenticationCookie_ShouldUseTheEmailAuthenticationVersion()
    {
        IOptionsMonitor<CookieAuthenticationOptions> optionsMonitor =
            _factory.Services.GetRequiredService<
                IOptionsMonitor<CookieAuthenticationOptions>>();

        CookieAuthenticationOptions options = optionsMonitor.Get(
            CookieAuthenticationDefaults.AuthenticationScheme);

        Assert.Equal("CarteDeBucate.Auth.v2", options.Cookie.Name);
    }

    [Fact]
    public void Services_WithRedisConnectionString_ShouldRegisterRecipeCache()
    {
        using AuthenticationApiWebApplicationFactory factory =
            new("localhost:6379");
        using IServiceScope scope = factory.Services.CreateScope();

        IRecipeCacheService recipeCacheService =
            scope.ServiceProvider.GetRequiredService<IRecipeCacheService>();

        Assert.IsType<RedisRecipeCacheService>(recipeCacheService);
    }

    [Fact]
    public async Task CreateRecipe_WithoutToken_ShouldReturnUnauthorized()
    {
        using HttpClient client = CreateClient();

        HttpResponseMessage response = await client.PostAsJsonAsync(
            "/api/recipes",
            CreateRecipeRequest());

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task CreateRecipe_WithInvalidToken_ShouldReturnUnauthorized()
    {
        using HttpClient client = CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", "not-a-valid-jwt");

        HttpResponseMessage response = await client.PostAsJsonAsync(
            "/api/recipes",
            CreateRecipeRequest());

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task CreateRecipe_WithValidToken_ShouldReachTheCurrentUserContext()
    {
        _factory.SaveProbe.Reset();
        using HttpClient client = CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue(
                "Bearer",
                _factory.CreateToken("1", "chef@example.com"));

        HttpResponseMessage response = await client.PostAsJsonAsync(
            "/api/recipes",
            CreateRecipeRequest());

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.True(_factory.SaveProbe.IsAuthenticated);
        Assert.Equal(1, _factory.SaveProbe.UserId);
        Assert.Equal("chef@example.com", _factory.SaveProbe.Email);
    }

    [Fact]
    public async Task RecipeExists_WithoutToken_ShouldReturnUnauthorized()
    {
        using HttpClient client = CreateClient();

        HttpResponseMessage response = await client.GetAsync(
            CreateRecipeExistsRequestUri());

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task RecipeExists_WithInvalidToken_ShouldReturnUnauthorized()
    {
        using HttpClient client = CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", "not-a-valid-jwt");

        HttpResponseMessage response = await client.GetAsync(
            CreateRecipeExistsRequestUri());

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task RecipeExists_WithValidToken_ShouldReturnBooleanAndReachCurrentUserContext()
    {
        _factory.ExistsProbe.Reset();
        _factory.ExistsProbe.ResultToReturn = true;
        using HttpClient client = CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue(
                "Bearer",
                _factory.CreateToken("1", "chef@example.com"));

        HttpResponseMessage response = await client.GetAsync(
            CreateRecipeExistsRequestUri());
        RecipeExistsResponse? result =
            await response.Content.ReadFromJsonAsync<RecipeExistsResponse>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(result);
        Assert.True(result.Exists);
        Assert.Equal(1, _factory.ExistsProbe.CallCount);
        Assert.Equal(
            "https://recipes.example.test/pipeline-soup",
            _factory.ExistsProbe.SourceUrl);
        Assert.True(_factory.ExistsProbe.IsAuthenticated);
        Assert.Equal(1, _factory.ExistsProbe.UserId);
        Assert.Equal("chef@example.com", _factory.ExistsProbe.Email);
    }

    [Fact]
    public async Task GetCurrentUser_WithoutToken_ShouldReturnUnauthorized()
    {
        using HttpClient client = CreateClient();

        HttpResponseMessage response = await client.GetAsync(
            "/api/authentication/me");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task GetCurrentUser_WithValidToken_ShouldReturnTheTokenIdentity()
    {
        using HttpClient client = CreateClient();
        client.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue(
                "Bearer",
                _factory.CreateToken("1", "chef@example.com"));

        HttpResponseMessage response = await client.GetAsync(
            "/api/authentication/me");
        CurrentUserResponse? currentUser =
            await response.Content.ReadFromJsonAsync<CurrentUserResponse>();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(currentUser);
        Assert.Equal("1", currentUser.UserId);
        Assert.Equal("chef@example.com", currentUser.Email);
    }

    [Fact]
    public async Task SignOutFromAllDevices_WithoutAuthentication_ShouldChallengeAndLeaveSecurityVersionsUnchanged()
    {
        using AuthenticationApiWebApplicationFactory factory = new();
        using HttpClient client = CreateClient(factory);

        HttpResponseMessage response = await client.PostAsync(
            "/Account/SignOutFromAllDevices",
            new FormUrlEncodedContent([]));

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Uri? redirectLocation = response.Headers.Location;
        Assert.NotNull(redirectLocation);
        Assert.Equal("/Account/Login", redirectLocation.AbsolutePath);
        Assert.Equal(1L, GetSecurityVersion(factory, AuthenticationApiWebApplicationFactory.UserAId));
        Assert.Equal(1L, GetSecurityVersion(factory, AuthenticationApiWebApplicationFactory.UserBId));
    }

    [Fact]
    public async Task SignOutFromAllDevices_WithoutAntiForgeryToken_ShouldBeRejectedWithoutInvalidatingSessions()
    {
        using AuthenticationApiWebApplicationFactory factory = new();
        string userACookie = factory.CreateCookie(
            AuthenticationApiWebApplicationFactory.UserAId,
            AuthenticationApiWebApplicationFactory.UserAEmail,
            securityVersion: 1);
        using HttpClient client = CreateClient(factory);
        using HttpRequestMessage request = CreateRequestWithCookie(
            HttpMethod.Post,
            "/Account/SignOutFromAllDevices",
            userACookie);
        request.Content = new FormUrlEncodedContent([]);

        HttpResponseMessage response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal(1L, GetSecurityVersion(factory, AuthenticationApiWebApplicationFactory.UserAId));
        Assert.Equal(1L, GetSecurityVersion(factory, AuthenticationApiWebApplicationFactory.UserBId));
    }

    [Fact]
    public async Task SignOutFromAllDevices_Get_ShouldNotInvalidateSessions()
    {
        using AuthenticationApiWebApplicationFactory factory = new();
        string userACookie = factory.CreateCookie(
            AuthenticationApiWebApplicationFactory.UserAId,
            AuthenticationApiWebApplicationFactory.UserAEmail,
            securityVersion: 1);
        using HttpClient client = CreateClient(factory);
        using HttpRequestMessage request = CreateRequestWithCookie(
            HttpMethod.Get,
            "/Account/SignOutFromAllDevices",
            userACookie);

        HttpResponseMessage response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(1L, GetSecurityVersion(factory, AuthenticationApiWebApplicationFactory.UserAId));
        Assert.Equal(1L, GetSecurityVersion(factory, AuthenticationApiWebApplicationFactory.UserBId));
    }

    [Fact]
    public async Task SignOutFromAllDevices_WithSettingsAntiForgeryToken_ShouldExpireCookieAndInvalidateOnlyTheAuthenticatedUser()
    {
        using AuthenticationApiWebApplicationFactory factory = new();
        string userACookie = factory.CreateCookie(
            AuthenticationApiWebApplicationFactory.UserAId,
            AuthenticationApiWebApplicationFactory.UserAEmail,
            securityVersion: 1);
        using HttpClient client = CreateClient(factory);
        AntiForgeryForm antiForgeryForm = await GetGlobalSignOutFormAsync(
            client,
            userACookie);
        using HttpRequestMessage request = CreateRequestWithCookie(
            HttpMethod.Post,
            "/Account/SignOutFromAllDevices",
            $"{userACookie}; {antiForgeryForm.Cookie}");
        request.Content = new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>(
                "__RequestVerificationToken",
                antiForgeryForm.Token)
        ]);

        HttpResponseMessage response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Equal("/Account/Login", response.Headers.Location?.OriginalString);
        Assert.Contains(
            response.Headers.GetValues("Set-Cookie"),
            value => value.StartsWith(
                    "CarteDeBucate.Auth.v2=",
                    StringComparison.Ordinal)
                && value.Contains("expires=", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(2L, GetSecurityVersion(factory, AuthenticationApiWebApplicationFactory.UserAId));
        Assert.Equal(1L, GetSecurityVersion(factory, AuthenticationApiWebApplicationFactory.UserBId));
    }

    [Fact]
    public async Task SignOutFromAllDevices_ShouldRejectOnlyTheTargetUsersOldCredentialsAndAllowFreshAuthentication()
    {
        using AuthenticationApiWebApplicationFactory factory = new();
        string userACookie = factory.CreateCookie(
            AuthenticationApiWebApplicationFactory.UserAId,
            AuthenticationApiWebApplicationFactory.UserAEmail,
            securityVersion: 1);
        string userAToken = factory.CreateToken(
            AuthenticationApiWebApplicationFactory.UserAId.ToString(),
            AuthenticationApiWebApplicationFactory.UserAEmail,
            securityVersion: 1);
        string userBToken = factory.CreateToken(
            AuthenticationApiWebApplicationFactory.UserBId.ToString(),
            AuthenticationApiWebApplicationFactory.UserBEmail,
            securityVersion: 1);

        using HttpClient currentTokenClient = CreateClient(factory);
        currentTokenClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", userAToken);
        HttpResponseMessage currentTokenResponse = await currentTokenClient.GetAsync(
            "/api/authentication/me");

        Assert.Equal(HttpStatusCode.OK, currentTokenResponse.StatusCode);

        using HttpClient globalSignOutClient = CreateClient(factory);
        AntiForgeryForm antiForgeryForm = await GetGlobalSignOutFormAsync(
            globalSignOutClient,
            userACookie);
        using HttpRequestMessage globalSignOutRequest = CreateRequestWithCookie(
            HttpMethod.Post,
            "/Account/SignOutFromAllDevices",
            $"{userACookie}; {antiForgeryForm.Cookie}");
        globalSignOutRequest.Content = new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>(
                "__RequestVerificationToken",
                antiForgeryForm.Token)
        ]);
        HttpResponseMessage globalSignOutResponse = await globalSignOutClient.SendAsync(
            globalSignOutRequest);

        Assert.Equal(HttpStatusCode.Found, globalSignOutResponse.StatusCode);
        Assert.Equal("/Account/Login", globalSignOutResponse.Headers.Location?.OriginalString);

        HttpResponseMessage staleTokenCurrentUserResponse = await currentTokenClient.GetAsync(
            "/api/authentication/me");

        Assert.Equal(HttpStatusCode.Unauthorized, staleTokenCurrentUserResponse.StatusCode);

        using HttpClient staleCookieClient = CreateClient(factory);
        using HttpRequestMessage staleCookieRequest = CreateRequestWithCookie(
            HttpMethod.Get,
            "/Settings",
            userACookie);
        HttpResponseMessage staleCookieResponse = await staleCookieClient.SendAsync(
            staleCookieRequest);

        Assert.Equal(HttpStatusCode.Found, staleCookieResponse.StatusCode);
        Assert.NotNull(staleCookieResponse.Headers.Location);
        Assert.Equal(
            "/Account/Login",
            staleCookieResponse.Headers.Location.AbsolutePath);
        Assert.Contains(
            staleCookieResponse.Headers.GetValues("Set-Cookie"),
            value => value.StartsWith(
                "CarteDeBucate.Auth.v2=",
                StringComparison.Ordinal));

        HttpResponseMessage staleTokenProtectedApiResponse =
            await currentTokenClient.GetAsync(CreateRecipeExistsRequestUri());

        Assert.Equal(HttpStatusCode.Unauthorized, staleTokenProtectedApiResponse.StatusCode);

        using HttpClient userBClient = CreateClient(factory);
        userBClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", userBToken);
        HttpResponseMessage userBResponse = await userBClient.GetAsync(
            "/api/authentication/me");

        Assert.Equal(HttpStatusCode.OK, userBResponse.StatusCode);

        string renewedCookie = await SignInAndGetCookieAsync(factory);
        using HttpClient renewedCookieClient = CreateClient(factory);
        using HttpRequestMessage renewedCookieRequest = CreateRequestWithCookie(
            HttpMethod.Get,
            "/Settings",
            renewedCookie);
        HttpResponseMessage renewedCookieResponse = await renewedCookieClient.SendAsync(
            renewedCookieRequest);

        Assert.Equal(HttpStatusCode.OK, renewedCookieResponse.StatusCode);

        using HttpClient extensionAuthenticationClient = CreateClient(factory);
        string renewedToken = await CreateExtensionTokenAsync(
            extensionAuthenticationClient,
            renewedCookie);
        extensionAuthenticationClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue("Bearer", renewedToken);
        HttpResponseMessage renewedTokenResponse = await extensionAuthenticationClient.GetAsync(
            "/api/authentication/me");

        Assert.Equal(HttpStatusCode.OK, renewedTokenResponse.StatusCode);

        HttpResponseMessage staleTokenAfterRenewalResponse =
            await currentTokenClient.GetAsync("/api/authentication/me");
        using HttpRequestMessage staleCookieAfterRenewalRequest = CreateRequestWithCookie(
            HttpMethod.Get,
            "/Settings",
            userACookie);
        HttpResponseMessage staleCookieAfterRenewalResponse =
            await staleCookieClient.SendAsync(staleCookieAfterRenewalRequest);

        Assert.Equal(HttpStatusCode.Unauthorized, staleTokenAfterRenewalResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Found, staleCookieAfterRenewalResponse.StatusCode);
        Assert.NotNull(staleCookieAfterRenewalResponse.Headers.Location);
        Assert.Equal(
            "/Account/Login",
            staleCookieAfterRenewalResponse.Headers.Location.AbsolutePath);
    }

    [Fact]
    public async Task ChangePassword_WithSettingsAntiForgeryToken_ShouldPersistCredentialsAndNotifyOnlyTheAuthenticatedUser()
    {
        const string newPassword = "pipeline-replacement-password";
        using AuthenticationApiWebApplicationFactory factory = new();
        User userABefore = GetUser(factory, AuthenticationApiWebApplicationFactory.UserAId);
        User userBBefore = GetUser(factory, AuthenticationApiWebApplicationFactory.UserBId);
        string userACookie = factory.CreateCookie(
            AuthenticationApiWebApplicationFactory.UserAId,
            AuthenticationApiWebApplicationFactory.UserAEmail,
            securityVersion: 1);
        InMemoryEmailSender emailSender = Assert.IsType<InMemoryEmailSender>(
            factory.Services.GetRequiredService<IEmailSender>());
        using HttpClient client = CreateClient(factory);
        AntiForgeryForm antiForgeryForm = await GetPasswordChangeFormAsync(client, userACookie);
        using HttpRequestMessage request = CreateRequestWithCookie(
            HttpMethod.Post,
            "/Settings/ChangePassword",
            $"{userACookie}; {antiForgeryForm.Cookie}");
        request.Content = CreatePasswordChangeContent(
            antiForgeryForm,
            AuthenticationApiWebApplicationFactory.UserAPassword,
            newPassword);

        HttpResponseMessage response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Equal("/Settings", response.Headers.Location?.OriginalString);
        User userAAfter = GetUser(factory, AuthenticationApiWebApplicationFactory.UserAId);
        User userBAfter = GetUser(factory, AuthenticationApiWebApplicationFactory.UserBId);
        PasswordHasher hasher = new();
        Assert.NotEqual(userABefore.PasswordHash, userAAfter.PasswordHash);
        Assert.NotEqual(userABefore.PasswordSalt, userAAfter.PasswordSalt);
        Assert.False(hasher.VerifyPassword(
            AuthenticationApiWebApplicationFactory.UserAPassword,
            userAAfter.PasswordHash,
            userAAfter.PasswordSalt));
        Assert.True(hasher.VerifyPassword(
            newPassword,
            userAAfter.PasswordHash,
            userAAfter.PasswordSalt));
        Assert.Equal(userBBefore.PasswordHash, userBAfter.PasswordHash);
        Assert.Equal(userBBefore.PasswordSalt, userBAfter.PasswordSalt);
        Assert.True(hasher.VerifyPassword(
            AuthenticationApiWebApplicationFactory.UserAPassword,
            userBAfter.PasswordHash,
            userBAfter.PasswordSalt));
        Assert.Equal(1L, GetSecurityVersion(factory, AuthenticationApiWebApplicationFactory.UserAId));
        Assert.Equal(1L, GetSecurityVersion(factory, AuthenticationApiWebApplicationFactory.UserBId));

        EmailMessage notification = Assert.Single(emailSender.SentMessages);
        string notificationContent = string.Join(
            " ",
            notification.Subject,
            notification.HtmlBody,
            notification.PlainTextBody,
            notification.IdempotencyKey);
        Assert.Equal(AuthenticationApiWebApplicationFactory.UserAEmail, notification.Recipient);
        Assert.DoesNotContain(AuthenticationApiWebApplicationFactory.UserAPassword, notificationContent);
        Assert.DoesNotContain(newPassword, notificationContent);
        Assert.DoesNotContain(userAAfter.PasswordHash, notificationContent);
        Assert.DoesNotContain(userAAfter.PasswordSalt, notificationContent);

        string tempDataCookie = GetTempDataCookie(response);
        using HttpRequestMessage settingsRequest = CreateRequestWithCookie(
            HttpMethod.Get,
            "/Settings",
            $"{userACookie}; {tempDataCookie}");
        HttpResponseMessage settingsResponse = await client.SendAsync(settingsRequest);
        string settingsPage = await settingsResponse.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, settingsResponse.StatusCode);
        Assert.Contains("alert-success", settingsPage);
    }

    [Fact]
    public async Task ChangePassword_ShouldRejectThePreviousPasswordAndAllowTheNewOneToSignIn()
    {
        const string newPassword = "pipeline-replacement-password";
        using AuthenticationApiWebApplicationFactory factory = new();
        string userACookie = factory.CreateCookie(
            AuthenticationApiWebApplicationFactory.UserAId,
            AuthenticationApiWebApplicationFactory.UserAEmail,
            securityVersion: 1);
        using HttpClient passwordChangeClient = CreateClient(factory);
        AntiForgeryForm antiForgeryForm = await GetPasswordChangeFormAsync(
            passwordChangeClient,
            userACookie);
        using HttpRequestMessage passwordChangeRequest = CreateRequestWithCookie(
            HttpMethod.Post,
            "/Settings/ChangePassword",
            $"{userACookie}; {antiForgeryForm.Cookie}");
        passwordChangeRequest.Content = CreatePasswordChangeContent(
            antiForgeryForm,
            AuthenticationApiWebApplicationFactory.UserAPassword,
            newPassword);
        HttpResponseMessage passwordChangeResponse =
            await passwordChangeClient.SendAsync(passwordChangeRequest);

        Assert.Equal(HttpStatusCode.Found, passwordChangeResponse.StatusCode);

        using HttpClient oldPasswordLoginClient = CreateClient(factory);
        using HttpClient newPasswordLoginClient = CreateClient(factory);
        HttpResponseMessage oldPasswordLogin = await SubmitLoginAsync(
            factory,
            AuthenticationApiWebApplicationFactory.UserAPassword,
            oldPasswordLoginClient);
        HttpResponseMessage newPasswordLogin = await SubmitLoginAsync(
            factory,
            newPassword,
            newPasswordLoginClient);

        Assert.Equal(HttpStatusCode.OK, oldPasswordLogin.StatusCode);
        Assert.Equal(HttpStatusCode.Found, newPasswordLogin.StatusCode);
        Assert.Equal("/Recipes", newPasswordLogin.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task PasswordReset_ShouldRejectEarlierSessionsAndAllowOnlyTheNewPasswordToSignIn()
    {
        const string newPassword = "pipeline-reset-password";
        using AuthenticationApiWebApplicationFactory factory = new();
        string cookieBeforeReset = factory.CreateCookie(
            AuthenticationApiWebApplicationFactory.UserAId,
            AuthenticationApiWebApplicationFactory.UserAEmail,
            securityVersion: 1);

        using HttpClient requestClient = CreateClient(factory);
        AntiForgeryForm requestForm = await GetPostFormAsync(
            requestClient,
            "/Account/ForgotPassword",
            "/Account/ForgotPassword");
        using HttpRequestMessage resetRequest = CreateRequestWithCookie(
            HttpMethod.Post,
            "/Account/ForgotPassword",
            requestForm.Cookie);
        resetRequest.Content = new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>(
                "__RequestVerificationToken",
                requestForm.Token),
            new KeyValuePair<string, string>(
                "Email",
                AuthenticationApiWebApplicationFactory.UserAEmail)
        ]);
        HttpResponseMessage resetRequestResponse = await requestClient.SendAsync(resetRequest);

        Assert.Equal(HttpStatusCode.Found, resetRequestResponse.StatusCode);
        Assert.Equal(
            "/Account/ForgotPasswordSent",
            resetRequestResponse.Headers.Location?.OriginalString);

        string resetPath = GetPasswordResetPathFromEmail(factory);
        using HttpClient confirmClient = CreateClient(factory);
        AntiForgeryForm confirmForm = await GetPostFormAsync(
            confirmClient,
            resetPath,
            "/Account/ResetPassword");
        using HttpRequestMessage confirmRequest = CreateRequestWithCookie(
            HttpMethod.Post,
            "/Account/ResetPassword",
            confirmForm.Cookie);
        confirmRequest.Content = new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>(
                "__RequestVerificationToken",
                confirmForm.Token),
            new KeyValuePair<string, string>(
                "Token",
                resetPath[(resetPath.IndexOf('=') + 1)..]),
            new KeyValuePair<string, string>("Password", newPassword),
            new KeyValuePair<string, string>("ConfirmPassword", newPassword)
        ]);
        HttpResponseMessage confirmResponse = await confirmClient.SendAsync(confirmRequest);

        Assert.Equal(HttpStatusCode.Found, confirmResponse.StatusCode);
        Assert.Equal(
            "/Account/PasswordResetDone",
            confirmResponse.Headers.Location?.OriginalString);

        using HttpClient staleCookieClient = CreateClient(factory);
        using HttpRequestMessage staleCookieRequest = CreateRequestWithCookie(
            HttpMethod.Get,
            "/Settings",
            cookieBeforeReset);
        HttpResponseMessage staleCookieResponse = await staleCookieClient.SendAsync(
            staleCookieRequest);

        Assert.Equal(HttpStatusCode.Found, staleCookieResponse.StatusCode);
        Assert.Equal(
            "/Account/Login",
            staleCookieResponse.Headers.Location?.AbsolutePath);

        using HttpClient reusedLinkClient = CreateClient(factory);
        HttpResponseMessage reusedLinkResponse = await reusedLinkClient.GetAsync(resetPath);

        Assert.Equal(HttpStatusCode.Found, reusedLinkResponse.StatusCode);
        Assert.Equal(
            "/Account/PasswordResetInvalid",
            reusedLinkResponse.Headers.Location?.OriginalString);

        using HttpClient oldPasswordLoginClient = CreateClient(factory);
        using HttpClient newPasswordLoginClient = CreateClient(factory);
        HttpResponseMessage oldPasswordLogin = await SubmitLoginAsync(
            factory,
            AuthenticationApiWebApplicationFactory.UserAPassword,
            oldPasswordLoginClient);
        HttpResponseMessage newPasswordLogin = await SubmitLoginAsync(
            factory,
            newPassword,
            newPasswordLoginClient);

        Assert.Equal(HttpStatusCode.OK, oldPasswordLogin.StatusCode);
        Assert.Equal(HttpStatusCode.Found, newPasswordLogin.StatusCode);
        Assert.Equal("/Recipes", newPasswordLogin.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task ChangePassword_WithoutAuthenticationOrAntiForgeryToken_ShouldNotChangeCredentials()
    {
        using AuthenticationApiWebApplicationFactory factory = new();
        User userBefore = GetUser(factory, AuthenticationApiWebApplicationFactory.UserAId);
        using HttpClient client = CreateClient(factory);

        HttpResponseMessage unauthenticatedResponse = await client.PostAsync(
            "/Settings/ChangePassword",
            new FormUrlEncodedContent([]));

        Assert.Equal(HttpStatusCode.Found, unauthenticatedResponse.StatusCode);
        Assert.Equal("/Account/Login", unauthenticatedResponse.Headers.Location?.AbsolutePath);

        string userACookie = factory.CreateCookie(
            AuthenticationApiWebApplicationFactory.UserAId,
            AuthenticationApiWebApplicationFactory.UserAEmail,
            securityVersion: 1);
        using HttpRequestMessage antiForgeryRequest = CreateRequestWithCookie(
            HttpMethod.Post,
            "/Settings/ChangePassword",
            userACookie);
        antiForgeryRequest.Content = new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>(
                "ChangePassword.CurrentPassword",
                AuthenticationApiWebApplicationFactory.UserAPassword),
            new KeyValuePair<string, string>(
                "ChangePassword.NewPassword",
                "pipeline-replacement-password"),
            new KeyValuePair<string, string>(
                "ChangePassword.ConfirmNewPassword",
                "pipeline-replacement-password")
        ]);

        HttpResponseMessage antiForgeryResponse = await client.SendAsync(antiForgeryRequest);

        Assert.Equal(HttpStatusCode.BadRequest, antiForgeryResponse.StatusCode);
        User userAfter = GetUser(factory, AuthenticationApiWebApplicationFactory.UserAId);
        Assert.Equal(userBefore.PasswordHash, userAfter.PasswordHash);
        Assert.Equal(userBefore.PasswordSalt, userAfter.PasswordSalt);
    }

    [Fact]
    public async Task ChangePassword_ShouldReturnTooManyRequestsAfterTheConfiguredLimit()
    {
        const string newPassword = "pipeline-replacement-password";
        using AuthenticationApiWebApplicationFactory factory = new();
        string userACookie = factory.CreateCookie(
            AuthenticationApiWebApplicationFactory.UserAId,
            AuthenticationApiWebApplicationFactory.UserAEmail,
            securityVersion: 1);
        using HttpClient client = CreateClient(factory);
        AntiForgeryForm antiForgeryForm = await GetPasswordChangeFormAsync(client, userACookie);
        string requestCookie = $"{userACookie}; {antiForgeryForm.Cookie}";

        for (int attempt = 0;
             attempt < 5;
             attempt++)
        {
            using HttpRequestMessage request = CreateRequestWithCookie(
                HttpMethod.Post,
                "/Settings/ChangePassword",
                requestCookie);
            request.Content = CreatePasswordChangeContent(
                antiForgeryForm,
                AuthenticationApiWebApplicationFactory.UserAPassword,
                newPassword);

            HttpResponseMessage response = await client.SendAsync(request);

            Assert.NotEqual(HttpStatusCode.TooManyRequests, response.StatusCode);
        }

        using HttpRequestMessage limitedRequest = CreateRequestWithCookie(
            HttpMethod.Post,
            "/Settings/ChangePassword",
            requestCookie);
        limitedRequest.Content = CreatePasswordChangeContent(
            antiForgeryForm,
            AuthenticationApiWebApplicationFactory.UserAPassword,
            newPassword);

        HttpResponseMessage limitedResponse = await client.SendAsync(limitedRequest);

        Assert.Equal(HttpStatusCode.TooManyRequests, limitedResponse.StatusCode);
    }

    [Fact]
    public async Task ChangePassword_WhenNotificationDeliveryFails_ShouldKeepTheNewPasswordAndShowAWarning()
    {
        const string newPassword = "pipeline-replacement-password";
        using AuthenticationApiWebApplicationFactory factory = new(new ThrowingEmailSender());
        string userACookie = factory.CreateCookie(
            AuthenticationApiWebApplicationFactory.UserAId,
            AuthenticationApiWebApplicationFactory.UserAEmail,
            securityVersion: 1);
        using HttpClient client = CreateClient(factory);
        AntiForgeryForm antiForgeryForm = await GetPasswordChangeFormAsync(client, userACookie);
        using HttpRequestMessage request = CreateRequestWithCookie(
            HttpMethod.Post,
            "/Settings/ChangePassword",
            $"{userACookie}; {antiForgeryForm.Cookie}");
        request.Content = CreatePasswordChangeContent(
            antiForgeryForm,
            AuthenticationApiWebApplicationFactory.UserAPassword,
            newPassword);

        HttpResponseMessage response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Equal("/Settings", response.Headers.Location?.OriginalString);
        User changedUser = GetUser(factory, AuthenticationApiWebApplicationFactory.UserAId);
        Assert.True(new PasswordHasher().VerifyPassword(
            newPassword,
            changedUser.PasswordHash,
            changedUser.PasswordSalt));

        string tempDataCookie = GetTempDataCookie(response);
        using HttpRequestMessage settingsRequest = CreateRequestWithCookie(
            HttpMethod.Get,
            "/Settings",
            $"{userACookie}; {tempDataCookie}");
        HttpResponseMessage settingsResponse = await client.SendAsync(settingsRequest);
        string settingsPage = await settingsResponse.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, settingsResponse.StatusCode);
        Assert.Contains("alert-success", settingsPage);
        Assert.Contains("alert-warning", settingsPage);
    }

    [Fact]
    public async Task ChangePassword_WhenPersistenceFails_ShouldNotNotifyOrReportSuccess()
    {
        const string newPassword = "pipeline-replacement-password";
        using AuthenticationApiWebApplicationFactory factory = new(throwOnPasswordUpdate: true);
        User userBefore = GetUser(factory, AuthenticationApiWebApplicationFactory.UserAId);
        InMemoryEmailSender emailSender = Assert.IsType<InMemoryEmailSender>(
            factory.Services.GetRequiredService<IEmailSender>());
        string userACookie = factory.CreateCookie(
            AuthenticationApiWebApplicationFactory.UserAId,
            AuthenticationApiWebApplicationFactory.UserAEmail,
            securityVersion: 1);
        using HttpClient client = CreateClient(factory);
        AntiForgeryForm antiForgeryForm = await GetPasswordChangeFormAsync(client, userACookie);
        using HttpRequestMessage request = CreateRequestWithCookie(
            HttpMethod.Post,
            "/Settings/ChangePassword",
            $"{userACookie}; {antiForgeryForm.Cookie}");
        request.Content = CreatePasswordChangeContent(
            antiForgeryForm,
            AuthenticationApiWebApplicationFactory.UserAPassword,
            newPassword);

        HttpResponseMessage response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        Assert.Null(response.Headers.Location);
        Assert.Empty(emailSender.SentMessages);
        User userAfter = GetUser(factory, AuthenticationApiWebApplicationFactory.UserAId);
        Assert.Equal(userBefore.PasswordHash, userAfter.PasswordHash);
        Assert.Equal(userBefore.PasswordSalt, userAfter.PasswordSalt);
    }

    [Fact]
    public async Task MissingSecurityVersionCredentials_ShouldBeRejected()
    {
        using AuthenticationApiWebApplicationFactory factory = new();

        using HttpClient missingVersionTokenClient = CreateClient(factory);
        missingVersionTokenClient.DefaultRequestHeaders.Authorization =
            new AuthenticationHeaderValue(
                "Bearer",
                factory.CreateToken(
                    AuthenticationApiWebApplicationFactory.UserAId.ToString(),
                    AuthenticationApiWebApplicationFactory.UserAEmail,
                    includeSecurityVersion: false));
        HttpResponseMessage missingVersionTokenResponse =
            await missingVersionTokenClient.GetAsync("/api/authentication/me");

        Assert.Equal(HttpStatusCode.Unauthorized, missingVersionTokenResponse.StatusCode);

        using HttpClient missingVersionCookieClient = CreateClient(factory);
        missingVersionCookieClient.DefaultRequestHeaders.Add(
            "Cookie",
            factory.CreateCookie(
                AuthenticationApiWebApplicationFactory.UserAId,
                AuthenticationApiWebApplicationFactory.UserAEmail,
                securityVersion: 1,
                includeSecurityVersion: false));
        HttpResponseMessage missingVersionCookieResponse =
            await missingVersionCookieClient.GetAsync(
                "/api/authentication/extension-complete");

        Assert.Equal(HttpStatusCode.Unauthorized, missingVersionCookieResponse.StatusCode);
        Assert.Contains(
            missingVersionCookieResponse.Headers.GetValues("Set-Cookie"),
            value => value.StartsWith(
                "CarteDeBucate.Auth.v2=",
                StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Credentials_WithMissingOrDifferentAccountUuid_ShouldBeRejected(bool includeAccountUuid)
    {
        using AuthenticationApiWebApplicationFactory factory = new();
        using HttpClient tokenClient = CreateClient(factory);
        using HttpClient cookieClient = CreateClient(factory);
        User user = GetUser(factory, AuthenticationApiWebApplicationFactory.UserAId);
        Guid oldAccountUuid = Guid.NewGuid();

        tokenClient.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            factory.CreateToken(
                user.Id.ToString(),
                user.Email,
                user.SecurityVersion,
                includeAccountUuid: includeAccountUuid,
                accountUuid: oldAccountUuid));
        cookieClient.DefaultRequestHeaders.Add(
            "Cookie",
            factory.CreateCookie(
                user.Id,
                user.Email,
                user.SecurityVersion,
                includeAccountUuid: includeAccountUuid,
                accountUuid: oldAccountUuid));

        using HttpResponseMessage tokenResponse = await tokenClient.GetAsync("/api/authentication/me");
        using HttpResponseMessage cookieResponse = await cookieClient.GetAsync("/api/authentication/extension-complete");

        Assert.Equal(HttpStatusCode.Unauthorized, tokenResponse.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, cookieResponse.StatusCode);
    }

    [Fact]
    public async Task Cors_WithConfiguredExtensionOrigin_ShouldAllowTheOrigin()
    {
        using HttpClient client = CreateClient();
        using HttpRequestMessage request = CreateCorsPreflightRequest(
            AuthenticationApiWebApplicationFactory.AllowedExtensionOrigin);

        HttpResponseMessage response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.True(
            response.Headers.TryGetValues(
                "Access-Control-Allow-Origin",
                out IEnumerable<string>? allowedOrigins));
        Assert.Equal(
            AuthenticationApiWebApplicationFactory.AllowedExtensionOrigin,
            Assert.Single(allowedOrigins));
    }

    [Fact]
    public async Task Cors_WithUnknownOrigin_ShouldNotAllowTheOrigin()
    {
        using HttpClient client = CreateClient();
        using HttpRequestMessage request = CreateCorsPreflightRequest(
            "chrome-extension://unknown-extension-id");

        HttpResponseMessage response = await client.SendAsync(request);

        Assert.False(response.Headers.Contains("Access-Control-Allow-Origin"));
    }

    private HttpClient CreateClient()
    {
        return CreateClient(_factory);
    }

    private static HttpClient CreateClient(AuthenticationApiWebApplicationFactory factory)
    {
        return factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            AllowAutoRedirect = false,
            HandleCookies = false,
            BaseAddress = new Uri("https://localhost")
        });
    }

    private static HttpRequestMessage CreateRequestWithCookie(
        HttpMethod method,
        string requestUri,
        string cookie)
    {
        HttpRequestMessage request = new(method, requestUri);
        request.Headers.Add("Cookie", cookie);

        return request;
    }

    private static long GetSecurityVersion(
        AuthenticationApiWebApplicationFactory factory,
        int userId)
    {
        return GetUser(factory, userId).SecurityVersion;
    }

    private static User GetUser(
        AuthenticationApiWebApplicationFactory factory,
        int userId)
    {
        using IServiceScope scope = factory.Services.CreateScope();
        User? user = scope.ServiceProvider
            .GetRequiredService<IUserRepository>()
            .GetById(userId);

        return Assert.IsType<User>(user);
    }

    private static string GetTempDataCookie(HttpResponseMessage response)
    {
        return Assert.Single(
            response.Headers.GetValues("Set-Cookie"),
            value => value.StartsWith(
                ".AspNetCore.Mvc.CookieTempDataProvider=",
                StringComparison.Ordinal))
            .Split(';', 2)[0];
    }

    private static async Task<AntiForgeryForm> GetGlobalSignOutFormAsync(
        HttpClient client,
        string authenticationCookie)
    {
        return await GetPostFormAsync(
            client,
            "/Settings",
            "/Account/SignOutFromAllDevices",
            authenticationCookie);
    }

    private static async Task<AntiForgeryForm> GetPasswordChangeFormAsync(
        HttpClient client,
        string authenticationCookie)
    {
        return await GetPostFormAsync(
            client,
            "/Settings",
            "/Settings/ChangePassword",
            authenticationCookie);
    }

    private static string GetPasswordResetPathFromEmail(
        AuthenticationApiWebApplicationFactory factory)
    {
        InMemoryEmailSender emailSender = Assert.IsType<InMemoryEmailSender>(
            factory.Services.GetRequiredService<IEmailSender>());
        EmailMessage resetEmail = Assert.Single(
            emailSender.SentMessages,
            message => message.Recipient == AuthenticationApiWebApplicationFactory.UserAEmail);
        Match linkMatch = Regex.Match(
            resetEmail.PlainTextBody,
            "https://integration\\.example\\.test(?<path>/Account/ResetPassword\\?token=[A-Za-z0-9_-]+)");
        Assert.True(linkMatch.Success, "The password reset email did not contain a reset link.");

        return linkMatch.Groups["path"].Value;
    }

    private static async Task<string> SignInAndGetCookieAsync(
        AuthenticationApiWebApplicationFactory factory)
    {
        using HttpClient client = CreateClient(factory);
        HttpResponseMessage response = await SubmitLoginAsync(
            factory,
            AuthenticationApiWebApplicationFactory.UserAPassword,
            client);

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Equal("/Recipes", response.Headers.Location?.OriginalString);

        return Assert.Single(
            response.Headers.GetValues("Set-Cookie"),
            value => value.StartsWith(
                "CarteDeBucate.Auth.v2=",
                StringComparison.Ordinal))
            .Split(';', 2)[0];
    }

    private static async Task<HttpResponseMessage> SubmitLoginAsync(
        AuthenticationApiWebApplicationFactory factory,
        string password,
        HttpClient client)
    {
        AntiForgeryForm antiForgeryForm = await GetPostFormAsync(
            client,
            "/Account/Login",
            "/Account/Login");
        using HttpRequestMessage request = CreateRequestWithCookie(
            HttpMethod.Post,
            "/Account/Login",
            antiForgeryForm.Cookie);
        request.Content = new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>(
                "__RequestVerificationToken",
                antiForgeryForm.Token),
            new KeyValuePair<string, string>(
                "Email",
                AuthenticationApiWebApplicationFactory.UserAEmail),
            new KeyValuePair<string, string>("Password", password)
        ]);

        return await client.SendAsync(request);
    }

    private static FormUrlEncodedContent CreatePasswordChangeContent(
        AntiForgeryForm antiForgeryForm,
        string currentPassword,
        string newPassword)
    {
        return new FormUrlEncodedContent(
        [
            new KeyValuePair<string, string>(
                "__RequestVerificationToken",
                antiForgeryForm.Token),
            new KeyValuePair<string, string>(
                "ChangePassword.CurrentPassword",
                currentPassword),
            new KeyValuePair<string, string>(
                "ChangePassword.NewPassword",
                newPassword),
            new KeyValuePair<string, string>(
                "ChangePassword.ConfirmNewPassword",
                newPassword)
        ]);
    }

    private static async Task<string> CreateExtensionTokenAsync(
        HttpClient client,
        string authenticationCookie)
    {
        using HttpRequestMessage extensionCompleteRequest = CreateRequestWithCookie(
            HttpMethod.Get,
            "/api/authentication/extension-complete",
            authenticationCookie);
        HttpResponseMessage extensionCompleteResponse = await client.SendAsync(
            extensionCompleteRequest);

        Assert.Equal(HttpStatusCode.Found, extensionCompleteResponse.StatusCode);
        Uri? callbackUri = extensionCompleteResponse.Headers.Location;
        Assert.NotNull(callbackUri);
        Match codeMatch = Regex.Match(
            callbackUri.Query,
            "(?:^|[?&])code=(?<code>[^&]+)");
        Assert.True(codeMatch.Success, "The extension callback did not contain an authentication code.");

        string code = Uri.UnescapeDataString(codeMatch.Groups["code"].Value);
        HttpResponseMessage exchangeResponse = await client.PostAsJsonAsync(
            "/api/authentication/exchange-code",
            new { Code = code });
        ExtensionAuthenticationResponse? exchangeResult =
            await exchangeResponse.Content.ReadFromJsonAsync<ExtensionAuthenticationResponse>();

        Assert.Equal(HttpStatusCode.OK, exchangeResponse.StatusCode);
        Assert.NotNull(exchangeResult);
        Assert.False(string.IsNullOrWhiteSpace(exchangeResult.AccessToken));

        return exchangeResult.AccessToken;
    }

    private static async Task<AntiForgeryForm> GetPostFormAsync(
        HttpClient client,
        string requestUri,
        string actionUri,
        string? authenticationCookie = null)
    {
        using HttpRequestMessage request = string.IsNullOrWhiteSpace(authenticationCookie)
            ? new HttpRequestMessage(HttpMethod.Get, requestUri)
            : CreateRequestWithCookie(
                HttpMethod.Get,
                requestUri,
                authenticationCookie);
        HttpResponseMessage response = await client.SendAsync(request);
        string page = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        Match formMatch = Regex.Match(
            page,
            $"<form\\b(?=[^>]*\\baction=\"{Regex.Escape(actionUri)}\")(?=[^>]*\\bmethod=\"post\")[^>]*>(?<content>.*?)</form>",
            RegexOptions.Singleline);
        Assert.True(formMatch.Success, $"The form for {actionUri} was not rendered.");

        Match tokenMatch = Regex.Match(
            formMatch.Groups["content"].Value,
            "<input\\b(?=[^>]*\\bname=\"__RequestVerificationToken\")(?=[^>]*\\bvalue=\"(?<token>[^\"]+)\")[^>]*>",
            RegexOptions.Singleline);
        Assert.True(tokenMatch.Success, $"The form for {actionUri} did not contain an anti-forgery token.");

        string antiForgeryCookie = Assert.Single(
            response.Headers.GetValues("Set-Cookie"),
            value => value.StartsWith(
                ".AspNetCore.Antiforgery.",
                StringComparison.Ordinal))
            .Split(';', 2)[0];

        return new AntiForgeryForm(
            WebUtility.HtmlDecode(tokenMatch.Groups["token"].Value),
            antiForgeryCookie);
    }

    private static CreateRecipeRequest CreateRecipeRequest()
    {
        return new CreateRecipeRequest
        {
            Name = "Pipeline soup",
            SourceUrl = "https://recipes.example.test/pipeline-soup",
            Ingredients = ["Water", "Salt"],
            Steps = ["Boil.", "Serve."]
        };
    }

    private static string CreateRecipeExistsRequestUri()
    {
        string sourceUrl = Uri.EscapeDataString(
            "https://recipes.example.test/pipeline-soup");

        return $"/api/recipes/exists?sourceUrl={sourceUrl}";
    }

    private static HttpRequestMessage CreateCorsPreflightRequest(string origin)
    {
        HttpRequestMessage request = new(HttpMethod.Options, "/api/recipes");
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", "POST");

        return request;
    }

    private sealed class CurrentUserResponse
    {
        public string? UserId { get; init; }

        public string? Email { get; init; }
    }

    private sealed class RecipeExistsResponse
    {
        public bool Exists { get; init; }
    }

    private sealed class ExtensionAuthenticationResponse
    {
        public string AccessToken { get; init; } = string.Empty;
    }

    private sealed record AntiForgeryForm(string Token, string Cookie);

    private sealed class ThrowingEmailSender : IEmailSender
    {
        public Task SendAsync(
            EmailMessage message,
            CancellationToken cancellationToken = default)
        {
            throw new EmailDeliveryException(EmailDeliveryFailureCode.ProviderFailure);
        }
    }
}

public sealed class AuthenticationApiWebApplicationFactory
    : WebApplicationFactory<Program>
{
    public const int UserAId = 1;
    public const string UserAEmail = "pipeline-user@example.com";
    public const string UserAPassword = "pipeline-password";
    public const int UserBId = 2;
    public const string UserBEmail = "pipeline-other-user@example.com";
    public const string AllowedExtensionOrigin =
        "chrome-extension://integration-test-extension-id";

    private const string TestJwtKey =
        "integration-test-signing-key-that-is-long-enough-for-hs256-1234567890";
    private const string TestJwtIssuer = "CarteDeBucate.IntegrationTests";
    private const string TestJwtAudience = "RecipeClipper.IntegrationTests";

    private readonly string _temporaryDirectory;
    private readonly string _redisConnectionString;
    private readonly IEmailSender? _emailSenderOverride;
    private readonly bool _throwOnPasswordUpdate;

    public AuthenticationApiWebApplicationFactory()
        : this(string.Empty, null, throwOnPasswordUpdate: false)
    {
    }

    internal AuthenticationApiWebApplicationFactory(string redisConnectionString)
        : this(redisConnectionString, null, throwOnPasswordUpdate: false)
    {
    }

    internal AuthenticationApiWebApplicationFactory(IEmailSender emailSender)
        : this(string.Empty, emailSender, throwOnPasswordUpdate: false)
    {
    }

    internal AuthenticationApiWebApplicationFactory(bool throwOnPasswordUpdate)
        : this(string.Empty, null, throwOnPasswordUpdate)
    {
    }

    private AuthenticationApiWebApplicationFactory(
        string redisConnectionString,
        IEmailSender? emailSenderOverride,
        bool throwOnPasswordUpdate)
    {
        _redisConnectionString = redisConnectionString;
        _emailSenderOverride = emailSenderOverride;
        _throwOnPasswordUpdate = throwOnPasswordUpdate;
        _temporaryDirectory = Path.Combine(
            Path.GetTempPath(),
            "CarteDeBucate.AuthenticationPipelineTests",
            Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_temporaryDirectory);
        new AccountRecoveryStorage(DatabasePath, PhotoRoot).Bootstrap();
    }

    public RecipeSaveProbe SaveProbe { get; } = new();
    public RecipeExistsProbe ExistsProbe { get; } = new();

    public string CreateToken(
        string userId,
        string email,
        long securityVersion = 1,
        bool includeSecurityVersion = true,
        bool includeAccountUuid = true,
        Guid? accountUuid = null)
    {
        Guid uuid = accountUuid ?? ReadAccountUuid(int.Parse(userId));

        if (!includeSecurityVersion || !includeAccountUuid)
        {
            return CreateTokenWithClaims(
                userId,
                email,
                includeSecurityVersion ? securityVersion : null,
                includeAccountUuid ? uuid : null);
        }

        IConfiguration configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(CreateSettings())
            .Build();

        return new JwtTokenService(configuration)
            .CreateToken(userId, email, securityVersion, uuid);
    }

    public string CreateCookie(
        int userId,
        string email,
        long securityVersion,
        bool includeSecurityVersion = true,
        bool includeAccountUuid = true,
        Guid? accountUuid = null)
    {
        List<Claim> claims =
        [
            new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
            new Claim(ClaimTypes.Name, email),
            new Claim(ClaimTypes.Email, email)
        ];

        if (includeSecurityVersion)
        {
            claims.Add(new Claim(
                AuthenticationClaimTypes.SecurityVersion,
                securityVersion.ToString()));
        }

        if (includeAccountUuid)
        {
            Guid uuid = accountUuid ?? ReadAccountUuid(userId);
            claims.Add(new Claim(AuthenticationClaimTypes.AccountUuid, uuid.ToString("D")));
        }

        ClaimsIdentity identity = new(
            claims,
            CookieAuthenticationDefaults.AuthenticationScheme);
        AuthenticationTicket ticket = new(
            new ClaimsPrincipal(identity),
            CookieAuthenticationDefaults.AuthenticationScheme);
        IOptionsMonitor<CookieAuthenticationOptions> optionsMonitor =
            Services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>();
        CookieAuthenticationOptions options = optionsMonitor.Get(
            CookieAuthenticationDefaults.AuthenticationScheme);

        return $"{options.Cookie.Name}={options.TicketDataFormat.Protect(ticket)}";
    }

    private Guid ReadAccountUuid(int userId)
    {
        using IServiceScope scope = Services.CreateScope();
        return scope.ServiceProvider.GetRequiredService<IUserRepository>()
            .GetById(userId)?.AccountUuid ?? Guid.NewGuid();
    }

    protected override IHost CreateHost(IHostBuilder builder)
    {
        builder.ConfigureHostConfiguration(configuration =>
        {
            configuration.AddInMemoryCollection(CreateSettings());
        });

        IHost host = base.CreateHost(builder);

        using IServiceScope scope = host.Services.CreateScope();
        IUserRepository userRepository =
            scope.ServiceProvider.GetRequiredService<IUserRepository>();
        PasswordHasher passwordHasher = new();
        (string passwordHash, string passwordSalt) = passwordHasher.HashPassword(
            UserAPassword);
        User userA = new()
        {
            Email = UserAEmail,
            PasswordHash = passwordHash,
            PasswordSalt = passwordSalt,
            CreatedAt = DateTime.UtcNow,
            EmailVerifiedAtUtc = DateTime.UtcNow
        };
        User userB = new()
        {
            Email = UserBEmail,
            PasswordHash = passwordHash,
            PasswordSalt = passwordSalt,
            CreatedAt = DateTime.UtcNow,
            EmailVerifiedAtUtc = DateTime.UtcNow
        };
        userRepository.Add(userA);
        userRepository.Add(userB);

        if (userA.Id != UserAId || userB.Id != UserBId)
        {
            throw new InvalidOperationException(
                "The authentication test users were not assigned the expected identifiers.");
        }

        return host;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(CreateSettings());
        });
        builder.ConfigureTestServices(services =>
        {
            if (_throwOnPasswordUpdate)
            {
                services.RemoveAll<IUserRepository>();
                services.AddScoped<IUserRepository>(_ =>
                    new ThrowingPasswordUpdateUserRepository(
                        AppServiceFactory.CreateDatabaseUserRepository(DatabasePath)));
            }

            if (_emailSenderOverride is not null)
            {
                services.RemoveAll<IEmailSender>();
                services.AddSingleton(_emailSenderOverride);
            }

            services.RemoveAll<IRecipeLibraryService>();
            services.AddSingleton(SaveProbe);
            services.AddSingleton(ExistsProbe);
            services.AddScoped<IRecipeLibraryService>(serviceProvider =>
                new PipelineRecipeLibraryService(
                    serviceProvider.GetRequiredService<ICurrentUserContext>(),
                    serviceProvider.GetRequiredService<RecipeSaveProbe>(),
                    serviceProvider.GetRequiredService<RecipeExistsProbe>()));
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);

        if (disposing && Directory.Exists(_temporaryDirectory))
        {
            Directory.Delete(_temporaryDirectory, recursive: true);
        }
    }

    private Dictionary<string, string?> CreateSettings()
    {
        return new Dictionary<string, string?>
        {
            ["DatabasePath"] = DatabasePath,
            ["RecipePhotosPath"] = PhotoRoot,
            ["Application:PublicBaseUrl"] = "https://integration.example.test",
            ["Jwt:Key"] = TestJwtKey,
            ["Jwt:Issuer"] = TestJwtIssuer,
            ["Jwt:Audience"] = TestJwtAudience,
            ["Jwt:ExpirationMinutes"] = "30",
            ["ConnectionStrings:Redis"] = _redisConnectionString,
            ["Cors:AllowedOrigins:0"] = AllowedExtensionOrigin,
            ["ChromeExtension:AuthenticationRedirectUrl"] =
                "https://integration-test-extension-id.chromiumapp.org/authentication-callback"
        };
    }

    private string DatabasePath => Path.Combine(_temporaryDirectory, "recipes.db");
    private string PhotoRoot => Path.Combine(_temporaryDirectory, "recipe-photos");

    private static string CreateTokenWithClaims(
        string userId,
        string email,
        long? securityVersion,
        Guid? accountUuid)
    {
        List<Claim> claims =
        [
            new Claim(JwtRegisteredClaimNames.Sub, userId),
            new Claim(ClaimTypes.NameIdentifier, userId),
            new Claim(ClaimTypes.Name, email),
            new Claim(ClaimTypes.Email, email)
        ];
        if (securityVersion.HasValue)
        {
            claims.Add(new Claim(AuthenticationClaimTypes.SecurityVersion, securityVersion.Value.ToString()));
        }

        if (accountUuid.HasValue)
        {
            claims.Add(new Claim(AuthenticationClaimTypes.AccountUuid, accountUuid.Value.ToString("D")));
        }

        SigningCredentials signingCredentials = new(
            new SymmetricSecurityKey(Encoding.UTF8.GetBytes(TestJwtKey)),
            SecurityAlgorithms.HmacSha256);
        JwtSecurityToken token = new(
            issuer: TestJwtIssuer,
            audience: TestJwtAudience,
            claims: claims,
            expires: DateTime.UtcNow.AddMinutes(30),
            signingCredentials: signingCredentials);

        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}

internal sealed class ThrowingPasswordUpdateUserRepository : IUserRepository
{
    private readonly IUserRepository _inner;

    public ThrowingPasswordUpdateUserRepository(IUserRepository inner)
    {
        _inner = inner;
    }

    public void Add(User user) => _inner.Add(user);

    public User? GetByEmail(string email) => _inner.GetByEmail(email);

    public User? GetById(int userId) => _inner.GetById(userId);

    public long? GetSecurityVersion(int userId, Guid accountUuid) => _inner.GetSecurityVersion(userId, accountUuid);

    public bool IncrementSecurityVersion(int userId) => _inner.IncrementSecurityVersion(userId);

    public bool UpdatePassword(UserPasswordUpdate update)
    {
        throw new InvalidOperationException("Simulated password persistence failure.");
    }

    public bool UpdatePreferredCulture(int userId, string preferredCulture) =>
        _inner.UpdatePreferredCulture(userId, preferredCulture);
}

public sealed class RecipeSaveProbe
{
    public bool IsAuthenticated { get; private set; }

    public int? UserId { get; private set; }

    public string? Email { get; private set; }

    public void Capture(ICurrentUserContext currentUserContext)
    {
        IsAuthenticated = currentUserContext.IsAuthenticated;
        UserId = currentUserContext.UserId;
        Email = currentUserContext.Email;
    }

    public void Reset()
    {
        IsAuthenticated = false;
        UserId = null;
        Email = null;
    }
}

public sealed class RecipeExistsProbe
{
    public bool ResultToReturn { get; set; }

    public int CallCount { get; private set; }

    public string? SourceUrl { get; private set; }

    public bool IsAuthenticated { get; private set; }

    public int? UserId { get; private set; }

    public string? Email { get; private set; }

    public bool Capture(
        string sourceUrl,
        ICurrentUserContext currentUserContext)
    {
        CallCount++;
        SourceUrl = sourceUrl;
        IsAuthenticated = currentUserContext.IsAuthenticated;
        UserId = currentUserContext.UserId;
        Email = currentUserContext.Email;

        return ResultToReturn;
    }

    public void Reset()
    {
        ResultToReturn = false;
        CallCount = 0;
        SourceUrl = null;
        IsAuthenticated = false;
        UserId = null;
        Email = null;
    }
}

public sealed class PipelineRecipeLibraryService : IRecipeLibraryService
{
    private readonly ICurrentUserContext _currentUserContext;
    private readonly RecipeSaveProbe _saveProbe;
    private readonly RecipeExistsProbe _existsProbe;

    public PipelineRecipeLibraryService(
        ICurrentUserContext currentUserContext,
        RecipeSaveProbe saveProbe,
        RecipeExistsProbe existsProbe)
    {
        _currentUserContext = currentUserContext;
        _saveProbe = saveProbe;
        _existsProbe = existsProbe;
    }

    public RecipeSaveResult SaveRecipe(Recipe recipe)
    {
        _saveProbe.Capture(_currentUserContext);
        recipe.Id = 321;

        return RecipeSaveResult.Success(
            "Recipe saved successfully.",
            recipe);
    }

    public List<RecipeSummary> GetRecipeSummaries()
    {
        throw new NotSupportedException();
    }

    public PagedResult<RecipeSummary> GetRecipeSummariesPage(
        int pageNumber,
        int pageSize)
    {
        throw new NotSupportedException();
    }

    public bool HasRecipesInCurrentContext()
    {
        throw new NotSupportedException();
    }

    public Recipe? GetRecipeById(int recipeId)
    {
        throw new NotSupportedException();
    }

    public List<RecipeSummary> SearchRecipes(string searchText)
    {
        throw new NotSupportedException();
    }

    public PagedResult<RecipeSummary> SearchRecipesPage(
        string searchText,
        int pageNumber,
        int pageSize)
    {
        throw new NotSupportedException();
    }

    public bool RecipeExistsBySourceUrl(string sourceUrl)
    {
        return _existsProbe.Capture(sourceUrl, _currentUserContext);
    }

    public RecipeSaveResult UpdateRecipe(Recipe recipe)
    {
        throw new NotSupportedException();
    }

    public RecipeSaveResult DeleteRecipe(int recipeId)
    {
        throw new NotSupportedException();
    }

    public Task<Recipe?> GetRecipeByIdAsync(int recipeId)
    {
        throw new NotSupportedException();
    }

    public Task<RecipeSaveResult> UpdateRecipeAsync(Recipe recipe)
    {
        throw new NotSupportedException();
    }
    public Task<RecipeSaveResult> DeleteRecipeAsync(int recipeId)
    {
        throw new NotSupportedException();
    }
}
