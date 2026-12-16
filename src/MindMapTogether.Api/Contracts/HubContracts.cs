using MindMapTogether.Application.Live;
using MindMapTogether.Domain.Documents;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;

namespace MindMapTogether.Api.Contracts;

/// <summary>
/// What a client gets when it joins a map. Events after <paramref name="Version"/> follow by
/// themselves; everything up to it is in the snapshot and the operation log.
/// </summary>
/// <param name="PresenceId">Identifies this connection in <see cref="PresenceResponse"/>.</param>
/// <param name="Writing">What an agent was already writing, as one piece.</param>
/// <param name="Team">What the agents are doing.</param>
/// <param name="Usage">What the map has cost until now.</param>
/// <param name="Run">What the team is doing by itself; null when it is not.</param>
public sealed record JoinedMapResponse(
    string MapId, long Version, MapRole MyRole, string PresenceId, IReadOnlyList<PresenceResponse> Present,
    ChatMessageDeltaResponse? Writing, TeamStatusResponse Team, MapSettingsResponse Settings, UsageResponse Usage,
    RunResponse? Run);

/// <param name="Speaker">Who has the floor, when the activity is Working.</param>
/// <param name="HasNothingToAdd">The agents have just decided that nobody had to answer.</param>
public sealed record TeamStatusResponse(
    string MapId, TeamActivity Activity, Actor? Speaker, IReadOnlyList<Actor> Next, bool HasNothingToAdd)
{
    public static TeamStatusResponse Idle(string mapId) => new(mapId, TeamActivity.Idle, null, [], false);
}

/// <param name="WebResearchEnabled">Whether the agents may search the internet for this map.</param>
/// <param name="RunBudget">The most that one run of the team can get.</param>
/// <param name="Layout">How the map is drawn, the same for everybody.</param>
/// <param name="SuggestRelations">Whether an agent suggests the relation of a new link.</param>
/// <param name="Reach">How far the agents go.</param>
/// <param name="Brief">The facts about the situation that every agent reads.</param>
/// <param name="AgentModels">The models and thinking the owner chose instead of the defaults.</param>
public sealed record MapSettingsResponse(
    string MapId, bool WebResearchEnabled, decimal RunBudget, decimal MapBudget, MapLayout Layout,
    bool SuggestRelations, AgentReach Reach, string Brief, IReadOnlyList<AgentModelChoice> AgentModels)
{
    public static MapSettingsResponse From(Map map) => new(
        map.Id, map.Settings.WebResearchEnabled, map.Settings.RunBudget, map.Settings.MapBudget,
        map.Settings.Layout, map.Settings.SuggestRelations, map.Settings.Reach, map.Settings.Brief,
        map.Settings.AgentModels ?? []);
}

/// <param name="PresenceId">One per connection: somebody with two browser tabs is there twice.</param>
/// <param name="IsOnline">False when this connection has left the map.</param>
public sealed record PresenceResponse(
    string MapId,
    string PresenceId,
    string UserId,
    string DisplayName,
    bool IsOnline,
    bool IsTyping,
    Position? Cursor,
    IReadOnlyList<string> SelectedNodeIds);

public sealed record OperationRejectedResponse(
    string MapId, string? ClientOpId, RejectionReason Reason, string Message);

/// <summary>
/// A piece of a message that an agent is still writing. The first one is empty: the agent has started.
/// The complete message follows as ChatMessagePosted, with the same id.
/// </summary>
/// <param name="Offset">Position of this piece in the text, to notice that earlier pieces were missed.</param>
/// <param name="IsCancelled">No message will follow; forget what was received.</param>
public sealed record ChatMessageDeltaResponse(
    string MapId, string MessageId, Actor Author, int Offset, string Delta, bool IsCancelled);

/// <param name="Status">Null when the document was deleted.</param>
public sealed record DocumentStatusResponse(string MapId, string DocumentId, DocumentStatus? Status, string? Error);

/// <param name="MapCost">The calculated cost of the map until now.</param>
public sealed record UsageResponse(string MapId, decimal MapCost, string Currency);
