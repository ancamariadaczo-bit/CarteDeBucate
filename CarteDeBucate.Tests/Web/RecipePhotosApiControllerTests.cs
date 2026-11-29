using System.Reflection;
using CarteDeBucate.Web.Controllers.Api;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

public class RecipePhotosApiControllerTests
{
    [Fact]
    public async Task AddPhoto_WithoutFile_ShouldReturnBadRequestWithoutCallingService()
    {
        FakeRecipePhotoService photoService = new FakeRecipePhotoService();
        RecipePhotosApiController controller = CreateController(photoService);

        IActionResult result = await controller.AddPhoto(
            7,
            null,
            CancellationToken.None);

        BadRequestObjectResult badRequest =
            Assert.IsType<BadRequestObjectResult>(result);
        Assert.Equal(
            "MissingPhoto",
            GetResponseProperty<string>(badRequest.Value, "code"));
        Assert.False(photoService.AddPhotoAsyncWasCalled);
    }

    [Fact]
    public async Task AddPhoto_WhenServiceSucceeds_ShouldReturnCreatedWithPhoto()
    {
        RecipePhotoInfo photo = new RecipePhotoInfo { Id = 3, RecipeId = 7 };
        FakeRecipePhotoService photoService = new FakeRecipePhotoService
        {
            AddPhotoResultToReturn =
                RecipePhotoResult.Success("Photo added.", photo)
        };
        RecipePhotosApiController controller = CreateController(photoService);
        using CancellationTokenSource cancellation = new CancellationTokenSource();

        IActionResult result = await controller.AddPhoto(
            7,
            CreateFile("dish.jpg", "image/jpeg", [1, 2, 3]),
            cancellation.Token);

        ObjectResult created = Assert.IsType<ObjectResult>(result);
        Assert.Equal(StatusCodes.Status201Created, created.StatusCode);
        Assert.Equal("Success", GetResponseProperty<string>(created.Value, "code"));
        Assert.Same(photo, GetResponseProperty<RecipePhotoInfo>(created.Value, "photo"));
        Assert.Equal(7, photoService.RecipeIdPassedToAddPhoto);
        Assert.Equal("dish.jpg", photoService.OriginalFileNamePassedToAddPhoto);
        Assert.Equal("image/jpeg", photoService.DeclaredContentTypePassedToAddPhoto);
        Assert.Equal(3, photoService.DeclaredLengthPassedToAddPhoto);
        Assert.Equal(RecipePhotoOrigin.UserUpload, photoService.OriginPassedToAddPhoto);
        Assert.Equal(cancellation.Token, photoService.CancellationTokenPassedToAddPhoto);
    }

    [Theory]
    [InlineData(RecipePhotoResultCode.InvalidRecipeId, StatusCodes.Status400BadRequest)]
    [InlineData(RecipePhotoResultCode.EmptyContent, StatusCodes.Status400BadRequest)]
    [InlineData(RecipePhotoResultCode.InvalidContent, StatusCodes.Status400BadRequest)]
    [InlineData(RecipePhotoResultCode.RecipeNotFound, StatusCodes.Status404NotFound)]
    [InlineData(RecipePhotoResultCode.PhotoLimitReached, StatusCodes.Status409Conflict)]
    [InlineData(RecipePhotoResultCode.FileTooLarge, StatusCodes.Status413PayloadTooLarge)]
    [InlineData(RecipePhotoResultCode.UnsupportedFormat, StatusCodes.Status415UnsupportedMediaType)]
    [InlineData(RecipePhotoResultCode.StorageFailure, StatusCodes.Status500InternalServerError)]
    [InlineData(RecipePhotoResultCode.PersistenceFailure, StatusCodes.Status500InternalServerError)]
    [InlineData(RecipePhotoResultCode.PhotoNotFound, StatusCodes.Status500InternalServerError)]
    public async Task AddPhoto_WhenServiceFails_ShouldMapCodeToStatus(
        RecipePhotoResultCode code,
        int expectedStatus)
    {
        FakeRecipePhotoService photoService = new FakeRecipePhotoService
        {
            AddPhotoResultToReturn =
                RecipePhotoResult.Failure(code, "Photo was not added.")
        };
        RecipePhotosApiController controller = CreateController(photoService);

        IActionResult result = await controller.AddPhoto(
            7,
            CreateFile("dish.jpg", "image/jpeg", [1]),
            CancellationToken.None);

        ObjectResult objectResult = Assert.IsAssignableFrom<ObjectResult>(result);
        Assert.Equal(expectedStatus, objectResult.StatusCode);
        object? value = objectResult.Value;
        Assert.Equal(code.ToString(), GetResponseProperty<string>(value, "code"));
        Assert.Equal(
            "Photo was not added.",
            GetResponseProperty<string>(value, "message"));
    }

    [Fact]
    public void DeletePhoto_WhenServiceSucceeds_ShouldReturnOk()
    {
        FakeRecipePhotoService photoService = new FakeRecipePhotoService();
        RecipePhotosApiController controller = CreateController(photoService);

        IActionResult result = controller.DeletePhoto(11);

        OkObjectResult ok = Assert.IsType<OkObjectResult>(result);
        Assert.Equal("Success", GetResponseProperty<string>(ok.Value, "code"));
        Assert.Equal(11, photoService.PhotoIdPassedToDelete);
    }

    [Theory]
    [InlineData(RecipePhotoResultCode.PhotoNotFound, StatusCodes.Status404NotFound)]
    [InlineData(RecipePhotoResultCode.StorageFailure, StatusCodes.Status500InternalServerError)]
    [InlineData(RecipePhotoResultCode.PersistenceFailure, StatusCodes.Status500InternalServerError)]
    [InlineData(RecipePhotoResultCode.InvalidRecipeId, StatusCodes.Status500InternalServerError)]
    public void DeletePhoto_WhenServiceFails_ShouldMapCodeToStatus(
        RecipePhotoResultCode code,
        int expectedStatus)
    {
        FakeRecipePhotoService photoService = new FakeRecipePhotoService
        {
            DeletePhotoResultToReturn =
                RecipePhotoResult.Failure(code, "Photo was not deleted.")
        };
        RecipePhotosApiController controller = CreateController(photoService);

        IActionResult result = controller.DeletePhoto(11);

        ObjectResult objectResult = Assert.IsAssignableFrom<ObjectResult>(result);
        Assert.Equal(expectedStatus, objectResult.StatusCode);
        Assert.Equal(
            code.ToString(),
            GetResponseProperty<string>(objectResult.Value, "code"));
    }

    [Fact]
    public void ReconcilePhotos_ShouldReturnServiceReport()
    {
        RecipePhotoReconciliationReport report = new RecipePhotoReconciliationReport
        {
            DeletedCount = 2,
            RestoredCount = 1
        };
        FakeReconciliationService reconciliationService =
            new FakeReconciliationService(report);
        RecipePhotosApiController controller = new RecipePhotosApiController(
            new FakeRecipePhotoService(),
            reconciliationService);

        IActionResult result = controller.ReconcilePhotos();

        OkObjectResult ok = Assert.IsType<OkObjectResult>(result);
        Assert.Same(report, ok.Value);
        Assert.Equal(1, reconciliationService.CallCount);
    }

    private static RecipePhotosApiController CreateController(
        IRecipePhotoService photoService)
    {
        return new RecipePhotosApiController(
            photoService,
            new FakeReconciliationService(new RecipePhotoReconciliationReport()));
    }

    private static FormFile CreateFile(
        string fileName,
        string contentType,
        byte[] bytes)
    {
        return new FormFile(new MemoryStream(bytes), 0, bytes.Length, "photo", fileName)
        {
            Headers = new HeaderDictionary(),
            ContentType = contentType
        };
    }

    private static T GetResponseProperty<T>(object? response, string propertyName)
    {
        Assert.NotNull(response);

        PropertyInfo? property = response.GetType().GetProperty(propertyName);

        Assert.NotNull(property);

        return Assert.IsAssignableFrom<T>(property.GetValue(response));
    }

    private sealed class FakeReconciliationService : IRecipePhotoReconciliationService
    {
        private readonly RecipePhotoReconciliationReport _report;

        public FakeReconciliationService(RecipePhotoReconciliationReport report)
        {
            _report = report;
        }

        public int CallCount { get; private set; }

        public RecipePhotoReconciliationReport Reconcile()
        {
            CallCount++;

            return _report;
        }
    }
}
