using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;

namespace MindMapTogether.Application.Operations;

/// <summary>What somebody wants to do. The engine decides whether and how it happens.</summary>
/// <param name="TenantId">From the caller's token, never from the client.</param>
/// <param name="Actor">From the caller's token or the agent runtime, never from the client.</param>
/// <param name="ClientOpId">Chosen by the sender, to recognise the result and to make resending safe.</param>
/// <param name="BaseVersion">The map version the sender was looking at.</param>
/// <param name="RunId">The run an agent is working in. Humans do not have one.</param>
public sealed record OperationIntent(
    string TenantId,
    string MapId,
    Actor Actor,
    string? ClientOpId,
    long BaseVersion,
    OperationPayload Payload,
    string? RunId = null)
{
    public OperationType Type => Payload.Type;
}

public abstract record SubmitResult
{
    private SubmitResult()
    {
    }

    /// <param name="IsResend">The sender sent this before; everybody has already been told about it.</param>
    public sealed record Applied(AppliedOperation Operation, bool IsResend = false) : SubmitResult;

    public sealed record Rejected(Rejection Rejection) : SubmitResult;
}
