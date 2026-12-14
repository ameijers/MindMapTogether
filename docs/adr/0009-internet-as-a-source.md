# ADR 0009: The internet as a source

- **Status:** accepted
- **Source:** README sections 5, 8 and 15
- **Replaces:** decision 7 of [ADR 0008](0008-documents-and-search.md)

## Context

The agents could only use documents and links that people had added. In use, that felt like a wall: somebody asks for examples or numbers, and the team says that it can't look them up. The web search of Foundry can do it, but its questions can leave the Azure compliance boundary, while this app promises that data stays in the EU.

## Decision

**1. One switch per map, "Use the internet", off by default.** Only the owner can change it, everybody can see it, and the chat says when it changes. The text next to the switch says what leaves the app. `AgentRuntime:AllowWebSearch` switches it off for a whole environment.

**2. Only the search question goes out.** The agent with the map and the chat doesn't search. It gives `search_web` up to three questions, and a separate model call without any other content does the search. So the search tool never sees the map, the chat or a document. Code checks each question: at most 200 characters, no e-mail address and no name of a member. The setting is read again just before every search.

**3. The web search of Foundry, on the model that we already use.** It needs no new service, key or package.

**4. Every finding keeps its page.** What has no link to a page is dropped. Evidence still needs a source that was found in the same turn. The text below such a source is a summary by the model and not a quote, and the app says so.

**5. The Researcher and the Explorer can use it.** One looks for facts, the other for examples that lead to ideas. The others work with what is on the map.

**6. At most four searches per answer,** for all agents together (`MaxWebSearchesPerRound`). The number is stored as usage.

## Alternatives considered

- **Giving the search tool to the agents directly:** one model call less, but the search would then run in a call that has the map, the chat and passages from documents in it.
- **A separate search service:** more control over where the data goes, but another service with its own contract and key.
- **Only links that people add:** stays possible, and is still the way to use one specific page in full.

## Consequences

- With the switch on, search questions are an exception to the rule that data stays in the EU. A question such as "repair café insurance in the Netherlands" also shows what a map is about. The owner decides that for each map.
- The checks on a question are a safety net, not a guarantee. A text on a page or in a document could try to make an agent put something from the map in a question. The length, the separate call and the limit on the number of searches keep that small.
- A search costs about $7 or €13 per 1,000, plus the tokens of the pages. The price list of Azure has both, and only a bill can show which one applies. The app counts the higher one ([ADR 0010](0010-runs-and-budgets.md)). In a trial, one search used about 12,500 input tokens of the fast model.
- An answer with searches takes 17 to 24 seconds, against 5 to 10 without.
- An administrator can block web search for the whole Azure subscription. The agents then say that they couldn't search.
