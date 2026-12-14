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
    public void SetPhase_closes_other_suggestions_about_the_phase()
    {
        var accepted = _map.Propose(new SetPhasePayload(Phase.Diverge));
        var other = _map.Propose(new SetPhasePayload(Phase.Shape));

        var applied = _map.Do(new AcceptSuggestionPayload(accepted));

        _map.State.Phase.ShouldBe(Phase.Diverge);
        _map.State.ProposedChanges[accepted].Status.ShouldBe(SuggestionStatus.Accepted);
        _map.State.ProposedChanges[other].Status.ShouldBe(SuggestionStatus.Rejected);
        applied.Changes.CountDiscardedProposals(applied.Operation.Payload).ShouldBe(0);
    }

    [Fact]
    public void A_phase_is_never_accepted_or_rejected_along_with_a_run()
    {
        _map.Propose(new AddNodePayload("ghost", Scenario.Root, "Ghost"));
        var phase = _map.Propose(new SetPhasePayload(Phase.Diverge));

        _map.Do(new AcceptRunPayload(Scenario.Run));

        _map.State.Phase.ShouldBe(Phase.Seed);
        _map.State.ProposedChanges[phase].Status.ShouldBe(SuggestionStatus.Proposed);
        _map.Refused(new AcceptRunPayload(Scenario.Run)).ShouldBe(RejectionReason.NothingPending);
        _map.Refused(new RejectRunPayload(Scenario.Run)).ShouldBe(RejectionReason.NothingPending);
    }

    [Fact]
    public void UpdateOutcome_replaces_only_the_given_sections()
    {
        var idea = new OutcomeItem("1", "Start small", "Less risk", "a");
        var step = new NextStep("1", "Call a customer", "Alice", new DateOnly(2026, 2, 1));
        Build(new UpdateOutcomePayload("Summary", [idea], [idea], [idea], [step]));

        var applied = Build(new UpdateOutcomePayload(KeyIdeas: []));

        Outcome.Summary.ShouldBe("Summary");
        Outcome.KeyIdeas.ShouldBeEmpty();
        Outcome.Decisions.ShouldBe([idea]);
        Outcome.OpenQuestions.ShouldBe([idea]);
        Outcome.NextSteps.ShouldBe([step]);
        Outcome.UpdatedAt.ShouldBe(applied.Operation.Timestamp);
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
            new UpdateOutcomePayload(NextSteps: [new NextStep("1", "Text", new string('x', 201))]),
        ];

        invalid.ShouldAllBe(payload =>
            _map.RefusedAs(Scenario.Explorer, payload, SuggestionStatus.Accepted, null) == RejectionReason.InvalidPayload);
    }

    [Fact]
    public void People_change_the_summary_and_single_items_but_not_whole_lists()
    {
        _map.Refused(new UpdateOutcomePayload("Summary", KeyIdeas: [])).ShouldBe(RejectionReason.InvalidPayload);
        _map.Refused(new SetOutcomeItemPayload(OutcomeSection.KeyIdeas, "1", " ")).ShouldBe(RejectionReason.InvalidPayload);
        _map.Refused(new SetOutcomeItemPayload(OutcomeSection.KeyIdeas, "1", "Text", Owner: "Bob"))
            .ShouldBe(RejectionReason.InvalidPayload);
        _map.Refused(new SetOutcomeItemPayload(OutcomeSection.NextSteps, "1", "Text", "Detail"))
            .ShouldBe(RejectionReason.InvalidPayload);
        _map.Refused(new SetOutcomeItemPayload((OutcomeSection)9, "1", "Text")).ShouldBe(RejectionReason.InvalidPayload);
        _map.Refused(new RemoveOutcomeItemPayload(OutcomeSection.KeyIdeas, "1"))
            .ShouldBe(RejectionReason.OutcomeItemNotFound);
    }

    [Fact]
    public void A_summary_by_a_person_stays_until_somebody_clears_it()
    {
        _map.Do(new UpdateOutcomePayload("By Alice"));

        Build(new UpdateOutcomePayload("By the Builder"));
        Outcome.Summary.ShouldBe("By Alice");
        Outcome.SummaryEditedBy.ShouldBe(Scenario.Alice);

        _map.Do(new UpdateOutcomePayload(""));
        Build(new UpdateOutcomePayload("By the Builder"));
        Outcome.Summary.ShouldBe("By the Builder");
        Outcome.SummaryEditedBy.ShouldBeNull();
    }

    [Fact]
    public void Agents_keep_the_items_of_people_and_maintain_their_own()
    {
        Build(new UpdateOutcomePayload(
            KeyIdeas: [new OutcomeItem("1", "One", "Detail", "a"), new OutcomeItem("2", "Two")]));
        _map.Do(new SetOutcomeItemPayload(OutcomeSection.KeyIdeas, "1", "One by Alice"));
        _map.Do(new SetOutcomeItemPayload(OutcomeSection.KeyIdeas, "mine", "Alice's own idea"));

        Build(new UpdateOutcomePayload(KeyIdeas:
        [
            new OutcomeItem("3", "Three"),
            new OutcomeItem("1", "One by the Builder"),
            new OutcomeItem("4", "The same node again", NodeId: "a"),
            new OutcomeItem("5", "alice's own IDEA"),
            new OutcomeItem("6", "Pretends to be Alice", EditedBy: Scenario.Alice),
        ]));

        Outcome.KeyIdeas.ShouldBe(
        [
            new OutcomeItem("3", "Three"),
            new OutcomeItem("1", "One by Alice", null, "a", Scenario.Alice),
            new OutcomeItem("6", "Pretends to be Alice"),
            new OutcomeItem("mine", "Alice's own idea", EditedBy: Scenario.Alice),
        ]);
    }

    [Fact]
    public void What_people_take_out_does_not_come_back_from_an_agent()
    {
        Build(new UpdateOutcomePayload(NextSteps: [new NextStep("1", "Call Anna", NodeId: "a")]));
        _map.Do(new RemoveOutcomeItemPayload(OutcomeSection.NextSteps, "1"));

        Build(new UpdateOutcomePayload(
            Decisions: [new OutcomeItem("1", "Call Anna")],
            NextSteps: [new NextStep("2", "call anna"), new NextStep("3", "Ring Anna", NodeId: "a")]));

        Outcome.NextSteps.ShouldBeEmpty();
        Outcome.Decisions.Count.ShouldBe(1, "the other sections are not affected");

        _map.Do(new SetOutcomeItemPayload(OutcomeSection.NextSteps, "9", "Call Anna", Owner: "Bob"));
        Outcome.NextSteps.ShouldHaveSingleItem().Owner.ShouldBe("Bob");
        Outcome.Removed.ShouldNotBeNull().ShouldBeEmpty();
    }

    private Outcome Outcome => _map.State.Outcome;

    private AppliedOperation Build(UpdateOutcomePayload payload) => _map.DoAs(Scenario.Explorer, payload);
}
