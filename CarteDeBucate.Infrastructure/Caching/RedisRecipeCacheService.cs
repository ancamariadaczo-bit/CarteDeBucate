using System.Text.Json;
using Microsoft.Extensions.Caching.Distributed;

public class RedisRecipeCacheService : IRecipeCacheService
{
    private static readonly TimeSpan CacheDuration = TimeSpan.FromMinutes(30);

    private readonly IDistributedCache _cache;

    private readonly string _keyPrefix;

    public RedisRecipeCacheService(IDistributedCache cache, string environment, Guid bootNamespace)
    {
        _cache = cache;
        _keyPrefix = $"recipe:{environment}:{bootNamespace:D}";
    }

    public async Task<Recipe?> GetAsync(int recipeId, Guid accountUuid, CancellationToken cancellationToken = default)
    {
        string key = GetCacheKey(recipeId, accountUuid);

        string? json = await _cache.GetStringAsync(key, cancellationToken);

        if (json == null)
        {
            return null;
        }

        return JsonSerializer.Deserialize<Recipe>(json);
    }

    public async Task SetAsync(Recipe recipe, Guid accountUuid, CancellationToken cancellationToken = default)
    {
        string key = GetCacheKey(recipe.Id, accountUuid);

        string json = JsonSerializer.Serialize(recipe);

        var options = new DistributedCacheEntryOptions
        {
            AbsoluteExpirationRelativeToNow = CacheDuration,
        };

        await _cache.SetStringAsync(key, json, options, cancellationToken);
    }

    public async Task RemoveAsync(int recipeId, Guid accountUuid, CancellationToken cancellationToken = default)
    {
        string key = GetCacheKey(recipeId, accountUuid);

        await _cache.RemoveAsync(key, cancellationToken);
    }

    private string GetCacheKey(int recipeId, Guid accountUuid)
    {
        return $"{_keyPrefix}:{accountUuid:D}:{recipeId}";
    }
}
