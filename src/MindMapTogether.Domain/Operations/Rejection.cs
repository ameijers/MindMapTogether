namespace MindMapTogether.Domain.Operations;

/// <summary>Why an operation was refused.</summary>
/// <param name="Message">Explanation in plain English, suitable for a log or an agent.</param>
public sealed record Rejection(RejectionReason Reason, string Message);

public enum RejectionReason
{
    /// <summary>The map does not exist in this tenant, or the actor does not take part in it.</summary>
    MapNotFound,

    /// <summary>The actor has no permission to change this map.</summary>
    Forbidden,

    /// <summary>The base version is not a version of this map.</summary>
    InvalidBaseVersion,

    /// <summary>Too many others were changing the map at the same time; try again.</summary>
    ConcurrencyConflict,

    /// <summary>The agent run does not exist or is no longer running.</summary>
    RunNotActive,

    /// <summary>This kind of actor may never do this.</summary>
    ActorNotAllowed,

    /// <summary>An agent tried to change the map directly.</summary>
    MustBeProposed,

    /// <summary>The payload itself is wrong: empty, too long or out of range.</summary>
    InvalidPayload,

    /// <summary>The operation changes more than can be saved in one go.</summary>
    OperationTooLarge,

    /// <summary>The id is already used on this map.</summary>
    DuplicateId,

    NodeNotFound,
    EdgeNotFound,
    SuggestionNotFound,
    OperationNotFound,
    OutcomeItemNotFound,

    /// <summary>The central topic cannot be moved, merged or deleted.</summary>
    RootNodeProtected,

    WouldCreateCycle,
    SelfLink,
    DuplicateEdge,

    /// <summary>The change builds on a proposal that has not been accepted yet.</summary>
    DependsOnProposal,

    /// <summary>The item has already been accepted or rejected.</summary>
    NotProposed,

    /// <summary>The run has no open proposals.</summary>
    NothingPending,

    /// <summary>The map has changed so that the proposal no longer fits.</summary>
    SuggestionOutdated,

    /// <summary>Only the actor who did an operation can undo it.</summary>
    NotOwnOperation,

    /// <summary>Later changes build on or replaced what would be undone.</summary>
    UndoConflict,
}
