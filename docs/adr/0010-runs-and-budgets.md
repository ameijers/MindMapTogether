# ADR 0010: Runs and budgets

- **Status:** accepted
- **Source:** README sections 7 and 10

## Context

People can let the agents work by themselves for a few rounds. That needs an answer to three questions: how people follow it without a chat full of agents, how it stops, and what it may cost. Until now the app stored tokens, but knew no amounts.

## Decision

**1. A run is quiet.** The agents don't post messages while they work by themselves. People see a status line with the round, the agent and the cost, and one checkpoint message at the end. What every agent did is in the Activity tab. Six to ten messages per run would hide the conversation between people.

**2. People go first, between two rounds.** A message during a run is answered after the round that is going on, and then the run continues. Stopping a round halfway would throw away work that is already paid for. **Stop** does break off at once; what is on the map stays.

**3. The Facilitator judges and plans in one call,** on the fast model. It reads what was done, and then plans the next round or ends the run. Two separate calls would read the same things twice.

**4. The limits of a run are code, not prompts:** at most 5 rounds, 3 agents per round and 30 suggestions; only inside the chosen branch; no questions to people and no raised hands; one run per map at a time. A run also ends when a round brings nothing new.

**5. "Accept automatically" only covers new ideas, questions, risks and evidence,** is off by default and is chosen per run. `AcceptRun` and `RejectRun` work on what is still open, and never on a change of phase.

**6. Costs are calculated in the app, from a price table in `appsettings.json`.** Azure reports the real costs hours later, which is too late to stop something. The app doesn't start when a deployment or service in use has no price. Usage from before this table gets an amount with the prices of today.

**7. Three budgets: per run, per map, and per person per month.** The owner sets the first two, the environment sets the last one. They are checked before every model call and before a document is read. Every agent in a round counts for the person who asked.

**8. Totals live in the memory of the API,** and are read from Cosmos DB once. That works because there is one API instance, as with presence.

## Alternatives considered

- **Every agent posts in the chat during a run:** shows more, but nobody reads ten messages of agents in a row.
- **Reserving an amount before every call:** would keep the total exactly below the budget. It needs a guess of the cost of each call, and then refuses calls that would have fitted.
- **Budgets in Azure:** Azure Cost Management can warn, but doesn't stop anything. An AI Gateway can limit tokens, and stays on the roadmap as a second line of defence.

## Consequences

- A call that has started is finished, so a total can end a few cents above its budget. In a trial, a run with a budget of €0.01 ended at €0.019.
- When somebody presses Stop, the model call at that moment is broken off and doesn't report its tokens. Azure may still charge them, so the app can show a little less than the bill.
- The amounts are estimates. New prices have to be typed over from the price list of Azure.
- If the API restarts during a run, the run is closed the next time somebody opens the map or its Activity tab.
- More than one API instance needs shared storage for the totals and the current run.
- In trials, a run of three rounds took 55 to 76 seconds and cost €0.03 to €0.07, without the internet.
