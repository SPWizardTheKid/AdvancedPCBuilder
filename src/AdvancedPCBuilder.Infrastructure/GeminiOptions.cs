namespace AdvancedPCBuilder.Infrastructure;

/// <summary>
/// Gemini settings read once at startup: <c>Ai:GeminiApiKey</c> (secret: env var <c>Ai__GeminiApiKey</c>, in Docker
/// from GEMINI_API_KEY in .env; locally <c>dotnet user-secrets</c>), <c>Ai:Model</c> and <c>Ai:TimeoutSeconds</c>.
/// Without a key the API still starts; only the AI generator answers 503.
/// </summary>
public sealed record GeminiOptions(string? ApiKey, string Model, int TimeoutSeconds)
{
    public const string BaseAddress = "https://generativelanguage.googleapis.com/";

    public bool IsConfigured => !string.IsNullOrWhiteSpace(ApiKey);

    /// <summary>Throws at startup on a missing model name or a timeout outside 5–300 s, so a typo is seen at once.</summary>
    public static GeminiOptions Parse(string? apiKey, string? model, string? timeoutSeconds)
    {
        if (string.IsNullOrWhiteSpace(model))
        {
            throw new InvalidOperationException("Ai:Model is missing (e.g. \"gemini-3.5-flash-lite\").");
        }

        if (!int.TryParse(timeoutSeconds, out int timeout) || timeout is < 5 or > 300)
        {
            throw new InvalidOperationException($"Ai:TimeoutSeconds must be a whole number from 5 to 300 (was '{timeoutSeconds}').");
        }

        return new GeminiOptions(apiKey?.Trim(), model.Trim(), timeout);
    }
}
