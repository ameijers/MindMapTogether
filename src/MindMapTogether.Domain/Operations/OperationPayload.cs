using System.Text.Json.Serialization;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Domain.Operations;

public enum OperationType
{
    AddNode,
    UpdateNode,
    MoveNode,
    SetNodePosition,
    DeleteNode,
    AddEdge,
    DeleteEdge,
    MergeNodes,
    SetPriority,
    AcceptSuggestion,
    RejectSuggestion,
    AcceptRun,
    RejectRun,
    SetPhase,
    UpdateOutcome,
    SetOutcomeItem,
    RemoveOutcomeItem,
    Undo,
    AddNodes,
    SetTask,
    SetStyle,
    SetGroup,
    DeleteGroup,
    AddParent,
    RemoveParent,
}

/// <summary>What an operation does. There is exactly one payload type per <see cref="OperationType"/>.</summary>
[JsonPolymorphic(TypeDiscriminatorPropertyName = "kind")]
[JsonDerivedType(typeof(AddNodePayload), nameof(OperationType.AddNode))]
[JsonDerivedType(typeof(UpdateNodePayload), nameof(OperationType.UpdateNode))]
[JsonDerivedType(typeof(MoveNodePayload), nameof(OperationType.MoveNode))]
[JsonDerivedType(typeof(SetNodePositionPayload), nameof(OperationType.SetNodePosition))]
[JsonDerivedType(typeof(DeleteNodePayload), nameof(OperationType.DeleteNode))]
[JsonDerivedType(typeof(AddEdgePayload), nameof(OperationType.AddEdge))]
[JsonDerivedType(typeof(DeleteEdgePayload), nameof(OperationType.DeleteEdge))]
[JsonDerivedType(typeof(MergeNodesPayload), nameof(OperationType.MergeNodes))]
[JsonDerivedType(typeof(SetPriorityPayload), nameof(OperationType.SetPriority))]
[JsonDerivedType(typeof(AcceptSuggestionPayload), nameof(OperationType.AcceptSuggestion))]
[JsonDerivedType(typeof(RejectSuggestionPayload), nameof(OperationType.RejectSuggestion))]
[JsonDerivedType(typeof(AcceptRunPayload), nameof(OperationType.AcceptRun))]
[JsonDerivedType(typeof(RejectRunPayload), nameof(OperationType.RejectRun))]
[JsonDerivedType(typeof(SetPhasePayload), nameof(OperationType.SetPhase))]
[JsonDerivedType(typeof(UpdateOutcomePayload), nameof(OperationType.UpdateOutcome))]
[JsonDerivedType(typeof(SetOutcomeItemPayload), nameof(OperationType.SetOutcomeItem))]
[JsonDerivedType(typeof(RemoveOutcomeItemPayload), nameof(OperationType.RemoveOutcomeItem))]
[JsonDerivedType(typeof(UndoPayload), nameof(OperationType.Undo))]
[JsonDerivedType(typeof(AddNodesPayload), nameof(OperationType.AddNodes))]
[JsonDerivedType(typeof(SetTaskPayload), nameof(OperationType.SetTask))]
[JsonDerivedType(typeof(SetStylePayload), nameof(OperationType.SetStyle))]
[JsonDerivedType(typeof(SetGroupPayload), nameof(OperationType.SetGroup))]
[JsonDerivedType(typeof(DeleteGroupPayload), nameof(OperationType.DeleteGroup))]
[JsonDerivedType(typeof(AddParentPayload), nameof(OperationType.AddParent))]
[JsonDerivedType(typeof(RemoveParentPayload), nameof(OperationType.RemoveParent))]
public abstract record OperationPayload
{
    [JsonIgnore]
    public abstract OperationType Type { get; }

    /// <summary>Existing nodes this payload cannot do without.</summary>
    internal virtual IEnumerable<string> RequiredNodeIds => [];

    /// <summary>Existing cross-links this payload cannot do without.</summary>
    internal virtual IEnumerable<string> RequiredEdgeIds => [];

    internal bool RefersOnlyToActiveItems(MapState state) =>
        RequiredNodeIds.All(id => state.FindActiveNode(id) is not null)
        && RequiredEdgeIds.All(id => state.FindActiveEdge(id) is not null);
}

/// <param name="NodeId">Chosen by the sender, so that a client can show the node before the server confirms it.</param>
/// <param name="BeforeNodeId">Sibling to insert before; null (or no longer a sibling) means last.</param>
public sealed record AddNodePayload(
    string NodeId,
    string ParentId,
    string Label,
    NodeType NodeType = NodeType.Idea,
    string? Body = null,
    IReadOnlyList<SourceRef>? Sources = null,
    Priority? Priority = null,
    IReadOnlyList<string>? Tags = null,
    string? BeforeNodeId = null) : OperationPayload
{
    public override OperationType Type => OperationType.AddNode;
}

/// <summary>
/// Several new nodes in one go, for example a pasted list: one change, which one undo takes back.
/// </summary>
/// <param name="ParentId">Where the list goes.</param>
/// <param name="Nodes">In order. A node's parent is the place of the list or a node earlier in it.</param>
/// <param name="BeforeNodeId">The sibling that the top of the list comes before; null means last.</param>
public sealed record AddNodesPayload(
    string ParentId, IReadOnlyList<NewNode> Nodes, string? BeforeNodeId = null) : OperationPayload
{
    public override OperationType Type => OperationType.AddNodes;

    internal override IEnumerable<string> RequiredNodeIds => [ParentId];
}

/// <param name="ParentId">Null for the top of the list: then it goes below the parent of the whole list.</param>
public sealed record NewNode(string NodeId, string? ParentId, string Label, NodeType NodeType = NodeType.Idea);

/// <summary>Sets the task of an action. The whole task is replaced; null clears it.</summary>
public sealed record SetTaskPayload(string NodeId, NodeTask? Task) : OperationPayload
{
    public override OperationType Type => OperationType.SetTask;

    internal override IEnumerable<string> RequiredNodeIds => [NodeId];
}

/// <summary>Sets the look of a node. The whole style is replaced; null gives the standard look.</summary>
public sealed record SetStylePayload(string NodeId, NodeStyle? Style) : OperationPayload
{
    public override OperationType Type => OperationType.SetStyle;

    internal override IEnumerable<string> RequiredNodeIds => [NodeId];
}

/// <summary>
/// Makes a group of children of one node, or changes it. Its members leave any other group they were in.
/// </summary>
/// <param name="ParentId">The node whose children are in the group.</param>
public sealed record SetGroupPayload(
    string ParentId, string GroupId, string Label, NodeColor Color, IReadOnlyList<string> NodeIds) : OperationPayload
{
    public override OperationType Type => OperationType.SetGroup;

    internal override IEnumerable<string> RequiredNodeIds => [ParentId, .. NodeIds];
}

/// <summary>Removes the frame; its nodes stay where they are.</summary>
public sealed record DeleteGroupPayload(string ParentId, string GroupId) : OperationPayload
{
    public override OperationType Type => OperationType.DeleteGroup;

    internal override IEnumerable<string> RequiredNodeIds => [ParentId];
}

/// <summary>Puts a node under another node too, next to its home parent.</summary>
public sealed record AddParentPayload(string NodeId, string ParentId) : OperationPayload
{
    public override OperationType Type => OperationType.AddParent;

    internal override IEnumerable<string> RequiredNodeIds => [NodeId, ParentId];
}

/// <summary>Takes a node away from under one of its extra parents.</summary>
public sealed record RemoveParentPayload(string NodeId, string ParentId) : OperationPayload
{
    public override OperationType Type => OperationType.RemoveParent;

    internal override IEnumerable<string> RequiredNodeIds => [NodeId];
}

/// <summary>Changes only the fields that are not null. An empty body clears the body.</summary>
public sealed record UpdateNodePayload(
    string NodeId,
    string? Label = null,
    string? Body = null,
    NodeType? NodeType = null,
    IReadOnlyList<SourceRef>? Sources = null,
    IReadOnlyList<string>? Tags = null) : OperationPayload
{
    public override OperationType Type => OperationType.UpdateNode;

    internal override IEnumerable<string> RequiredNodeIds => [NodeId];
}

/// <summary>Moves a branch to another parent, or to another place under the same parent.</summary>
/// <param name="BeforeNodeId">Sibling to insert before; null (or no longer a sibling) means last.</param>
public sealed record MoveNodePayload(string NodeId, string NewParentId, string? BeforeNodeId = null) : OperationPayload
{
    public override OperationType Type => OperationType.MoveNode;

    internal override IEnumerable<string> RequiredNodeIds => [NodeId, NewParentId];
}

/// <param name="Position">Null returns the node to auto-layout.</param>
public sealed record SetNodePositionPayload(string NodeId, Position? Position) : OperationPayload
{
    public override OperationType Type => OperationType.SetNodePosition;

    internal override IEnumerable<string> RequiredNodeIds => [NodeId];
}

/// <summary>Deletes a node with everything below it.</summary>
public sealed record DeleteNodePayload(string NodeId) : OperationPayload
{
    public override OperationType Type => OperationType.DeleteNode;

    internal override IEnumerable<string> RequiredNodeIds => [NodeId];
}

public sealed record AddEdgePayload(string EdgeId, string FromId, string ToId, RelationType Relation) : OperationPayload
{
    public override OperationType Type => OperationType.AddEdge;
}

public sealed record DeleteEdgePayload(string EdgeId) : OperationPayload
{
    public override OperationType Type => OperationType.DeleteEdge;

    internal override IEnumerable<string> RequiredEdgeIds => [EdgeId];
}

/// <summary>Merges nodes into the first one, which gets the new label.</summary>
public sealed record MergeNodesPayload(IReadOnlyList<string> NodeIds, string Label) : OperationPayload
{
    public override OperationType Type => OperationType.MergeNodes;

    internal override IEnumerable<string> RequiredNodeIds => NodeIds;
}

/// <param name="Priority">Null clears the priority.</param>
public sealed record SetPriorityPayload(string NodeId, Priority? Priority) : OperationPayload
{
    public override OperationType Type => OperationType.SetPriority;

    internal override IEnumerable<string> RequiredNodeIds => [NodeId];
}

/// <param name="SuggestionId">Id of a proposed node, cross-link or change.</param>
public sealed record AcceptSuggestionPayload(string SuggestionId) : OperationPayload
{
    public override OperationType Type => OperationType.AcceptSuggestion;
}

/// <param name="SuggestionId">Id of a proposed node, cross-link or change.</param>
public sealed record RejectSuggestionPayload(string SuggestionId) : OperationPayload
{
    public override OperationType Type => OperationType.RejectSuggestion;
}

public sealed record AcceptRunPayload(string RunId) : OperationPayload
{
    public override OperationType Type => OperationType.AcceptRun;
}

public sealed record RejectRunPayload(string RunId) : OperationPayload
{
    public override OperationType Type => OperationType.RejectRun;
}

public sealed record SetPhasePayload(Phase Phase) : OperationPayload
{
    public override OperationType Type => OperationType.SetPhase;
}

/// <summary>
/// Replaces only the sections that are not null. The lists are for agents, and what belongs to people
/// stays in them. People use this for the summary; an empty one gives it back to the Builder.
/// </summary>
public sealed record UpdateOutcomePayload(
    string? Summary = null,
    IReadOnlyList<OutcomeItem>? KeyIdeas = null,
    IReadOnlyList<OutcomeItem>? Decisions = null,
    IReadOnlyList<OutcomeItem>? OpenQuestions = null,
    IReadOnlyList<NextStep>? NextSteps = null) : OperationPayload
{
    public override OperationType Type => OperationType.UpdateOutcome;
}

/// <summary>Adds an item to the outcome, or changes it. From then on it belongs to people.</summary>
/// <param name="ItemId">Chosen by the sender for a new item.</param>
/// <param name="Detail">Not for next steps.</param>
/// <param name="Owner">Only for next steps, as is the due date.</param>
public sealed record SetOutcomeItemPayload(
    OutcomeSection Section,
    string ItemId,
    string Text,
    string? Detail = null,
    string? Owner = null,
    DateOnly? DueDate = null) : OperationPayload
{
    public override OperationType Type => OperationType.SetOutcomeItem;
}

/// <summary>Takes an item out of the outcome. The Builder does not bring it back.</summary>
public sealed record RemoveOutcomeItemPayload(OutcomeSection Section, string ItemId) : OperationPayload
{
    public override OperationType Type => OperationType.RemoveOutcomeItem;
}

/// <param name="OperationId">The operation to undo.</param>
/// <param name="Original">
/// What that operation changed. Filled in by the operation engine from the log, never taken from a
/// client. It is stored with the undo so that the log can be replayed without looking back.
/// </param>
public sealed record UndoPayload(string OperationId, ChangeSet? Original = null) : OperationPayload
{
    public override OperationType Type => OperationType.Undo;
}
