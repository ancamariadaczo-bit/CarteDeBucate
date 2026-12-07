using Microsoft.Extensions.Logging;
using System.Text.Json;

public class RecipeLibraryServiceTests
{
    private static readonly Guid AccountUuid = Guid.NewGuid();

    [Fact]
    public void GetRecipeSummaries_WhenNoUserIsLoggedIn_ShouldReturnAllSummaries()
    {
        FakeRecipeRepository repository = new FakeRecipeRepository
        {
            Recipes = new List<Recipe>
            {
                CreateValidRecipe(userId: 7),
                CreateValidRecipe(userId: 9)
            }
        };

        RecipeLibraryService service = new RecipeLibraryService(repository);

        List<RecipeSummary> recipes = service.GetRecipeSummaries();

        Assert.Equal(2, recipes.Count);
        Assert.True(repository.GetAllRecipeSummariesWasCalled);
        Assert.False(repository.GetRecipeSummariesByUserIdWasCalled);
    }

    [Fact]
    public void GetRecipeSummaries_WhenUserIsLoggedIn_ShouldReturnCurrentUserSummaries()
    {
        FakeRecipeRepository repository = new FakeRecipeRepository
        {
            Recipes = new List<Recipe>
            {
                CreateValidRecipe(userId: 7),
                CreateValidRecipe(userId: 9)
            }
        };

        CurrentUserContext currentUserContext = new CurrentUserContext();
        currentUserContext.SetCurrentUser(new User { Id = 7, Email = "ana" });

        RecipeLibraryService service = new RecipeLibraryService(
            repository,
            currentUserContext);

        List<RecipeSummary> recipes = service.GetRecipeSummaries();

        Assert.Single(recipes);
        Assert.False(repository.GetAllRecipeSummariesWasCalled);
        Assert.True(repository.GetRecipeSummariesByUserIdWasCalled);
        Assert.Equal(7, repository.UserIdPassedToGetRecipeSummariesByUserId);
    }

    [Fact]
    public void GetRecipeSummariesPage_WhenNoUserIsLoggedIn_ShouldRequestGlobalPage()
    {
        FakeRecipeRepository repository = new FakeRecipeRepository
        {
            Recipes = new List<Recipe>
            {
                CreateValidRecipe(userId: 7),
                CreateValidRecipe(userId: 9)
            }
        };

        RecipeLibraryService service = new RecipeLibraryService(repository);

        PagedResult<RecipeSummary> result = service.GetRecipeSummariesPage(2, 1);

        Assert.Single(result.Items);
        Assert.Equal(2, result.TotalItems);
        Assert.True(repository.GetRecipeSummariesPageWasCalled);
        Assert.False(repository.GetRecipeSummariesPageByUserIdWasCalled);
        Assert.Equal(2, repository.PageNumberPassedToGetRecipeSummariesPage);
        Assert.Equal(1, repository.PageSizePassedToGetRecipeSummariesPage);
    }

    [Fact]
    public void GetRecipeSummariesPage_WhenUserIsLoggedIn_ShouldRequestCurrentUserPage()
    {
        FakeRecipeRepository repository = new FakeRecipeRepository
        {
            Recipes = new List<Recipe>
            {
                CreateValidRecipe(userId: 7),
                CreateValidRecipe(userId: 9)
            }
        };

        CurrentUserContext currentUserContext = new CurrentUserContext();
        currentUserContext.SetCurrentUser(new User { Id = 7, Email = "ana" });

        RecipeLibraryService service = new RecipeLibraryService(repository, currentUserContext);

        PagedResult<RecipeSummary> result = service.GetRecipeSummariesPage(1, 10);

        Assert.Single(result.Items);
        Assert.False(repository.GetRecipeSummariesPageWasCalled);
        Assert.True(repository.GetRecipeSummariesPageByUserIdWasCalled);
        Assert.Equal(7, repository.UserIdPassedToGetRecipeSummariesPageByUserId);
    }

    [Fact]
    public void HasRecipesInCurrentContext_WhenNoUserIsLoggedIn_ShouldCheckAllRecipes()
    {
        FakeRecipeRepository repository = new FakeRecipeRepository
        {
            Recipes = new List<Recipe> { CreateValidRecipe(userId: null) }
        };

        RecipeLibraryService service = new RecipeLibraryService(repository);

        bool hasRecipes = service.HasRecipesInCurrentContext();

        Assert.True(hasRecipes);
        Assert.True(repository.HasRecipesWasCalled);
        Assert.False(repository.HasRecipesForUserWasCalled);
    }

    [Fact]
    public void HasRecipesInCurrentContext_WhenUserIsLoggedIn_ShouldCheckCurrentUserRecipes()
    {
        FakeRecipeRepository repository = new FakeRecipeRepository
        {
            Recipes = new List<Recipe>
            {
                CreateValidRecipe(userId: 7),
                CreateValidRecipe(userId: 9)
            }
        };

        CurrentUserContext currentUserContext = new CurrentUserContext();
        currentUserContext.SetCurrentUser(new User { Id = 7, Email = "ana" });

        RecipeLibraryService service = new RecipeLibraryService(
            repository,
            currentUserContext);

        bool hasRecipes = service.HasRecipesInCurrentContext();

        Assert.True(hasRecipes);
        Assert.False(repository.HasRecipesWasCalled);
        Assert.True(repository.HasRecipesForUserWasCalled);
        Assert.Equal(7, repository.UserIdPassedToHasRecipesForUser);
    }

    [Fact]
    public void GetRecipeById_WithInvalidId_ShouldReturnNullWithoutCallingRepository()
    {
        FakeRecipeRepository repository = new FakeRecipeRepository();
        RecipeLibraryService service = new RecipeLibraryService(repository);

        Recipe? recipe = service.GetRecipeById(0);

        Assert.Null(recipe);
        Assert.False(repository.GetRecipeByIdWasCalled);
        Assert.False(repository.GetRecipeByIdAndUserIdWasCalled);
    }

    [Fact]
    public void GetRecipeById_WhenNoUserIsLoggedIn_ShouldReturnRecipeById()
    {
        Recipe expectedRecipe = CreateValidRecipe(userId: null);
        expectedRecipe.Id = 12;

        FakeRecipeRepository repository = new FakeRecipeRepository
        {
            Recipes = new List<Recipe> { expectedRecipe }
        };

        RecipeLibraryService service = new RecipeLibraryService(repository);

        Recipe? recipe = service.GetRecipeById(expectedRecipe.Id);

        Assert.Equal(expectedRecipe, recipe);
        Assert.True(repository.GetRecipeByIdWasCalled);
        Assert.False(repository.GetRecipeByIdAndUserIdWasCalled);
    }

    [Fact]
    public void GetRecipeById_WhenUserIsLoggedIn_ShouldReturnCurrentUserRecipeById()
    {
        Recipe expectedRecipe = CreateValidRecipe(userId: 7);
        expectedRecipe.Id = 12;

        FakeRecipeRepository repository = new FakeRecipeRepository
        {
            Recipes = new List<Recipe>
            {
                expectedRecipe,
                CreateValidRecipe(userId: 9)
            }
        };

        CurrentUserContext currentUserContext = new CurrentUserContext();
        currentUserContext.SetCurrentUser(new User { Id = 7, Email = "ana" });

        RecipeLibraryService service = new RecipeLibraryService(
            repository,
            currentUserContext);

        Recipe? recipe = service.GetRecipeById(expectedRecipe.Id);

        Assert.Equal(expectedRecipe, recipe);
        Assert.False(repository.GetRecipeByIdWasCalled);
        Assert.True(repository.GetRecipeByIdAndUserIdWasCalled);
    }

    [Fact]
    public void GetRecipeById_WithRecipeFromAnotherUser_ShouldReturnNull()
    {
        Recipe otherUserRecipe = CreateValidRecipe(userId: 9);
        otherUserRecipe.Id = 12;

        FakeRecipeRepository repository = new FakeRecipeRepository
        {
            Recipes = new List<Recipe> { otherUserRecipe }
        };

        CurrentUserContext currentUserContext = new CurrentUserContext();
        currentUserContext.SetCurrentUser(new User { Id = 7, Email = "ana" });

        RecipeLibraryService service = new RecipeLibraryService(
            repository,
            currentUserContext);

        Recipe? recipe = service.GetRecipeById(otherUserRecipe.Id);

        Assert.Null(recipe);
        Assert.False(repository.GetRecipeByIdWasCalled);
        Assert.True(repository.GetRecipeByIdAndUserIdWasCalled);
    }

    [Fact]
    public void SearchRecipes_WithEmptyText_ShouldReturnEmptyList()
    {
        FakeRecipeRepository repository = new FakeRecipeRepository
        {
            Recipes = new List<Recipe> { CreateValidRecipe(userId: null) }
        };

        RecipeLibraryService service = new RecipeLibraryService(repository);

        List<RecipeSummary> recipes = service.SearchRecipes("");

        Assert.Empty(recipes);
        Assert.False(repository.SearchRecipesWasCalled);
    }

    [Fact]
    public void SearchRecipes_WhenUserIsLoggedIn_ShouldPassCurrentUserToRepository()
    {
        FakeRecipeRepository repository = new FakeRecipeRepository
        {
            Recipes = new List<Recipe>
            {
                CreateValidRecipe(userId: 7),
                CreateValidRecipe(userId: 9)
            }
        };

        CurrentUserContext currentUserContext = new CurrentUserContext();
        currentUserContext.SetCurrentUser(new User { Id = 7, Email = "ana" });

        RecipeLibraryService service = new RecipeLibraryService(
            repository,
            currentUserContext);

        List<RecipeSummary> recipes = service.SearchRecipes("banana");

        Assert.Single(recipes);
        Assert.True(repository.SearchRecipesWasCalled);
        Assert.Equal(7, repository.UserIdPassedToSearchRecipes);
    }

    [Fact]
    public void SearchRecipes_ShouldPassSearchTextToRepository()
    {
        FakeRecipeRepository repository = new FakeRecipeRepository
        {
            Recipes = new List<Recipe> { CreateValidRecipe(userId: null) }
        };

        RecipeLibraryService service = new RecipeLibraryService(repository);

        service.SearchRecipes("banana");

        Assert.True(repository.SearchRecipesWasCalled);
        Assert.Equal("banana", repository.SearchTextPassedToSearchRecipes);
    }

    [Fact]
    public void SearchRecipesPage_WhenUserIsLoggedIn_ShouldPassPagingAndCurrentUser()
    {
        FakeRecipeRepository repository = new FakeRecipeRepository
        {
            Recipes = new List<Recipe>
            {
                CreateValidRecipe(userId: 7),
                CreateValidRecipe(userId: 9)
            }
        };

        CurrentUserContext currentUserContext = new CurrentUserContext();
        currentUserContext.SetCurrentUser(new User { Id = 7, Email = "ana" });

        RecipeLibraryService service = new RecipeLibraryService(repository, currentUserContext);

        PagedResult<RecipeSummary> result = service.SearchRecipesPage("banana", 2, 5);

        Assert.True(repository.SearchRecipesPageWasCalled);
        Assert.Equal("banana", repository.SearchTextPassedToSearchRecipesPage);
        Assert.Equal(7, repository.UserIdPassedToSearchRecipesPage);
        Assert.Equal(2, repository.PageNumberPassedToSearchRecipesPage);
        Assert.Equal(5, repository.PageSizePassedToSearchRecipesPage);
    }

    [Fact]
    public void SearchRecipesPage_WithWhitespaceText_ShouldReturnEmptyPageWithoutCallingRepository()
    {
        FakeRecipeRepository repository = new FakeRecipeRepository();
        RecipeLibraryService service = new RecipeLibraryService(repository);

        PagedResult<RecipeSummary> result = service.SearchRecipesPage("   ", 2, 5);

        Assert.Empty(result.Items);
        Assert.Equal(0, result.TotalItems);
        Assert.False(repository.SearchRecipesPageWasCalled);
    }

    [Fact]
    public void RecipeExistsBySourceUrl_WhenUrlExistsInGlobalContext_ShouldReturnTrue()
    {
        FakeRecipeRepository repository = new FakeRecipeRepository
        {
            SourceUrlExists = true
        };
        RecipeLibraryService service = new RecipeLibraryService(repository);

        bool exists = service.RecipeExistsBySourceUrl("https://example.com/banana-bread");

        Assert.True(exists);
        Assert.True(repository.RecipeExistsBySourceUrlWasCalled);
        Assert.False(repository.RecipeExistsBySourceUrlForUserWasCalled);
    }

    [Fact]
    public void RecipeExistsBySourceUrl_WhenUrlDoesNotExist_ShouldReturnFalse()
    {
        FakeRecipeRepository repository = new FakeRecipeRepository();
        RecipeLibraryService service = new RecipeLibraryService(repository);

        bool exists = service.RecipeExistsBySourceUrl("https://example.com/missing");

        Assert.False(exists);
        Assert.True(repository.RecipeExistsBySourceUrlWasCalled);
    }

    [Fact]
    public void RecipeExistsBySourceUrl_WithExteriorWhitespace_ShouldNormalizeUrl()
    {
        FakeRecipeRepository repository = new FakeRecipeRepository
        {
            SourceUrlExists = true
        };
        RecipeLibraryService service = new RecipeLibraryService(repository);

        bool exists = service.RecipeExistsBySourceUrl(
            "  https://example.com/banana-bread  ");

        Assert.True(exists);
        Assert.Equal(
            "https://example.com/banana-bread",
            repository.SourceUrlPassedToRecipeExists);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void RecipeExistsBySourceUrl_WithMissingUrl_ShouldReturnFalseWithoutCallingRepository(
        string? sourceUrl)
    {
        FakeRecipeRepository repository = new FakeRecipeRepository();
        RecipeLibraryService service = new RecipeLibraryService(repository);

        bool exists = service.RecipeExistsBySourceUrl(sourceUrl!);

        Assert.False(exists);
        Assert.False(repository.RecipeExistsBySourceUrlWasCalled);
        Assert.False(repository.RecipeExistsBySourceUrlForUserWasCalled);
    }

    [Fact]
    public void RecipeExistsBySourceUrl_WhenUserIsLoggedIn_ShouldUseOnlyCurrentUserCheck()
    {
        FakeRecipeRepository repository = new FakeRecipeRepository
        {
            SourceUrlExists = true
        };
        CurrentUserContext currentUserContext = new CurrentUserContext();
        currentUserContext.SetCurrentUser(new User { Id = 7, Email = "ana" });
        RecipeLibraryService service = new RecipeLibraryService(
            repository,
            currentUserContext);

        bool exists = service.RecipeExistsBySourceUrl("https://example.com/banana-bread");

        Assert.True(exists);
        Assert.False(repository.RecipeExistsBySourceUrlWasCalled);
        Assert.True(repository.RecipeExistsBySourceUrlForUserWasCalled);
        Assert.Equal(7, repository.UserIdPassedToRecipeExistsForUser);
    }

    [Fact]
    public void RecipeExistsBySourceUrl_WithUrlOwnedByAnotherUser_ShouldReturnFalse()
    {
        FakeRecipeRepository repository = new FakeRecipeRepository
        {
            Recipes = new List<Recipe>
            {
                CreateValidRecipe(userId: 9)
            }
        };
        CurrentUserContext currentUserContext = new CurrentUserContext();
        currentUserContext.SetCurrentUser(new User { Id = 7, Email = "ana" });
        RecipeLibraryService service = new RecipeLibraryService(
            repository,
            currentUserContext);

        bool exists = service.RecipeExistsBySourceUrl("https://example.com/banana-bread");

        Assert.False(exists);
        Assert.False(repository.RecipeExistsBySourceUrlWasCalled);
        Assert.True(repository.RecipeExistsBySourceUrlForUserWasCalled);
        Assert.Equal(7, repository.UserIdPassedToRecipeExistsForUser);
    }

    [Fact]
    public void SaveRecipe_WithValidRecipe_ShouldSaveRecipe()
    {
        FakeRecipeRepository repository = new FakeRecipeRepository();
        RecipeLibraryService service = new RecipeLibraryService(repository);

        Recipe recipe = CreateValidRecipe(userId: null);

        RecipeSaveResult result = service.SaveRecipe(recipe);

        Assert.True(result.IsSuccess);
        Assert.True(repository.AddRecipeWasCalled);
        Assert.Equal(recipe, repository.AddedRecipe);
    }

    [Fact]
    public void SaveRecipe_WithInvalidRecipe_ShouldNotSaveRecipe()
    {
        FakeRecipeRepository repository = new FakeRecipeRepository();
        RecipeLibraryService service = new RecipeLibraryService(repository);

        Recipe recipe = CreateValidRecipe(userId: null);
        recipe.Name = "";

        RecipeSaveResult result = service.SaveRecipe(recipe);

        Assert.False(result.IsSuccess);
        Assert.False(repository.AddRecipeWasCalled);
    }

    [Theory]
    [InlineData("javascript:alert(1)")]
    [InlineData("ftp://example.com/recipe")]
    [InlineData("/recipe/relative")]
    [InlineData("not a url")]
    public void SaveRecipe_WithInvalidSourceUrl_ShouldNotCallRepository(
        string sourceUrl)
    {
        FakeRecipeRepository repository = new FakeRecipeRepository();
        RecipeLibraryService service = new RecipeLibraryService(repository);
        Recipe recipe = CreateValidRecipe(userId: null);
        recipe.SourceUrl = sourceUrl;

        RecipeSaveResult result = service.SaveRecipe(recipe);

        Assert.False(result.IsSuccess);
        Assert.False(repository.AddRecipeWasCalled);
        Assert.Null(repository.SourceUrlPassedToRecipeExists);
    }

    [Fact]
    public void SaveRecipe_WithExteriorSourceUrlWhitespace_ShouldNormalizeBeforeRepositoryCalls()
    {
        FakeRecipeRepository repository = new FakeRecipeRepository();
        RecipeLibraryService service = new RecipeLibraryService(repository);
        Recipe recipe = CreateValidRecipe(userId: null);
        recipe.SourceUrl = "  https://example.com/banana-bread  ";

        RecipeSaveResult result = service.SaveRecipe(recipe);

        Assert.True(result.IsSuccess);
        Assert.Equal(
            "https://example.com/banana-bread",
            repository.SourceUrlPassedToRecipeExists);
        Assert.Equal(
            "https://example.com/banana-bread",
            repository.AddedRecipe?.SourceUrl);
    }

    [Fact]
    public void SaveRecipe_WithExistingSourceUrl_ShouldNotSaveRecipe()
    {
        FakeRecipeRepository repository = new FakeRecipeRepository
        {
            SourceUrlExists = true
        };

        RecipeLibraryService service = new RecipeLibraryService(repository);

        Recipe recipe = CreateValidRecipe(userId: null);

        RecipeSaveResult result = service.SaveRecipe(recipe);

        Assert.False(result.IsSuccess);
        Assert.False(repository.AddRecipeWasCalled);
        Assert.Equal(AppTexts.RecipeAlreadyExists, result.Message);
    }

    [Fact]
    public void SaveRecipe_WhenUserIsLoggedIn_ShouldSetCurrentUserId()
    {
        FakeRecipeRepository repository = new FakeRecipeRepository();
        CurrentUserContext currentUserContext = new CurrentUserContext();
        currentUserContext.SetCurrentUser(new User { Id = 7, Email = "ana" });

        RecipeLibraryService service = new RecipeLibraryService(
            repository,
            currentUserContext);

        Recipe recipe = CreateValidRecipe(userId: null);

        RecipeSaveResult result = service.SaveRecipe(recipe);

        Assert.True(result.IsSuccess);
        Assert.True(repository.AddRecipeWasCalled);
        Assert.Equal(7, repository.AddedRecipe?.UserId);
    }

    [Fact]
    public void UpdateRecipe_WhenRecipeDoesNotExist_ShouldFailWithoutUpdating()
    {
        FakeRecipeRepository repository = new FakeRecipeRepository();
        RecipeLibraryService service = new RecipeLibraryService(repository);

        Recipe recipe = CreateValidRecipe(userId: null);
        recipe.Id = 12;

        RecipeSaveResult result = service.UpdateRecipe(recipe);

        Assert.False(result.IsSuccess);
        Assert.Equal(AppTexts.RecipeNotFound, result.Message);
        Assert.False(repository.UpdateRecipeWasCalled);
    }

    [Fact]
    public void UpdateRecipe_WithInvalidRecipe_ShouldFailWithoutUpdating()
    {
        Recipe recipe = CreateValidRecipe(userId: null);
        recipe.Id = 12;

        FakeRecipeRepository repository = new FakeRecipeRepository
        {
            Recipes = new List<Recipe> { recipe }
        };

        RecipeLibraryService service = new RecipeLibraryService(repository);

        Recipe invalidRecipe = CreateValidRecipe(userId: null);
        invalidRecipe.Id = recipe.Id;
        invalidRecipe.Name = "";

        RecipeSaveResult result = service.UpdateRecipe(invalidRecipe);

        Assert.False(result.IsSuccess);
        Assert.False(repository.UpdateRecipeWasCalled);
    }

    [Fact]
    public void UpdateRecipe_WhenNoUserIsLoggedIn_ShouldUpdateRecipe()
    {
        Recipe recipe = CreateValidRecipe(userId: null);
        recipe.Id = 12;

        FakeRecipeRepository repository = new FakeRecipeRepository
        {
            Recipes = new List<Recipe> { recipe }
        };

        RecipeLibraryService service = new RecipeLibraryService(repository);

        Recipe updatedRecipe = CreateValidRecipe(userId: null);
        updatedRecipe.Id = recipe.Id;
        updatedRecipe.Name = "Updated banana bread";

        RecipeSaveResult result = service.UpdateRecipe(updatedRecipe);

        Assert.True(result.IsSuccess);
        Assert.True(repository.GetRecipeByIdWasCalled);
        Assert.False(repository.GetRecipeByIdAndUserIdWasCalled);
        Assert.True(repository.UpdateRecipeWasCalled);
        Assert.Equal(updatedRecipe, repository.UpdatedRecipe);
    }

    [Fact]
    public void UpdateRecipe_WhenUserIsLoggedIn_ShouldUpdateRecipeForCurrentUser()
    {
        Recipe recipe = CreateValidRecipe(userId: 7);
        recipe.Id = 12;

        FakeRecipeRepository repository = new FakeRecipeRepository
        {
            Recipes = new List<Recipe> { recipe }
        };

        CurrentUserContext currentUserContext = new CurrentUserContext();
        currentUserContext.SetCurrentUser(new User { Id = 7, Email = "ana" });

        RecipeLibraryService service = new RecipeLibraryService(
            repository,
            currentUserContext);

        Recipe updatedRecipe = CreateValidRecipe(userId: null);
        updatedRecipe.Id = recipe.Id;
        updatedRecipe.Name = "Updated banana bread";

        RecipeSaveResult result = service.UpdateRecipe(updatedRecipe);

        Assert.True(result.IsSuccess);
        Assert.False(repository.GetRecipeByIdWasCalled);
        Assert.True(repository.GetRecipeByIdAndUserIdWasCalled);
        Assert.True(repository.UpdateRecipeWasCalled);
        Assert.Equal(7, repository.UpdatedRecipe?.UserId);
    }

    [Fact]
    public void UpdateRecipe_WithRecipeFromAnotherUser_ShouldFailWithoutUpdating()
    {
        Recipe otherUserRecipe = CreateValidRecipe(userId: 9);
        otherUserRecipe.Id = 12;

        FakeRecipeRepository repository = new FakeRecipeRepository
        {
            Recipes = new List<Recipe> { otherUserRecipe }
        };

        CurrentUserContext currentUserContext = new CurrentUserContext();
        currentUserContext.SetCurrentUser(new User { Id = 7, Email = "ana" });

        RecipeLibraryService service = new RecipeLibraryService(
            repository,
            currentUserContext);

        Recipe recipe = CreateValidRecipe(userId: 7);
        recipe.Id = otherUserRecipe.Id;

        RecipeSaveResult result = service.UpdateRecipe(recipe);

        Assert.False(result.IsSuccess);
        Assert.Equal(AppTexts.RecipeNotFound, result.Message);
        Assert.False(repository.UpdateRecipeWasCalled);
    }

    [Fact]
    public void DeleteRecipe_WithInvalidId_ShouldFailWithoutDeleting()
    {
        FakeRecipeRepository repository = new FakeRecipeRepository();
        RecipeLibraryService service = new RecipeLibraryService(repository);

        RecipeSaveResult result = service.DeleteRecipe(0);

        Assert.False(result.IsSuccess);
        Assert.Equal(AppTexts.InvalidRecipeId, result.Message);
        Assert.False(repository.DeleteRecipeWasCalled);
        Assert.False(repository.DeleteRecipeForUserWasCalled);
    }

    [Fact]
    public void DeleteRecipe_WhenRecipeDoesNotExist_ShouldFailWithoutDeleting()
    {
        FakeRecipeRepository repository = new FakeRecipeRepository();
        RecipeLibraryService service = new RecipeLibraryService(repository);

        RecipeSaveResult result = service.DeleteRecipe(12);

        Assert.False(result.IsSuccess);
        Assert.Equal(AppTexts.RecipeNotFound, result.Message);
        Assert.False(repository.DeleteRecipeWasCalled);
        Assert.False(repository.DeleteRecipeForUserWasCalled);
    }

    [Fact]
    public void DeleteRecipe_WhenNoUserIsLoggedIn_ShouldDeleteRecipe()
    {
        Recipe recipe = CreateValidRecipe(userId: null);
        recipe.Id = 12;

        FakeRecipeRepository repository = new FakeRecipeRepository
        {
            Recipes = new List<Recipe> { recipe }
        };

        RecipeLibraryService service = new RecipeLibraryService(repository);

        RecipeSaveResult result = service.DeleteRecipe(recipe.Id);

        Assert.True(result.IsSuccess);
        Assert.True(repository.GetAllRecipeSummariesWasCalled);
        Assert.False(repository.GetRecipeByIdWasCalled);
        Assert.True(repository.DeleteRecipeWasCalled);
        Assert.False(repository.DeleteRecipeForUserWasCalled);
        Assert.Equal(recipe.Id, repository.DeletedRecipeId);
    }

    [Fact]
    public void DeleteRecipe_WhenUserIsLoggedIn_ShouldDeleteRecipeForCurrentUser()
    {
        Recipe recipe = CreateValidRecipe(userId: 7);
        recipe.Id = 12;

        FakeRecipeRepository repository = new FakeRecipeRepository
        {
            Recipes = new List<Recipe> { recipe }
        };

        CurrentUserContext currentUserContext = new CurrentUserContext();
        currentUserContext.SetCurrentUser(new User { Id = 7, Email = "ana" });

        RecipeLibraryService service = new RecipeLibraryService(
            repository,
            currentUserContext);

        RecipeSaveResult result = service.DeleteRecipe(recipe.Id);

        Assert.True(result.IsSuccess);
        Assert.True(repository.GetRecipeSummariesByUserIdWasCalled);
        Assert.False(repository.GetRecipeByIdAndUserIdWasCalled);
        Assert.True(repository.DeleteRecipeForUserWasCalled);
        Assert.Equal(recipe.Id, repository.DeletedRecipeId);
        Assert.Equal(7, repository.UserIdPassedToDeleteRecipeForUser);
    }

    [Fact]
    public void DeleteRecipe_WithRecipeFromAnotherUser_ShouldFailWithoutDeleting()
    {
        Recipe otherUserRecipe = CreateValidRecipe(userId: 9);
        otherUserRecipe.Id = 12;

        FakeRecipeRepository repository = new FakeRecipeRepository
        {
            Recipes = new List<Recipe> { otherUserRecipe }
        };

        CurrentUserContext currentUserContext = new CurrentUserContext();
        currentUserContext.SetCurrentUser(new User { Id = 7, Email = "ana" });

        RecipeLibraryService service = new RecipeLibraryService(
            repository,
            currentUserContext);

        RecipeSaveResult result = service.DeleteRecipe(otherUserRecipe.Id);

        Assert.False(result.IsSuccess);
        Assert.Equal(AppTexts.RecipeNotFound, result.Message);
        Assert.False(repository.DeleteRecipeForUserWasCalled);
        Assert.Single(repository.Recipes);
    }

    [Fact]
    public void DeleteRecipe_WithPhotoCoordinator_ShouldPrepareDeleteAndConfirmInGlobalContext()
    {
        Recipe recipe = CreateValidRecipe(userId: null);
        recipe.Id = 12;
        FakeRecipeRepository repository = new()
        {
            Recipes = [recipe]
        };
        FakeRecipePhotoDeletionCoordinator coordinator = new();
        RecipeLibraryService service = new(
            repository,
            null,
            null,
            coordinator,
            new RecordingRecipeLibraryLogger());

        RecipeSaveResult result = service.DeleteRecipe(recipe.Id);

        Assert.True(result.IsSuccess);
        Assert.True(coordinator.PrepareWasCalled);
        Assert.Equal(recipe.Id, coordinator.PreparedRecipeId);
        Assert.True(repository.DeleteRecipeWasCalled);
        Assert.False(repository.DeleteRecipeForUserWasCalled);
        Assert.True(coordinator.ConfirmWasCalled);
        Assert.False(coordinator.RestoreWasCalled);
        Assert.Same(
            coordinator.PreparedBatch,
            coordinator.ConfirmedBatch);
    }

    [Fact]
    public void DeleteRecipe_WhenPhotoPreparationFails_ShouldNotDeleteRecipe()
    {
        Recipe recipe = CreateValidRecipe(userId: null);
        recipe.Id = 12;
        FakeRecipeRepository repository = new()
        {
            Recipes = [recipe]
        };
        FakeRecipePhotoDeletionCoordinator coordinator = new()
        {
            PrepareSucceeds = false
        };
        RecipeLibraryService service = new(
            repository,
            null,
            null,
            coordinator,
            new RecordingRecipeLibraryLogger());

        RecipeSaveResult result = service.DeleteRecipe(recipe.Id);

        Assert.False(result.IsSuccess);
        Assert.Equal(AppTexts.RecipeDeletionFailed, result.Message);
        Assert.True(coordinator.PrepareWasCalled);
        Assert.False(repository.DeleteRecipeWasCalled);
        Assert.False(repository.DeleteRecipeForUserWasCalled);
        Assert.False(coordinator.ConfirmWasCalled);
        Assert.False(coordinator.RestoreWasCalled);
    }

    [Fact]
    public void DeleteRecipe_WhenRepositoryThrows_ShouldRestorePreparedPhotos()
    {
        Recipe recipe = CreateValidRecipe(userId: null);
        recipe.Id = 12;
        FakeRecipeRepository repository = new()
        {
            Recipes = [recipe],
            ExceptionToThrowOnDeleteRecipe =
                new InvalidOperationException("database failed")
        };
        FakeRecipePhotoDeletionCoordinator coordinator = new();
        RecordingRecipeLibraryLogger logger = new();
        RecipeLibraryService service = new(
            repository,
            null,
            null,
            coordinator,
            logger);

        RecipeSaveResult result = service.DeleteRecipe(recipe.Id);

        Assert.False(result.IsSuccess);
        Assert.Equal(AppTexts.RecipeDeletionFailed, result.Message);
        Assert.True(repository.DeleteRecipeWasCalled);
        Assert.True(coordinator.RestoreWasCalled);
        Assert.False(coordinator.ConfirmWasCalled);
        Assert.Same(
            coordinator.PreparedBatch,
            coordinator.RestoredBatch);
        Assert.Contains(LogLevel.Error, logger.Levels);
    }

    [Fact]
    public void DeleteRecipe_WhenPhotoConfirmationThrows_ShouldKeepSuccessfulDeletion()
    {
        Recipe recipe = CreateValidRecipe(userId: null);
        recipe.Id = 12;
        FakeRecipeRepository repository = new()
        {
            Recipes = [recipe]
        };
        FakeRecipePhotoDeletionCoordinator coordinator = new()
        {
            ConfirmException = new IOException("cleanup failed")
        };
        RecordingRecipeLibraryLogger logger = new();
        RecipeLibraryService service = new(
            repository,
            null,
            null,
            coordinator,
            logger);

        RecipeSaveResult result = service.DeleteRecipe(recipe.Id);

        Assert.True(result.IsSuccess);
        Assert.Equal(AppTexts.RecipeDeleted, result.Message);
        Assert.True(repository.DeleteRecipeWasCalled);
        Assert.True(coordinator.ConfirmWasCalled);
        Assert.False(coordinator.RestoreWasCalled);
        Assert.Contains(LogLevel.Warning, logger.Levels);
    }

    [Fact]
    public void DeleteRecipe_WithPhotoCoordinatorAndAuthenticatedUser_ShouldUseFilteredDelete()
    {
        const int userId = 7;
        Recipe recipe = CreateValidRecipe(userId);
        recipe.Id = 12;
        FakeRecipeRepository repository = new()
        {
            Recipes = [recipe]
        };
        CurrentUserContext currentUserContext = new();
        currentUserContext.SetCurrentUser(new User
        {
            Id = userId,
            Email = "ana"
        });
        FakeRecipePhotoDeletionCoordinator coordinator = new();
        RecipeLibraryService service = new(
            repository,
            null,
            currentUserContext,
            coordinator,
            new RecordingRecipeLibraryLogger());

        RecipeSaveResult result = service.DeleteRecipe(recipe.Id);

        Assert.True(result.IsSuccess);
        Assert.False(repository.DeleteRecipeWasCalled);
        Assert.True(repository.DeleteRecipeForUserWasCalled);
        Assert.Equal(
            userId,
            repository.UserIdPassedToDeleteRecipeForUser);
        Assert.True(coordinator.PrepareWasCalled);
        Assert.True(coordinator.ConfirmWasCalled);
    }

    [Fact]
    public async Task GetRecipeByIdAsync_WhenCacheReadThrows_ShouldReturnRecipeFromRepository()
    {
        const int userId = 7;

        Recipe expectedRecipe = CreateValidRecipe(userId);
        expectedRecipe.Id = 42;

        FakeRecipeRepository repository = new() { Recipes = [expectedRecipe] };

        CurrentUserContext currentUserContext = CreateCurrentUserContext(userId);

        ThrowingRecipeCacheService cache = new();
        RecordingRecipeLibraryLogger logger = new();

        RecipeLibraryService service = new(repository, cache, currentUserContext, null, logger);

        Recipe? result = await service.GetRecipeByIdAsync(expectedRecipe.Id);

        Assert.Same(expectedRecipe, result);
        Assert.True(repository.GetRecipeByIdAndUserIdWasCalled);
        Assert.Contains(LogLevel.Warning, logger.Levels);
    }

    [Fact]
    public async Task GetRecipeByIdAsync_WhenCacheContainsRecipe_ShouldReturnCacheWithoutCallingRepository()
    {
        const int userId = 7;
        Recipe cachedRecipe = CreateValidRecipe(userId);
        cachedRecipe.Id = 42;
        FakeRecipeRepository repository = new();
        FakeRecipeCacheService cache = new()
        {
            RecipeToReturn = cachedRecipe
        };
        CurrentUserContext currentUserContext = CreateCurrentUserContext(userId);
        RecipeLibraryService service = new(
            repository,
            cache,
            currentUserContext,
            null,
            new RecordingRecipeLibraryLogger());

        Recipe? result = await service.GetRecipeByIdAsync(cachedRecipe.Id);

        Assert.Same(cachedRecipe, result);
        Assert.Equal(1, cache.GetCallCount);
        Assert.Equal(cachedRecipe.Id, cache.RecipeIdPassedToGet);
        Assert.Equal(AccountUuid, cache.AccountUuidPassedToGet);
        Assert.Equal(0, cache.SetCallCount);
        Assert.False(repository.GetRecipeByIdWasCalled);
        Assert.False(repository.GetRecipeByIdAndUserIdWasCalled);
    }

    [Fact]
    public async Task GetRecipeByIdAsync_WhenCacheMisses_ShouldReturnAndCacheRepositoryRecipe()
    {
        const int userId = 7;
        Recipe expectedRecipe = CreateValidRecipe(userId);
        expectedRecipe.Id = 42;
        FakeRecipeRepository repository = new()
        {
            Recipes = [expectedRecipe]
        };
        FakeRecipeCacheService cache = new();
        CurrentUserContext currentUserContext = CreateCurrentUserContext(userId);
        RecipeLibraryService service = new(
            repository,
            cache,
            currentUserContext,
            null,
            new RecordingRecipeLibraryLogger());

        Recipe? result = await service.GetRecipeByIdAsync(expectedRecipe.Id);

        Assert.Same(expectedRecipe, result);
        Assert.Equal(1, cache.GetCallCount);
        Assert.True(repository.GetRecipeByIdAndUserIdWasCalled);
        Assert.Equal(1, cache.SetCallCount);
        Assert.Same(expectedRecipe, cache.RecipePassedToSet);
        Assert.Equal(AccountUuid, cache.AccountUuidPassedToSet);
    }

    [Fact]
    public async Task GetRecipeByIdAsync_WhenRecipeDoesNotExist_ShouldNotPopulateCache()
    {
        const int userId = 7;
        FakeRecipeRepository repository = new();
        FakeRecipeCacheService cache = new();
        CurrentUserContext currentUserContext = CreateCurrentUserContext(userId);
        RecipeLibraryService service = new(
            repository,
            cache,
            currentUserContext,
            null,
            new RecordingRecipeLibraryLogger());

        Recipe? result = await service.GetRecipeByIdAsync(42);

        Assert.Null(result);
        Assert.Equal(1, cache.GetCallCount);
        Assert.True(repository.GetRecipeByIdAndUserIdWasCalled);
        Assert.Equal(0, cache.SetCallCount);
    }

    [Fact]
    public async Task GetRecipeByIdAsync_WhenCacheWriteThrows_ShouldStillReturnRepositoryRecipe()
    {
        const int userId = 7;
        Recipe expectedRecipe = CreateValidRecipe(userId);
        expectedRecipe.Id = 42;
        FakeRecipeRepository repository = new()
        {
            Recipes = [expectedRecipe]
        };
        FakeRecipeCacheService cache = new()
        {
            ExceptionToThrowOnSet = new InvalidOperationException("cache write failed")
        };
        RecordingRecipeLibraryLogger logger = new();
        CurrentUserContext currentUserContext = CreateCurrentUserContext(userId);
        RecipeLibraryService service = new(
            repository,
            cache,
            currentUserContext,
            null,
            logger);

        Recipe? result = await service.GetRecipeByIdAsync(expectedRecipe.Id);

        Assert.Same(expectedRecipe, result);
        Assert.True(repository.GetRecipeByIdAndUserIdWasCalled);
        Assert.Equal(1, cache.SetCallCount);
        Assert.Contains(LogLevel.Warning, logger.Levels);
    }

    [Fact]
    public async Task GetRecipeByIdAsync_WithoutCurrentUser_ShouldBypassCache()
    {
        Recipe expectedRecipe = CreateValidRecipe(userId: null);
        expectedRecipe.Id = 42;
        FakeRecipeRepository repository = new()
        {
            Recipes = [expectedRecipe]
        };
        FakeRecipeCacheService cache = new();
        RecipeLibraryService service = new(
            repository,
            cache,
            null,
            null,
            new RecordingRecipeLibraryLogger());

        Recipe? result = await service.GetRecipeByIdAsync(expectedRecipe.Id);

        Assert.Same(expectedRecipe, result);
        Assert.Equal(0, cache.GetCallCount);
        Assert.Equal(0, cache.SetCallCount);
        Assert.True(repository.GetRecipeByIdWasCalled);
        Assert.False(repository.GetRecipeByIdAndUserIdWasCalled);
    }

    [Fact]
    public async Task UpdateRecipeAsync_WhenUpdateSucceeds_ShouldInvalidateCache()
    {
        const int userId = 7;
        Recipe existingRecipe = CreateValidRecipe(userId);
        existingRecipe.Id = 42;
        Recipe updatedRecipe = CreateValidRecipe(userId);
        updatedRecipe.Id = existingRecipe.Id;
        updatedRecipe.Name = "Updated recipe";
        FakeRecipeRepository repository = new()
        {
            Recipes = [existingRecipe]
        };
        FakeRecipeCacheService cache = new();
        CurrentUserContext currentUserContext = CreateCurrentUserContext(userId);
        RecipeLibraryService service = new(
            repository,
            cache,
            currentUserContext,
            null,
            new RecordingRecipeLibraryLogger());

        RecipeSaveResult result = await service.UpdateRecipeAsync(updatedRecipe);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, cache.RemoveCallCount);
        Assert.Equal(updatedRecipe.Id, cache.RecipeIdPassedToRemove);
        Assert.Equal(AccountUuid, cache.AccountUuidPassedToRemove);
    }

    [Fact]
    public async Task UpdateRecipeAsync_WhenUpdateFails_ShouldNotInvalidateCache()
    {
        const int userId = 7;
        Recipe recipe = CreateValidRecipe(userId);
        recipe.Id = 42;
        FakeRecipeRepository repository = new();
        FakeRecipeCacheService cache = new();
        CurrentUserContext currentUserContext = CreateCurrentUserContext(userId);
        RecipeLibraryService service = new(
            repository,
            cache,
            currentUserContext,
            null,
            new RecordingRecipeLibraryLogger());

        RecipeSaveResult result = await service.UpdateRecipeAsync(recipe);

        Assert.False(result.IsSuccess);
        Assert.Equal(0, cache.RemoveCallCount);
    }

    [Fact]
    public async Task DeleteRecipeAsync_WhenDeleteSucceeds_ShouldInvalidateCache()
    {
        const int userId = 7;
        Recipe recipe = CreateValidRecipe(userId);
        recipe.Id = 42;
        FakeRecipeRepository repository = new()
        {
            Recipes = [recipe]
        };
        FakeRecipeCacheService cache = new();
        CurrentUserContext currentUserContext = CreateCurrentUserContext(userId);
        RecipeLibraryService service = new(
            repository,
            cache,
            currentUserContext,
            null,
            new RecordingRecipeLibraryLogger());

        RecipeSaveResult result = await service.DeleteRecipeAsync(recipe.Id);

        Assert.True(result.IsSuccess);
        Assert.Equal(1, cache.RemoveCallCount);
        Assert.Equal(recipe.Id, cache.RecipeIdPassedToRemove);
        Assert.Equal(AccountUuid, cache.AccountUuidPassedToRemove);
    }

    [Fact]
    public async Task DeleteRecipeAsync_WhenDeleteFails_ShouldNotInvalidateCache()
    {
        const int userId = 7;
        FakeRecipeRepository repository = new();
        FakeRecipeCacheService cache = new();
        CurrentUserContext currentUserContext = CreateCurrentUserContext(userId);
        RecipeLibraryService service = new(
            repository,
            cache,
            currentUserContext,
            null,
            new RecordingRecipeLibraryLogger());

        RecipeSaveResult result = await service.DeleteRecipeAsync(42);

        Assert.False(result.IsSuccess);
        Assert.Equal(0, cache.RemoveCallCount);
    }

    [Fact]
    public async Task UpdateRecipeAsync_WhenCacheInvalidationThrows_ShouldKeepSuccessfulUpdate()
    {
        const int userId = 7;
        Recipe existingRecipe = CreateValidRecipe(userId);
        existingRecipe.Id = 42;
        Recipe updatedRecipe = CreateValidRecipe(userId);
        updatedRecipe.Id = existingRecipe.Id;
        updatedRecipe.Name = "Updated recipe";
        FakeRecipeRepository repository = new()
        {
            Recipes = [existingRecipe]
        };
        FakeRecipeCacheService cache = new()
        {
            ExceptionToThrowOnRemove = new InvalidOperationException("cache invalidation failed")
        };
        RecordingRecipeLibraryLogger logger = new();
        CurrentUserContext currentUserContext = CreateCurrentUserContext(userId);
        RecipeLibraryService service = new(
            repository,
            cache,
            currentUserContext,
            null,
            logger);

        RecipeSaveResult result = await service.UpdateRecipeAsync(updatedRecipe);

        Assert.True(result.IsSuccess);
        Assert.True(repository.UpdateRecipeWasCalled);
        Assert.Equal(1, cache.RemoveCallCount);
        Assert.Contains(LogLevel.Warning, logger.Levels);
    }

    private static CurrentUserContext CreateCurrentUserContext(int userId)
    {
        CurrentUserContext currentUserContext = new();
        currentUserContext.SetCurrentUser(new User
        {
            Id = userId,
            AccountUuid = AccountUuid,
            Email = "ana"
        });

        return currentUserContext;
    }

    private static Recipe CreateValidRecipe(int? userId)
    {
        return new Recipe
        {
            Name = "Banana bread",
            SourceUrl = "https://example.com/banana-bread",
            SavedAt = new DateTime(2026, 1, 1),
            UserId = userId,
            Ingredients = new List<string>
            {
                "2 bananas",
                "2 eggs"
            },
            Steps = new List<string>
            {
                "Mix ingredients.",
                "Bake for 30 minutes."
            }
        };
    }

    private sealed class FakeRecipePhotoDeletionCoordinator : IRecipePhotoDeletionCoordinator
    {
        public bool PrepareSucceeds { get; set; } = true;

        public Exception? ConfirmException { get; set; }

        public bool PrepareWasCalled { get; private set; }

        public bool ConfirmWasCalled { get; private set; }

        public bool RestoreWasCalled { get; private set; }

        public int? PreparedRecipeId { get; private set; }

        public PreparedRecipePhotoDeletionBatch? PreparedBatch
        {
            get;
            private set;
        }

        public PreparedRecipePhotoDeletionBatch? ConfirmedBatch
        {
            get;
            private set;
        }

        public PreparedRecipePhotoDeletionBatch? RestoredBatch
        {
            get;
            private set;
        }

        public PreparedRecipePhotoDeletionBatch? PrepareRecipeDeletion(
            int recipeId)
        {
            PrepareWasCalled = true;
            PreparedRecipeId = recipeId;

            if (!PrepareSucceeds)
            {
                return null;
            }

            PreparedBatch = new PreparedRecipePhotoDeletionBatch(
                recipeId,
                []);
            return PreparedBatch;
        }

        public void ConfirmRecipeDeletion(
            PreparedRecipePhotoDeletionBatch batch)
        {
            ConfirmWasCalled = true;
            ConfirmedBatch = batch;

            if (ConfirmException is not null)
            {
                throw ConfirmException;
            }
        }

        public void RestoreRecipeDeletion(
            PreparedRecipePhotoDeletionBatch batch)
        {
            RestoreWasCalled = true;
            RestoredBatch = batch;
        }
    }

    private sealed class RecordingRecipeLibraryLogger : ILogger<RecipeLibraryService>
    {
        public List<LogLevel> Levels { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull
        {
            return null;
        }

        public bool IsEnabled(LogLevel logLevel)
        {
            return true;
        }

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Levels.Add(logLevel);
        }
    }

    private sealed class ThrowingRecipeCacheService : IRecipeCacheService
    {
        public Task<Recipe?> GetAsync(int recipeId, Guid accountUuid, CancellationToken cancellationToken = default)
        {
            return Task.FromException<Recipe?>(new JsonException("Cached recipe contains malformed JSON."));
        }

        public Task SetAsync(Recipe recipe, Guid accountUuid, CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }

        public Task RemoveAsync(int recipeId, Guid accountUuid, CancellationToken cancellationToken = default)
        {
            return Task.CompletedTask;
        }
    }
}
