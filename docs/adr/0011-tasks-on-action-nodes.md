# ADR 0011: Tasks on action nodes

- **Status:** accepted
- **Source:** README sections 3.2, 9, 13 and 14

## Context

A map ends in next steps. People want to tick them off, say who does them and by when, and see how far a branch has come. Next steps already live in the Outcome, which the Builder writes, and many of them come from nodes of the type Action. Keeping a task in two places would let them drift apart.

## Decision

**1. The task lives on the node.** A node gets `Task: NodeTask(Done, Owner, DueDate)`, and only nodes of the type Action show it. A next step of the Outcome that points to an action shows the checkbox of that node; it has no checkbox of its own.

**2. A new operation, `SetTask`, for people only.** It sets the whole task at once, like `SetPriority` sets the priority. Undo works per field, so somebody else who ticked the task off afterwards keeps that. Agents can't propose or change tasks: they read them, and the Builder takes the owner and the date over in Next steps.

**3. The owner is free text.** Until people work together on a map (phase 2) there is one person per map, so there is nobody to choose from. It is checked like a label.

**4. A node that stops being an action keeps its task, hidden.** Changing the type back brings it back. The exports, the JSON file and the agents only see tasks of actions; an import refuses a task on another type.

**5. Progress is counted, not stored.** "2 of 5 done" on a node counts the accepted actions below it every time the map is drawn. Nothing has to be kept in step.

## Alternatives considered

- **Tasks in the Outcome only:** the Builder rewrites Next steps when the map changes, and a checkbox there would be lost or would block the Builder. Nodes are what people already work with.
- **A separate task list next to the map:** a second place to keep up to date, and the map would no longer show what is done.
- **Owners as members of the map:** better once there are more people on a map. Free text can be turned into a member later.

## Consequences

- Ticking off a task is an operation in the log, so it shows in the history and in history playback.
- Agents never mark something as done; people decide that.
- Planner tasks (phase 2) can be made from these tasks, with the owner as a hint.
