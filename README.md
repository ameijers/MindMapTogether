# MindMapTogether

> Mind-map an idea into something real, together with a team of AI agents.

MindMapTogether is a collaborative mind-mapping application in which people and specialised AI agents work on the same map and in the same group chat. Agents explore, research, challenge, structure and finally shape the map into a concrete outcome: what was decided, what is still open, and what the next steps are.

The application runs in the Microsoft ecosystem: a custom web app on Azure, AI agents on Microsoft Foundry, and Microsoft Teams as an additional channel.

**Status:** phase 1 complete (see [CHANGELOG.md](CHANGELOG.md)); phase 2 not started. This document is the single source of truth for what the application is and how it is built. It will change over time. When the design changes, update this file in the same commit.

---

## Table of contents

1. [Vision](#1-vision)
2. [Core concepts](#2-core-concepts)
3. [User experience](#3-user-experience)
4. [The mind-mapping process](#4-the-mind-mapping-process)
5. [The agent team](#5-the-agent-team)
6. [Collaboration model](#6-collaboration-model)
7. [Semi-autopilot runs](#7-semi-autopilot-runs)
8. [Documents and knowledge](#8-documents-and-knowledge)
9. [Outcome and export](#9-outcome-and-export)
10. [Cost management](#10-cost-management)
11. [Architecture](#11-architecture)
12. [Technology stack](#12-technology-stack)
13. [Data model](#13-data-model)
14. [Operations protocol](#14-operations-protocol)
15. [Security and tenancy](#15-security-and-tenancy)
16. [Observability](#16-observability)
17. [Roadmap](#17-roadmap)
18. [Repository structure](#18-repository-structure)
19. [Local development and deployment](#19-local-development-and-deployment)
20. [Open questions](#20-open-questions)
21. [Glossary](#21-glossary)

---

## 1. Vision

Most mind-map tools are digital whiteboards: they help you draw what you already think. MindMapTogether helps you **think further**. A small team of AI agents takes part in the session like colleagues would: one keeps generating ideas, one checks them against your documents, one pokes holes in them, one keeps the map tidy, and one turns it all into a result.

Principles:

- **Humans decide, agents propose.** Agents never change the map directly. Everything they add appears as a suggestion ("ghost") until a human accepts it, unless the human explicitly allows agents to work autonomously for a limited run.
- **The map is the shared workspace.** Agents and humans don't only talk; they work on the same structure. The chat explains, the map holds the result.
- **Grounded, not generic.** Ideas are backed by the user's own documents wherever possible, with citations on the nodes.
- **From idea to next step.** Every map ends in a clear outcome: key ideas, decisions, open questions and next steps with owners.
- **Cost is visible.** Every AI action has a visible cost, and runs have budgets.

Target audience (phase 1): one person, extending to small groups of **1–4 people** per map.

Language: **English** (UI and agents). Internationalisation is a later option; keep all UI strings in one place from the start.

---

## 2. Core concepts

| Concept | Description |
|---|---|
| **Map** | A mind map with a central topic, a goal and an outcome type. Contains nodes, edges, chat, documents and runs. |
| **Node** | One item on the map: an idea, question, risk, piece of evidence, decision or action. Has a parent (tree structure). |
| **Cross-link** | An extra relation between two nodes outside the tree (e.g. "depends on", "contradicts"). |
| **Room** | The live session around a map: the canvas, the group chat and the participants who are present. |
| **Participant** | A human (Entra ID user) or an agent. Both appear in the participant list with name and avatar. |
| **Ghost (suggestion)** | A node, edge or change proposed by an agent that has not been accepted yet. Shown semi-transparent with the agent's colour. |
| **Operation** | The smallest unit of change on a map (`AddNode`, `MoveNode`, `AcceptSuggestion`, …). Everything that changes the map is an operation. |
| **Phase** | The current stage of the mind-mapping process (Seed, Diverge, Ground, Challenge, Converge, Shape). |
| **Run** | A unit of agent work. Interactive (a reply to a human) or autopilot (several rounds autonomously, with a budget). |
| **Checkpoint** | The end of an autopilot run: a digest of all changes the agents made, for humans to review. |
| **Outcome** | The live result of the map: summary, key ideas, decisions, open questions, next steps. Maintained by the Builder agent. |
| **Knowledge base** | The indexed documents attached to a map, used by agents for grounding. |

---

## 3. User experience

### 3.1 Main layout (the room)

```
┌───────────────────────────────────────────────────────────────────────────┐
│ Top bar: map title · phases · participants · search · cost · present ·    │
│ history playback · export                                                 │
├───────────────┬───────────────────────────────────────┬───────────────────┤
│ Left panel    │                                       │ Right panel       │
│ (collapsible) │          Mind-map canvas              │ (tabs)            │
│               │                                       │                   │
│ • Brief       │   central topic, branches, ghosts,    │ • Group chat      │
│ • Documents   │                                       │                   │
│ • Outline     │   cross-links, risk/evidence badges   │ • Outcome         │
│   (tree view) │                                       │ • Suggestions     │
│ • Filters     │   minimap · zoom                      │   (review queue)  │
│               │                                       │ • Activity/cost   │
├───────────────┴───────────────────────────────────────┴───────────────────┤
│ Bottom bar (canvas): add node · layout · focus · branch colours · shown · │
│ "Let the team work" (autopilot) button with rounds + budget               │
└───────────────────────────────────────────────────────────────────────────┘
```

### 3.2 Canvas behaviour

- Tree layout from a central topic, laid out automatically, with manual dragging allowed. Manual positions are kept; "Put everything back in its automatic place" resets them.
- **Layouts:** each map has one layout, the same for everybody: *Balanced* (left and right, the default), *To the right*, *Top down* (like an organisation chart) and *Around the centre* (each level on a ring). Owners and Editors choose it in the bottom bar. Places set by hand only fit the layout they were set in, so changing the layout puts them back in automatic places, after a question. In every layout nodes never overlap; the tests check that on random trees.
- Dragging a node takes its branch along. Dropping it on another node makes it a child of that node.
- A cross-link is made by dragging from the handle of a node to another node, and then choosing the relation. **Meanwhile the Facilitator suggests one:** the light model reads the two labels, the nodes above them and the map's title and goal (as untrusted text), and the dialog pre-selects its answer with a short reason; Enter takes it. The choices work without waiting, and without an answer (no models, no budget left, too slow, unclear) the dialog works as before. A call costs a fraction of a cent and counts for the Facilitator on the map's cost; the Owner switches it off in the same dialog (`MapSettings.SuggestRelations`).
- Node visuals by **type**: idea (default), question (?), risk (warning), evidence (document/quote), decision (check), action (task).
- Node visuals by **status**: accepted (solid), proposed (ghost: dashed border, transparent, coloured by agent, with Accept / Reject / Edit buttons), rejected (hidden, recoverable from history).
- **Edit** on a ghost changes its text. Saving also accepts it.
- Badges on a node: number of sources, open risks, comments.
- A detail panel shows the selected node: full text, sources (with links to the document passage), history (who created/changed it), and "Ask an agent about this". It opens with the info button on the selected node or Ctrl+Enter, not by selecting alone, because it covers the chat. While it is open, it follows the selection.
- Keyboard first: Enter = sibling, Tab = child, Delete, F2 = edit, Space = collapse/expand, arrows = navigate, Ctrl+Z and Ctrl+Y = undo and redo your own changes, Escape = clear the selection. Tab while typing saves the node and starts a child, so a branch can be typed without the mouse.
- **Right-click a node** (or Shift+F10 or the menu key) for its menu: add a node below or next to it, edit, details, ask an agent, fold, focus on the branch, type, priority, group, link to another node (then click that node, or select it and press Enter), remove all its links and delete. A suggestion gets Accept, Reject and Details. Somebody who may only read gets what doesn't change the map. Removing all links sends one operation per link, so undo takes them back one by one.
- Focus mode: show one branch only.
- **Search** (Ctrl+F or the search button): finds every word of the query in labels, explanations and tags, suggestions included, without caring about capitals or accents. Matches are marked; Enter and Shift+Enter step through them, opening folded branches on the way.
- **Tags:** a node can have tags (a word or two each, at most 20). The detail panel adds them and offers tags already on the map; a node shows two of them and how many more. The filters can show only nodes with certain tags.
- **Explanations are Markdown:** bold, italic, lists, links and code. The detail panel shows them formatted; Edit opens the plain text. HTML and images stay out, as in the chat.
- **Branch colours:** each main branch has its own colour, on its lines and on the edge of its nodes; suggestions keep the colour of their agent. A personal choice, on by default and kept in the browser. Images of the map follow the screen.
- **The look of a node:** people give a node a colour (nine named colours that work in light and dark mode), an icon (24 to choose from, next to the icon of its type) and a shape (rounded, pill, square, or only the text on a line), in the detail panel. Everyone sees the same (`SetStyle`, people only; agents don't change it). Its own colour wins over the branch colour; a suggestion keeps the colour of its agent. JSON export and import and images keep the look; Markdown, Word and OPML leave it out.
- **Groups:** people frame some children of one node as a named, coloured group: "Make a group" in the detail panel (or Ctrl+G) frames the selected node, and ticking its siblings adds them. The members sit together, at the place of the first one, with a little more space around the group. The frame goes around the members only; their branches go on outside it, because a rectangle around whole branches could cover other nodes. On a radial map each member gets a small frame of its own. Clicking the name of a frame opens its first member, where the group can be renamed, recoloured or removed (the nodes stay). A member that moves to another parent leaves the group; an empty group goes. The outline shows the group's name next to its members. People only (`SetGroup`, `DeleteGroup`).
- **A node under more than one node:** a node has one home parent, where the layout puts it, and up to five extra parents. Drawing a line from one node to another offers a fifth choice next to the four relations: put the second node under the first one too (`AddParent`). The Facilitator can suggest that as well. An extra parent is drawn as a solid line with an arrow; the node is shown once. The detail panel lists the extra parents and can take them away (`RemoveParent`); the outline shows the node again, in italics with a link icon, under each extra parent. Progress counts a task once for every node above it, through every parent, and selecting a node highlights every way up. Deleting the home parent moves the node to its first extra parent outside the deleted branch, with everything below it, instead of deleting it. No change may make a loop through any parent. People only; the agents see groups and extra parents in their view of the map (`(group "…")`, `(also under n12)`) but cannot change them. See [ADR 0012](docs/adr/0012-one-home-parent-and-extra-parents.md).
- **What nodes show** is a personal choice in the bottom bar, kept in the browser: the type icon, priority, tags, the task's owner and date, progress, sources, risks, conversation, proposed changes and the notes (off by default). A **Notes** button next to it switches the notes quickly between none, the first line and all of them (as plain text, at most six lines on a card). *Compact* shows only the text and the type, *Detailed* everything. The selected node always shows everything but the notes, which its details show in full.
- **Connections:** selecting a node lets the rest of the map step back a little, except the way to the central topic, everything below the node and the nodes it is linked with. Its cross-links are drawn stronger.
- **The outline can be written too**, with the keys of the canvas: Enter adds a node, Tab and Shift+Tab move it in and out, Alt with the arrow keys moves it up and down, F2 renames it and Delete removes it. The outline and the canvas share the selection.
- **Paste a list:** pasting text with more than one line on the canvas or in the outline puts it below the selected node (or the central topic) as a branch. Indentation with tabs or spaces sets the depth; bullets (`-`, `*`, `+`), numbers (`1.`, `1)`), task boxes and heading marks are left off. It is one operation (`AddNodes`) of at most 200 nodes, so one Undo removes it. One line is pasted as text.
- **Actions are tasks:** an accepted node of the type Action shows a checkbox instead of its icon, and its owner and due date (red when it is late). The detail panel sets them. The owner is free text, because there is one person per map until phase 2. A node with actions below it shows "2 of 5 done" with a bar. A next step in the Outcome that comes from an action has the same checkbox. Only people set tasks (`SetTask`); agents read them, and the Builder takes owner and date over in Next steps. A node that stops being an action keeps its task hidden, in case it becomes one again. See [ADR 0011](docs/adr/0011-tasks-on-action-nodes.md).
- **History playback** (the clock button in the top bar) plays the map back from its start, or from the import, to now: play and pause, a slider, 1×, 4× or 16×, and who did what at each step. The map is shown as it really was, suggestions included; the filters still apply. Nothing can change meanwhile, and Viewers can use it too. It walks back from the current map with what each operation changed it from (`before`, only in the log, not in live updates), so it also works for an imported map whose start isn't in the log.
- **Present** shows the map full screen, slide by slide: the title and goal, the central topic with its main branches, then every branch with something below it (two levels deep) on the canvas itself, with its explanation and tags next to it, and at the end the Outcome. Only accepted items are shown, and nothing on the map can change meanwhile. Arrow keys, Space and Page Down go on; Escape stops. Viewers can present too.
- A Viewer can read and chat, and doesn't see the editing controls.
- On narrow screens the side panels slide over the canvas.
- When a chat message refers to nodes, hovering the message highlights the nodes; clicking a node badge scrolls to the related message.

### 3.3 Group chat

- One shared thread per map for humans and agents.
- Agents have a name, colour and avatar (Facilitator, Explorer, Researcher, Critic, Structurer, Builder).
- `@mentions` to address a specific agent or human.
- Message kinds: normal message, **hand raise** (collapsed one-liner from an agent: "Critic has a concern about *Pricing*"; expand to read), **summary** (periodic recap by the Facilitator), **checkpoint** (end of an autopilot run), **system** (joins, phase changes, document processed).
- Agent messages appear while they are written, with "Explorer is thinking…" before that.
- A raised hand has a button that lets the agent speak. Questions of an agent have answers to click and are sent together.
- Agent messages that changed the map include links to the affected nodes and an "Accept all" action. When two agents answered, it is below the last one.
- A **status line** above the message box says whose turn it is: "Choosing who answers…", "Explorer is working, then Critic", or "Your turn: 2 questions, 4 suggestions". Clicking a number goes to what is meant. When the agents read a message and have nothing to add, it says that too. During a run it shows the round, the cost and a **Stop** button (§7).
- Below a message of an agent is what it cost, small and grey.

### 3.4 Key user flows

1. **Start a map:** "New map" → central topic + goal ("What do you want to end up with?") + outcome type (plan, product concept, business case, decision, free) → **the agents wait**: a card in the chat says that people can first put their own ideas on the map and add documents or links. They start when an Owner or Editor presses **Let the agents start** (`POST /api/maps/{id}/agents/start`), or with the first message that doesn't mention one agent; until an agent has spoken in Seed, either one starts them. Then the Facilitator greets, builds on what people added, asks 1–3 clarifying questions and proposes the first branches that are still missing; then the Explorer adds two or three angles nobody had in mind yet, such as another way to look at the question or a missing main branch. After somebody adds a document, it can draft branches from that too.
2. **Work interactively:** the user adds nodes and chats; agents reply and propose ghosts; the user accepts, rejects or edits.
3. **Let the team work:** the user picks rounds (1–5) and a budget, and optionally a branch and a question; agents work autonomously; at the checkpoint the user reviews the digest.
4. **Ground with documents:** upload a PDF/Word/PowerPoint file or paste a link → it is read and indexed → the Researcher adds evidence nodes with citations and flags claims that contradict the documents. Or the owner switches on "Use the internet", and the agents search there too (§8).
5. **Converge and finish:** the Structurer proposes clusters and merges; the Builder keeps the Outcome tab updated; the user exports.
6. **Invite others (phase 2):** share the map with up to 3 colleagues in the same tenant; everyone sees each other's cursors and selections, and changes appear live.

---

## 4. The mind-mapping process

Every map moves through six phases. The Facilitator suggests when to move on, but humans can switch phase at any time from the phase stepper. Below the stepper, a small line says what the current phase is for. Phases influence which agents are most active and what the Facilitator steers toward.

| # | Phase | Goal | Lead agent(s) | Typical output |
|---|---|---|---|---|
| 1 | **Seed** | Capture the idea, goal, constraints and source material | Facilitator, with the Explorer on a new map | Central topic, goal statement, 3–6 first-level branches, uploaded docs |
| 2 | **Diverge** | Generate breadth; quantity over quality | Explorer | Many idea nodes across branches |
| 3 | **Ground** | Back ideas with evidence from documents (and the web, if allowed) | Researcher | Evidence nodes, citations, contradictions flagged |
| 4 | **Challenge** | Find gaps, risks, contradictions and untested assumptions | Critic | Risk and question nodes |
| 5 | **Converge** | Cluster, merge duplicates, prioritise | Structurer | Cleaner tree, priorities, merged nodes |
| 6 | **Shape** | Turn the map into an outcome with next steps | Builder | Outcome: summary, decisions, open questions, next steps |

The phases don't have to run in a straight line: a user can go back from Challenge to Diverge to explore a new direction.

- **A suggestion to move on** appears in a bar below the top bar, with **Go to …** and **Not now**. It isn't part of "Accept all", because it changes the way of working for everybody. Choosing a phase closes other suggestions about it.
- **Every phase starts with an introduction** by the Facilitator: what it is for, who leads and what it needs from people. It is a fixed text, so it is there at once and costs nothing.
- **The lead agent starts by itself** when the phase changes. Clicking through several phases counts as one change. In Seed nobody starts (a new map waits for people, see §3.4), and in Ground only when the map has documents or may use the internet. Without those, the introduction says how to add them.
- **A check before the next phase:** the button **Next phase**, always at the same place above the message box, shows what is done and what is still open, such as main branches without ideas. It is advice: people can always go on. In Shape it is called **Are we done?**
- **After a review** of the last open suggestions, the Facilitator reacts once, in one or two sentences, with the next step.
- **The Facilitator prefers the lead agent** when it picks a speaker. A clear request for something else goes first.

---

## 5. The agent team

All agents are built with **Microsoft Agent Framework (.NET)** and run on **Foundry models**. Each agent has its own instructions, tools and model deployment (configurable, see §10).

### 5.1 Agents

| Agent | Purpose | When active | Model tier |
|---|---|---|---|
| **Facilitator** | Leads the session. Decides which agent acts next, asks humans clarifying questions, keeps the session goal-oriented, writes periodic summaries, suggests phase changes, enforces turn-taking rules and budgets. | Always (orchestrator) | Reasoning |
| **Explorer** | Expands branches with new ideas, angles, analogies and alternatives. Avoids duplicates by checking the map first. | Diverge, on request | Reasoning |
| **Researcher** | Searches the map's knowledge base, and the internet when the owner allows it, to add evidence, cite sources and flag claims that conflict with the documents. | Ground, whenever facts are relevant | Fast or reasoning |
| **Critic** | Devil's advocate. Adds risks, open questions, missing perspectives and contradictions. Constructive: every risk comes with a possible mitigation question. | Challenge, after large changes | Reasoning |
| **Structurer** | Keeps the map tidy: proposes merges, re-parenting, clustering in new groups, renaming and priorities. Never deletes; only proposes. | Converge, when the map grows large | Fast |
| **Builder** | Maintains the Outcome (summary, key ideas, decisions, open questions, next steps) and prepares exports. | Shape, and continuously in the background in light mode | Reasoning; fast in the background |

The owner of a map can choose another model and more or less thinking per agent, for that map only (§10.1).

Later: optional **domain specialists** (e.g. Tech Architect, Market Analyst, UX Designer, Finance) that users can switch on per map. The agent registry must therefore be data-driven (agent definitions in configuration, not hard-coded classes per agent where avoidable).

### 5.2 Agent tools

Agents interact with the map only through tools. All write tools create **proposed** operations (ghosts), with three exceptions: the Builder's `update_outcome` takes effect directly, so that the Outcome stays live; the Facilitator's `add_to_brief` adds facts that people gave to the brief (§5.6); and in autopilot runs the run's acceptance policy applies (see §7).

| Tool | Description | Used by |
|---|---|---|
| `get_map_summary` | Compact text representation of the map (titles, types, hierarchy, statuses), limited to a token budget | All |

Every turn also starts with the whole map in this compact form, up to 6,000 tokens (`AgentRuntime:MaxMapTokens`, a few hundred nodes). When the whole tree fits with them, each node also has the first 100 characters of its notes; otherwise the notes are left out first and then the deepest levels. When several Explorers work at once in Diverge, each gets the main branch it works on with everything in it, notes included.
| `get_subtree(nodeId, depth)` | Full detail of a branch | All |
| `search_nodes(query)` | Find existing nodes (avoid duplicates) | All |
| `propose_nodes(nodes[])` | Propose new nodes, each with a parent, label, body, type and later sources, and the new nodes below it (up to three levels in one go, as far as the map allows, §5.5). Several in one call, because small models rarely call a tool more than once at a time. An evidence node must name a passage that `search_documents` or `search_web` returned in the same turn | Explorer, Researcher, Critic, Structurer, Facilitator |
| `propose_update(changes[])` | Propose changes to nodes | Structurer, Researcher |
| `propose_move(moves[])` | Propose re-parenting, also to a group that is itself still a suggestion | Structurer |
| `propose_merge(merges[])` | Propose merging duplicates | Structurer |
| `propose_link(fromId, toId, relation)` | Propose a cross-link | Structurer, Critic, Researcher |
| `set_priority(priorities[])` | Propose priorities | Structurer |
| `search_documents(query)` | Retrieve passages from the map's knowledge base with citations | Researcher (others may request it via the Facilitator) |
| `search_web(questions[])` | Search the internet with one to three questions, when the owner allows it (§8) | Researcher, Explorer |
| `raise_hand(summary)` | Post a collapsed hand raise instead of a full message | All except Facilitator |
| `ask_humans(questions[])` | Ask the group one to three questions in one message, each optionally with quick-reply options | Facilitator |
| `update_outcome(summary, keyIdeas[], …)` | Update one or more sections of the Outcome. What people wrote stays (§9) | Builder |
| `set_phase(phase)` | Propose a phase change (humans confirm) | Facilitator |
| `add_to_brief(facts[])` | Add facts that people gave about their situation to the brief, once per turn. Only adds, never changes or removes; the chat says what was added (§5.6) | Facilitator |

There is no tool for posting in the chat: what an agent writes as its answer is its message. That makes it possible to show the text while it is being written. Nodes proposed in the same turn are linked to the message.

Agents always see the titles of the documents on the map, and whether they can use the internet. For what is in the documents, they use `search_documents`.

### 5.3 Orchestration

- Pattern: **group chat with a manager**. The Facilitator acts as the manager that picks the next speaker (Agent Framework group-chat / Magentic-style orchestration). It uses the built-in group chat of the Agent Framework with our own manager.
- A model only picks the speaker when nobody was mentioned; the rules of §6.1 are code. That choice runs on the fast model, because it is made for most messages.
- Agents run in the background in the API, one round per map at a time. See [ADR 0006](docs/adr/0006-agent-runtime.md).
- Parallelism: the lead of the phase can work on several branches at once, when its configuration says `WorksOnBranches`: the Explorer (Diverge), the Researcher (Ground) and the Critic (Challenge). It happens when the phase starts (the main branches with the least in them first) and when people want its work everywhere. How many at once depends on how far the agents go (§5.5). Together the copies post one message, so they count as one answer.
- The Builder also works outside the group chat: `OutcomeKeeper` updates the Outcome in the background (§9).
- Context: agents never receive the full map by default. They get `get_map_summary` (budgeted) plus the relevant subtree and the last N chat messages. This keeps cost down and quality up.
- Every agent call is tagged with `mapId`, `runId`, `agentName` and `phase` for tracing and cost attribution.
- Agents must be robust to concurrent human edits: a proposal that refers to a node deleted meanwhile is refused, and the agent hears why. When open suggestions are dropped because somebody removed what they were about, a system message in the chat says so.

### 5.4 Agent behaviour rules (system-prompt level)

- Be concise in chat (max ~80 words unless asked for more); put substance on the map, not in the chat.
- Check for duplicates before proposing a node.
- Every Researcher claim must have a citation; no citation, no evidence node.
- Never pretend to be human; always identify as the agent role.
- Respect the current phase and the map's goal.
- When unsure about the user's intent, the Facilitator asks instead of guessing.
- Be concrete: use the brief, name who, what, where, how many, how much and when. A specific proposal with a number or a name is good; an invented fact is not. When a fact is missing, state the assumption ("Assuming about 40 guests: …"). Fewer and sharper beats many and vague.
- A node has a label of two to eight words and always a body of one or two concrete sentences.

### 5.5 How far the agents go

The owner of a map chooses how far the agents go, in the cost popover in the top bar ([ADR 0013](docs/adr/0013-how-far-the-agents-go.md)). Everybody sees the choice, and the chat says when it changes. It is about doing more, not about saving money: the budgets of §10 still apply, and the cost stays visible.

| Choice | Covers | Levels of new nodes in one go | Suggestions per turn / per run | Branches at once | Room for an answer |
|---|---|---|---|---|---|
| Focused | what is asked | 1 | 10 / 30 | 3 | as configured |
| **Thorough** (default) | every main branch, nodes people added first | 2 | 15 / 60 | 6 | 2× |
| Deep | every branch at every level | 3 | 25 / 100 | 8 | 3× |

- Each turn tells the agent the choice, from `Prompts/reach-*.md`, and how many suggestions it can still make.
- The map the agents see marks nodes that people added ("added by Alice"), and the shared instructions put those first.
- A suggested node that is already on the map gets nothing new, but the nodes suggested below it go below the one that is there.
- The cost estimate of a run counts the longer answers, and at the high end a copy of the lead for every main branch. As an indication, with our list prices: a Diverge round on six branches costs a few cents (fast model), a Challenge round about €0.50 to €1 (reasoning model).

### 5.6 The brief

Each map has a **brief** of at most 2,000 characters: the facts about the situation that every agent reads with every turn, whole and never cut, as untrusted content. Who it is for, where, how many, the budget, the timing and the limits. The brief is what makes suggestions concrete instead of generic ([ADR 0014](docs/adr/0014-the-brief.md)).

- It is at the top of the left panel. Owners and Editors write it; Viewers read it.
- The Facilitator asks for what is missing, and adds the facts people give with `add_to_brief`: only adds, at most once per turn, and never more than the limit. The chat says what it added, and people can change or remove it.
- The Builder bases the next steps on it.

---

## 6. Collaboration model

### 6.1 Humans and agents in one chat

Agents are full members of the group. To keep the chat readable with up to 4 humans and 6 agents:

- **Addressing:** an agent replies when it is `@mentioned`, or when the Facilitator gives it the turn. If a message only mentions people, the agents stay out of it. Otherwise the Facilitator picks itself, another agent, two agents or nobody. The second agent sees the answer of the first and reacts to it.
- **Who can ask:** Owners and Editors. Messages of Viewers don't start agents, because that costs money and changes the map.
- **Reply cap:** after each human message, at most **2 agents** reply with a full message. Others that have something to add post a **hand raise** (collapsed).
- **Cooldown:** an agent doesn't speak twice in a row without a human message in between (except during autopilot).
- **Summaries:** the Facilitator posts a short recap every ~10 messages, and when somebody opens the map who missed at least five messages since their last one and since the last recap. Opening a map as a Viewer doesn't start one.
- **Humans first:** if a human is typing, agents wait (typing indicator from the client, short debounce).

### 6.2 Multiple humans (phase 2)

- Up to **4 humans** per map in the same Entra ID tenant.
- Live presence: avatars in the top bar, coloured cursors and selections on the canvas.
- Changes appear live for everyone through SignalR.
- Conflict handling: the server applies operations in order (sequence numbers). Field-level last-writer-wins on the same node; structural conflicts (e.g. moving a deleted node) are rejected and the client resyncs.
- Roles per map: **Owner** (settings, budget, delete), **Editor** (edit, accept/reject, start runs within budget), **Viewer** (read and chat).

### 6.3 Voice (phase 3)

- **In the web app:** push-to-talk or an open conversation with the Facilitator through **Voice Live** (real-time speech-to-speech on Foundry). Transcripts go into the chat as normal messages.
- **One voice, many minds:** only the Facilitator speaks aloud. It relays the other agents' contributions ("The Critic points out…") while their full input lands in the chat and on the map.
- **In Teams meetings (later):** a Teams meeting bot built on the Microsoft Graph cloud communications real-time media platform that joins a call, listens, and speaks as the Facilitator. This is a separate, substantial project; see §17.

---

## 7. Semi-autopilot runs

Users can let the agents work on their own for a limited number of rounds.

- Started by an Owner or Editor from **"Let the team work"** with: number of **rounds** (1–5, default 3), a **budget** (currency amount, at most the one in the map settings), an optional **branch** (the selected node), an optional **focus** in the user's own words, and an **acceptance policy**:
  - *Review at checkpoint* (default): everything stays a ghost until the checkpoint.
  - *Auto-accept low-risk*: new idea, question, risk and evidence nodes are accepted automatically, unless they hang under a node that is still a ghost. Everything else (decisions, actions, changes, merges, moves and deletions) always needs review.
- Before starting, the app shows a **cost estimate** for the run.
- A **round** = the Facilitator looks at what was done and plans → one to three agents act (possibly in parallel). Judging and planning are one model call.
- **A run is quiet.** The agents don't post in the chat. The status line shows the round, who is working and the cost so far. What every agent did per round is in the **Activity** tab, also afterwards.
- **Humans can keep working.** A message during a run is answered after the round that is going on; then the run continues. Agents don't ask questions during a run, but put them on the map as question nodes.
- **Limits in code:** only the chosen branch, at most 30, 60 or 100 suggestions per run, depending on how far the agents go (§5.5), and one run per map at a time.
- The run stops when: the rounds are used up, the budget is reached, the Facilitator finds that it is enough, a round brought nothing new, the suggestions of the run are used up, or an Owner or Editor presses **Stop**. Stop breaks off at once; what is on the map stays. If the app restarts during a run, the run is closed with a message.
- At the end, a **checkpoint** message appears: "14 new nodes · 2 risks · 3 changes · 3 rounds · €0.08", with a few sentences about what deserves attention first, and **Review** (opens the Suggestions tab filtered on this run), **Accept all** and **Reject all**. The last two are about what is still open. When the phase seems finished after a run on the whole map, the Facilitator suggests the next one.

The reasons are in [ADR 0010](docs/adr/0010-runs-and-budgets.md).

---

## 8. Documents and knowledge

- **Files:** PDF, Word (.docx), PowerPoint (.pptx), Markdown and text. The type follows from the content, not from the name. Files with macros or a password are refused. Phase 2: pick files from OneDrive/SharePoint through Microsoft Graph.
- **Links:** a public web page, or a file on the web. It is read once, when somebody adds it, and then treated like a document; "Read again" replaces the text. Pages behind a sign-in, or that only work with JavaScript, can't be read.
- **Limits,** set in `Documents`: 25 MB per file, the first 300 pages, 20 documents per map. The panel says so when only the first part was read.
- **Who:** Owners and Editors add and delete documents. Viewers can read and download them.
- **Pipeline,** in the background in the API:
  1. The file goes to **Azure Blob Storage**, under `tenantId/mapId/documentId`.
  2. **Azure Content Understanding** turns PDF, Word and PowerPoint into Markdown with tables and page numbers, also when they are scans. Pictures, charts and speaker notes aren't read. Other types need no service.
  3. Our code cuts the text into passages at headings and pages. `embedding-model` makes them searchable by meaning.
  4. They go into **Azure AI Search** (Foundry IQ), with `tenantId`, `mapId`, `documentId`, page and section.
  5. The Documents panel shows the status: uploading → reading → ready or failed, with the reason and "Try again". After a restart the work goes on when somebody opens the map.
- **Retrieval:** the Researcher uses `search_documents`, on words and meaning together, always filtered on the current `tenantId` and `mapId`. Results include the passage and its source (document, page or section).
- **Sources on nodes:** evidence nodes store their sources, each with a quote of at most 500 characters. Clicking a source opens the text of the document with the passage marked. The original can be downloaded.
- **Document-to-map:** when a document is ready, the chat says so. During Seed that message has the button "Draft branches from this document". The Facilitator then gets the headings and the first part of the text, and suggests branches with sources.
- **The internet:** the switch **Use the internet** in the Documents panel lets the Researcher and the Explorer search the web, through the web search of Foundry. It is off on a new map, only the owner can change it, and everybody sees whether it is on. Only the search question goes out, never the map, the chat or the documents. That question can leave the EU, and can show what the map is about; the switch says so. At most four searches per answer. Every finding keeps a link to its page. `AgentRuntime:AllowWebSearch` switches it off for a whole environment. The reasons are in [ADR 0009](docs/adr/0009-internet-as-a-source.md).
- **Deletion:** removing a document removes its file, its text and its passages; nodes keep their quote with the mark "source removed". Storage keeps a deleted file for 7 more days. Deleting a map also deletes its documents.

The reasons, and how links are kept from reaching our own network, are in [ADR 0008](docs/adr/0008-documents-and-search.md). Reading and search are behind `IDocumentReader`, `ILinkReader` and `IKnowledgeService`, so that they can change without touching the agents.

---

## 9. Outcome and export

The map is the primary result. The **Outcome tab** is a live, structured view of what the map has produced, maintained by the Builder and editable by humans:

- **Summary:** 3–6 sentences on what was explored and concluded.
- **Key ideas:** the accepted, highest-priority ideas, linked to nodes.
- **Decisions:** decision nodes with rationale.
- **Open questions and risks:** unresolved questions and risks, with mitigations where known.
- **Next steps:** action items with optional owner and due date. The Builder only fills these in when people mentioned them.

**Human edits win.** What a person writes or changes is marked with their name, and agents can't change or remove it. What a person removes doesn't come back. Clearing the summary lets the Builder write it again. These are rules in the operation engine. See [ADR 0007](docs/adr/0007-outcome-ownership.md).

**Background updates** follow accepted changes that matter: nodes, priorities, merges, deletions and the phase, but not places on the canvas or chat. They start after 30 seconds without changes (10 in Shape), or after 3 minutes of continuous work, at most once per 2 minutes, and on a map with at least five nodes. Only accepted nodes count.

### Export formats

| Format | Content | Phase |
|---|---|---|
| Markdown (.md) | Outcome + full map outline | 1 |
| Word (.docx) | Formatted outcome report with map image and outline (Open XML SDK) | 1 |
| PNG / SVG | Image of the map (client-side render) | 1 |
| JSON | Full map in MindMapTogether's own format (re-importable) | 1 |
| OPML | Outline for other mind-map / outliner tools | 1 |
| Planner tasks | Next steps created as Microsoft Planner tasks via Graph | 2 |

Everybody on a map can export it, Viewers too: they could copy it anyway. Exports use no models, so they cost nothing.

- **Only what was accepted.** Open and rejected suggestions are left out of every export, the image too. An export says how many suggestions were still waiting for review.
- **Made on request, not stored.** The server writes Markdown, Word, JSON and OPML (`IExportService`) and sends them straight back. The browser makes the image of the whole map, also what is outside the screen, in the colours of the theme in use. The Word report gets that same image along as a PNG.
- **Groups and extra parents** are in every export. Markdown and Word put the members of a group under a "Group: name" item, and add "Also under: …" below a node with extra parents; OPML has a group item and keeps "Also under" in the note. JSON keeps both; the import gives groups new ids and refuses loops.
- **Tasks** are in every export: ☐ or ☑, the owner and the due date under the action. JSON keeps them, with the layout of the map.
- **Tags and explanations** are in every export. Word turns the Markdown of an explanation and of the summary into formatting (bold, italic, lists, links, code); Markdown keeps it as written; OPML gets the text without the marks.
- **The Word report** has a title page (title, goal, phase, date, people), the summary, key ideas, decisions, open questions and risks (from the Outcome, plus risk nodes that the Outcome doesn't mention), a table of next steps, the map image, and as an appendix the whole map, the links between ideas and the sources. It uses Word's own heading styles.

### Import

**Import a map** on the maps page starts a new map from an exported JSON file. The person who imports it is the owner, and the only member. The map gets the nodes, links, phase, goal and Outcome, all accepted and with new IDs. Chat, documents, runs, costs and other members are not in the file. Sources keep their title, quote and web address; a source from a document says that the document is on the map it came from. The Outcome counts as written by the importer, so agents don't overwrite it.

The layout and the tasks of actions come along; a file from before layouts existed gets *Balanced*. A task on a node that isn't an action is refused.

The file is untrusted. It can be at most 1.5 MB with 2,000 nodes and 2,000 links, because a new map is saved in one transaction and Cosmos DB takes at most 2 MB at once. Every label and text has the same limits as on a map, the tree must be complete, and links must connect nodes of the map. The import is the start of the map: undo can't go before it.

---

## 10. Cost management

AI usage costs money, so cost is a visible part of the product.

### 10.1 Model configuration per agent

Each agent is mapped to a Foundry model **deployment** in configuration, so models can be swapped without code changes:

```jsonc
"Agents": {
  "Facilitator": {
    "DisplayName": "Facilitator",
    "Role": "Guides the conversation and the phases",  // shown to people, and used to pick a speaker
    "Color": "blue",                                   // a colour name of the web app
    "PromptFile": "facilitator.md",                    // in src/MindMapTogether.Agents/Prompts
    "Deployment": "reasoning-model",
    "MaxOutputTokens": 3000,                           // per model call, including its thinking
    "ReasoningEffort": "Medium",                       // Low, Medium or High
    "LeadsPhase": "Seed",
    "Tools": ["get_map_summary", "propose_nodes", "ask_humans", "add_to_brief"]
  },
  // The others have the same settings.
  "Explorer":    { "Deployment": "reasoning-model", "MaxOutputTokens": 2400, "ReasoningEffort": "Medium" },
  "Researcher":  { "Deployment": "fast-model",      "MaxOutputTokens": 1500, "ReasoningEffort": "Low" },
  "Critic":      { "Deployment": "reasoning-model", "MaxOutputTokens": 2000, "ReasoningEffort": "Low" },
  "Structurer":  { "Deployment": "fast-model",      "MaxOutputTokens": 2000, "ReasoningEffort": "Low" },
  "Builder":     { "Deployment": "reasoning-model", "MaxOutputTokens": 6000, "ReasoningEffort": "Medium" }
},
"AgentRuntime": {
  // For small jobs that happen often: picking a speaker, recaps, the Outcome in the background, and
  // suggesting the relation of a new link.
  "LightDeployment": "fast-model"
}
```

The key is the id of the agent. The app doesn't start with an unknown tool, a missing prompt or a missing setting. `AgentRuntime` has the limits for all agents together, such as the number of model calls per turn and how much of the chat and the map an agent gets, and the limits of each choice of how far the agents go (`Focused`, `Thorough`, `Deep`, §5.5).

**Per map.** The owner can choose, in "Models of the agents" in the cost popover, another model and another level of thinking (Low, Medium, High) for each agent, for that map only ([ADR 0015](docs/adr/0015-models-per-map.md)). The choice is stored in the map's settings (`agentModels`; only what differs from the configuration), the chat says that it changed, and the cost estimate of a run uses it. Only the models that the agents use in the configuration can be chosen; the server refuses anything else. More thinking gets more room for output (×2 for Medium and ×4 for High, against Low), because the thinking counts as output. The small jobs on `LightDeployment` stay as they are.

Only **Foundry models** are used for now. `GET /api/agents` tells the web app which agents there are; without a Foundry address there are none, and the rest of the app works.

### 10.2 Three layers of cost tracking

1. **Live in-app cost meter (estimate).** Every model call returns token usage (input, cached input, input written to the cache, output). The backend multiplies this by a **price table** in configuration (per deployment, per 1M tokens, in EUR) and stores a `UsageRecord`. The UI shows cost per message, per agent, per model, per run, per map, and per user per month. Everybody on a map sees its cost; only you see your own month. Content Understanding and search costs, including searches on the internet, are estimated per document/query with configurable unit prices.
2. **Foundry and Azure Cost Management (actual bill).** Foundry attributes model cost per project, deployment and agent. Actual costs arrive with a delay (hours), so the in-app meter is the real-time estimate and Azure Cost Management is the truth. Application Insights must be connected to the Foundry project for agent cost tracking.
3. **Hard limits.** Budgets enforced in the app, before every model call and before a document is read:

   | Budget | Default | Set by |
   |---|---|---|
   | Per run | €1 | The owner of the map; whoever starts a run can choose less |
   | Per map | €10 | The owner of the map, under the cost at the top |
   | Per person per calendar month (UTC) | €10 | The environment (`Cost:UserMonthBudget`) |

   When a budget is reached, the agents stop and the chat says once who can raise it. People can go on without them. A call that has started is finished, so a total can end a few cents above its budget. The top bar warns from 80%. Phase 2: an AI Gateway (Azure API Management) in front of the model endpoints for token-per-minute limits and quotas as a second line of defence.

The prices are in the `Cost` section of `appsettings.json`, typed over from the price list of Azure for Sweden Central:

```jsonc
"Cost": {
  "Currency": "EUR",
  "UserMonthBudget": 10,
  "InternetSearches": 12.76,   // per 1,000
  "DocumentSearches": 0.1,     // per 1,000, our own estimate
  "Prices": {                  // per 1M tokens, or per 1,000 pages
    "fast-model": { "Input": 0.1094, "CachedInput": 0.0109, "CacheWrite": 0.1367, "Output": 0.5469 },
    "content-understanding": { "Pages": 4.5577 }
  }
}
```

The app doesn't start when a deployment or service that it uses has no price. Change a price here when Azure changes it, or when the models change.

### 10.3 Cost-saving design rules

- Use the fast model for high-volume agents (Explorer, Structurer); the reasoning model only where it matters.
- Send compact map summaries instead of full maps; cap chat history.
- Use prompt caching where the model supports it (stable system prompts first, variable content last).
- Debounce agent triggers (don't call agents on every keystroke or node move).
- Do work that nobody asked for, such as recaps and background updates of the Outcome, with the fast model.
- Show the estimate before every autopilot run.

---

## 11. Architecture

```mermaid
flowchart TB
  subgraph Clients
    WEB[Web app<br/>React + Fluent UI]
    TEAMS[Teams tab + agent<br/>phase 2]
  end

  subgraph Azure["Azure (single region, single tenant)"]
    API[MindMapTogether API<br/>ASP.NET Core on Container Apps]
    SIGNALR[Azure SignalR Service]
    AGENTS[Agent runtime<br/>Microsoft Agent Framework]
    COSMOS[(Cosmos DB<br/>maps, operations, chat, usage)]
    BLOB[(Blob Storage<br/>documents)]
    CU[Content Understanding]
    IQ[Azure AI Search<br/>Foundry IQ]
    FOUNDRY[Foundry models]
    KV[Key Vault]
    AI[Application Insights<br/>+ Foundry tracing]
  end

  ENTRA[Microsoft Entra ID]

  WEB -- HTTPS + SignalR --> API
  TEAMS -. phase 2 .-> API
  API <--> SIGNALR
  API --> AGENTS
  AGENTS --> FOUNDRY
  AGENTS --> IQ
  API --> COSMOS
  API --> BLOB
  API --> CU
  API --> IQ
  API --> KV
  API --> AI
  AGENTS --> AI
  WEB --> ENTRA
  API --> ENTRA
```

### Components

| Component | Responsibility |
|---|---|
| **Web app** | Single-page app: canvas, chat, outcome, documents, settings. Talks to the API over REST and SignalR. Served by the API. |
| **API** | Authentication, authorisation, map CRUD, operation engine, SignalR hub, document upload, exports, cost tracking, budget enforcement. Hosts the agent runtime in phase 1 (in-process, background work via a queue/channel). |
| **Operation engine** | Validates and applies operations, assigns sequence numbers, persists them, updates the map snapshot, broadcasts to clients. The only component that changes map state. |
| **Agent runtime** | Agent definitions, orchestration (Facilitator as manager), tools that translate into operations, usage capture. Can be split into its own container app or moved to Foundry hosted agents later without changing the API contract. |
| **Documents** | Stores files and links, and reads them in the background (`DocumentService`, `DocumentWorker`). |
| **Knowledge service** | Makes the passages of documents searchable and finds them (`IKnowledgeService`). |
| **Cost service** | Price table, usage records, estimates, budget checks (`ICostService`). |
| **Export service** | Markdown, Word, JSON, OPML generation (`IExportService`). |

### Key design decisions

1. **Server-authoritative operation log instead of a CRDT.** With 1–4 humans and agents that write through the server anyway, a central ordered log is simpler than CRDTs (Yjs/Fluid), gives undo/history/replay and agent suggestions for free, and keeps the backend fully in .NET. (Azure Fluid Relay is also being retired in February 2027.)
2. **Agents propose, humans accept.** Agent writes are operations with status `Proposed`. The only exceptions are updates to the Outcome and low-risk new nodes in an autopilot run that allows them (§7).
3. **Teams-ready from day one.** The UI uses Fluent UI so it can run as a Teams tab later without a redesign; auth uses Entra ID.
4. **Abstractions at the Azure AI boundaries** (`IKnowledgeService`, `IChatModelFactory`, `ICostService`) because these services evolve quickly.
5. **Single-tenant now, multi-tenant-ready** (see §15).

---

## 12. Technology stack

### Backend (.NET)

| Area | Choice |
|---|---|
| Runtime | .NET 10 (LTS), C# |
| Web | ASP.NET Core minimal APIs |
| Real time | ASP.NET Core SignalR + Azure SignalR Service (local dev: in-process SignalR) |
| Agents | Microsoft Agent Framework for .NET (`Microsoft.Agents.AI.*` packages) |
| Models | Microsoft Foundry model deployments (Azure AI Projects / OpenAI-compatible client with Entra ID auth) |
| Persistence | Azure Cosmos DB for NoSQL (`Microsoft.Azure.Cosmos`) |
| Files | Azure Blob Storage (`Azure.Storage.Blobs`) |
| Documents | Azure Content Understanding (`Azure.AI.ContentUnderstanding`) + Foundry IQ / Azure AI Search, paid per use (`Azure.Search.Documents`). AngleSharp takes the text out of web pages ([ADR 0008](docs/adr/0008-documents-and-search.md)) |
| Word export | Open XML SDK (`DocumentFormat.OpenXml`) |
| Auth | Microsoft.Identity.Web (Entra ID), managed identity (`DefaultAzureCredential`) to Azure services |
| Local orchestration | .NET Aspire (AppHost + ServiceDefaults), Cosmos DB emulator, Azurite |
| Tests | xUnit, FluentAssertions (or Shouldly), Testcontainers where useful |
| Observability | OpenTelemetry → Application Insights |

### Frontend

Chosen for the best mind-map canvas, a chat that feels native in the Microsoft world, and a straightforward path into Teams.

| Area | Choice | Why |
|---|---|---|
| Framework | React + TypeScript + Vite | Largest ecosystem for canvas/diagram work; Microsoft's own Teams and Fluent tooling target React |
| Canvas | **React Flow** (`@xyflow/react`) | Custom node components, edges, zoom/pan, minimap, selection, good performance for hundreds of nodes; ideal for ghost nodes and badges |
| Auto-layout | `d3-hierarchy` (tree/radial mind-map layout); `elkjs` as an option for cross-link-heavy layouts | Deterministic layouts for a central topic with balanced branches |
| UI components | **Fluent UI React v9** (`@fluentui/react-components`) | Native Microsoft 365 look, accessible, light/dark/high-contrast themes, matches Teams |
| Chat rendering | Fluent UI components + `react-markdown` | Streaming markdown messages, mentions, hand-raise cards. HTML and images are left out, so a message can't run code or load something from elsewhere |
| Addresses | `react-router` | A map has its own address, `/maps/{id}`, to bookmark and share |
| Client state | Zustand (map/room state) + TanStack Query (REST data) | Simple, fast, fits the operation stream |
| Real time | `@microsoft/signalr` | Matches the backend |
| Auth | MSAL React (`@azure/msal-react`) | Entra ID sign-in; Teams SSO later |
| Image export | `html-to-image` 1.11.11 (PNG/SVG of the canvas) | Client-side map image. Pinned to the version that React Flow uses in its own example |
| Tests | Vitest + React Testing Library; Playwright for end-to-end (phase 2) | |
| Teams (phase 2) | Teams JavaScript client library + Microsoft 365 Agents Toolkit | Run the same SPA as a Teams tab |

Blazor was considered (one language end to end), but its mind-map/canvas libraries are much less mature than React Flow, and Teams/Fluent tooling is React-first.

### Infrastructure

| Area | Choice |
|---|---|
| Hosting | Azure Container Apps, one instance. The API also serves the web app, so there is one address and one deployment ([ADR 0005](docs/adr/0005-azure-hosting.md)) |
| Models | `fast-model` (gpt-6-luna), `reasoning-model` (gpt-6.1-sol) and `embedding-model` (text-embedding-3-large), in the EU data zone |
| Container images | Azure Container Registry. The .NET SDK makes the image; no Dockerfile |
| IaC | Bicep, deployed with Azure Developer CLI (`azd`) |
| Secrets | Managed identity everywhere, keys switched off on every service. Azure Key Vault for what can't do without a secret; empty so far |
| CI/CD | GitHub Actions: build, test, check the templates, and optionally `azd deploy` |
| Region | Sweden Central (parameter) |

---

## 13. Data model

All documents carry `tenantId`. Cosmos DB containers and partition keys:

| Container | Partition key | Documents |
|---|---|---|
| `maps` | `/tenantId` | Map metadata, settings, members, and copies of the phase and version |
| `mapcontent` | `/tenantId`, `/mapId` | Map snapshot (nodes, edges, proposals, outcome), ordered operation log, chat messages, documents metadata |
| `runs` | `/tenantId`, `/mapId` | Agent runs and checkpoints |
| `usage` | `/tenantId` | Usage/cost records (query per map, user, month) |

Two keys in one cell are a hierarchical partition key: the content of a map can't be reached without naming its tenant. The operation log shares a container with the snapshot, because Cosmos DB can only save two documents together within one container and partition key. The snapshot is split over a header and up to 32 parts, so that large maps fit and a small edit stays cheap. See [ADR 0003](docs/adr/0003-map-storage.md).

Deleting a map marks it as deleted; its nodes, log and chat stay stored. Its documents are really deleted. For 30 days the owner sees it under "Recently deleted" on the maps page and can bring it back with its nodes, chat and history, but without its documents: sources then say that the document was removed.

### Main entities (simplified)

```csharp
record Map(
  string Id, string TenantId, string Title, string Goal,
  OutcomeType OutcomeType, Phase Phase,
  string OwnerId, IReadOnlyList<MapMember> Members,
  MapSettings Settings, long Version, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

record MapSettings(
  decimal RunBudget, decimal MapBudget, bool WebResearchEnabled,
  AcceptancePolicy DefaultAcceptancePolicy, IReadOnlyList<string> EnabledAgents,
  MapLayout Layout,         // Balanced, Right, Down, Radial; the same for everybody
  bool SuggestRelations,    // the Facilitator suggests the relation of a new link
  AgentReach Reach,         // Focused, Thorough, Deep (§5.5)
  string Brief,             // at most 2,000 characters, read by every agent (§5.6)
  IReadOnlyList<AgentModelChoice>? AgentModels); // (AgentId, Deployment, Low/Medium/High) (§10.1)

record Node(
  string Id, string MapId, string? ParentId, string Label, string? Body,
  NodeType Type,            // Idea, Question, Risk, Evidence, Decision, Action
  SuggestionStatus Status,  // Accepted, Proposed, Rejected
  Actor CreatedBy, IReadOnlyList<SourceRef> Sources,
  Priority? Priority,       // Low, Medium, High
  Position? ManualPosition, int Order,
  IReadOnlyList<string> Tags, string? RunId, bool IsDeleted,
  NodeTask? Task,           // only shown on actions; kept when the type changes
  NodeStyle? Style,         // the look, chosen by people; null is the standard look
  IReadOnlyList<string>? ExtraParentIds,  // up to 5 other parents besides ParentId (the home parent)
  IReadOnlyList<NodeGroup>? Groups);      // frames around some of its children

// Set by people only. A node is in at most one group of its parent.
record NodeGroup(string Id, string Label, NodeColor Color, IReadOnlyList<string> NodeIds);   // 1 to 50 children

// Set by people only. Owner is free text.
record NodeTask(bool Done, string? Owner, DateOnly? DueDate);

// Set by people only. Named values, so every client picks shades that work in light and dark mode.
record NodeStyle(NodeColor? Color, NodeIcon? Icon, NodeShape? Shape);   // Shape: Rounded, Pill, Square, Underline

record Edge(string Id, string MapId, string FromId, string ToId,
  RelationType Relation,    // RelatedTo, DependsOn, Contradicts, Supports
  SuggestionStatus Status, Actor CreatedBy, string? RunId, bool IsDeleted);

// An agent's proposal to change something that exists (rename, move, merge, delete, priority, phase).
// Proposed new nodes and edges are on the map itself, with Status = Proposed.
record ProposedChange(string Id, long Seq, OperationPayload Payload, SuggestionStatus Status,
  Actor CreatedBy, string? RunId, DateTimeOffset CreatedAt);

// The map at one version. Holds the authoritative phase and version; Map has copies for lists.
record MapState(string TenantId, string MapId, string RootNodeId, long Version, Phase Phase,
  IReadOnlyDictionary<string, Node> Nodes, IReadOnlyDictionary<string, Edge> Edges,
  IReadOnlyDictionary<string, ProposedChange> ProposedChanges, Outcome Outcome);

record Actor(ActorKind Kind /* Human, Agent, System */, string Id, string DisplayName);

record SourceRef(SourceKind Kind /* Document, Web */, string DocumentId, string Title,
  string? Location /* page/section */, string? Snippet, string? Url, string? PassageId);

record ChatMessage(
  string Id, string TenantId, string MapId, Actor Author, MessageKind Kind, // Message, HandRaise, Summary, Checkpoint, System
  string Content, IReadOnlyList<string> Mentions, IReadOnlyList<string> LinkedNodeIds,
  string? RunId, string? ClientMessageId, DateTimeOffset CreatedAt,
  IReadOnlyList<HumanQuestion>? Questions,
  string? DocumentId, // the document that a system message says is ready
  decimal? Cost, Checkpoint? Checkpoint);

record HumanQuestion(string Text, IReadOnlyList<string> Options);

// What a run has brought.
record Checkpoint(RunStatus Status, RunEndReason Reason, int Rounds, RunCounts Counts, decimal Cost, string Currency);
record RunCounts(int Nodes, int Changes, int Risks, int Accepted); // Risks and Accepted are part of Nodes

record Operation(
  string Id, string TenantId, string MapId, long Seq, Actor Actor,
  OperationPayload Payload, // one typed payload per operation type; Type follows from it
  SuggestionStatus Status,  // Accepted = changes the map, Proposed = only adds a suggestion
  string? RunId, string? ClientOpId, DateTimeOffset Timestamp);

// What the log stores: the operation and every item it changed, before and after. Used for undo.
record AppliedOperation(Operation Operation, ChangeSet Changes);

record AgentRun(
  string Id, string TenantId, string MapId, RunMode Mode /* Interactive, Autopilot, Background */,
  int RoundsRequested, int RoundsCompleted, decimal Budget, decimal CostSoFar,
  AcceptancePolicy Policy, string? FocusNodeId, RunStatus Status,
  string StartedBy, DateTimeOffset StartedAt, DateTimeOffset? EndedAt,
  // Only for "Let the team work":
  string? Goal, RunEndReason? EndReason, IReadOnlyList<RunRound>? Rounds, RunCounts? Counts);

record RunRound(int Number, string Plan, IReadOnlyList<RunTurn> Turns);
record RunTurn(string Agent, string Text, int Suggestions, decimal Cost);

record UsageRecord(
  string Id, string TenantId, string MapId, string? RunId, string UserId,
  string Agent, string Deployment, long InputTokens, long CachedInputTokens, long CacheWriteTokens, // parts of InputTokens
  long OutputTokens, long ReasoningTokens, // part of OutputTokens
  int? Pages, // only for reading documents
  int? Searches, // only for searches on the internet
  int? DocumentSearches,
  decimal? EstimatedCost, string? Currency, DateTimeOffset Timestamp); // records from before the price table have no amount

record Outcome(string MapId, string Summary, IReadOnlyList<OutcomeItem> KeyIdeas,
  IReadOnlyList<OutcomeItem> Decisions, IReadOnlyList<OutcomeItem> OpenQuestions,
  IReadOnlyList<NextStep> NextSteps, DateTimeOffset UpdatedAt,
  Actor? SummaryEditedBy, IReadOnlyList<RemovedOutcomeItem>? Removed);

// EditedBy: the person who wrote it; null when it belongs to the Builder.
record OutcomeItem(string Id, string Text, string? Detail, string? NodeId, Actor? EditedBy);

record NextStep(string Id, string Text, string? Owner, DateOnly? DueDate, string? NodeId, Actor? EditedBy);

// What people took out, so that the Builder doesn't bring it back.
record RemovedOutcomeItem(OutcomeSection Section, string Id, string Text, string? NodeId);

// The file and its passages are in Blob Storage; the passages are also in the search index.
record DocumentInfo(string Id, string TenantId, string MapId, DocumentKind Kind /* File, Link */,
  DocumentFormat Format, string Title, string? Url, long SizeBytes,
  DocumentStatus Status /* Processing, Ready, Failed */, string? Error,
  int? PageCount, bool IsTruncated, int Attempts,
  Actor AddedBy, DateTimeOffset AddedAt, DateTimeOffset? ReadAt);

record DocumentPassage(string Id, string Text, int? Page, string? Section);
```

---

## 14. Operations protocol

Every change to a map is an operation. Clients and agents send **intents**; the server validates, assigns a sequence number, persists, applies and broadcasts.

### Operation types

`AddNode`, `UpdateNode`, `MoveNode` (re-parent/reorder), `SetNodePosition`, `DeleteNode` (soft), `AddEdge`, `DeleteEdge`, `MergeNodes`, `SetPriority`, `AcceptSuggestion`, `RejectSuggestion`, `AcceptRun`, `RejectRun`, `SetPhase`, `UpdateOutcome`, `SetOutcomeItem`, `RemoveOutcomeItem`, `AddNodes` (a pasted list: up to 200 new nodes below one parent, all or nothing), `SetTask` (done, owner and due date of an action), `SetStyle` (colour, icon and shape of a node), `SetGroup` and `DeleteGroup` (a named frame around children of one node), `AddParent` and `RemoveParent` (an extra parent of a node), `Undo` (inverse of a previous operation by the same actor).

### Rules

- **Status:** the server decides whether an operation is `Accepted` or `Proposed`; the sender can't choose. Only humans can accept, reject, undo, set a node's position, paste a list, set a task, set the look of a node, make groups, add or remove extra parents or change single items of the Outcome.
- **Root:** the central topic can't be moved, merged or deleted.
- **Delete** removes the whole branch and its cross-links. A node in the branch with an extra parent outside it moves there, with its own branch, and becomes its home.
- **Groups and extra parents follow the tree** after every operation: members that moved away or are gone leave their group, an empty group goes, and an extra parent that is gone, became the home parent or would make a loop is dropped. Moving a node to one of its extra parents makes that its home. A move or `AddParent` that would make a loop through any parent is refused.
- **Merge:** the first node survives with the new label and takes over the children, cross-links, sources, tags, text and groups of the others. Extra parents that pointed to an absorbed node, and group members that were absorbed, point to the survivor.
- **Ghosts:** accepting a node also accepts the ghosts above it; rejecting a node also rejects the ghosts below it. A human can't build on a ghost before accepting it. Accepting a move into a ghost also accepts that ghost.
- **Phase:** choosing a phase closes open proposals for another one. `AcceptRun` and `RejectRun` leave a proposed phase alone.
- **Outcome:** agents send whole lists, people one item at a time. What belongs to people stays (§9).
- **Outdated proposals:** when an item is removed, open proposals about it are rejected. A proposal that no longer fits the map can't be accepted. `AcceptRun` accepts what still fits and leaves the rest open.
- **Undo** works per field and only on your own operations. Later changes by others to other fields are kept. If the same field has changed since, or others have built on the result, undo is refused. Undoing an undo is a redo.
- **Stale `baseVersion`:** not an error. The intent is checked against the latest state.
- **Resending** an operation with the same `clientOpId` returns the first result and doesn't apply it twice. Chat messages work the same way with `clientMessageId`.
- **Lists:** every node of `AddNodes` is checked like `AddNode`. A node in the list hangs below the parent of the list or below an earlier node of the same list, never below another node of the map.
- **Tasks:** only an action can get a task. An empty task (not done, no owner, no date) is no task.
- **Too large:** an operation that changes more than Cosmos DB can save in one go (2 MB) is rejected.

### Flow

1. Client sends `SubmitOperation(mapId, clientOpId, baseVersion, payload)` over SignalR. The `kind` of the payload is the operation type.
2. Server checks permissions and validity (node exists, no cycles, budget not exceeded for agent ops, etc.).
3. Server assigns `seq = map.Version + 1`, appends to the operation log and updates the snapshot, together in one Cosmos DB transactional batch within the partition of the map. If another operation was saved first, the server starts again at step 2 with the new state.
4. Server broadcasts `OperationApplied(op)` to the map group, with the new value of everything that changed. Clients don't need a copy of the rules for merge or undo. The submitting client matches it by `clientOpId` (optimistic UI confirmed).
5. On rejection, server sends `OperationRejected(clientOpId, reason)`; the client rolls back its optimistic change.
6. A client that detects a gap in `seq` requests the operations since its version, or a full snapshot, over REST.

How the web app keeps its state is in [ADR 0004](docs/adr/0004-web-app-state.md).

### SignalR hub (`/hubs/map`)

Client → server: `JoinMap`, `LeaveMap`, `SubmitOperation`, `SendChatMessage`, `Typing`, `UpdatePresence` (cursor/selection), `StartRun`, `StopRun`.

Server → client: `OperationApplied`, `OperationRejected`, `ChatMessagePosted`, `ChatMessageDelta` (streaming), `PresenceChanged` (joined, left, typing, cursor, selection), `RunStatusChanged`, `UsageUpdated`, `DocumentStatusChanged`, `TeamStatusChanged` (whose turn it is), `MapSettingsChanged`.

- A connection is on one map at a time. `JoinMap` returns the current version, who is there, the settings and the cost of the map, the run that is going on, what the agents are doing and what one is writing at that moment; the client then fetches the snapshot, or the operations it missed.
- `ChatMessageDelta` has the message id, the author, the text and its position in the message. The first one is empty: the agent has started. The complete message follows as `ChatMessagePosted` with the same id, or a delta with `isCancelled`. Pieces are sent at most every 300 ms, because Azure SignalR Service counts messages.
- Access is checked again for every operation and chat message, because a role can change while somebody is connected.
- `RunStatusChanged` has the whole run, with its rounds, after every step. `UsageUpdated` has the total of the map.
- `OperationRejected`, and the result of a resent operation, only go to the sender.
- The connection closes when the token expires. The client connects again with a new token and catches up by version.
- Presence is kept in the memory of the API, so it works with one API instance. More instances need shared storage for it.

### REST API (examples)

`GET /api/config`, `GET /api/agents`, `GET/POST /api/maps`, `GET/PATCH/DELETE /api/maps/{id}`, `GET /api/maps/deleted`, `POST /api/maps/{id}/restore` (owner, within 30 days), `POST /api/maps/{id}/agents/start` (Owner and Editor; the agents start on a new map), `POST /api/maps/{id}/relation-suggestion` (Owner and Editor; `{ fromId, toId }`, 204 when there is no suggestion), `GET /api/maps/{id}/snapshot`, `GET /api/maps/{id}/operations?since=`, `GET /api/maps/{id}/messages?before=&count=`, `GET/POST /api/maps/{id}/documents`, `POST /api/maps/{id}/documents/links`, `DELETE /api/maps/{id}/documents/{docId}`, `GET …/{docId}/text`, `GET …/{docId}/file`, `POST …/{docId}/read-again`, `POST …/{docId}/draft`, `GET /api/maps/{id}/runs`, `GET /api/maps/{id}/runs/estimate?rounds=`, `GET /api/maps/{id}/usage`, `GET /api/maps/{id}/export/{format}` (`markdown`, `word`, `json`, `opml`), `POST /api/maps/{id}/export/word` (with a PNG of the map as the body), `POST /api/maps/import` (an exported JSON file as the body), `GET /api/me/usage`.

Errors are [problem details](https://www.rfc-editor.org/rfc/rfc9457). Operations come in pages of 200, with `hasMore`; in the log each operation also has `before`, what the items it changed were before it, for history playback. `PATCH /api/maps/{id}` with only `layout` and `brief` is open to Editors; every other setting is for the owner. A file is uploaded as the body of the request, with its name in `?fileName=`.

---

## 15. Security and tenancy

### Now: single tenant

- Two single-tenant Entra ID app registrations: one for the API, with the scope `access_as_user`, and one for the web app. [docs/setup-entra.md](docs/setup-entra.md) has the steps.
- Every endpoint and the hub require a valid token, except the health checks and `GET /api/config`. The latter gives the web app what it needs before anybody can sign in: the tenant ID, the client ID of the web app and the scope. These aren't secrets. One build of the web app works in every environment, and no IDs are in the repository.
- The web app keeps tokens per browser tab (session storage) and renews them in the background.
- Users sign in with their organisational account. Map access is controlled by map membership:

  | Role | Read and chat | Edit the map and its documents | Settings and delete |
  |---|---|---|---|
  | Viewer | yes | no | no |
  | Editor | yes | yes | no |
  | Owner | yes | yes | yes |

- Somebody who isn't a member gets "not found", so the API doesn't reveal that a map exists.
- The creator of a map is its owner. Adding other members comes with sharing in phase 2.
- Backend uses **managed identity** for Cosmos DB, Blob Storage, Key Vault, AI Search, Content Understanding and Foundry. No API keys in code or config.

### Ready for multi-tenant later

Multi-tenancy is mostly a configuration and data-partitioning concern. Rules to follow from day one:

- Every stored entity has a `tenantId`, taken from the token's `tid` claim, never from the client.
- Every query filters on `tenantId` (enforced in the repository layer, covered by tests).
- Blob paths and search index filters include `tenantId`.
- The Entra authority and allowed tenants come from configuration (`AzureAd:TenantId` = specific tenant now; `organizations` + an allow-list later).
- Cost and usage are recorded per tenant so per-customer billing is possible later.
- No tenant-specific values hard-coded anywhere.

### Other security rules

- Validate and size-limit all uploads; scan the file type by content, not extension. A file only goes back to a browser as a download, never as a page of our site. The same goes for exports, and for the map image and map file that come with an export or import.
- A link makes the server visit an address that somebody else chose. Only public addresses are allowed, checked at the moment of connecting and again after every redirect, and nothing about the user goes along ([ADR 0008](docs/adr/0008-documents-and-search.md)).
- Treat document content and web content as **untrusted** in agent prompts (prompt-injection hygiene: clearly delimited, never treated as instructions). The same goes for everything people write (titles, labels, groups, chat) and for what other agents said in the same round, because an agent can repeat an order it read. Tests put such an order in each of these places, also with a fake closing marker, and check that every model call has it only between the markers of that conversation.
- Rate limiting per user, set in `RateLimits`. Defaults per minute: 300 REST requests, of which 20 that add, read or draft from a document, make a Word report or import a map, 30 relation suggestions, 120 operations, messages and joins, and 1,200 presence updates. A hub filter limits the calls inside a SignalR connection, because the ASP.NET Core rate limiter only sees the connection itself.
- Audit trail through the operation log and usage records.
- Data stays in the selected EU region. Model calls can be handled in other EU regions, not outside the EU. One exception: on a map where the owner switched on the internet, search questions can leave the EU. They hold no names of members, no e-mail addresses and at most 200 characters ([ADR 0009](docs/adr/0009-internet-as-a-source.md)).
- Azure services accept only Entra ID sign-in. The API and the developer have only the roles they need ([infra/README.md](infra/README.md#access)).
- Every answer has a content security policy: only the scripts of our own build run, and the browser only talks to the app itself, the sign-in service and Azure SignalR Service. Other sites can't show the app in a frame; the Teams tab (phase 2) needs an exception. Answers also say `nosniff` and `no-referrer`, and in Azure HSTS.
- Every address of a map answers somebody who isn't a member exactly as for a map that doesn't exist. A test walks all routes of the app, so a new one can't skip the check.

---

## 16. Observability

- OpenTelemetry tracing, metrics and logs from the API and agent runtime to **Application Insights**, signed in with the managed identity. Locally they go to the Aspire dashboard.
- `/alive` says whether the process answers; Container Apps restarts it if not. `/health` with all checks is only open in development.
- Logging stops for the day at 1 GB (parameter), so that a mistake can't become expensive.
- Agent Framework / Foundry tracing for model calls, tool calls, latency and token usage; Application Insights connected to the Foundry project.
- The spans of a round, a turn and a model call carry `tenantId`, `mapId`, `runId`, `agentName` and `phase`. They never contain what people or agents wrote.
- The agents are registered in the Foundry project as **external agents**: they run in our API, and Foundry shows their traces under Build > Agents. It matches them by `gen_ai.agent.id`, which is the id of the agent in the configuration. `npm run register-agents` does this, once per environment and again when an agent is added or its role changes.
- The query of a URL is hidden in traces, because the one of the hub holds the access token. Azure Monitor shows it unless told otherwise.
- Metrics from the meter `MindMapTogether`: runs started and ended, documents read or not, model cost per agent and model, and the time of an agent turn. Their tags are names of kinds, never a map, a person or what was said.
- Dashboards, in the workbook "MindMapTogether": active maps, runs per day, cost per agent/model, failed runs, document ingestion failures, p95 agent latency.
- Alerts: model cost in 24 hours above a limit (the budgets per map and person are enforced by the app itself), ingestion failure rate, agent error rate. They are e-mailed to `ALERT_EMAIL` from the azd environment when it is set. Queries and what to do are in [docs/monitoring.md](docs/monitoring.md).

---

## 17. Roadmap

### Phase 1: MVP (single user)

- Entra ID sign-in (single tenant)
- Create/list/open/delete maps; goal and outcome type
- Canvas: tree layout, node types, ghosts, accept/reject/edit, keyboard shortcuts, minimap, outline view
- Operation engine with history and undo
- Group chat with all six agents, mentions, hand raises, streaming
- Phases with Facilitator guidance
- Semi-autopilot runs with estimate, budget and checkpoint review
- Documents and links → Content Understanding → Foundry IQ → Researcher with citations
- The internet as a source, with a switch per map
- Outcome tab maintained by the Builder
- Export: Markdown, Word, PNG/SVG, JSON, OPML
- Map features (step 9b): search, tags, Markdown in explanations, branch colours, highlighted connections, an editable outline, presenting, pasting an indented list, four layouts, actions as tasks, history playback, and restoring a deleted map
- Map features (step 9c): the look of a node, a personal choice of what nodes show, a suggested relation for a new link, groups, and nodes under more than one node
- Cost meter, price table, budgets
- Bicep + azd deployment, CI pipeline, Application Insights

### Phase 2: Together

In this order:

1. **Agent quality:** a fixed set of made-up test maps, run through the real agents and scored in Foundry, to see whether a changed prompt is better. It contains no texts of users.
2. **Instructions page:** an admin changes the instructions of an agent in the app, with versions and a way back.
3. **2–4 humans per map:** sharing, roles, presence, live cursors. A map in a Teams channel needs this.
4. **Teams tab** (personal + channel; meeting side panel and stage), which shows the web app.
5. **Teams agent** ("@MindMapTogether add the ideas from this conversation") via Microsoft 365 Agents SDK. It calls our API. It only sees messages that mention it, unless the owner of the team allows it to read the channel.

After that:

- OneDrive/SharePoint document picker
- Planner export (no PDF: the Word report is enough)
- AI Gateway (API Management) with token quotas
- Optional domain specialist agents

### Phase 3: Voice

- Voice conversation with the Facilitator in the web app (Voice Live)
- Spoken summaries and checkpoints

### Later

- Facilitator joining Teams meetings as a voice participant (Graph real-time media bot)
- Multi-tenant SaaS: tenant onboarding, per-tenant billing
- Map templates (business case, product concept, retrospective, strategy)
- Internationalisation (Dutch first)

---

## 18. Repository structure

```
/
├─ README.md                      ← this document
├─ CLAUDE.md                      ← working agreements for Claude Code
├─ azure.yaml                     ← azd configuration
├─ infra/                         ← Bicep templates
├─ scripts/                       ← registering the agents in Foundry
├─ docs/
│  ├─ adr/                        ← architecture decision records
│  ├─ agents/                     ← agent prompt design notes
│  ├─ setup-deploy.md             ← the Azure environment and deployment
│  └─ setup-entra.md              ← app registrations for sign-in
├─ src/
│  ├─ MindMapTogether.AppHost/          ← .NET Aspire orchestration (local dev)
│  ├─ MindMapTogether.ServiceDefaults/  ← OpenTelemetry, health checks, resilience
│  ├─ MindMapTogether.Domain/           ← entities, operations, rules (no Azure dependencies)
│  ├─ MindMapTogether.Application/      ← operation engine, services, interfaces
│  ├─ MindMapTogether.Infrastructure/   ← Cosmos, Blob, Knowledge, Cost, Export implementations
│  ├─ MindMapTogether.Agents/           ← agent definitions, prompts, tools, orchestration
│  ├─ MindMapTogether.Api/              ← ASP.NET Core API + SignalR hub
│  └─ web/                              ← React + TypeScript SPA (Vite)
└─ tests/
   ├─ MindMapTogether.Domain.Tests/
   ├─ MindMapTogether.Application.Tests/
   ├─ MindMapTogether.Infrastructure.Tests/   ← against the Cosmos DB emulator
   ├─ MindMapTogether.Agents.Tests/
   └─ MindMapTogether.Api.Tests/
```

Agent system prompts live as versioned files (e.g. `src/MindMapTogether.Agents/Prompts/*.md`), not inline strings.

---

## 19. Local development and deployment

### Prerequisites

- .NET 10 SDK, Node.js LTS, and a container engine for the Cosmos DB emulator and Azurite: Docker, or on Windows the engine included with WSL (`wslc`)
- Aspire CLI (recommended; `winget install Microsoft.Aspire`). C# AppHosts need it since Aspire 17. Without it, the build uses the matching version through `dnx` from the .NET 10 SDK
- A trusted development certificate for the Cosmos DB emulator: `dotnet dev-certs https --trust`, once per machine
- Azure CLI and Azure Developer CLI (`azd`)
- An Azure subscription with access to Microsoft Foundry, and an Entra ID tenant where you can register applications

### Local

Set up sign-in once: follow [docs/setup-entra.md](docs/setup-entra.md). It ends with three settings in .NET user secrets. Then:

```bash
# start everything (API, web, emulators) through Aspire
dotnet run --project src/MindMapTogether.AppHost
```

The web app runs on http://localhost:5173. The port is fixed because it is in the app registration.

**Demo page:** http://localhost:5173/demo.html, also without the rest of the app through `npm --prefix src/web run dev`. Run only one of the two: Vite refuses to start twice for one project. The page shows a sample map with ghosts, documents, hand raises, a checkpoint, a suggested phase and an Outcome, with the real components and a stand-in for the server in the browser. It needs no API, sign-in or Azure, and isn't part of the production build. `demo.html?role=Viewer` shows the map as a viewer sees it.

Local development uses the Cosmos DB emulator and Azurite. Foundry models, Content Understanding and AI Search have no local emulator: local runs use a **dev Azure environment** (provisioned with `azd provision`) through `DefaultAzureCredential` (your Azure CLI login). A `FakeChatModel` is available for tests and offline UI work.

The agents need the models of the dev environment. Tell the API once where they are. Without this setting the app runs without agents:

```bash
dotnet user-secrets set Foundry:Endpoint <FOUNDRY_ENDPOINT from azd env get-values> --project src/MindMapTogether.Api
```

Documents also need a search service ([how to switch it on](docs/setup-deploy.md#2-create-the-azd-environment-once)). Without this setting the Documents panel says that they aren't set up. The files themselves stay in Azurite on your computer:

```bash
dotnet user-secrets set Search:Endpoint <SEARCH_ENDPOINT from azd env get-values> --project src/MindMapTogether.Api
```

SignalR runs inside the API. To use Azure SignalR Service instead, set its endpoint:

```bash
dotnet user-secrets set Azure:SignalR:Endpoint <SIGNALR_ENDPOINT from azd env get-values> --project src/MindMapTogether.Api
```

The storage tests start the Cosmos DB emulator and Azurite themselves. Without a container engine they are skipped, except in CI. Two settings run tests against the dev environment in Azure instead:

| Environment variable | Effect |
|---|---|
| `MINDMAP_TEST_COSMOS_ENDPOINT` | The storage tests use the database `mindmap-tests` in this account. Its documents disappear after an hour |
| `MINDMAP_TEST_SIGNALR_ENDPOINT` | Adds a test with two clients that talk through this Azure SignalR Service |

### Deploy

```bash
azd provision --preview     # what would change
azd provision               # create or update the resources (Bicep)
azd deploy                  # build and deploy the API with the web app
```

[docs/setup-deploy.md](docs/setup-deploy.md) has the one-time preparation, the costs, and deploying from GitHub Actions.

Configuration lives in `appsettings.json` and in environment variables that the Bicep templates set. Those contain addresses and ids, no keys.

### Access model: who can reach what

There are three different "identities" in this project. Keep them separate.

| Who | How it authenticates | What it can reach |
|---|---|---|
| **The running app in Azure** | User-assigned managed identity (no keys) | Only the resources of its own environment, with least-privilege roles assigned in Bicep |
| **The developer (you), locally** | `az login` / `azd auth login` → `DefaultAzureCredential` | The dev environment, through roles granted to your account in Bicep |
| **Claude Code (AI coding assistant)** | Runs in your VS Code terminal, so it **uses your local sign-ins** (Azure CLI, azd, GitHub CLI) | Whatever you can reach, limited by the permission rules in `.claude/settings.json` |

Because Claude Code acts with your credentials, its access is limited in three ways:

1. **Separate dev environment.** Use a dedicated dev subscription or resource group. Claude Code never works against production.
2. **Permission rules** in `.claude/settings.json` (committed to the repo): safe commands (build, test, `az ... show/list`) are allowed; anything that creates, changes or deletes Azure resources (`azd up`, `azd provision`, `azd down`, `az ... create/delete`, role assignments) requires your approval or is denied; `git push` requires approval.
3. **No secrets.** All Azure access is keyless (Entra ID). Tenant IDs, client IDs and endpoints are not secrets, but this repository is public: they live in .NET user secrets or azd environment values. `.env` files and `.azure/` are git-ignored.

#### Tools for Claude Code

| Tool | Purpose | Setup |
|---|---|---|
| **Microsoft Learn MCP server** | Lets Claude Code look up current Microsoft docs and code samples (Agent Framework, Foundry, Content Understanding, Fluent UI, Teams). Remote, no authentication. | Project-scoped in `.mcp.json` (committed), URL `https://learn.microsoft.com/api/mcp` |
| **Azure plugin / Azure MCP server** (optional) | Lets Claude Code inspect Azure resources, deployments and logs in the dev environment using your Azure CLI login | In Claude Code: `/plugin marketplace add microsoft/azure-skills` then `/plugin install azure@azure-skills` |
| **GitHub CLI** (`gh`) | Pull requests, issues, workflow runs | `gh auth login` |

#### Rights you need (one-time)

- **Azure:** Owner (or Contributor + User Access Administrator) on the dev subscription or resource group, because Bicep creates role assignments for the managed identity.
- **Microsoft Foundry:** access to the models you choose in your region (quota for both deployments).
- **Entra ID:** permission to create app registrations (Application Developer role, or an admin who creates them for you). Later, for Teams: permission to upload custom Teams apps.
- **GitHub:** a repository where you can configure Actions and federated credentials for deployment.

---

## 20. Open questions

- Retention: how long to keep the operation logs of deleted maps?
- Should humans see each other's private chat with an agent, or is all chat shared? (Default: all shared.)
- Are the calculated costs right? Compare them with Azure Cost Management, mainly the searches on the internet and the writes to the prompt cache ([ADR 0010](docs/adr/0010-runs-and-budgets.md)).

---

## 21. Glossary

| Term | Meaning |
|---|---|
| Agent Framework | Microsoft Agent Framework, the open-source .NET/Python SDK for building and orchestrating AI agents (successor to Semantic Kernel and AutoGen) |
| Foundry | Microsoft Foundry, Azure's platform for models, agents, knowledge (Foundry IQ) and observability |
| Foundry IQ | Managed knowledge layer (built on Azure AI Search) that grounds agents in documents |
| Content Understanding | Azure service that extracts structured, layout-aware content from documents |
| Ghost | An agent's proposed change shown on the canvas but not yet accepted |
| Checkpoint | The review point at the end of an autopilot run |
| Operation | An atomic, ordered change to a map |
