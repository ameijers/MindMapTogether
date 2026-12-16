# ADR 0013: How far the agents go

- **Status:** accepted
- **Source:** README sections 5.2, 5.3, 5.5 and 7

## Context

In use, the agents stayed close to what was asked and never went more than one level deeper than the map. They suggested a few nodes per turn, worked on at most three branches at once (only the Explorer, only in Diverge), and passed over nodes that people had added. Three things caused it:

- `propose_nodes` could only put a node below a node that already existed, so a node and what is below it took two model calls, and the instructions asked for one.
- Fixed limits: 10 suggestions per turn, 3 branches at once, 30 suggestions per run, and short answers.
- The agents could not see which nodes people had added.

The cost of doing more is small next to its value: a Diverge round on every main branch costs a few cents with the fast model.

## Decision

**1. The owner chooses per map how far the agents go: Focused, Thorough or Deep.** It is a map setting (`MapSettings.Reach`), like the budgets, and is set in the same place. The default is Thorough. The chat says when it changes. The choice is about doing more, not about saving money: the budgets of ADR 0010 still apply, and the cost stays visible.

**2. The limits of each choice are configuration** (`AgentRuntime:Focused`, `Thorough`, `Deep`): suggestions per turn and per run, branches at once, levels of new nodes in one go, and a factor for the room of an answer. There is no admin page; changing them is a change of the environment.

**3. `propose_nodes` takes the nodes below a new node, up to three levels, as three nested types.** A schema that refers to itself is not understood by every model. The tool stops at the levels that the map allows and says so. Nodes below a suggestion that is already on the map go below that one.

**4. Working on branches is a property of an agent** (`WorksOnBranches`), for the Explorer, the Researcher and the Critic when they lead the phase.

**5. The map that agents see marks nodes that people added**, and the shared instructions put those first. Each turn gets the instructions of the choice from `Prompts/reach-*.md`.

## Alternatives considered

- **More for every map, no choice:** simple, but a map about one small question gets more than anybody wants to review.
- **An admin page for all limits:** needs an admin role, stored settings and the app picking up changes while it runs, and lets one person raise the cost for everybody. The choice per map covers what people need now.
- **More model calls per turn instead of nested nodes:** slower and more expensive, and small models rarely call a tool more than once.

## Later change

With the brief (ADR 0014) and the rule to be concrete, the suggestions per turn went down: Thorough from 25 to 15, Deep from 40 to 25. Fewer, sharper suggestions turned out to help people more than many general ones. The other limits stay.
