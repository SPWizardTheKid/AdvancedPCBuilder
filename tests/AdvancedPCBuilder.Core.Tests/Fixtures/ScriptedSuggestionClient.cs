using System.Text.Json;
using AdvancedPCBuilder.Core.Application;

namespace AdvancedPCBuilder.Core.Tests.Fixtures;

/// <summary>
/// A fake AI model: returns prepared answers in order and remembers every prompt it received.
/// Makes the generator's handling of good and bad answers reproducible without a real model.
/// </summary>
public sealed class ScriptedSuggestionClient : IBuildSuggestionClient
{
    private readonly Queue<string> _answers;

    public ScriptedSuggestionClient(params string[] answers)
    {
        _answers = new Queue<string>(answers);
    }

    public List<string> Prompts { get; } = [];

    public Task<string> SuggestAsync(string prompt, CancellationToken cancellationToken = default)
    {
        Prompts.Add(prompt);
        if (_answers.Count == 0)
        {
            throw new InvalidOperationException("The test did not prepare enough answers.");
        }

        return Task.FromResult(_answers.Dequeue());
    }

    /// <summary>A well-formed model answer: { "build": {...}, "explanation": "..." }.</summary>
    public static string Answer(BuildRequest build, string explanation = "Fits the purpose.") =>
        JsonSerializer.Serialize(new { build, explanation }, BuildPrompt.Json);
}
