using MindMapTogether.Application.Security;

namespace MindMapTogether.Application;

public enum ServiceStatus { Ok, Invalid, Forbidden, NotFound }

/// <summary>Result of a request that can be refused for a normal reason.</summary>
/// <param name="Error">Explanation for the caller when the request was refused.</param>
public sealed record ServiceResult<T>(ServiceStatus Status, T? Value, string? Error)
    where T : class;

internal static class ServiceResult
{
    public static ServiceResult<T> Ok<T>(T value)
        where T : class => new(ServiceStatus.Ok, value, null);

    public static ServiceResult<T> Invalid<T>(string error)
        where T : class => new(ServiceStatus.Invalid, null, error);

    public static ServiceResult<T> NotFound<T>()
        where T : class => NotFound<T>("This map does not exist.");

    public static ServiceResult<T> NotFound<T>(string error)
        where T : class => new(ServiceStatus.NotFound, null, error);

    /// <summary>Returns null when access is allowed.</summary>
    public static ServiceResult<T>? Refuse<T>(AccessDecision decision)
        where T : class => decision switch
        {
            AccessDecision.Allowed => null,
            AccessDecision.NotFound => NotFound<T>(),
            _ => new(ServiceStatus.Forbidden, null, "Your role on this map does not allow this."),
        };
}
