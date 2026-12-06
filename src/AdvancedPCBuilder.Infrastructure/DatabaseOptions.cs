namespace AdvancedPCBuilder.Infrastructure;

/// <summary>Which database engine the API uses (configuration key <c>Database:Provider</c>).</summary>
public enum DatabaseProvider
{
    /// <summary>A local file. Tests and the optional <c>dotnet run</c>; schema made by EnsureCreated.</summary>
    Sqlite,

    /// <summary>PostgreSQL server (Docker). Schema made by EF Core migrations (<c>--migrate</c>).</summary>
    Postgres
}

/// <summary>Database settings read once at startup: the provider and its connection string.</summary>
public sealed record DatabaseOptions(DatabaseProvider Provider, string ConnectionString)
{
    /// <summary>
    /// Builds the options from the two configuration values. Throws at startup on a missing or unknown
    /// provider or a missing connection string, so a typo never silently selects the wrong database.
    /// </summary>
    public static DatabaseOptions Parse(string? provider, string? connectionString)
    {
        if (!Enum.TryParse(provider, ignoreCase: true, out DatabaseProvider parsed) || !Enum.IsDefined(parsed))
        {
            throw new InvalidOperationException(
                $"Database:Provider must be '{DatabaseProvider.Sqlite}' or '{DatabaseProvider.Postgres}' (was '{provider}').");
        }

        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("Connection string 'Default' (ConnectionStrings:Default) is missing.");
        }

        return new DatabaseOptions(parsed, connectionString);
    }
}
