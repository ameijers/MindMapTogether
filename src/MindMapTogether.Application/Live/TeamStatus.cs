using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Application.Live;

public enum TeamActivity
{
    /// <summary>It is up to the people.</summary>
    Idle,

    /// <summary>The agents have read something, and wait until everybody has finished talking.</summary>
    Waiting,

    /// <summary>The Facilitator decides who answers.</summary>
    Choosing,

    /// <summary>An agent has the floor.</summary>
    Working,
}

/// <summary>What the agents are doing on a map right now, so that people know whose turn it is.</summary>
/// <param name="Speaker">Who has the floor; null unless somebody is working.</param>
/// <param name="Next">Who speaks after that.</param>
/// <param name="HasNothingToAdd">The agents are ready, and decided that nobody had to answer.</param>
public sealed record TeamStatus(
    string TenantId,
    string MapId,
    TeamActivity Activity,
    Actor? Speaker = null,
    IReadOnlyList<Actor>? Next = null,
    bool HasNothingToAdd = false);
