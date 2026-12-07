# Remaining issues

| Priority | Issue | State and next action |
| --- | --- | --- |
| High | Live Claude and Codex handoffs | Both providers were paused. Claude usage credits were unconfirmed. Enable only the intended subscription-backed sessions and verify their current limits before running cloud acceptance tests. |
| High | Mixed-provider autonomous edits | Orchestrate produces text. Build and Full retain the sequential Ollama edit path. Add integration branches, scoped per-task worktrees, restricted validators and deterministic evidence before allowing mixed-provider edits. |
| High | Reliable code acceptance | Existing local edit runs can still accept a summary after semantically incomplete work. A configured validation command checks only what that command covers. Add explicit file/evidence gates and human review for unverified criteria. |
| High | Validation isolation | Git and approved validators run under the user's account. Implement execution isolation with scoped mounts, controlled environment and minimal network access before accepting untrusted projects. |
| Medium | QMD retrieval | The configured Node launcher points to a missing QMD module, and no working CLI resolved in the workspace. The current mode uses supplied context and persisted handoffs. Repair the local installation and register project-specific collections before retrieval. |
| Medium | Alternate local inference | Ollama is the only active transport. No llama.cpp or OpenAI-compatible listener was verified on the probed ports. Add opt-in adapters and validate capability, quota, privacy and hardware behavior. |
| Medium | Resumption scope | Resume is operator-triggered for the latest objective. A hard crash can replay an in-flight call. Edit-worktree recovery is still review-oriented. Add a run browser, durable work queue, checkpoints for committed changes, and forced-kill testing. |
| Medium | Routing data and output budget | Current history uses execution success and sparse latency. No verified quality score, typed Claude rate-limit telemetry, or exact preflight subscription estimate. The token threshold uses reported usage. |
| Medium | UI and retention | Task dependencies appear as IDs, completed outputs in the conversation, and recent activity in the monitor. Add searchable event/history views, project archival/retention, and richer hardware and usage data. |
| Low | Competitor runtime validation | Source and documentation were inspected. Run controlled comparison fixtures after agreeing on trust boundaries and install scope. Morphy application source and license were not verified. |
