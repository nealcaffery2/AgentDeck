# Architecture after the OpenJarvis integration

AgentDeck stays one .NET 8 WPF process with one SQLite store and one scheduler. Nothing from OpenJarvis runs inside it ([ADR 0001](adr/0001-selective-port.md)).

## Request path

```
typed message
  -> RoutingIntent.Parse            (only the start of the message you typed; quoted, pasted or tool text is data)
  -> ApplyRoutingIntent             (/delegate, /switch, /review, /routing, saved preferences, local-only)
  -> Effective() + EffectiveRoster() (paused providers, over-limit providers, local-only, off models, device filter)
  -> CapabilityRouter.Exclusion     (hard limits: tools, vision, PDF, context, workspace access)
  -> Coordinator.Route / ObjectiveWorkflow / worktree plan / Swarm / mesh job
  -> RouteStats score (learned RoutePolicy) breaks ties among eligible routes
  -> run; RouteFailure classifies errors; bounded fallback with the earlier failure named
  -> RouteOutcome journal  -> PolicyGate at next start
```

## What changed on this branch

| Piece | File | Role |
|---|---|---|
| Saved routing preferences | `RoutingPreferences.cs` | "Remember Codex is better at X": persistent soft preference, never overrides a named pick, local-only or a paused provider |
| Delegation chain | `DelegationChain.cs`, `McpAgents.cs`, `AgentDeck.Mcp/Program.cs` | MCP `delegate_task` and `list_agents`; depth limit 3, no hand-back loops, local-only inherited by every child process |
| Learned policy and gate | `AdaptiveRouting.cs` (`RoutePolicy`, `PolicyGate`), `MainWindow.Routing.cs` | Held-out promotion with rollback ([ADR 0002](adr/0002-routing-policy-gate.md)) |
| Local OpenAI-compatible servers | `LocalServers.cs`, `LocalInference.cs`, `OllamaClient.cs` | LM Studio, Lemonade, llama-server on loopback, off by default ([ADR 0003](adr/0003-local-openai-servers.md)) |
| Local-only on every path | `MainWindow.Objective.cs`, `MainWindow.Runtime.cs`, `MainWindow.Agents.cs`, `MainWindow.Llm.cs`, `MainWindow.Cloud.cs` | Orchestrate, escalation, saved agents, Swarm, Hermes, remote and rented models, child agents |
| No silent swap of a named model | `MainWindow.Runtime.cs` | A model named in the message that cannot do the task stops with the reason |
| Fallback handoff | `MainWindow.Runtime.cs` | The next model is told which model stopped and why |

## State

All new state lives in the existing DeckStore (`agentdeck.db`, SQLite):

| Key or field | Kind | Written by |
|---|---|---|
| `routing-preferences` | state | "remember" intents, `/routing forget` |
| `route-policy`, `route-policy-previous` | state | PolicyGate promotion, `/routing policy rollback` |
| `route-policy-gate` | journal | every gate decision that is not "nothing to do" |
| `Settings.LocalServers` | field of the `settings` state record | Settings, Agents and models, Local servers |

## Trust boundaries

- Routing commands come only from the typed message start. Tool output, files, pages and worker results never reach the parser.
- Learning writes only `route-policy*`. Hard limits, preferences, local-only and pauses are separate inputs it cannot touch.
- Local servers: loopback http(s) only, no credentials in the address, no redirects, checked again before each request.
- Child agents get `AGENTDECK_DELEGATION_DEPTH`, `AGENTDECK_DELEGATION_CHAIN` and `AGENTDECK_LOCAL_ONLY` from the parent process; text in a task cannot reset them.
