# ADR 0001: Port selected OpenJarvis ideas into C#, no sidecar

Date: 2026-12-11. Status: accepted.

## Context

The integration directive asked whether AgentDeck should adopt OpenJarvis (pinned at `5d8352a`) as a library, a loopback sidecar, a selective port or a full migration. The audit is in [openjarvis-comparison.md](../openjarvis-comparison.md).

## Decision

Selective port of ideas, re-implemented in C#. AgentDeck stays the single coordinator, scheduler and user-facing process.

## Reasons

- OpenJarvis is Python plus an optional Rust extension; AgentDeck is .NET 8 WPF. A library link is not possible.
- A sidecar would add a 275 MB Python runtime and a keyless loopback API in front of engines AgentDeck already calls, and would mean two schedulers for one session.
- The OpenJarvis workflow engine, learned router and learning orchestrator are less mature than AgentDeck's equivalents (verified by probes and source reading).
- The parts worth having are small and self-contained: OpenAI-compatible local server profiles, typed context errors, and a gated policy update with rollback.

## Consequences

- No OpenJarvis code or dependency ships. Attribution is kept in `THIRD_PARTY_NOTICES.md` because the ideas and default ports came from there.
- Nothing to migrate and no second scheduler to guard against.
- Future ports (tool-call taint pipeline, sensitive-file policy, SSRF guard) follow the same rule: re-implement, attribute, test.
