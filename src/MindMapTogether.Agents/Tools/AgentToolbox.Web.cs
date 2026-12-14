using System.ComponentModel;
using System.Text.RegularExpressions;
using MindMapTogether.Agents.Context;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Agents.Tools;

/// <summary>Looking on the internet, when the owner of the map has switched that on.</summary>
internal sealed partial class AgentToolbox
{
    private const int MaxWebQuestionLength = 200;

    private const string InternetIsOff =
        "The internet is switched off for this map. The owner can switch it on in the Documents panel.";

    [Description("Searches the internet. The questions leave this app, so keep them general: no names of people, and nothing copied from the map, the chat or the documents. Every finding has an id such as s1, which you give as the source of what you base on it.")]
    public async Task<string> SearchWebAsync(
        [Description("One to three questions, all in one call. Each one is complete in itself, and names the country or the year when that matters.")]
        IReadOnlyList<string> questions,
        CancellationToken cancellationToken)
    {
        // Looked up again: the owner may have switched it off while the agent was thinking.
        if (await services.Maps.GetAsync(round.TenantId, round.MapId, cancellationToken) is not { } map)
        {
            return MapIsGone;
        }

        if (!services.CanSearchWeb(map))
        {
            return InternetIsOff;
        }

        var asked = questions.Select(UntrustedText.OneLine).Where(question => question.Length > 0)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (asked.Count == 0)
        {
            return "There was no question.";
        }

        if (asked.FirstOrDefault(question => question.Length > MaxWebQuestionLength) is not null)
        {
            return $"A question can have at most {MaxWebQuestionLength} characters. Nothing was searched.";
        }

        if (asked.Any(question => NamesSomebody(question, map)))
        {
            return "A question names somebody or has an e-mail address in it. Ask it in general terms. Nothing was searched.";
        }

        var allowed = round.TakeWebSearches(asked.Count, services.Options.MaxWebSearchesPerRound);
        if (allowed == 0)
        {
            return "You have searched the internet enough for now. Go on with what you have.";
        }

        var found = await Task.WhenAll(asked.Take(allowed).Select(question =>
            services.Web.SearchAsync(round, map.Phase, agent.Id, question, cancellationToken)));
        if (found.All(findings => findings is null))
        {
            return "The internet could not be searched at the moment. Say so, and go on without it.";
        }

        var lines = found.SelectMany(findings => findings ?? [])
            .Select(finding => result.AddPassage(finding, MaxPassageLength)).ToList();
        return lines.Count > 0
            ? round.Untrusted.Wrap(string.Join('\n', lines))
            : "Nothing useful was found on the internet.";
    }

    /// <summary>
    /// A safety net; the instructions already say that names must stay here. A first or last name on its own
    /// counts only with its capital, because names such as Will and Mark are also words.
    /// </summary>
    private static bool NamesSomebody(string question, Map map) =>
        EmailAddress().IsMatch(question)
        || map.Members.Select(member => member.DisplayName?.Trim() ?? "").Any(name =>
            Mentions(question, name, RegexOptions.IgnoreCase)
            || name.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Any(part => part.Length > 2 && char.IsUpper(part[0]) && Mentions(question, part, RegexOptions.None)));

    private static bool Mentions(string question, string name, RegexOptions options) =>
        name.Length > 0 && Regex.IsMatch(
            question, $@"(?<!\w){Regex.Escape(name)}(?!\w)", options | RegexOptions.CultureInvariant);

    [GeneratedRegex(@"\S+@\S+\.\w+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1_000)]
    private static partial Regex EmailAddress();
}
