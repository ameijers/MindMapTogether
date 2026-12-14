using System.Buffers;
using System.IO.Compression;
using System.Text;
using System.Text.Unicode;
using MindMapTogether.Domain.Documents;

namespace MindMapTogether.Application.Documents;

/// <summary>
/// Recognises a file by what is in it. The name is only used to tell Markdown from plain text, which
/// makes no difference for safety.
/// </summary>
public static class FileTypes
{
    private const string Unsupported =
        "This type of file is not supported. You can add PDF, Word (.docx), PowerPoint (.pptx), Markdown and text files.";

    /// <summary>A PDF may have a few other bytes in front.</summary>
    private const int PdfSearchLength = 1024;

    private const int MaxZipEntries = 20_000;

    /// <summary>Control characters that never occur in text, so not tab, new lines and form feed.</summary>
    private static readonly SearchValues<char> NotText = SearchValues.Create(
        [.. Enumerable.Range(0, 32).Select(code => (char)code).Except(['\t', '\n', '\r', '\f'])]);

    /// <exception cref="DocumentProblemException">This file cannot be used.</exception>
    public static DocumentFormat Detect(byte[] content, string? fileName)
    {
        var bytes = content.AsSpan();
        if (bytes.IsEmpty)
        {
            throw new DocumentProblemException("This file is empty.");
        }

        if (bytes[..Math.Min(bytes.Length, PdfSearchLength)].IndexOf("%PDF-"u8) >= 0)
        {
            return DocumentFormat.Pdf;
        }

        if (bytes.StartsWith("PK\u0003\u0004"u8))
        {
            return DetectOffice(content);
        }

        // The container of old Office files, and of new ones with a password.
        if (bytes is [0xD0, 0xCF, 0x11, 0xE0, ..])
        {
            throw new DocumentProblemException(
                "This Office file is protected with a password or has an old format. Save it without a password "
                + "as .docx or .pptx and add it again.");
        }

        if (bytes.StartsWith(@"{\rtf"u8) || DecodeText(content) is null)
        {
            throw new DocumentProblemException(Unsupported);
        }

        return Path.GetExtension(fileName)?.ToUpperInvariant() is ".MD" or ".MARKDOWN"
            ? DocumentFormat.Markdown
            : DocumentFormat.Text;
    }

    /// <summary>Reads UTF-8, UTF-16 or, when it is neither, Western European text. Null when it is not text.</summary>
    public static string? DecodeText(byte[] content)
    {
        var bytes = content.AsSpan();
        var text = bytes switch
        {
            [0xFF, 0xFE, ..] => Encoding.Unicode.GetString(bytes[2..]),
            [0xFE, 0xFF, ..] => Encoding.BigEndianUnicode.GetString(bytes[2..]),
            [0xEF, 0xBB, 0xBF, ..] => Encoding.UTF8.GetString(bytes[3..]),
            _ => (Utf8.IsValid(bytes) ? Encoding.UTF8 : Encoding.Latin1).GetString(bytes),
        };
        return text.AsSpan().ContainsAny(NotText) ? null : text;
    }

    /// <summary>Only looks at the list of parts; nothing is unpacked.</summary>
    private static DocumentFormat DetectOffice(byte[] content)
    {
        List<string> names;
        try
        {
            using var archive = new ZipArchive(new MemoryStream(content, writable: false), ZipArchiveMode.Read);
            names = [.. archive.Entries.Take(MaxZipEntries).Select(entry => entry.FullName)];
        }
        catch (InvalidDataException exception)
        {
            throw new DocumentProblemException("This file is damaged and cannot be read.", exception);
        }

        if (names.Any(name => name.EndsWith("vbaProject.bin", StringComparison.OrdinalIgnoreCase)))
        {
            throw new DocumentProblemException(
                "Files with macros are not supported. Save it without macros as .docx or .pptx.");
        }

        return names switch
        {
            _ when !Has("[Content_Types].xml") => throw new DocumentProblemException(Unsupported),
            _ when Has("word/document") => DocumentFormat.Word,
            _ when Has("ppt/presentation") => DocumentFormat.PowerPoint,
            _ => throw new DocumentProblemException(Unsupported),
        };

        bool Has(string start) => names.Any(name => name.StartsWith(start, StringComparison.OrdinalIgnoreCase));
    }
}
