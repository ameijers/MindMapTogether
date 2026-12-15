# Monitoring

What to look at when MindMapTogether runs in Azure, and what tells you when something is wrong. The dashboard and the alerts are in [infra/modules/monitoring.bicep](../infra/modules/monitoring.bicep); the queries below are the same, to run by hand in the Log Analytics workspace (`log-mindmap-…`, under **Logs**).

## Where the numbers come from

The API sends its telemetry to Application Insights with OpenTelemetry. Application Insights keeps it in the Log Analytics workspace:

| Table | What is in it |
|---|---|
| `AppRequests` | Every REST request, with its address and duration. |
| `AppDependencies` | Spans: calls to Cosmos DB, Blob Storage and the models, and our own spans such as `agent_turn`. Their `Properties` have `tenantId`, `mapId`, `runId`, `agentName` and `phase`. |
| `AppMetrics` | The meter `MindMapTogether` ([AppMetrics.cs](../src/MindMapTogether.Application/Telemetry/AppMetrics.cs)), summed per minute: `Sum` is the total, the tags are in `Properties`. |

The meter has these instruments. Their tags are names of a few kinds, never a map, a person or what was said.

| Metric | Tags | Counts |
|---|---|---|
| `mindmap.runs.started` | `mode` (Interactive, Background, Autopilot) | Runs of the agents that started. |
| `mindmap.runs.ended` | `mode`, `status` (Completed, Failed, Stopped, BudgetReached) | Runs that ended, and how. |
| `mindmap.documents.read` | `kind` (File, Link), `outcome` (read, problem, timeout, budget, error) | Documents that were read, or why not. A `problem` is the document's fault (such as a file without text); `timeout` and `error` are ours. |
| `mindmap.model.cost` | `agent`, `deployment` | What the models cost, in the currency of the price list. |
| `mindmap.agent.turn.duration` | `agent`, `outcome` | Seconds per turn of an agent. Azure Monitor keeps only the sum, count, minimum and maximum of a histogram, so the p95 below comes from the `agent_turn` spans. |

## The dashboard

The workbook **MindMapTogether** (in the resource group, under **Workbooks**) shows the last 30 days.

Active maps per day (maps that somebody opened):

```kusto
AppRequests
| where Url has "/snapshot"
| extend map = extract(@"/api/maps/([^/?]+)/snapshot", 1, Url)
| summarize ["Maps opened"] = dcount(map) by bin(TimeGenerated, 1d)
| render columnchart
```

Runs of the agents per day:

```kusto
AppMetrics
| where Name == "mindmap.runs.started"
| summarize Runs = sum(Sum) by bin(TimeGenerated, 1d), Mode = tostring(Properties.mode)
| render columnchart
```

Model cost per agent and model:

```kusto
AppMetrics
| where Name == "mindmap.model.cost"
| summarize Cost = round(sum(Sum), 2) by Agent = tostring(Properties.agent), Model = tostring(Properties.deployment)
| order by Cost desc
```

Failed runs:

```kusto
AppMetrics
| where Name == "mindmap.runs.ended"
| summarize Ended = sum(Sum), Failed = sumif(Sum, tostring(Properties.status) == "Failed") by bin(TimeGenerated, 1d)
| extend ["Failed %"] = round(100.0 * Failed / Ended, 1)
| render timechart
```

Documents read, and why not:

```kusto
AppMetrics
| where Name == "mindmap.documents.read"
| summarize Documents = sum(Sum) by bin(TimeGenerated, 1d), Outcome = tostring(Properties.outcome)
| render columnchart
```

p95 time of an agent turn:

```kusto
AppDependencies
| where Name == "agent_turn"
| summarize ["p95 seconds"] = round(percentile(DurationMs, 95) / 1000, 1) by bin(TimeGenerated, 1h), Agent = tostring(Properties.agentName)
| render timechart
```

## The alerts

| Alert | When | Checked |
|---|---|---|
| Model cost is high | The models cost more than `dailyModelCostAlert` (default 5) in 24 hours. Budgets per map and per person are enforced by the app itself; this is about the environment as a whole. | Every hour |
| Documents cannot be read | More than 25% of the documents of the last hour failed because of a timeout or an error, and at least 3. | Every 15 minutes |
| Agents fail | More than 20% of the runs of the last hour failed, and at least 3. | Every 15 minutes |

Alerts go to the e-mail address in the azd environment value `ALERT_EMAIL`. It is never in the repository:

```bash
azd env set ALERT_EMAIL <address> -e dev
azd provision -e dev
```

Without it the alerts only show in the portal, under **Monitor > Alerts**.

When an alert fires:

- **Model cost is high:** the cost query above shows which agent and model. Look for a run of the team that keeps going, or a map with a high budget.
- **Documents cannot be read:** the `AppDependencies` of Content Understanding and AI Search in that hour usually show the cause. People see the failure on the document and can choose "Read again".
- **Agents fail:** look for exceptions in `AppExceptions` and failed model calls in `AppDependencies`; a common cause is a model deployment without quota.
