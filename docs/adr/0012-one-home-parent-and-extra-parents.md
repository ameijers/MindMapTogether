# ADR 0012: One home parent and extra parents

- **Status:** accepted
- **Source:** README sections 3.2, 9, 13 and 14

## Context

People bring ideas together that belong in more than one place: a monthly subscription is part of the offer and of the money. Until now every node had exactly one parent, so such a node could only be in one place, linked to the other with a cross-link that doesn't say "this belongs here too". People also wanted to frame some nodes next to each other as a group, without adding a node above them.

## Decision

**1. A node keeps one home parent and can have up to five extra parents.** `Node.ParentId` stays the home: the layout, the exports, undo and the agents keep working on a tree. `Node.ExtraParentIds` lists the other parents. The canvas draws a solid line with an arrow from each extra parent, and shows the node once.

**2. Groups are stored on the parent.** `Node.Groups` holds named, coloured frames around some of that node's children (1 to 50), and a child is in at most one of them. Storing them on the parent keeps them in the snapshot, the log and undo without a new kind of entity.

**3. The rules keep both in line with the tree.** After every operation the server tidies: an extra parent that is gone, became the home or would make a loop is dropped, and group members that moved away or are gone leave their group; an empty group goes. A move or a new extra parent that would make a loop through any parent is refused.

**4. Rerouting has fixed rules.** Deleting a branch moves a node in it that has an extra parent outside the branch to that parent, with everything below it, instead of deleting it. A merge points extra parents and group members to the survivor. Undo brings back the old home and the old lists, field by field.

**5. People only.** `SetGroup`, `DeleteGroup`, `AddParent` and `RemoveParent` are for people, like the look of a node. The agents see both in their view of the map.

**6. A frame goes around the members, not their branches.** Members sit together in the layout, with extra space around them, so a rectangle around them never covers another node. A rectangle around whole branches could, because deeper levels stick out. On a radial map each member gets its own small frame.

## Alternatives considered

- **A full graph (any number of equal parents):** the layout, the outline, the exports and undo all assume a tree, and the agents reason about branches. Every one of them would need a rule for which parent counts.
- **Copies of a node under each parent:** two nodes drift apart when one is changed, and tasks would be counted twice.
- **Groups as a separate collection on the map:** more storage and protocol for the same result; the frame is always about children of one node.
- **Agents proposing groups and extra parents:** possible later, for the Structurer in Converge. For now people decide the structure that the agents work on.

## Consequences

- Task progress, risk counts and highlighting walk through all parents and count each node once.
- The JSON file carries both; an import gives groups new ids and refuses loops and unknown nodes.
- The client predicts these rules (`map/structure.ts`) so that own changes show at once, and the server keeps the last word.
