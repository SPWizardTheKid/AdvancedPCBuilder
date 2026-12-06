namespace AdvancedPCBuilder.Core.Application;

/// <summary>
/// The AI model (port). It gets one prompt and returns the model's raw text answer; it knows nothing about
/// builds. Everything the answer is checked against (format, catalog, budget, compatibility) is done by
/// <see cref="BuildGeneratorService"/>, so a model answer is never trusted as it is.
/// </summary>
public interface IBuildSuggestionClient
{
    /// <exception cref="AiUnavailableException">
    /// The model cannot be used right now: no API key configured, network error, timeout, quota or server error.
    /// </exception>
    Task<string> SuggestAsync(string prompt, CancellationToken cancellationToken = default);
}

/// <summary>The AI model cannot answer (not configured, unreachable, quota, timeout). The API answers 503.</summary>
public sealed class AiUnavailableException(string message, Exception? innerException = null)
    : Exception(message, innerException);
