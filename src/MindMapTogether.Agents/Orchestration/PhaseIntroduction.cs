using MindMapTogether.Domain.Maps;

namespace MindMapTogether.Agents.Orchestration;

/// <summary>What there is to find facts in.</summary>
internal sealed record SourcesOnMap(bool HasDocuments, bool HasInternet, bool CanGetInternet)
{
    public bool Any => HasDocuments || HasInternet;
}

/// <summary>
/// What the Facilitator says at the start of a phase: what it is for, who starts and what people can
/// do. A fixed text, so it is there at once and costs nothing.
/// </summary>
internal static class PhaseIntroduction
{
    /// <param name="lead">Name of the agent that starts now; null when nobody does.</param>
    public static string Write(Phase phase, string? lead, SourcesOnMap sources) => phase switch
    {
        Phase.Seed => Join(
            "**Seed.** We get clear what the question is and what the main branches are.",
            "Change the branches until they fit, and tell me what is fixed already."),
        Phase.Diverge => Join(
            "**Diverge.** We collect many ideas, and judge them later.",
            lead is null ? null : $"The {lead} starts where the map has the least.",
            "Add your own ideas as well, also the odd ones."),
        Phase.Ground => Join(
            "**Ground.** We look for facts that support or contradict the ideas.",
            lead is null ? null : $"The {lead} starts with {Describe(sources)}.",
            sources.Any
                ? "Which idea do you doubt most? Ask about that one."
                : "There is nothing to look in yet. Add a document or a link in the Documents panel"
                    + (sources.CanGetInternet ? ", or let the owner switch on \"Use the internet\" there." : ".")),
        Phase.Challenge => Join(
            "**Challenge.** We look for what could go wrong, while it is still easy to change.",
            lead is null ? null : $"The {lead} starts.",
            "Say which risks you recognise, and what could be done about them."),
        Phase.Converge => Join(
            "**Converge.** We group what belongs together and choose what matters most.",
            lead is null ? null : $"The {lead} starts with a proposal.",
            "The choice is yours: accept what fits, and change the priorities that don't."),
        Phase.Shape => Join(
            "**Shape.** We write down the outcome and the next steps.",
            lead is null ? null : $"The {lead} writes them in the Outcome tab.",
            "Check them there, and give every step an owner and a date."),
        _ => throw new ArgumentOutOfRangeException(nameof(phase)),
    };

    private static string Describe(SourcesOnMap sources) => sources switch
    {
        { HasDocuments: true, HasInternet: true } => "your documents and the internet",
        { HasInternet: true } => "the internet",
        _ => "your documents",
    };

    private static string Join(params string?[] sentences) =>
        string.Join(' ', sentences.Where(sentence => sentence is not null));
}
