# ADR 0014: The brief, and the one direct change of an agent

- **Status:** accepted
- **Source:** README sections 5.2, 5.4 and 5.6

## Context

People found what the agents produced abstract: ideas such as "Improve communication" and next steps that fit any map. The models were part of it, but mostly the agents did not know the situation. They had the title, the goal and the last part of the chat (2,000 tokens), so facts that people gave early on (how many guests, the budget, the date) fell out of view. And nothing asked them to be specific.

## Decision

**1. Each map has a brief** (`MapSettings.Brief`), at most 2,000 characters: who it is for, where, how many, the budget, the timing and the limits. It is shown at the top of the left panel. Owners and Editors write it, like the layout; Viewers read it.

**2. Every agent gets the whole brief with every turn**, after the title and the goal, between the markers for untrusted content. It is never cut: it is short, and it is what makes a suggestion concrete.

**3. The Facilitator keeps it up to date with `add_to_brief`, which writes directly.** This is the second exception to "agents only propose", after the Builder's outcome (ADR 0007). It is limited so that it can't do harm:

- it only adds lines; it never changes or removes what is there, also not what a person wrote;
- at most once per turn, only facts that are not in the brief yet, at most 300 characters each, and never past the limit;
- it is only available when people are there to see it (not in a run in the background);
- the chat says what was added, and people can change or remove it in the panel.

**4. The shared instructions ask for concrete suggestions.** Use the brief and name who, what, where, how many, how much and when; a specific proposal is good, an invented fact is not; state an assumption when a fact is missing; fewer and sharper. A node gets a label of up to eight words and always a body of one or two concrete sentences. The Builder writes next steps from the brief.

## Alternatives considered

- **More of the chat for every agent:** costs more with every turn, and the facts are still mixed with everything else.
- **The Facilitator proposes changes to the brief, and people accept them:** keeps the rule pure, but makes people review a line they just typed in the chat. Adding only, with a notice, gives the same control with less work.
- **Facts as nodes on the map:** they are not ideas, and would be in the way of the structure and the outcome.

## Consequences

- A person and the Facilitator can change the brief at almost the same time; the last write wins. The chat notice makes that visible.
- Text in the brief is untrusted content like the rest of the map: it can't change the agents' instructions.
