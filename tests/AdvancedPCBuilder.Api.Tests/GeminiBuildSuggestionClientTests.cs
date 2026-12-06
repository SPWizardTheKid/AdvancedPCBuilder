using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using AdvancedPCBuilder.Core.Application;
using AdvancedPCBuilder.Infrastructure;

namespace AdvancedPCBuilder.Api.Tests;

/// <summary>
/// The Gemini client against a fake HTTP handler (no network): what it sends, how it reads the answer, and that
/// every failure becomes AiUnavailableException (→ 503). Plus the startup checks of the AI settings.
/// </summary>
public class GeminiBuildSuggestionClientTests
{
    private static readonly GeminiOptions Options = new(ApiKey: "test-key", Model: "gemini-test", TimeoutSeconds: 30);

    private static (GeminiBuildSuggestionClient Client, FakeHandler Handler) Create(
        HttpStatusCode status, string responseBody, GeminiOptions? options = null)
    {
        var handler = new FakeHandler(status, responseBody);
        var http = new HttpClient(handler) { BaseAddress = new Uri(GeminiOptions.BaseAddress) };
        return (new GeminiBuildSuggestionClient(http, options ?? Options), handler);
    }

    [Fact]
    public async Task SendsThePromptWithJsonMode_KeyInHeaderNotUrl_AndReturnsTheText()
    {
        const string answer = """{"candidates":[{"content":{"parts":[{"text":"{\"build\":"},{"text":"null}"}]}}]}""";
        var (client, handler) = Create(HttpStatusCode.OK, answer);

        string text = await client.SuggestAsync("my prompt");

        Assert.Equal("{\"build\":null}", text);   // all text parts joined
        HttpRequestMessage request = handler.Request!;
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://generativelanguage.googleapis.com/v1beta/models/gemini-test:generateContent", request.RequestUri!.ToString());
        Assert.Equal("test-key", Assert.Single(request.Headers.GetValues("x-goog-api-key")));
        Assert.DoesNotContain("test-key", request.RequestUri.ToString());
        JsonNode body = JsonNode.Parse(handler.Body!)!;
        Assert.Equal("my prompt", (string?)body["contents"]![0]!["parts"]![0]!["text"]);
        Assert.Equal("application/json", (string?)body["generationConfig"]!["responseMimeType"]);
    }

    [Fact]
    public async Task AnswerWithoutCandidates_ReturnsEmptyText()
    {
        var (client, _) = Create(HttpStatusCode.OK, """{"promptFeedback":{"blockReason":"SAFETY"}}""");

        Assert.Equal("", await client.SuggestAsync("prompt"));
    }

    [Theory]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task HttpError_IsAiUnavailable(HttpStatusCode status)
    {
        var (client, _) = Create(status, """{"error":{"message":"quota"}}""");

        await Assert.ThrowsAsync<AiUnavailableException>(() => client.SuggestAsync("prompt"));
    }

    [Fact]
    public async Task NetworkError_IsAiUnavailable()
    {
        var http = new HttpClient(new FailingHandler()) { BaseAddress = new Uri(GeminiOptions.BaseAddress) };
        var client = new GeminiBuildSuggestionClient(http, Options);

        await Assert.ThrowsAsync<AiUnavailableException>(() => client.SuggestAsync("prompt"));
    }

    [Fact]
    public async Task NoApiKey_IsAiUnavailable_WithoutAnyHttpCall()
    {
        var (client, handler) = Create(HttpStatusCode.OK, "{}", Options with { ApiKey = "" });

        await Assert.ThrowsAsync<AiUnavailableException>(() => client.SuggestAsync("prompt"));
        Assert.Null(handler.Request);
    }

    [Theory]
    [InlineData(null, "60")]
    [InlineData("gemini-3.5-flash-lite", "4")]
    [InlineData("gemini-3.5-flash-lite", "abc")]
    public void InvalidGeminiSettings_FailAtStartup(string? model, string timeout)
    {
        Assert.Throws<InvalidOperationException>(() => GeminiOptions.Parse("key", model, timeout));
    }

    [Theory]
    [InlineData("0")]
    [InlineData("6")]
    [InlineData(null)]
    public void InvalidMaxAttempts_FailsAtStartup(string? maxAttempts)
    {
        Assert.Throws<InvalidOperationException>(() => BuildGeneratorSettings.Parse(maxAttempts));
    }

    [Fact]
    public void MissingKey_IsAllowed_TheApiStartsWithoutAi()
    {
        GeminiOptions options = GeminiOptions.Parse(null, "gemini-3.5-flash-lite", "60");

        Assert.False(options.IsConfigured);
    }

    private sealed class FakeHandler(HttpStatusCode status, string responseBody) : HttpMessageHandler
    {
        public HttpRequestMessage? Request { get; private set; }

        public string? Body { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Request = request;
            Body = request.Content is null ? null : await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(status) { Content = new StringContent(responseBody, Encoding.UTF8, "application/json") };
        }
    }

    private sealed class FailingHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            throw new HttpRequestException("No route to host.");
    }
}
