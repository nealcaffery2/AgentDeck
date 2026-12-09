# Benchmark and validation results

Windows, AMD RX 9070 XT. Ollama 0.40.21, Claude Code 2.1.319 and Codex CLI 0.174.0. The local tests ran on the installed Ollama service. Both cloud logins were detected, and both providers were paused in the saved AgentDeck settings. Claude's usage-credit confirmation was unset. Live cloud generation was skipped.

## Local model spot benchmark

One sequential round per model, three exact-output probes using loopback Ollama chat with thinking off, temperature 0, 8,192 context, and at most 96 generated tokens. The probes were a literal JSON payload, log stage extraction, and correction of a short Python expression. The timings are end to end. Ollama runner reuse and model caching were visible in load metrics, so the numbers do not support a clean cold-start or sustained-throughput comparison.

| Model | Disk listing | Exact matches | End-to-end seconds | Decode tokens/s |
| --- | ---: | ---: | --- | --- |
| qwen3.5:4b | 3.3 GB | 3/3 | 5.78, 4.91, 4.69 | 93.7, 161.4, 95.2 |
| qwen3.5:9b | 6.6 GB | 3/3 | 0.43, 0.10, 0.19 | 78.1, 134.9, 77.4 |
| qwen9b-agent:latest | 6.6 GB | 3/3 | 0.20, 0.09, 0.17 | 77.9, 135.8, 79.2 |

The 9B default was retained because it also completed the real planning, synthesis and file-tool fixtures. After worktree execution, Ollama reported 6.1 GB resident, 100% GPU, 16,384 context and a llamacpp runner. Large 13–23 GB candidates appeared in the inventory and were not loaded for this comparison. Some exceed the card's 16 GB VRAM before runtime overhead. No model was installed.

## Acceptance evidence

| Requested scenario | Evidence | Result |
| --- | --- | --- |
| Claude delegates to Codex | Scripted planner response generated a Codex-ranked implementation assignment. | Simulated pass. Live blocked by provider settings. |
| Codex delegates to Qwen | Genuine stdio MCP to Qwen passed using the server harness. A real Codex caller was not used. | Local leg live. Cloud caller unverified. |
| Automatic selection | Scripted mixed roster checked Claude planning, Qwen routine work and Codex implementation. | Simulated pass. |
| Rate limits | Scripted Codex 429 triggered suspension and Claude fallback while Qwen output survived. | Simulated pass. |
| Parallel development | Two real Git worktrees independently wrote different content to the same relative path. Shared Git metadata writes used a lease. A scripted objective proved provider overlap with completion gates. | Git isolation live. Product-managed parallel edit integration remains missing. |
| Persistent context | Downstream scripted provider received both prerequisites. Reopened SQLite supplied the persisted checkpoint. | Real persistence with scripted providers. |
| Cross-agent review and correction | A scripted reviewer rejected, a second synthesis incorporated the feedback, and review accepted. | Simulated pass. |
| Interrupted execution | Cancelled a real async operation in the scheduler fixture and reopened an interrupted checkpoint in a separate store instance. | Simulated provider interruption with real persistence. No hard-process kill test. |
| Multi-step development objective | Genuine local Qwen planned and synthesized a four-call text objective, reporting 2,607 tokens on the final test run. A second live objective had Qwen generate an edit plan and write the exact fixture text in a managed worktree. The harness then ran host Git validation and checked the changed path scope. | Live local components pass. Mixed-provider code objective remains unverified. |
| Resource and permission limits | Call-budget test, strict provider selection, write denial, staged-path isolation and outside-root MCP attachment rejection. | Scripted budget and live filesystem/MCP boundaries. |

The expanded desktop suite passed 101 assertions with both live local options. The local-only objective correctly ended at **Needs independent review**. During development, an unconstrained model once attempted an unauthorized path and once substituted an allowed path. The gate regression now uses a scripted unauthorized tool call for a reproducible assertion. Arbitrary acceptance criteria still require independent evidence.
