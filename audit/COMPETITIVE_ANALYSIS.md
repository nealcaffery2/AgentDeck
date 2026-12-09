# Competitive analysis

Research date 2026-12-07. GitHub repository existence, default-branch commits, and SPDX identifiers were checked via the GitHub API. Representative files were read at the pinned commits below. Competitor scores are provisional source or documentation assessments. No competitor was installed or executed. The AgentDeck columns incorporate the local and simulated runtime results in [Benchmark results](BENCHMARK_RESULTS.md).

| Platform | Source and license | Verified implementation or documented behavior |
| --- | --- | --- |
| Morphy | Public product documentation. No corresponding public application source or reusable license was verified. | The documentation describes persisted scheduled messages, stop and resumable handoffs between accounts and providers, along with Ollama and Windows support. These claims lack source and local runtime verification. [Chats](https://www.appmorphy.com/docs/chats) · [Provider setup](https://www.appmorphy.com/docs/connect-your-ai) · [Releases](https://www.appmorphy.com/releases) |
| SwarmClaw | ed38ba5329c20e48c03b4a4028f4a76a1a75e2d1, MIT | Swarm jobs have durable records, parent/child IDs, lifecycle events, bounded checkpoint and artifact arrays, cancel handlers, and a stale-job recovery sweep. The sweep marks orphaned running jobs failed, so its presence does not establish automatic continuation. Memory endpoints and provider setup are present in the repository. [Delegation implementation](https://github.com/swarmclawai/swarmclaw/blob/ed38ba5329c20e48c03b4a4028f4a76a1a75e2d1/src/lib/server/agents/delegation-jobs.ts) · [Repository](https://github.com/swarmclawai/swarmclaw/tree/ed38ba5329c20e48c03b4a4028f4a76a1a75e2d1) |
| Ordewell | 7a44dddc761bf3029605bd6819f9dff838a9661d, Apache-2.0 | Core worktree integration uses trial merges and conflict reporting. Runner availability and automatic routing have dedicated architecture decisions. Its task-branch and integration model is closest to the requested editing workflow. [Worktree implementation](https://github.com/ordewell/ordewell/blob/7a44dddc761bf3029605bd6819f9dff838a9661d/packages/core/src/services/GitWorktreeIsolation.ts) · [Routing decisions](https://github.com/ordewell/ordewell/tree/7a44dddc761bf3029605bd6819f9dff838a9661d/docs/adr/routing) |
| Maestro | 285aede9ab76d5e237d7ea7ac04629ca8a1099fe, Apache-2.0 | The Claude delegation skill specifies native tool restrictions, nonoverlapping file ownership, completion gates, and validated handoff sections. Runtime-specific hooks and host capabilities vary. The prescribed protocol alone is insufficient evidence of durable cross-provider execution. [Delegation protocol](https://github.com/josstei/maestro-orchestrate/blob/285aede9ab76d5e237d7ea7ac04629ca8a1099fe/claude/src/skills/shared/delegation/SKILL.md) · [Repository](https://github.com/josstei/maestro-orchestrate/tree/285aede9ab76d5e237d7ea7ac04629ca8a1099fe) |
| Forge Delegate | c6908379b59c62c0444df0edd4415ff382fd8069, MIT | Its MCP server calls OpenCode, supports bounded timeouts, background jobs, continuation by session ID, and token/cost footers. Its delegation schema defaults auto-approval to true through configuration. That is a materially different execution policy from AgentDeck's local text MCP. [Server implementation](https://github.com/MuhamadBarzani/forge-delegate/blob/c6908379b59c62c0444df0edd4415ff382fd8069/server.mjs) · [Delegation guide](https://github.com/MuhamadBarzani/forge-delegate/blob/c6908379b59c62c0444df0edd4415ff382fd8069/docs/DELEGATION.md) |
| Agentic Software Factory | 580eeaa29117edc7c2a6255341483dc798890f11, MIT | Rust workflow code explicitly gates dependencies on integration state and reopens work after requested corrections. The router considers capacity, earlier attempts and observed performance. Dashboard and runtime test files are present. Its broader service architecture would enlarge the Windows desktop deployment. [Workflow](https://github.com/OmegaMc1331/agentic-software-factory/blob/580eeaa29117edc7c2a6255341483dc798890f11/crates/factory-core/src/workflow.rs) · [Routing](https://github.com/OmegaMc1331/agentic-software-factory/blob/580eeaa29117edc7c2a6255341483dc798890f11/crates/factory-core/src/routing.rs) |

## Capability scores

0 means no evidence found in the reviewed scope, 1–3 means narrow coverage, 4–6 means material limitations, and 7–10 means broader evidenced coverage. Scores measure product capabilities relevant to this Windows workspace and do not imply comparative throughput, security certification, or test pass rates. Morphy's scores rely on public docs and carry the lowest confidence.

| Capability | AgentDeck before | AgentDeck after | Morphy | SwarmClaw | Ordewell | Maestro | Forge Delegate | Software Factory |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Automatic task delegation | 4 | 7 | 4 | 8 | 8 | 7 | 6 | 9 |
| Intelligent model routing | 4 | 7 | 5 | 6 | 8 | 6 | 4 | 9 |
| Multi-agent collaboration | 3 | 6 | 5 | 8 | 7 | 7 | 5 | 8 |
| Subscription utilization | 6 | 7 | 9 | 5 | 7 | 6 | 5 | 7 |
| Local model integration | 7 | 8 | 6 | 7 | 5 | 4 | 6 | 5 |
| Context management | 5 | 6 | 7 | 8 | 7 | 7 | 7 | 7 |
| Persistent memory | 3 | 5 | 6 | 8 | 7 | 6 | 4 | 8 |
| Parallel execution | 2 | 5 | 5 | 7 | 9 | 7 | 6 | 9 |
| Fault recovery | 3 | 6 | 8 | 7 | 8 | 6 | 6 | 9 |
| Security | 5 | 6 | 5 | 6 | 7 | 6 | 4 | 7 |
| User experience | 5 | 6 | 8 | 7 | 8 | 5 | 5 | 7 |
| Extensibility | 5 | 6 | 6 | 9 | 8 | 8 | 7 | 8 |
| Resource efficiency | 5 | 7 | 6 | 6 | 6 | 7 | 7 | 7 |
| Autonomous task completion | 4 | 7 | 5 | 8 | 8 | 7 | 5 | 9 |

### Implementation choices

- Keep durable run state separate from a provider's ephemeral session. Persist task results and explicit call reservations.
- Use small typed assignment and review contracts. Validate dependencies before scheduling and bound review correction.
- Preserve the existing Windows app, SQLite, worktree utilities and provider adapters. No third-party source was copied or packaged.
- Follow up with integration branches, Git trial merge evidence, restricted validation execution and role-specific performance metrics. Ordewell and Software Factory provide concrete reference points.
