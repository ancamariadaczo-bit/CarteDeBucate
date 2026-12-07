public class FakeRecipeCacheService : IRecipeCacheService
{
    public Recipe? RecipeToReturn { get; set; }

    public Exception? ExceptionToThrowOnGet { get; set; }

    public Exception? ExceptionToThrowOnSet { get; set; }

    public Exception? ExceptionToThrowOnRemove { get; set; }

    public int GetCallCount { get; private set; }

    public int SetCallCount { get; private set; }

    public int RemoveCallCount { get; private set; }

    public int? RecipeIdPassedToGet { get; private set; }

    public Guid? AccountUuidPassedToGet { get; private set; }

    public Recipe? RecipePassedToSet { get; private set; }

    public Guid? AccountUuidPassedToSet { get; private set; }

    public int? RecipeIdPassedToRemove { get; private set; }

    public Guid? AccountUuidPassedToRemove { get; private set; }

    public Task<Recipe?> GetAsync(
        int recipeId,
        Guid accountUuid,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        GetCallCount++;
        RecipeIdPassedToGet = recipeId;
        AccountUuidPassedToGet = accountUuid;

        if (ExceptionToThrowOnGet is not null)
        {
            throw ExceptionToThrowOnGet;
        }

        return Task.FromResult(RecipeToReturn);
    }

    public Task SetAsync(
        Recipe recipe,
        Guid accountUuid,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        SetCallCount++;
        RecipePassedToSet = recipe;
        AccountUuidPassedToSet = accountUuid;

        if (ExceptionToThrowOnSet is not null)
        {
            throw ExceptionToThrowOnSet;
        }

        return Task.CompletedTask;
    }

    public Task RemoveAsync(
        int recipeId,
        Guid accountUuid,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        RemoveCallCount++;
        RecipeIdPassedToRemove = recipeId;
        AccountUuidPassedToRemove = accountUuid;

        if (ExceptionToThrowOnRemove is not null)
        {
            throw ExceptionToThrowOnRemove;
        }

        return Task.CompletedTask;
    }
}
