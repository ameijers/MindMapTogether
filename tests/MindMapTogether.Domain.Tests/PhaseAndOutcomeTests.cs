using MindMapTogether.Domain.Maps;
using MindMapTogether.Domain.Operations;

namespace MindMapTogether.Domain.Tests;

public sealed class PhaseAndOutcomeTests
{
    private readonly Scenario _map = new();

    [Fact]
    public void SetPhase_can_go_to_any_phase_and_back()
    {
        _map.State.Phase.ShouldBe(Phase.Seed);

        _map.Do(new SetPhasePayload(Phase.Challenge));
        _map.Do(new SetPhasePayload(Phase.Diverge));

        _map.State.Phase.ShouldBe(Phase.Diverge);
        _map.Refused(new SetPhasePayload((Phase)99)).ShouldBe(RejectionReason.InvalidPayload);
    }

    [Fact]
    public void UpdateOutcome_replaces_only_the_given_sections()
    {
        var idea = new OutcomeItem("1", "Start small", "Less risk", "a");
        var step = new NextStep("1", "Call a customer", "Alice", new DateOnly(2026, 2, 1));
        _map.Do(new UpdateOutcomePayload("Summary", [idea], [idea], [idea], [step]));

        var applied = _map.Do(new UpdateOutcomePayload(KeyIdeas: []));

        _map.State.Outcome.Summary.ShouldBe("Summary");
        _map.State.Outcome.KeyIdeas.ShouldBeEmpty();
        _map.State.Outcome.Decisions.ShouldBe([idea]);
        _map.State.Outcome.OpenQuestions.ShouldBe([idea]);
        _map.State.Outcome.NextSteps.ShouldBe([step]);
        _map.State.Outcome.UpdatedAt.ShouldBe(applied.Operation.Timestamp);
    }

    [Fact]
    public void UpdateOutcome_refuses_invalid_content()
    {
        OperationPayload[] invalid =
        [
            new UpdateOutcomePayload(),
            new UpdateOutcomePayload(Summary: new string('x', PayloadLimits.MaxTextLength + 1)),
            new UpdateOutcomePayload(KeyIdeas: [new OutcomeItem("1", " ")]),
            new UpdateOutcomePayload(Decisions: [new OutcomeItem("", "Text")]),
            new UpdateOutcomePayload(NextSteps: [new NextStep("1", "")]),
        ];

        invalid.ShouldAllBe(payload => _map.Refused(payload) == RejectionReason.InvalidPayload);
    }
}
