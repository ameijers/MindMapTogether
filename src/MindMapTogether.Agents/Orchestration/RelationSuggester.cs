using System.ComponentModel;
using System.Text.Json;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using MindMapTogether.Agents.Configuration;
using MindMapTogether.Agents.Context;
using MindMapTogether.Application;
using MindMapTogether.Application.Agents;
using MindMapTogether.Application.Cost;
using MindMapTogether.Application.Maps;
using MindMapTogether.Application.Security;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Usage;

namespace MindMapTogether.Agents.Orchestration;

/// <param name="Relation">Null when <paramref name="Under"/> is the suggestion.</param>
/// <param name="Reason">One short sentence, for the person who draws the link.</param>
/// <param name="Under">To put the second node below the first one too, instead of a link.</param>
public sealed record RelationSuggestion(RelationType? Relation, string Reason, bool Under = false);

/// <param name="Suggestion">Null when there is none: no models, switched off, no budget, or no clear answer.</param>
public sealed record RelationAnswer(RelationSuggestion? Suggestion);

/// <summary>
/// The Facilitator suggests what a new link means, while the person is choosing. It is only help: the
/// person still chooses, and without an answer the choice works as before.
/// </summary>
public sealed partial class RelationSuggester(
    IMapAuthorization authorization,
    IMapRepository maps,
    IChatModelFactory models,
    ICostService costs,
    AgentRuntimeOptions options,
    TimeProvider timeProvider,
    ILogger<RelationSuggester> logger)
{
    public const int MaxReasonLength = 200;

    private const int MaxLabelLength = 200;

    private const string UnderChoice = "Under";

    private static readonly string Instructions = PromptFiles.Read("suggest-relation.md");

    private static readonly RelationAnswer None = new(Suggestion: null);

    /// <summary>For those who may change the map: only they draw links.</summary>
    public async Task<ServiceResult<RelationAnswer>> SuggestAsync(
        ICurrentUser user, string mapId, string fromId, string toId, CancellationToken cancellationToken)
    {
        if (ServiceResult.Refuse<RelationAnswer>(await authorization.CheckAsync(
                user.TenantId, mapId, user.Actor, MapAccess.Edit, cancellationToken)) is { } refusal)
        {
            return refusal;
        }

        if (await maps.GetAsync(user.TenantId, mapId, cancellationToken) is not { } map
            || await maps.GetStateAsync(user.TenantId, mapId, cancellationToken) is not { } state)
        {
            return ServiceResult.NotFound<RelationAnswer>();
        }

        if (fromId == toId || state.FindActiveNode(fromId) is not { } from || state.FindActiveNode(toId) is not { } to)
        {
            return ServiceResult.Invalid<RelationAnswer>("Choose two different nodes that are on the map.");
        }

        if (!models.IsAvailable || !map.Settings.SuggestRelations
            || await costs.FindUsedUpAsync(map, user.UserId, cancellationToken) is not null)
        {
            return ServiceResult.Ok(None);
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(options.RelationSuggestionTime);
        try
        {
            return ServiceResult.Ok(new RelationAnswer(await AskAsync(map, state, from, to, user, limit.Token)));
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            // Too slow or failed: the person simply chooses without help.
            LogFailed(exception, map.Id);
            return ServiceResult.Ok(None);
        }
    }

    private async Task<RelationSuggestion?> AskAsync(
        Map map, MapState state, Node from, Node to, ICurrentUser user, CancellationToken cancellationToken)
    {
        var untrusted = new UntrustedText();
        var question = $"""
            {untrusted.Explanation}

            The map:
            {untrusted.Wrap($"Title: {Cut(map.Title)}\nGoal: {(map.Goal.Length > 0 ? Cut(map.Goal) : "(not given)")}")}

            The link goes from:
            {untrusted.Wrap(Describe(state, from))}

            to:
            {untrusted.Wrap(Describe(state, to))}

            {(state.CanAddParent(to.Id, from.Id) ? "Under is possible." : "Under is not possible here.")}

            What does the link mean?
            """;

        var deployment = options.LightDeployment;
        using var client = new ChatClientBuilder(models.Create(deployment))
            .UseOpenTelemetry(sourceName: AgentTelemetry.SourceName, configure: telemetry =>
                telemetry.EnableSensitiveData = false)
            .Build();
        var response = await client.GetResponseAsync<RelationChoice>(
            [new ChatMessage(ChatRole.System, Instructions), new ChatMessage(ChatRole.User, question)],
            new ChatOptions
            {
                MaxOutputTokens = options.RelationSuggestionMaxOutputTokens,
                Reasoning = new ReasoningOptions { Effort = ReasoningEffort.Low },
            },
            cancellationToken: cancellationToken);

        await RecordAsync(map, user, deployment, response.Usage);
        if (!TryRead(response, out var choice) || string.IsNullOrWhiteSpace(choice.Reason))
        {
            LogUnreadable(response.FinishReason?.Value);
            return null;
        }

        var reason = UntrustedText.Cut(choice.Reason, MaxReasonLength);
        if (string.Equals(choice.Relation.Trim(), UnderChoice, StringComparison.OrdinalIgnoreCase))
        {
            return state.CanAddParent(to.Id, from.Id) ? new RelationSuggestion(null, reason, Under: true) : null;
        }

        if (!Enum.TryParse<RelationType>(choice.Relation.Trim(), ignoreCase: true, out var relation)
            || !Enum.IsDefined(relation)
            || int.TryParse(choice.Relation, out _))
        {
            LogUnreadable(response.FinishReason?.Value);
            return null;
        }

        return new RelationSuggestion(relation, reason);
    }

    /// <summary>The node with its type and the node above it, which often says what it is about.</summary>
    private static string Describe(MapState state, Node node)
    {
        var parent = node.ParentId is { } parentId ? state.FindActiveNode(parentId) : null;
        return parent is null
            ? $"{node.Type}: {Cut(node.Label)}"
            : $"{node.Type}: {Cut(node.Label)}\nBelow: {Cut(parent.Label)}";
    }

    private static string Cut(string text) => UntrustedText.Cut(text, MaxLabelLength);

    private async Task RecordAsync(Map map, ICurrentUser user, string deployment, UsageDetails? usage)
    {
        if (usage is null)
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        await costs.RecordAsync(map.TenantId, new UsageRecord(
            Guid.CreateVersion7(now).ToString(), map.TenantId, map.Id, RunId: null, user.UserId,
            AgentRegistry.FacilitatorId, deployment, usage.InputTokenCount ?? 0, usage.CachedInputTokenCount ?? 0,
            usage.OutputTokenCount ?? 0, usage.ReasoningTokenCount ?? 0, EstimatedCost: null, Currency: null, now,
            CacheWriteTokens: usage.AdditionalCounts?.GetValueOrDefault(ModelUsage.CacheWriteTokens) ?? 0));
    }

    private static bool TryRead(ChatResponse<RelationChoice> response, out RelationChoice choice)
    {
        try
        {
            return response.TryGetResult(out choice!) && choice is { Relation: not null, Reason: not null };
        }
        catch (JsonException)
        {
            choice = new RelationChoice(string.Empty, string.Empty);
            return false;
        }
    }

    [LoggerMessage(LogLevel.Warning, "The relation for a new link on map {MapId} could not be suggested.")]
    private partial void LogFailed(Exception exception, string mapId);

    [LoggerMessage(LogLevel.Warning, "The suggested relation could not be read (finish reason {FinishReason}).")]
    private partial void LogUnreadable(string? finishReason);
}

internal sealed record RelationChoice(
    [property: Description("RelatedTo, DependsOn, Contradicts, Supports or Under.")] string Relation,
    [property: Description("Why, in one short sentence.")] string Reason);
