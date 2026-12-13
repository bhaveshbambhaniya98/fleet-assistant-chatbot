using System.Text.Json;
using Microsoft.Extensions.AI;

namespace FleetAssistant.Api.AI;

/// <summary>
/// Collects the tool calls and results of one answer so they can be stored with the assistant
/// message and replayed in later prompts.
/// </summary>
public class ToolCallLog
{
    public record Entry(string CallId, string Name, Dictionary<string, JsonElement> Arguments, JsonElement? Result);

    /// <summary>Results are already capped at 50 rows by the tools; this guards the stored size.</summary>
    public const int MaxResultChars = 8000;

    private readonly List<Entry> _entries = [];
    private readonly Dictionary<string, int> _byCallId = [];

    public IEnumerable<string> Names => _entries.Select(e => e.Name);

    public void Add(AIContent content)
    {
        switch (content)
        {
            case FunctionCallContent call when !_byCallId.ContainsKey(call.CallId):
                _byCallId[call.CallId] = _entries.Count;
                var args = (call.Arguments ?? new Dictionary<string, object?>())
                    .ToDictionary(a => a.Key, a => JsonSerializer.SerializeToElement(a.Value));
                _entries.Add(new Entry(call.CallId, call.Name, args, null));
                break;
            case FunctionResultContent result when _byCallId.TryGetValue(result.CallId, out var i):
                var json = JsonSerializer.Serialize(result.Result);
                if (json.Length > MaxResultChars) json = JsonSerializer.Serialize(new { error = "Result too large to store." });
                _entries[i] = _entries[i] with { Result = JsonDocument.Parse(json).RootElement.Clone() };
                break;
        }
    }

    /// <summary>JSON for Messages.ToolCalls, or null if no complete call was made.</summary>
    public string? ToJson()
    {
        var complete = _entries.Where(e => e.Result is not null).ToList();
        return complete.Count == 0 ? null : JsonSerializer.Serialize(complete);
    }

    /// <summary>Rebuilds the assistant tool-call message and the tool-result message for a prompt.</summary>
    public static IEnumerable<ChatMessage> ToMessages(string? json)
    {
        if (string.IsNullOrEmpty(json)) yield break;
        var entries = JsonSerializer.Deserialize<List<Entry>>(json);
        if (entries is null || entries.Count == 0) yield break;
        yield return new ChatMessage(ChatRole.Assistant,
            entries.Select(e => (AIContent)new FunctionCallContent(e.CallId, e.Name,
                e.Arguments.ToDictionary(a => a.Key, a => (object?)a.Value))).ToList());
        yield return new ChatMessage(ChatRole.Tool,
            entries.Select(e => (AIContent)new FunctionResultContent(e.CallId, e.Result)).ToList());
    }
}
