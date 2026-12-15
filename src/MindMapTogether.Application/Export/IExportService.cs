namespace MindMapTogether.Application.Export;

public enum ExportFormat { Markdown, Word, Json, Opml }

public sealed record ExportFile(string FileName, string ContentType, byte[] Content);

/// <summary>Writes a map as a file. Uses no models, so an export costs nothing.</summary>
public interface IExportService
{
    /// <param name="image">A PNG of the map, only used in a Word report.</param>
    ExportFile Create(MapReport report, ExportFormat format, byte[]? image);
}
