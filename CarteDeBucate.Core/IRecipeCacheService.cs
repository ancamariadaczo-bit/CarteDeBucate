public interface IRecipeCacheService
{
    Task<Recipe?> GetAsync(int recipeId, Guid accountUuid, CancellationToken cancellationToken = default);

    Task SetAsync(Recipe recipe, Guid accountUuid, CancellationToken cancellationToken = default);

    Task RemoveAsync(int recipeId, Guid accountUuid, CancellationToken cancellationToken = default);
}
