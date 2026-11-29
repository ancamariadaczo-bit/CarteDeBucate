using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;

public class ResendEmailDeliveryTests
{
    [Fact]
    public async Task SendAsync_ShouldPostTheMessageToResendWithIdempotencyKey()
    {
        HttpRequestMessage? sentRequest = null;
        string? sentBody = null;
        IEmailSender sender = CreateSender(request =>
        {
            sentRequest = request;
            sentBody = request.Content!.ReadAsStringAsync().GetAwaiter().GetResult();

            return JsonResponse(HttpStatusCode.OK, "{\"id\":\"4ef9a417-02e9-4d39-ad75-9611e0fcc33c\"}");
        });

        await sender.SendAsync(new EmailMessage(
            "recipient@example.com",
            "Subject",
            "<p>HTML body</p>",
            "Plain-text body",
            "registration-verification/42"));

        Assert.NotNull(sentRequest);
        Assert.Equal(HttpMethod.Post, sentRequest.Method);
        Assert.EndsWith("/emails", sentRequest.RequestUri!.AbsolutePath);
        Assert.Equal(
            "registration-verification/42",
            Assert.Single(sentRequest.Headers.GetValues("Idempotency-Key")));
        Assert.Equal("Bearer", sentRequest.Headers.Authorization?.Scheme);

        using JsonDocument body = JsonDocument.Parse(sentBody!);
        JsonElement root = body.RootElement;
        Assert.Equal("sender@example.com", root.GetProperty("from").GetString());
        Assert.Equal(
            "recipient@example.com",
            Assert.Single(root.GetProperty("to").EnumerateArray()).GetString());
        Assert.Equal("Subject", root.GetProperty("subject").GetString());
        Assert.Equal("<p>HTML body</p>", root.GetProperty("html").GetString());
        Assert.Equal("Plain-text body", root.GetProperty("text").GetString());
    }

    [Fact]
    public async Task SendAsync_WhenResendRejectsTheMessage_ShouldThrowProviderFailure()
    {
        IEmailSender sender = CreateSender(_ => JsonResponse(
            HttpStatusCode.UnprocessableEntity,
            "{\"statusCode\":422,\"name\":\"validation_error\",\"message\":\"Invalid recipient.\"}"));

        EmailDeliveryException exception = await Assert.ThrowsAsync<EmailDeliveryException>(
            () => sender.SendAsync(new EmailMessage(
                "recipient@example.com",
                "Subject",
                "<p>HTML body</p>",
                "Plain-text body",
                "registration-verification/42")));

        Assert.Equal(EmailDeliveryFailureCode.ProviderFailure, exception.FailureCode);
    }

    [Fact]
    public void AddResendEmailDelivery_WithoutOptions_ShouldThrow()
    {
        ServiceCollection services = new ServiceCollection();

        Assert.Throws<ArgumentNullException>(
            () => services.AddResendEmailDelivery(null!));
    }

    private static IEmailSender CreateSender(
        Func<HttpRequestMessage, HttpResponseMessage> respond)
    {
        ServiceCollection services = new ServiceCollection();
        services.AddResendEmailDelivery(new ResendOptions
        {
            Enabled = true,
            ApiToken = "re_test_token",
            FromAddress = "sender@example.com"
        });
        services.ConfigureAll<HttpClientFactoryOptions>(options =>
            options.HttpMessageHandlerBuilderActions.Add(builder =>
                builder.PrimaryHandler = new FakeHttpMessageHandler(respond)));

        return services.BuildServiceProvider().GetRequiredService<IEmailSender>();
    }

    private static HttpResponseMessage JsonResponse(HttpStatusCode status, string json)
    {
        return new HttpResponseMessage(status)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
    }
}
