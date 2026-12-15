using System.Text.Json;
using MindMapTogether.Application;
using MindMapTogether.Application.Export;

namespace MindMapTogether.Infrastructure.Export;

/// <summary>Writes a map in one of the export formats. Uses no Azure services.</summary>
internal sealed class ExportService : IExportService
{
    private static readonly JsonSerializerOptions Json = new(MapJson.CreateOptions()) { WriteIndented = true };

    public ExportFile Create(MapReport report, ExportFormat format, byte[]? image) => format switch
    {
        ExportFormat.Markdown => new(
            report.FileName("md"), "text/markdown; charset=utf-8", MarkdownExporter.Create(report)),
        ExportFormat.Word => new(
            report.FileName("docx"),
            "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
            WordExporter.Create(report, image)),
        ExportFormat.Json => new(
            report.FileName("json"), "application/json", JsonSerializer.SerializeToUtf8Bytes(MapFile.From(report), Json)),
        ExportFormat.Opml => new(report.FileName("opml"), "text/x-opml; charset=utf-8", OpmlExporter.Create(report)),
        _ => throw new ArgumentOutOfRangeException(nameof(format), format, "This format does not exist."),
    };
}
