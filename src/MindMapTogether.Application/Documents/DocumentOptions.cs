namespace MindMapTogether.Application.Documents;

/// <summary>Limits for documents. They also limit what reading one can cost.</summary>
public sealed class DocumentOptions
{
    public const string Section = "Documents";

    /// <summary>What counts as one page where a format has none. It is also how the service counts.</summary>
    public const int CharactersPerPage = 3_000;

    public int MaxFileMegabytes { get; set; } = 25;

    /// <summary>Of a longer document, only the first pages are read.</summary>
    public int MaxPages { get; set; } = 300;

    public int MaxDocumentsPerMap { get; set; } = 20;

    /// <summary>How many documents are read at the same time.</summary>
    public int Parallel { get; set; } = 2;

    public TimeSpan MaxReadTime { get; set; } = TimeSpan.FromMinutes(10);

    public long MaxFileBytes => MaxFileMegabytes * 1024L * 1024;

    public int MaxTextLength => MaxPages * CharactersPerPage;
}
