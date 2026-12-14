using System.Diagnostics;
using System.Runtime.CompilerServices;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Logging;
using MindMapTogether.Application.Agents;
using MindMapTogether.Application.Cost;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Usage;

namespace MindMapTogether.Agents.Orchestration;

/// <summary>
/// Stores the tokens of every single model call, also of those between tool calls, and refuses a call
/// when a budget is used up. A call that has started is finished, so the total can end a little above a
/// budget. A call that breaks off halfway reports no tokens, so it is missing here although it may cost money.
/// </summary>
internal sealed partial class UsageRecordingChatClient(
    IChatClient inner,
    ICostService costs,
    TimeProvider timeProvider,
    ILogger logger,
    Round round,
    string agentName,
    string deployment,
    Phase phase) : DelegatingChatClient(inner)
{
    public override async Task<ChatResponse> GetResponseAsync(
        IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
    {
        await EnsureBudgetAsync(cancellationToken);
        Activity.Current.Tag(round, phase, agentName);
        var response = await base.GetResponseAsync(messages, options, cancellationToken);
        await RecordAsync(
            response.Usage, CountSearches(response.Messages.SelectMany(message => message.Contents)));
        return response;
    }

    public override async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(
        IEnumerable<ChatMessage> messages,
        ChatOptions? options = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        await EnsureBudgetAsync(cancellationToken);
        Activity.Current.Tag(round, phase, agentName);
        UsageDetails? total = null;
        var searches = 0;
        try
        {
            await foreach (var update in base.GetStreamingResponseAsync(messages, options, cancellationToken))
            {
                foreach (var content in update.Contents.OfType<UsageContent>())
                {
                    total ??= new UsageDetails();
                    total.Add(content.Details);
                }

                searches += CountSearches(update.Contents);

                yield return update;
            }
        }
        finally
        {
            await RecordAsync(total, searches);
        }
    }

    private async Task EnsureBudgetAsync(CancellationToken cancellationToken)
    {
        round.UsedUp ??= round.IsRunBudgetUsedUp
            ? BudgetKind.Run
            : await costs.FindUsedUpAsync(round.Map, round.UserId, cancellationToken);
        if (round.UsedUp is { } kind)
        {
            throw new BudgetUsedUpException(kind);
        }
    }

    /// <summary>The service charges every question that the model sends to the search engine.</summary>
    private static int CountSearches(IEnumerable<AIContent> contents) =>
        contents.OfType<WebSearchToolCallContent>().Sum(call => Math.Max(call.Queries?.Count ?? 0, 1));

    private async Task RecordAsync(UsageDetails? details, int searches)
    {
        if (details is null)
        {
            LogNoUsage(deployment);
            return;
        }

        var now = timeProvider.GetUtcNow();
        round.AddCost(agentName, await costs.RecordAsync(
            round.TenantId,
            new UsageRecord(
                Guid.CreateVersion7(now).ToString(), round.TenantId, round.MapId, round.RunId, round.UserId,
                agentName, deployment, details.InputTokenCount ?? 0, details.CachedInputTokenCount ?? 0,
                details.OutputTokenCount ?? 0, details.ReasoningTokenCount ?? 0, EstimatedCost: null,
                Currency: null, now, Searches: searches > 0 ? searches : null,
                CacheWriteTokens: details.AdditionalCounts?.GetValueOrDefault(ModelUsage.CacheWriteTokens) ?? 0)));
    }

    [LoggerMessage(LogLevel.Warning, "A call to {Deployment} did not report its tokens.")]
    private partial void LogNoUsage(string deployment);
}

/// <summary>An agent wanted to use a model, but there is no money left for it.</summary>
internal sealed class BudgetUsedUpException(BudgetKind kind) : Exception($"The budget is used up: {kind}.")
{
    public BudgetKind Kind { get; } = kind;
}
