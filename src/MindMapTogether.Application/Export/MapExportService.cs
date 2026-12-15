using MindMapTogether.Application.Maps;
using MindMapTogether.Application.Security;

namespace MindMapTogether.Application.Export;

/// <summary>
/// Exports a map for everybody who can read it, Viewers too: they could copy it anyway. Files are
/// made on request and not stored.
/// </summary>
public sealed class MapExportService(
    IMapAuthorization authorization, IMapRepository maps, IExportService exports, TimeProvider timeProvider)
{
    public const int MaxImageBytes = 10 * 1024 * 1024;

    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

    public async Task<ServiceResult<ExportFile>> ExportAsync(
        ICurrentUser user, string mapId, ExportFormat format, Stream? image, CancellationToken cancellationToken)
    {
        if (!Enum.IsDefined(format))
        {
            return ServiceResult.Invalid<ExportFile>("This format does not exist.");
        }

        var decision = await authorization.CheckAsync(
            user.TenantId, mapId, user.Actor, MapAccess.Read, cancellationToken);
        if (ServiceResult.Refuse<ExportFile>(decision) is { } refusal)
        {
            return refusal;
        }

        byte[]? picture = null;
        if (image is not null)
        {
            picture = await Upload.ReadAtMostAsync(image, MaxImageBytes, cancellationToken);
            if (picture is null)
            {
                return ServiceResult.Invalid<ExportFile>(
                    $"The image of the map is too large. It can be at most {MaxImageBytes / 1024 / 1024} MB.");
            }

            if (picture.Length == 0)
            {
                picture = null;
            }
            else if (!picture.AsSpan().StartsWith(PngSignature))
            {
                return ServiceResult.Invalid<ExportFile>("The image of the map must be a PNG.");
            }
        }

        var map = await maps.GetAsync(user.TenantId, mapId, cancellationToken);
        var state = await maps.GetStateAsync(user.TenantId, mapId, cancellationToken);
        if (map is null || state is null)
        {
            return ServiceResult.NotFound<ExportFile>();
        }

        var report = MapReport.Create(map, state, timeProvider.GetUtcNow());
        return ServiceResult.Ok(exports.Create(report, format, format == ExportFormat.Word ? picture : null));
    }
}
