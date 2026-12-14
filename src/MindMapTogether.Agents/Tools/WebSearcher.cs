using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using MindMapTogether.Agents.Configuration;
using MindMapTogether.Agents.Context;
using MindMapTogether.Agents.Orchestration;
using MindMapTogether.Application.Agents;
using MindMapTogether.Application.Knowledge;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Agents.Tools;

/// <summary>
/// Searches the internet with the web search of Foundry. That is a separate model call which only gets
/// the question: what people write may leave the region with it, so the map, the chat and the documents
/// are never sent along (ADR 0009).
/// </summary>
internal sealed partial class WebSearcher(
    IChatModelFactory models, ModelConnector connector, AgentRuntimeOptions options, ILogger<WebSearcher> logger)
{
    private const int MaxFindings = 5;
    private const int MaxTitleLength = 120;
    private const int MaxAddressLength = 2_000;

    private static readonly string Instructions = PromptFiles.Read("search-web.md");

    public bool IsAvailable => options.AllowWebSearch && models.IsAvailable;

    /// <summary>Returns null when the search did not work.</summary>
    public async Task<IReadOnlyList<KnowledgePassage>?> SearchAsync(
        Round round, Phase phase, string agentId, string question, CancellationToken cancellationToken)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(options.MaxWebSearchTime);
        try
        {
            using var client = connector.Connect(round, phase, options.LightDeployment, agentId);
            var response = await client.GetResponseAsync(
                [new ChatMessage(ChatRole.System, Instructions), new ChatMessage(ChatRole.User, question)],
                new ChatOptions
                {
                    Tools = [new HostedWebSearchTool()],
                    ToolMode = ChatToolMode.RequireAny,
                    MaxOutputTokens = options.WebSearchMaxOutputTokens,
                    Reasoning = new ReasoningOptions { Effort = ReasoningEffort.Low },
                },
                limit.Token);
            return Read(response.Messages.SelectMany(message => message.Contents).OfType<TextContent>());
        }
        catch (BudgetUsedUpException)
        {
            // The next call of the agent itself ends its turn.
            return null;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Without the question: telemetry does not say what people are working on.
            LogFailed(exception, round.MapId);
            return null;
        }
    }

    /// <summary>One finding per line. A line without a link to a page is worth nothing as a source.</summary>
    internal static IReadOnlyList<KnowledgePassage> Read(IEnumerable<TextContent> contents) =>
        [.. contents.SelectMany(ReadLines).Take(MaxFindings)];

    private static IEnumerable<KnowledgePassage> ReadLines(TextContent content)
    {
        var citations = (content.Annotations ?? []).OfType<CitationAnnotation>()
            .SelectMany(citation => (citation.AnnotatedRegions ?? []).OfType<TextSpanAnnotatedRegion>()
                .Select(region => (Citation: citation, Start: region.StartIndex ?? 0, End: region.EndIndex ?? 0)))
            .Where(item => IsWebAddress(item.Citation.Url))
            .OrderBy(item => item.Start)
            .ToList();
        var start = 0;
        foreach (var line in content.Text.Split('\n'))
        {
            var end = start + line.Length;
            var cited = citations.Where(item => item.Start >= start && item.End <= end && item.Start <= item.End).ToList();
            if (cited.Count > 0 && Clean(line, start, cited) is { Length: > 0 } text)
            {
                var (citation, _, _) = cited[0];
                var site = SiteOf(citation.Url!);
                var title = string.IsNullOrWhiteSpace(citation.Title)
                    ? site
                    : UntrustedText.Cut(citation.Title, MaxTitleLength);
                yield return new KnowledgePassage(
                    text,
                    new SourceRef(
                        SourceKind.Web, DocumentId: string.Empty, title, site, KnowledgePassage.Shorten(text),
                        citation.Url!.AbsoluteUri));
            }

            start = end + 1;
        }
    }

    /// <summary>The line without its links and its bullet.</summary>
    private static string Clean(
        string line, int offset, IReadOnlyList<(CitationAnnotation Citation, int Start, int End)> cited)
    {
        foreach (var (_, start, end) in cited.Reverse())
        {
            // Two pages can have been cited in the same place.
            var from = Math.Min(start - offset, line.Length);
            line = line.Remove(from, Math.Min(end - start, line.Length - from));
        }

        return UntrustedText.OneLine(line.Replace("**", null, StringComparison.Ordinal)).TrimStart('-', '*', '•', ' ');
    }

    private static bool IsWebAddress(Uri? address) =>
        address is { IsAbsoluteUri: true }
        && (address.Scheme == Uri.UriSchemeHttps || address.Scheme == Uri.UriSchemeHttp)
        && address.AbsoluteUri.Length <= MaxAddressLength;

    private static string SiteOf(Uri address) =>
        address.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? address.Host[4..] : address.Host;

    [LoggerMessage(LogLevel.Warning, "The internet could not be searched for map {MapId}.")]
    private partial void LogFailed(Exception exception, string mapId);
}
