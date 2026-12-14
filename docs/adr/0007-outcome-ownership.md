# ADR 0007: Who owns the outcome

- **Status:** accepted
- **Source:** README sections 5.2 and 9

## Context

The Builder keeps the Outcome up to date after every few changes on the map. People can edit it at the same time, and what they write has to stay. The Builder writes whole lists, works for seconds on a version that can be outdated when it is done, and doesn't always do what its prompt says.

## Decision

**1. What a person writes belongs to that person.** Items and the summary have `EditedBy`. The server fills it in, never the sender. From then on agents can't change or remove it. Other people can.

**2. This is a rule in the operation engine, not only in the prompt.** `UpdateOutcome` by an agent is combined with what is there: everything from people stays, and what would repeat it (the same id, node or text) is left out.

**3. What a person removes doesn't come back.** The outcome remembers the last 100 removed items in `Removed`. Who writes the item again wants it back.

**4. Clearing the summary gives it back to the Builder.** Without this, one correction would stop all later updates.

**5. People change one item at a time,** with `SetOutcomeItem` and `RemoveOutcomeItem`. Sending a whole list from a screen would undo what others did meanwhile.

**6. The Builder works in two ways.** In the background it runs beside the chat, says nothing and uses the light model. In Shape, and when somebody mentions it, it uses its own reasoning model.

## Alternatives considered

- **Only tell the Builder to leave it alone:** a model follows that nearly always, and "nearly" isn't enough for somebody's own text.
- **The outcome as suggestions, like nodes:** safe, but then it is never up to date, and there are two review queues.
- **Locking the outcome while somebody edits:** needs extra messages and time limits, and still doesn't protect the text afterwards.

## Consequences

- An item that a person has corrected can become outdated. The app shows who edited it.
- Background updates cost money without anybody asking for them. They wait for a pause, leave time in between (`AgentRuntime:Outcome`), only follow changes that matter, and are stored as runs with the mode `Background`, so that build step 8 can show and limit their cost.
- The waiting updates are kept in memory, like the queue of the agents ([ADR 0006](0006-agent-runtime.md)). After a restart the next change on the map starts a new one.
