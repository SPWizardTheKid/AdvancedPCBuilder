using System.Net.Http.Json;
using AdvancedPCBuilder.Core.Application;

namespace AdvancedPCBuilder.Infrastructure;

/// <summary>
/// <see cref="IBuildSuggestionClient"/> for Google Gemini (REST API "generateContent", plain HttpClient, no SDK).
/// Sends the prompt, asks for a JSON answer (responseMimeType) and returns the model's text unchanged:
/// checking that text is the job of <see cref="BuildGeneratorService"/>. Every reason the model cannot be used
/// (no key, network, timeout, HTTP error such as 429 quota) becomes <see cref="AiUnavailableException"/> → 503.
/// The key is sent in the "x-goog-api-key" header, never in the URL (URLs end up in logs).
/// </summary>
public sealed class GeminiBuildSuggestionClient : IBuildSuggestionClient
{
    private readonly HttpClient _http;
    private readonly GeminiOptions _options;

    /// <param name="http">Created by IHttpClientFactory with <see cref="GeminiOptions.BaseAddress"/> and the timeout.</param>
    public GeminiBuildSuggestionClient(HttpClient http, GeminiOptions options)
    {
        _http = http;
        _options = options;
    }

    public async Task<string> SuggestAsync(string prompt, CancellationToken cancellationToken = default)
    {
        if (!_options.IsConfigured)
        {
            throw new AiUnavailableException(
                "The AI generator is not configured: set GEMINI_API_KEY in .env (configuration key Ai:GeminiApiKey).");
        }

        var body = new
        {
            contents = new[] { new { role = "user", parts = new[] { new { text = prompt } } } },
            generationConfig = new { responseMimeType = "application/json" }
        };
        using var request = new HttpRequestMessage(HttpMethod.Post, $"v1beta/models/{_options.Model}:generateContent")
        {
            Content = JsonContent.Create(body)
        };
        request.Headers.Add("x-goog-api-key", _options.ApiKey);

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, cancellationToken);
        }
        catch (HttpRequestException exception)
        {
            throw new AiUnavailableException("Gemini could not be reached.", exception);
        }
        catch (TaskCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            // The HttpClient timeout, not the caller cancelling the request.
            throw new AiUnavailableException($"Gemini did not answer within {_options.TimeoutSeconds} s.", exception);
        }

        using (response)
        {
            if (!response.IsSuccessStatusCode)
            {
                throw new AiUnavailableException(
                    $"Gemini answered HTTP {(int)response.StatusCode} ({response.ReasonPhrase}) for model '{_options.Model}'.");
            }

            GenerateContentResponse? answer = await response.Content.ReadFromJsonAsync<GenerateContentResponse>(cancellationToken);

            // No candidate (e.g. blocked by a safety filter) → empty text: the generator treats it as an invalid answer.
            IEnumerable<string?> texts = answer?.Candidates?.FirstOrDefault()?.Content?.Parts?.Select(part => part.Text) ?? [];
            return string.Concat(texts);
        }
    }

    // Only the fields of the Gemini answer that are used: candidates[0].content.parts[*].text
    private sealed record GenerateContentResponse(List<Candidate>? Candidates);

    private sealed record Candidate(Content? Content);

    private sealed record Content(List<Part>? Parts);

    private sealed record Part(string? Text);
}
