using MindMapTogether.Application.Security;
using MindMapTogether.Domain.Chat;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;

namespace MindMapTogether.Application.Chat;

/// <param name="ClientMessageId">Chosen by the sender, to recognise the result and to make resending safe.</param>
public sealed record NewChatMessage(
    string ClientMessageId,
    string Content,
    IReadOnlyList<string>? Mentions = null,
    IReadOnlyList<string>? LinkedNodeIds = null);

/// <param name="IsNew">False when the message had been sent before.</param>
public sealed record PostedMessage(ChatMessage Message, bool IsNew);

/// <param name="Id">Chosen when the agent starts writing, so it also identifies the pieces sent before the message.</param>
/// <param name="CreatedAt">When the agent started writing.</param>
public sealed record NewAgentMessage(
    string Id,
    MessageKind Kind,
    string Content,
    string RunId,
    DateTimeOffset CreatedAt,
    IReadOnlyList<string>? LinkedNodeIds = null,
    IReadOnlyList<HumanQuestion>? Questions = null,
    decimal? Cost = null,
    Checkpoint? Checkpoint = null);

/// <summary>The group chat of a map. Everybody who can read the map can also chat.</summary>
public sealed class ChatService(IMapAuthorization authorization, IChatRepository messages, TimeProvider timeProvider)
{
    public const int MaxContentLength = 4_000;
    public const int MaxMentions = 20;
    public const int MaxLinkedNodes = 100;
    public const int MaxPageSize = 100;

    private static readonly Actor Application = new(ActorKind.System, "system", "MindMapTogether");

    public async Task<ServiceResult<PostedMessage>> PostAsync(
        ICurrentUser user, string mapId, NewChatMessage message, CancellationToken cancellationToken)
    {
        var decision = await authorization.CheckAsync(
            user.TenantId, mapId, user.Actor, MapAccess.Read, cancellationToken);
        if (ServiceResult.Refuse<PostedMessage>(decision) is { } refusal)
        {
            return refusal;
        }

        if (Validate(message) is { } error)
        {
            return ServiceResult.Invalid<PostedMessage>(error);
        }

        var now = timeProvider.GetUtcNow();
        var candidate = new ChatMessage(
            Guid.CreateVersion7(now).ToString(), user.TenantId, mapId, user.Actor, MessageKind.Message,
            message.Content.Trim(), message.Mentions ?? [], message.LinkedNodeIds ?? [], RunId: null,
            message.ClientMessageId, now);

        var saved = await messages.AddAsync(user.TenantId, candidate, cancellationToken);
        return ServiceResult.Ok(new PostedMessage(saved, saved.Id == candidate.Id));
    }

    /// <summary>Posts as an agent. Refused when the agent is switched off for this map.</summary>
    public async Task<ServiceResult<PostedMessage>> PostAsAgentAsync(
        string tenantId, string mapId, Actor agent, NewAgentMessage message, CancellationToken cancellationToken)
    {
        var decision = await authorization.CheckAsync(tenantId, mapId, agent, MapAccess.Read, cancellationToken);
        if (ServiceResult.Refuse<PostedMessage>(decision) is { } refusal)
        {
            return refusal;
        }

        var content = message.Content.Trim();
        if (content.Length == 0)
        {
            return ServiceResult.Invalid<PostedMessage>("A message cannot be empty.");
        }

        // A model does not count characters, so a text that is too long is cut instead of lost.
        var saved = await messages.AddAsync(
            tenantId,
            new ChatMessage(
                message.Id, tenantId, mapId, agent, message.Kind,
                content.Length > MaxContentLength ? content[..MaxContentLength] : content,
                Mentions: [], [.. (message.LinkedNodeIds ?? []).Take(MaxLinkedNodes)], message.RunId,
                ClientMessageId: null, message.CreatedAt, message.Questions, DocumentId: null, message.Cost,
                message.Checkpoint),
            cancellationToken);
        return ServiceResult.Ok(new PostedMessage(saved, IsNew: true));
    }

    /// <summary>The end of a run, when there is no Facilitator to tell about it.</summary>
    public Task<ChatMessage> PostCheckpointAsync(
        string tenantId, string mapId, string content, string runId, Checkpoint checkpoint,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        return messages.AddAsync(
            tenantId,
            new ChatMessage(
                Guid.CreateVersion7(now).ToString(), tenantId, mapId, Application, MessageKind.Checkpoint, content,
                Mentions: [], LinkedNodeIds: [], runId, ClientMessageId: null, now, Checkpoint: checkpoint),
            cancellationToken);
    }

    /// <summary>A short notice from the application itself.</summary>
    /// <param name="documentId">The document that it is about, if any.</param>
    public Task<ChatMessage> PostNoticeAsync(
        string tenantId, string mapId, string content, string? runId, CancellationToken cancellationToken,
        string? documentId = null)
    {
        var now = timeProvider.GetUtcNow();
        return messages.AddAsync(
            tenantId,
            new ChatMessage(
                Guid.CreateVersion7(now).ToString(), tenantId, mapId, Application, MessageKind.System, content,
                Mentions: [], LinkedNodeIds: [], runId, ClientMessageId: null, now,
                DocumentId: documentId),
            cancellationToken);
    }

    public async Task<ServiceResult<IReadOnlyList<ChatMessage>>> GetLatestAsync(
        ICurrentUser user, string mapId, string? before, int count, CancellationToken cancellationToken)
    {
        var decision = await authorization.CheckAsync(
            user.TenantId, mapId, user.Actor, MapAccess.Read, cancellationToken);
        if (ServiceResult.Refuse<IReadOnlyList<ChatMessage>>(decision) is { } refusal)
        {
            return refusal;
        }

        if (count is < 1 or > MaxPageSize)
        {
            return ServiceResult.Invalid<IReadOnlyList<ChatMessage>>($"Ask for 1 to {MaxPageSize} messages at a time.");
        }

        return ServiceResult.Ok(await messages.GetLatestAsync(user.TenantId, mapId, before, count, cancellationToken));
    }

    private static string? Validate(NewChatMessage message)
    {
        if (!IsId(message.ClientMessageId))
        {
            return $"A client message id must have 1 to {PayloadLimits.MaxIdLength} characters.";
        }

        if (string.IsNullOrWhiteSpace(message.Content) || message.Content.Trim().Length > MaxContentLength)
        {
            return $"A message must have 1 to {MaxContentLength} characters.";
        }

        if (message.Mentions?.Count > MaxMentions || message.LinkedNodeIds?.Count > MaxLinkedNodes)
        {
            return $"A message can have at most {MaxMentions} mentions and {MaxLinkedNodes} linked nodes.";
        }

        return (message.Mentions ?? []).Concat(message.LinkedNodeIds ?? []).All(IsId)
            ? null
            : $"Mentions and linked nodes must be ids of 1 to {PayloadLimits.MaxIdLength} characters.";
    }

    private static bool IsId(string? id) => !string.IsNullOrWhiteSpace(id) && id.Length <= PayloadLimits.MaxIdLength;
}
