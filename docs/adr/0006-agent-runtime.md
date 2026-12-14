# ADR 0006: How the agents run

- **Status:** accepted
- **Source:** README sections 5, 6.1 and 10

## Context

Agents join the group chat and suggest changes to the map. The hub has to stay fast while a model thinks, people should see an answer grow, and an agent must never be able to do more than suggest. Documents and chat can contain text that tries to give an agent orders.

## Decision

**1. Microsoft Agent Framework runs a round, and our code decides what happens.** A round uses the built-in group chat with our own manager. `ChatRules` holds the rules of README section 6.1 as plain code. A model only decides what rules can't: who should answer when nobody was mentioned. That call uses the fast model.

**2. Agents work in the background.** The hub and `POST /api/maps` put a trigger in a queue in memory. One round runs per map, and a few maps at the same time. Messages that arrive meanwhile are answered together in the next round.

**3. What an agent writes is its chat message.** There is no `post_message` tool. The text is sent in pieces while it is written, and then stored once under the same id. Nodes suggested in the same turn are linked to it.

**4. Tools suggest, and nothing else.** A tool works on one map of one tenant, fixed before the model is called. Changes go through `OperationEngine` with the agent as actor, which makes them suggestions. A tool that can't do something answers with the reason, so the model can try something else.

**5. The models are reached through the v1 address of the Foundry resource and the Responses API**, with `DefaultAzureCredential`. The service is told not to store conversations.

**6. Agents are configuration:** name, role, colour, prompt, model, limits and tools. A mistake in it stops the app from starting.

## Reasons

- *Rules in code:* "at most two answers" should always be true, can be tested without a model, and costs nothing.
- *No `post_message`:* the arguments of a tool arrive as JSON, which can't be shown while it is being written.
- *One call with several nodes or questions:* in a trial the small model made one suggestion per call and reached its limit after three. With a list it made five suggestions in half the calls.
- *Pieces every 300 ms:* the free tier of Azure SignalR Service has a limit per day, and reading doesn't need more.
- *No preview packages:* `Microsoft.Agents.AI.Foundry` is a preview, and the OpenAI client reaches the same models.

## Protection against orders in content

1. Everything that people wrote is put between markers with a random code per round. The prompts say that it is content.
2. That isn't a guarantee, so the limits are in code: only the tools of that agent, only this map, only suggestions, a maximum number of model calls and suggestions, and a person who accepts.

## Alternatives considered

- **Agents hosted by Foundry:** less to run ourselves, but our chat rules, our operation log and streaming to several people would have to be built around it. The agents are registered there as external agents, so that Foundry shows their traces.
- **Letting a model manage the whole conversation:** more flexible, but slower, more expensive and hard to test.
- **A queue in Service Bus:** survives a restart. Not worth a service while there is one instance and a lost answer only means asking again.

## Consequences

- If the app restarts while an agent is writing, that answer is lost. Suggestions that were already made stay.
- The queue, like presence, works with one instance of the API ([ADR 0005](0005-azure-hosting.md)).
- Signing in without a key, the Responses API and not storing conversations are marked as experimental in otherwise released packages. They are used in one file, `FoundryChatModelFactory`.
- Every model call is stored as a `UsageRecord`, with tokens but without an amount until build step 8. Until then only the fixed limits stop an agent.
