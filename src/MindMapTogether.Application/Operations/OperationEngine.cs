using MindMapTogether.Application.Maps;
using MindMapTogether.Application.Security;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;
using MindMapTogether.Domain.Runs;

namespace MindMapTogether.Application.Operations;

/// <summary>
/// The only component that changes maps. Puts all intents for a map in one order, validates them
/// against the latest state and stores the result (README section 14).
/// </summary>
public sealed class OperationEngine(
    IMapAuthorization authorization,
    IMapRepository maps,
    IOperationRepository operations,
    IRunRepository runs,
    TimeProvider timeProvider)
{
    /// <summary>
    /// Each failed attempt means that somebody else's operation was saved, so with a handful of
    /// people and agents on a map this limit is hardly ever reached.
    /// </summary>
    public const int MaxAttempts = 10;

    public async Task<SubmitResult> SubmitAsync(OperationIntent intent, CancellationToken cancellationToken)
    {
        switch (await authorization.CheckAsync(
            intent.TenantId, intent.MapId, intent.Actor, MapAccess.Edit, cancellationToken))
        {
            case AccessDecision.Allowed:
                break;
            case AccessDecision.NotFound:
                return MapNotFound();
            default:
                return Reject(RejectionReason.Forbidden, "You are not allowed to change this map.");
        }

        if (intent.ClientOpId is { Length: 0 or > PayloadLimits.MaxIdLength })
        {
            return Reject(
                RejectionReason.InvalidPayload,
                $"A client operation id must have 1 to {PayloadLimits.MaxIdLength} characters.");
        }

        for (var attempt = 0; attempt < MaxAttempts; attempt++)
        {
            if (await TrySubmitAsync(intent, cancellationToken) is { } result)
            {
                return result;
            }
        }

        return Reject(RejectionReason.ConcurrencyConflict, "The map is changing too fast. Please try again.");
    }

    /// <summary>Returns null when somebody else saved an operation first.</summary>
    private async Task<SubmitResult?> TrySubmitAsync(OperationIntent intent, CancellationToken cancellationToken)
    {
        var state = await maps.GetStateAsync(intent.TenantId, intent.MapId, cancellationToken);
        if (state is null)
        {
            return MapNotFound();
        }

        // After loading the state: a copy that is saved later than this check also changes the version.
        if (intent.ClientOpId is not null
            && await operations.FindByClientOpIdAsync(
                intent.TenantId, intent.MapId, intent.Actor, intent.ClientOpId, cancellationToken) is { } earlier)
        {
            return new SubmitResult.Applied(earlier, IsResend: true);
        }

        if (intent.BaseVersion < 0 || intent.BaseVersion > state.Version)
        {
            return Reject(
                RejectionReason.InvalidBaseVersion, $"Version {intent.BaseVersion} of this map does not exist.");
        }

        AgentRun? run = null;
        if (intent.RunId is not null)
        {
            if (intent.Actor.Kind != ActorKind.Agent)
            {
                return Reject(RejectionReason.ActorNotAllowed, "Only agents can work in a run.");
            }

            run = await runs.GetAsync(intent.TenantId, intent.MapId, intent.RunId, cancellationToken);
            if (run is not { Status: RunStatus.Running })
            {
                return Reject(RejectionReason.RunNotActive, "This run is not active.");
            }
        }

        var payload = intent.Payload;
        if (payload is UndoPayload undo)
        {
            var original = await operations.FindAsync(
                intent.TenantId, intent.MapId, undo.OperationId, cancellationToken);
            if (original is null)
            {
                return Reject(RejectionReason.OperationNotFound, "The operation to undo does not exist.");
            }

            if (!original.Operation.Actor.IsSameAs(intent.Actor))
            {
                return Reject(RejectionReason.NotOwnOperation, "You can only undo your own operations.");
            }

            payload = new UndoPayload(undo.OperationId, original.Changes);
        }

        var operation = new Operation(
            Guid.CreateVersion7(timeProvider.GetUtcNow()).ToString(),
            intent.TenantId,
            intent.MapId,
            state.Version + 1,
            intent.Actor,
            payload,
            SuggestionPolicy.Decide(state, intent.Actor, payload, run),
            intent.RunId,
            intent.ClientOpId,
            timeProvider.GetUtcNow());

        switch (state.Apply(operation))
        {
            case OperationResult.Rejected rejected:
                return new SubmitResult.Rejected(rejected.Rejection);
            case OperationResult.Applied applied:
                var entry = new AppliedOperation(operation, applied.Changes);
                return await operations.TryAppendAsync(
                    intent.TenantId, entry, applied.State, cancellationToken) switch
                {
                    AppendResult.Saved => new SubmitResult.Applied(entry),
                    AppendResult.Conflict => null,
                    _ => Reject(
                        RejectionReason.OperationTooLarge,
                        "This changes too much of the map at once. Please do it in smaller steps."),
                };
            default:
                throw new InvalidOperationException("Unknown operation result.");
        }
    }

    private static SubmitResult.Rejected MapNotFound() =>
        Reject(RejectionReason.MapNotFound, "This map does not exist.");

    private static SubmitResult.Rejected Reject(RejectionReason reason, string message) =>
        new(new Rejection(reason, message));
}
