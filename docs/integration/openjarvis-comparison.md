# OpenJarvis comparison and adoption decisions

Audited source: https://github.com/open-jarvis/OpenJarvis at commit `5d8352a340a6bf65e0fb3b423d86351ce258a9f3` (2026-12-11, `v1.0.5.dev1439-3-g5d8352a3`), cloned read-only. License at that commit: Apache-2.0 (`LICENSE`, `pyproject.toml`), no NOTICE file, no per-file headers. The full audit with file paths, probes and test runs is summarized here; README claims were not trusted.

## How the audit was done

- Read the source of every area below and its tests.
- Installed OpenJarvis in a repo-local venv only (`uv venv .venv --python 3.12`, `uv pip install -e ".[server]" pytest pytest-asyncio respx`), no install scripts, no GPU extras, no Rust build, analytics off, no server started.
- Ran focused pytest subsets on Windows 11, Python 3.12.10:

| Area | Result |
|---|---|
| Routing (`tests/intelligence`, `tests/learning/routing`, router tests) | 168 passed |
| Workflow, scheduler, operators, recipes, a2a | 204 passed |
| Server, daemon, sessions | 558 passed |
| `tests/engine` | 668 passed, 4 failed (all `live`, need a real model) |
| Security, traces, skills, memory (`not live/cloud/hub`) | 1239 passed, 55 failed: 40 need the unpublished Rust extension, 7 `os.setsid` on Windows, 5 POSIX chmod, 3 not investigated |

- Probes outside the repo confirmed three workflow defects (conditions never gate successors, `PARALLEL` node unimplemented, node timeouts not enforced) and broken JSON templating in skills.

## Side by side

| Area | OpenJarvis at 5d8352a | AgentDeck before this branch | Decision |
|---|---|---|---|
| Language and runtime | Python 3.11 to 3.13, 205k lines, optional Rust PyO3 mirror, 275 MB venv | C# .NET 8 WPF, one process, SQLite | Not a runtime dependency |
| Inference engines | Thin HTTP wrappers for Ollama, llama.cpp, LM Studio, Lemonade, vLLM and others; typed context-length error; no Vulkan, DirectML or ROCm code; AMD detection only via Linux `rocm-smi` | Ollama, own llama.cpp runtime for GGUF, paired PCs and rented GPUs | **Adapted**: OpenAI-compatible local server profiles (LM Studio, Lemonade, llama-server) and typed context errors, rewritten in C# (`LocalServers.cs`) |
| Routing | Regex heuristic router; "learned" router never loaded at runtime | Capability eligibility (hard limits), cost, per-PC track record, resting, bounded escalation | AgentDeck kept |
| Learning and promotion | `LearningOrchestrator` writes configs before evaluating and never rolls back; `spec_search` has a sound gate (overall gain plus per-cluster regression limit) and git checkpoints | Online scoring only, no gate | **Adapted design**: held-out promotion gate with rollback (`PolicyGate`, `RoutePolicy`) |
| Workflow and agents | Level-synchronous DAG, no retries, no cancellation, `agent_spawn` stub, no Codex or Gemini CLI dispatch | Work-conserving DAG (ObjectiveWorkflow), worktree workers, multi-CLI adapters, MCP delegation | AgentDeck kept; OpenJarvis workflow rejected |
| Tools and security | Good gate order (rate limit, redaction, capability floor, session taint, confirmation) but permission checks and file confinement off by default; subprocess sandbox crashes on Windows | Restricted provider adapters, WorkerSandbox, read-only MCP | Deferred: taint pipeline port (see remaining work) |
| Server | Partial OpenAI API, keyless on loopback by default, no Host-header check | Loopback ComputeHost with pairing keys | Rejected as a sidecar |
| Mesh | None (A2A not mounted; `mining/` builds from an unpinned branch) | Tailscale-paired ComputeHost, mesh jobs | AgentDeck kept |
| Traces, evals, analytics | Plain-text traces on by default; evals harness; analytics to a raw EC2 address when enabled | RouteTrace, RouteOutcome journal | Rejected (analytics), deferred (evals, trace schema) |
| Desktop UI | React, Tauri | WPF | Not applicable |

## Architecture choice

Options weighed: pinned library, loopback sidecar, selective port, broad migration.

- Library: impossible across Python and C# without a sidecar.
- Sidecar: adds a 275 MB Python runtime and a keyless loopback API in front of engines AgentDeck already calls directly, with no new capability.
- Broad migration: would replace a more mature scheduler with a less mature one and drop Codex, Gemini, Grok and droid dispatch.
- **Chosen: selective port of ideas**, re-implemented in C#. No OpenJarvis code is copied, so no file carries its license header. Provenance is recorded in `THIRD_PARTY_NOTICES.md`. See [ADR 0001](adr/0001-selective-port.md).

## What was adopted

| Idea | OpenJarvis source (5d8352a) | AgentDeck implementation |
|---|---|---|
| OpenAI-compatible local server profiles and default ports | `src/openjarvis/engine/openai_compat_engines.py`, `engine/_openai_compat.py` | `src/AgentDeck/LocalServers.cs` |
| Typed context-length error | `src/openjarvis/engine/_base.py` (`EngineContextLengthError`) | `LocalServers.RunAsync` raises a context-limit error that `RouteFailure` classifies |
| Never let a local model fall through to cloud on discovery failure | `src/openjarvis/engine/multi.py` | Loopback-only addresses, no redirects, server failures add no models |
| Gate on overall improvement with a regression limit, keep a checkpoint to revert | `learning/spec_search/gate/benchmark_gate.py`, `checkpoint/store.py` | `PolicyGate` (held-out quarter of the record), `route-policy-previous`, `/routing policy rollback` |

## What was explicitly not copied

Silent "drop tools and retry on HTTP 400", the workflow engine, the learned router, `LearningOrchestrator`, skill templating, `subprocess_sandbox`, the keyless server, analytics, energy telemetry, `mining/`, anything under `agents/hybrid/` or `evals/` (they carry ports from other projects whose notices are missing upstream).
