using System.Text;
using MindMapTogether.Application.Live;
using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Agents.Orchestration;

/// <summary>
/// Shows people what an agent is writing, in pieces of a few words. What it sends is only a preview;
/// the complete message replaces it. During a run it only collects the text, for the report.
/// </summary>
internal sealed class MessageWriter(
    IMapNotifier notifier, TimeProvider timeProvider, TimeSpan interval, Round round, Actor author)
{
    private readonly StringBuilder _text = new();
    private int _sent;
    private long _sentAt;
    private bool _isNewPart;

    /// <summary>Contains the time, so the message gets its place in the chat when the agent starts.</summary>
    public string MessageId { get; } = Guid.CreateVersion7(timeProvider.GetUtcNow()).ToString();

    public DateTimeOffset StartedAt { get; } = timeProvider.GetUtcNow();

    public string Text => _text.ToString();

    public Task StartAsync() => SendAsync(string.Empty);

    /// <summary>The next text is a new paragraph, because the agent did something else in between.</summary>
    public void StartNewPart() => _isNewPart = _text.Length > 0;

    public async Task AppendAsync(string text)
    {
        if (text.Length == 0)
        {
            return;
        }

        if (_isNewPart)
        {
            _text.Append("\n\n");
            _isNewPart = false;
        }

        _text.Append(text);
        if (timeProvider.GetElapsedTime(_sentAt) >= interval)
        {
            await SendAsync(_text.ToString(_sent, _text.Length - _sent));
        }
    }

    /// <summary>Takes back what people have seen so far: no message will follow.</summary>
    public Task CancelAsync() => round.Work is not null ? Task.CompletedTask : notifier.MessageDeltaAsync(
        new MessageDelta(round.TenantId, round.MapId, MessageId, author, 0, string.Empty, IsCancelled: true));

    private async Task SendAsync(string piece)
    {
        if (round.Work is not null)
        {
            return;
        }

        await notifier.MessageDeltaAsync(new MessageDelta(
            round.TenantId, round.MapId, MessageId, author, _sent, piece));
        _sent += piece.Length;
        _sentAt = timeProvider.GetTimestamp();
    }
}
