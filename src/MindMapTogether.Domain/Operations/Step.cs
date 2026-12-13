using System.Diagnostics.CodeAnalysis;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Domain.Operations;

/// <summary>Outcome of one rule: either the new state or the reason why not.</summary>
internal readonly record struct Step(MapState? State, Rejection? Rejection)
{
    [MemberNotNullWhen(true, nameof(State))]
    [MemberNotNullWhen(false, nameof(Rejection))]
    public bool Succeeded => State is not null;

    public static implicit operator Step(MapState state) => new(state, null);

    public static implicit operator Step(Rejection rejection) => new(null, rejection);

    public static Step Reject(RejectionReason reason, string message) => new Rejection(reason, message);
}
