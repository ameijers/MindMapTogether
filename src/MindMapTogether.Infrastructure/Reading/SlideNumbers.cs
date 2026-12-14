using System.IO.Compression;
using System.Xml;
using System.Xml.Linq;

namespace MindMapTogether.Infrastructure.Reading;

/// <summary>
/// Content Understanding says where the text of a slide ends, but not which slide it was, and it
/// leaves out slides without text. The file itself tells which ones have text.
/// </summary>
internal static class SlideNumbers
{
    /// <summary>A small file can unpack to something enormous.</summary>
    private const int MaxCharactersPerPart = 10_000_000;

    /// <summary>The numbers of the slides with text, in order. Empty when the file doesn't make it clear.</summary>
    public static IReadOnlyList<int> WithText(byte[] content)
    {
        try
        {
            using var archive = new ZipArchive(new MemoryStream(content, writable: false), ZipArchiveMode.Read);
            var targets = Load(archive, "ppt/_rels/presentation.xml.rels").Descendants()
                .Where(element => element.Name.LocalName == "Relationship")
                .ToDictionary(element => (string?)element.Attribute("Id") ?? "", element => (string?)element.Attribute("Target"));
            var slides = Load(archive, "ppt/presentation.xml").Descendants()
                .Where(element => element.Name.LocalName == "sldId")
                // The other attribute "id" has no namespace.
                .Select(element => element.Attributes()
                    .First(attribute => attribute.Name is { LocalName: "id", NamespaceName: not "" }).Value)
                .Select(id => PathOf(targets[id] ?? ""))
                .ToList();
            return [.. Enumerable.Range(1, slides.Count).Where(number => HasText(Load(archive, slides[number - 1])))];
        }
        catch (Exception exception) when (exception is
            InvalidDataException or XmlException or InvalidOperationException or KeyNotFoundException or ArgumentException)
        {
            return [];
        }
    }

    private static string PathOf(string target) => target.StartsWith('/') ? target[1..] : $"ppt/{target}";

    private static bool HasText(XDocument slide) =>
        slide.Descendants().Any(element => element.Name.LocalName == "t" && !string.IsNullOrWhiteSpace(element.Value));

    private static XDocument Load(ZipArchive archive, string path)
    {
        using var stream = (archive.GetEntry(path) ?? throw new InvalidDataException($"{path} is missing.")).Open();
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit,
            XmlResolver = null,
            MaxCharactersInDocument = MaxCharactersPerPart,
        });
        return XDocument.Load(reader);
    }
}
