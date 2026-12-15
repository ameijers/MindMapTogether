using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using MindMapTogether.Application.Export;

namespace MindMapTogether.Infrastructure.Export;

/// <summary>The outline in OPML 2.0, which most mind-map and outliner tools can open.</summary>
internal static class OpmlExporter
{
    public static byte[] Create(MapReport report)
    {
        var document = new XDocument(
            new XDeclaration("1.0", "utf-8", null),
            new XElement(
                "opml",
                new XAttribute("version", "2.0"),
                new XElement(
                    "head",
                    new XElement("title", ExportText.Line(report.Map.Title)),
                    new XElement(
                        "dateCreated",
                        report.CreatedAt.ToUniversalTime().ToString("r", CultureInfo.InvariantCulture))),
                new XElement("body", Outline(report.Root))));

        using var stream = new MemoryStream();
        using (var writer = XmlWriter.Create(
            stream, new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = true }))
        {
            document.Save(writer);
        }

        return stream.ToArray();
    }

    private static XElement Outline(ReportNode node)
    {
        var element = new XElement("outline", new XAttribute("text", ExportText.Line(node.Node.Label)));

        // "_note" is not in the standard, but it is how most outliners keep the text below an item.
        var note = string.Join(
            "\n\n",
            new[]
            {
                ExportText.Kind(node.Node), ExportText.Task(node.Node), ExportText.Tags(node.Node), ExportText.AlsoUnder(node),
                MarkdownText.Plain(node.Node.Body),
            }
                .Where(part => !string.IsNullOrWhiteSpace(part)));
        if (note.Length > 0)
        {
            element.Add(new XAttribute("_note", note));
        }

        element.Add(node.ChildrenByGroup().Select(run => run.Group is null
            ? (object)run.Nodes.Select(Outline)
            : new XElement("outline", new XAttribute("text", ExportText.Group(run.Group)), run.Nodes.Select(Outline))));
        return element;
    }
}
