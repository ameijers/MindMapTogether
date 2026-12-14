using System.ComponentModel;
using MindMapTogether.Agents.Context;
using MindMapTogether.Application.Chat;
using MindMapTogether.Domain.Chat;
using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;

namespace MindMapTogether.Agents.Tools;

/// <summary>Taking part in the conversation, next to writing a message.</summary>
internal sealed partial class AgentToolbox
{
    private const int MaxQuestions = 3;
    private const int MaxOptions = 4;
    private const int MaxQuestionLength = 300;
    private const int MaxOptionLength = 80;

    [Description("Suggests to go to another phase. People confirm it.")]
    public Task<string> SetPhaseAsync(
        [Description("The phase to go to.")] Phase phase, CancellationToken cancellationToken) =>
        SuggestAsync(
            async state =>
            {
                if (state.Phase == phase)
                {
                    return $"The map is already in the phase {phase}.";
                }

                return HasOpen<SetPhasePayload>(state, _ => true)
                    ? "A change of phase has already been suggested. People have not decided yet."
                    : await ProposeAsync(state, new SetPhasePayload(phase), cancellationToken) ?? Suggested;
            },
            cancellationToken);

    [Description("Lets the group know that you have something to add, without interrupting. Only when you have no full answer to give.")]
    public async Task<string> RaiseHandAsync(
        [Description("What you would like to say, in one or two sentences.")] string summary,
        CancellationToken cancellationToken)
    {
        if (result.HasRaisedHand)
        {
            return "Your hand is already up.";
        }

        var now = services.TimeProvider.GetUtcNow();
        var posted = await services.Chat.PostAsAgentAsync(
            round.TenantId, round.MapId, agent.Actor,
            new NewAgentMessage(
                Guid.CreateVersion7(now).ToString(), MessageKind.HandRaise, summary, round.RunId, now),
            cancellationToken);
        if (posted.Value is not { } message)
        {
            return posted.Error!;
        }

        result.HasRaisedHand = true;
        await services.Notifier.MessagePostedAsync(message.Message);
        return "Your hand is up. Write nothing else.";
    }

    [Description("Asks the people one to three questions. They appear below your chat message. Call this once.")]
    public string AskHumans(
        [Description("The questions, the most important one first.")] IReadOnlyList<QuestionInput> questions)
    {
        var valid = questions
            .Where(question => !string.IsNullOrWhiteSpace(question.Question))
            .Take(MaxQuestions)
            .Select(question => new HumanQuestion(
                UntrustedText.Cut(question.Question, MaxQuestionLength),
                [.. (question.Options ?? [])
                    .Where(option => !string.IsNullOrWhiteSpace(option))
                    .Select(option => UntrustedText.Cut(option, MaxOptionLength))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Take(MaxOptions)]))
            .ToList();
        if (valid.Count == 0)
        {
            return "There was no question.";
        }

        result.Questions = valid;
        return "The questions will appear below your message. Don't repeat them in your text.";
    }
}

/// <summary>A question as the model writes it.</summary>
internal sealed record QuestionInput(
    [property: Description("One short question.")] string Question,
    [property: Description("Two to four short answers to choose from; empty for an open question.")]
    IReadOnlyList<string>? Options = null);
