namespace AdvancedPCBuilder.Infrastructure;

/// <summary>
/// Cache settings read once at startup: <c>Cache:Enabled</c> (env var <c>Cache__Enabled</c>) and the Redis
/// address <c>ConnectionStrings:Redis</c> (env var <c>ConnectionStrings__Redis</c>, e.g. "redis:6379").
/// Off (the default in appsettings.json): the catalog and the settings are read from the database on every request.
/// </summary>
public sealed record CacheOptions(bool Enabled, string? RedisConnectionString)
{
    /// <summary>
    /// Throws at startup on a value that is not "true"/"false", or when the cache is on but the Redis address
    /// is missing, so a typo never silently turns the cache off (or on without a server).
    /// A missing <c>Cache:Enabled</c> means off.
    /// </summary>
    public static CacheOptions Parse(string? enabled, string? redisConnectionString)
    {
        bool isEnabled = false;
        if (!string.IsNullOrWhiteSpace(enabled) && !bool.TryParse(enabled, out isEnabled))
        {
            throw new InvalidOperationException($"Cache:Enabled must be 'true' or 'false' (was '{enabled}').");
        }

        if (isEnabled && string.IsNullOrWhiteSpace(redisConnectionString))
        {
            throw new InvalidOperationException(
                "Cache:Enabled is true, but the Redis connection string (ConnectionStrings:Redis) is missing.");
        }

        return new CacheOptions(isEnabled, redisConnectionString);
    }
}
