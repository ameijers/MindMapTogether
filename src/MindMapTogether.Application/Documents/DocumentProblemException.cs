namespace MindMapTogether.Application.Documents;

/// <summary>Something is wrong with the document itself. The message is meant for people.</summary>
public sealed class DocumentProblemException : Exception
{
    public DocumentProblemException()
    {
    }

    public DocumentProblemException(string message)
        : base(message)
    {
    }

    public DocumentProblemException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
