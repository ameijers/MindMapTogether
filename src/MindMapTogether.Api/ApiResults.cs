using MindMapTogether.Application;

namespace MindMapTogether.Api;

/// <summary>Turns the result of a service into an HTTP answer.</summary>
internal static class ApiResults
{
    public static IResult From<T>(ServiceResult<T> result, Func<T, IResult> onSuccess)
        where T : class => result.Status switch
        {
            ServiceStatus.Ok => onSuccess(result.Value!),
            ServiceStatus.NotFound => Problem(StatusCodes.Status404NotFound, result.Error),
            ServiceStatus.Forbidden => Problem(StatusCodes.Status403Forbidden, result.Error),
            _ => Problem(StatusCodes.Status400BadRequest, result.Error),
        };

    public static IResult Problem(int statusCode, string? detail) => Results.Problem(detail, statusCode: statusCode);
}
