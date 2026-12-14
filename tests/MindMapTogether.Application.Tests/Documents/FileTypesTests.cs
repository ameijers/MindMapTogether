using System.IO.Compression;
using System.Text;
using MindMapTogether.Application.Documents;
using MindMapTogether.Domain.Documents;

namespace MindMapTogether.Application.Tests.Documents;

public sealed class FileTypesTests
{
    [Theory]
    [InlineData("%PDF-1.7 something", DocumentFormat.Pdf)]
    [InlineData("\n\n%PDF-1.4", DocumentFormat.Pdf)]
    [InlineData("Just text", DocumentFormat.Text)]
    [InlineData("# A title\n\nMet 🚀 en accenten: é", DocumentFormat.Text)]
    public void Type_comes_from_the_content_and_not_from_the_name(string content, DocumentFormat expected) =>
        FileTypes.Detect(Encoding.UTF8.GetBytes(content), "holiday.docx").ShouldBe(expected);

    [Theory]
    [InlineData("notes.md")]
    [InlineData("NOTES.MARKDOWN")]
    public void Text_with_a_Markdown_name_is_Markdown(string name) =>
        FileTypes.Detect("# Title"u8.ToArray(), name).ShouldBe(DocumentFormat.Markdown);

    [Fact]
    public void Word_and_PowerPoint_are_recognised_by_their_parts()
    {
        FileTypes.Detect(Zip("[Content_Types].xml", "word/document.xml"), "x.txt").ShouldBe(DocumentFormat.Word);
        FileTypes.Detect(Zip("[Content_Types].xml", "ppt/presentation.xml"), null).ShouldBe(DocumentFormat.PowerPoint);
    }

    [Fact]
    public void Files_that_cannot_be_used_are_refused_with_a_reason()
    {
        Refusal([]).ShouldContain("empty");
        Refusal(Zip("[Content_Types].xml", "word/document.xml", "word/vbaProject.bin")).ShouldContain("macros");
        Refusal([0xD0, 0xCF, 0x11, 0xE0, 0xA1, 0xB1, 0x1A, 0xE1]).ShouldContain("password");
        Refusal(Zip("[Content_Types].xml", "xl/workbook.xml")).ShouldContain("not supported");
        Refusal(Zip("photos/one.jpg")).ShouldContain("not supported");
        Refusal([0x50, 0x4B, 0x03, 0x04, 1, 2, 3]).ShouldContain("damaged");
        Refusal([0x4D, 0x5A, 0x90, 0x00, 0x03]).ShouldContain("not supported");
        Refusal([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]).ShouldContain("not supported");
        Refusal(@"{\rtf1 hello}"u8.ToArray()).ShouldContain("not supported");
    }

    [Fact]
    public void Text_is_read_in_the_usual_encodings()
    {
        FileTypes.DecodeText(Encoding.UTF8.GetBytes("café")).ShouldBe("café");
        FileTypes.DecodeText([0xEF, 0xBB, 0xBF, .. "café"u8]).ShouldBe("café");
        FileTypes.DecodeText([0xFF, 0xFE, .. Encoding.Unicode.GetBytes("café")]).ShouldBe("café");
        FileTypes.DecodeText(Encoding.Latin1.GetBytes("café")).ShouldBe("café");
        FileTypes.DecodeText([65, 0, 66]).ShouldBeNull();
    }

    private static string Refusal(byte[] content) =>
        Should.Throw<DocumentProblemException>(() => FileTypes.Detect(content, "report.pdf")).Message;

    private static byte[] Zip(params string[] names)
    {
        using var stream = new MemoryStream();
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var name in names)
            {
                archive.CreateEntry(name);
            }
        }

        return stream.ToArray();
    }
}
