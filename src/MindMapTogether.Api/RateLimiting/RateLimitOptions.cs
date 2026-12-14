namespace MindMapTogether.Api.RateLimiting;

/// <summary>How much one person can do per minute, over all their browser tabs.</summary>
public sealed class RateLimitOptions
{
    public const string Section = "RateLimits";

    public int RequestsPerMinute { get; set; } = 300;

    /// <summary>Operations, chat messages, joining maps and connecting.</summary>
    public int ChangesPerMinute { get; set; } = 120;

    /// <summary>Adding and reading documents and links, which costs more than other requests.</summary>
    public int DocumentsPerMinute { get; set; } = 20;

    /// <summary>Typing, cursor and selection.</summary>
    public int PresenceUpdatesPerMinute { get; set; } = 1_200;
}
