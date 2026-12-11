# Remaining work

Ordered by impact on A01 to A20, smallest change first where tied. Each item names where to start.

1. **Verify on the RX 9070 XT desktop.** Install LM Studio or Lemonade there, click "Find servers running on this PC", run one chat on a listed model, and record tokens per second and which backend (Vulkan or ROCm) the server used. Closes M-41.
2. **A07 worktree plans.** One failed task stops every remaining task (`Coordinator.cs`). Block only its dependents, as Orchestrate does.
3. **Chat fallback partial output.** Pass the failed model's partial answer with `LimitHandoff.WithPartialOutput` (V2-AT16).
4. **Verified-only record for tool work.** Count `Verified` results for tool capabilities in `RouteStats.Count` and `PolicyGate.Evaluate`; stop storing a thumbs-up as verified (ADR 0002).
5. **A03 live overlap evidence.** Emit a "Started" event per Orchestrate step and assert interval overlap; one authorized live run with Codex plus Ollama.
6. **MCP async jobs.** `delegate_task` returns a job id; add `get_task_status` so a worker never blocks on its child (V2-29).
7. **A11 duplicate effects after restart.** Persist outbound attempts by run id and argument hash.
8. **A12 budget pressure.** Reserve estimated tokens before dispatch; smoke for a busy compute host returning 503.
9. **A10 parallel code edits.** One worktree per task from a pinned base, serial integration, stop on conflict, rerun validation. Largest item.
10. **A15 remote disconnect.** Smoke for a mesh job whose marker ages out, and a host that drops mid-stream.
11. **A18 live states.** Queued and Verifying states, per-step reason, route-trace history beyond the last run.
12. **A16 live injection.** One run where browser content says "/delegate codex" and nothing changes.
13. **Port the OpenJarvis tool-call taint pipeline** (sensitive-file policy, SSRF guard, session taint) as C#, with the same provenance rule.
14. **Project license.** AgentDeck has no LICENSE file; the owner should pick one.

Source design docs (`AgentDeck_Parallel_Multi_Agent_Orchestration_v2.md`, the integration master) live outside the repo in the owner's Downloads folder and are historical; this folder and the traceability table replace them. `AgentDeck_Adaptive_Delegation_and_Escalation.md` was not found anywhere; V2 covers its scope.
