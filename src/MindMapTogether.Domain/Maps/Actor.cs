namespace MindMapTogether.Domain.Maps;

/// <summary>Who did something: a person, an agent or the application itself.</summary>
public sealed record Actor(ActorKind Kind, string Id, string DisplayName)
{
    /// <summary>Compares identity only; a display name can change.</summary>
    public bool IsSameAs(Actor other) => Kind == other.Kind && string.Equals(Id, other.Id, StringComparison.Ordinal);
}
