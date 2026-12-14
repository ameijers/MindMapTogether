using MindMapTogether.Domain.Chat;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Agents.Context;

/// <summary>Writes the last part of the chat as text for a model.</summary>
internal static class Transcript
{
    /// <summary>Oldest first. When it gets too long, the oldest messages are left out.</summary>
    public static string Write(
        IReadOnlyList<ChatMessage> messages, MapState state, NodeAliases aliases, int maxTokens)
    {
        var lines = new List<string>();
        var tokensLeft = maxTokens;
        foreach (var message in messages.Reverse().Where(message => message.Kind != MessageKind.System))
        {
            var line = Write(message, state, aliases);
            tokensLeft -= UntrustedText.Tokens(line);
            if (tokensLeft < 0 && lines.Count > 0)
            {
                break;
            }

            lines.Add(line);
        }

        lines.Reverse();
        return lines.Count > 0 ? string.Join('\n', lines) : "(nobody has said anything yet)";
    }

    private static string Write(ChatMessage message, MapState state, NodeAliases aliases)
    {
        var kind = message.Author.Kind == ActorKind.Agent ? "AI agent" : "person";
        var about = message.LinkedNodeIds
            .Select(state.FindActiveNode)
            .OfType<Node>()
            .Select(node => $"{aliases.Of(node.Id)} {UntrustedText.OneLine(node.Label)}")
            .ToList();
        var subject = about.Count > 0 ? $", about {string.Join("; ", about)}" : null;
        var questions = (message.Questions ?? []).Select(question =>
            $"\nAsks: {question.Text}{(question.Options.Count > 0 ? $" ({string.Join(" / ", question.Options)})" : null)}");

        // Indented, so that a text with line breaks cannot look like a message of somebody else.
        var text = (message.Content + string.Concat(questions)).ReplaceLineEndings("\n  ");
        return $"{UntrustedText.OneLine(message.Author.DisplayName)} ({kind}{subject}): {text}";
    }
}
