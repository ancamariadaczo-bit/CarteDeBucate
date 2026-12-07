using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;

public sealed class RecipePhotosApiControllerTests
    : IClassFixture<AuthenticationApiWebApplicationFactory>
{
    private readonly AuthenticationApiWebApplicationFactory _factory;

    public RecipePhotosApiControllerTests(AuthenticationApiWebApplicationFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task PhotoRoutes_WhenSignedOut_ShouldReturnUnauthorized()
    {
        using HttpClient client = CreateClient();
        using MultipartFormDataContent photo = CreatePhoto();
        using HttpResponseMessage upload = await client.PostAsync("/api/recipes/1/photos", photo);
        using HttpResponseMessage deletion = await client.DeleteAsync("/api/photos/1");

        Assert.Equal(HttpStatusCode.Unauthorized, upload.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, deletion.StatusCode);
    }

    [Fact]
    public async Task PhotoRoutes_WhenRecipeIsOwnedByAnotherUser_ShouldPreserveTheOwnersPhoto()
    {
        using HttpClient owner = CreateClient(
            AuthenticationApiWebApplicationFactory.UserAId,
            AuthenticationApiWebApplicationFactory.UserAEmail);
        using HttpClient otherUser = CreateClient(
            AuthenticationApiWebApplicationFactory.UserBId,
            AuthenticationApiWebApplicationFactory.UserBEmail);
        using IServiceScope scope = _factory.Services.CreateScope();
        IRecipeRepository repository = scope.ServiceProvider.GetRequiredService<IRecipeRepository>();
        Recipe recipe = new()
        {
            Name = "Photo API test recipe",
            UserId = AuthenticationApiWebApplicationFactory.UserAId,
            SavedAt = DateTime.UtcNow
        };
        repository.AddRecipe(recipe);

        using MultipartFormDataContent otherPhoto = CreatePhoto();
        using HttpResponseMessage otherUpload = await otherUser.PostAsync(
            $"/api/recipes/{recipe.Id}/photos",
            otherPhoto);
        Assert.Equal(HttpStatusCode.NotFound, otherUpload.StatusCode);

        using MultipartFormDataContent ownerPhoto = CreatePhoto();
        using HttpResponseMessage ownerUpload = await owner.PostAsync(
            $"/api/recipes/{recipe.Id}/photos",
            ownerPhoto);
        Assert.Equal(HttpStatusCode.Created, ownerUpload.StatusCode);
        PhotoUploadResponse response = Assert.IsType<PhotoUploadResponse>(
            await ownerUpload.Content.ReadFromJsonAsync<PhotoUploadResponse>());
        string deletionUrl = $"/api/photos/{response.Photo.Id}";

        using HttpResponseMessage otherDeletion = await otherUser.DeleteAsync(deletionUrl);
        Assert.Equal(HttpStatusCode.NotFound, otherDeletion.StatusCode);

        using HttpResponseMessage ownerDeletion = await owner.DeleteAsync(deletionUrl);
        Assert.Equal(HttpStatusCode.OK, ownerDeletion.StatusCode);
    }

    [Fact]
    public async Task Reconcile_WhenPostedThroughHttp_ShouldReturnMethodNotAllowed()
    {
        using HttpClient client = CreateClient(
            AuthenticationApiWebApplicationFactory.UserAId,
            AuthenticationApiWebApplicationFactory.UserAEmail);
        using HttpResponseMessage response = await client.PostAsync("/api/photos/reconcile", null);

        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
    }

    private HttpClient CreateClient(int? userId = null, string? email = null)
    {
        HttpClient client = _factory.CreateClient(new WebApplicationFactoryClientOptions
        {
            BaseAddress = new Uri("https://localhost"),
            AllowAutoRedirect = false
        });

        if (userId.HasValue && email is not null)
        {
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
                "Bearer",
                _factory.CreateToken(userId.Value.ToString(CultureInfo.InvariantCulture), email));
        }

        return client;
    }

    private static MultipartFormDataContent CreatePhoto()
    {
        MultipartFormDataContent form = new();
        ByteArrayContent image = new([0xFF, 0xD8, 0xFF, 0xE0, 0x01]);
        image.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        form.Add(image, "photo", "recipe.jpg");
        return form;
    }

    private sealed record PhotoUploadResponse(RecipePhotoInfo Photo);
}
