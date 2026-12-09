# Implementation roadmap

## Delivered

1. Verify the desktop baseline, local MCP, provider authentication status, saved permission gates, QMD launch path and installed Ollama models.
2. Add bounded text orchestration with typed plans, a dependency scheduler, per-provider routing and fallback, persistent checkpoints, emergency stop, synthesis and independent review.
3. Add desktop execution controls and routing modes without replacing the workspace.
4. Fix malformed MCP handling, serialize AgentDeck inference and Git worktree creation, abort denied local writes, and preserve unrelated staged paths during a review commit.
5. Test the real local path and independent worktree edits. Cover failure, recovery, call limits and correction with scripted providers.

## Remaining engineering milestones

1. Define the editing execution boundary. Keep hosted providers in proposal/review mode until sandboxed editing is explicitly approved, or introduce an appropriately constrained runtime. Approve worktree creation and validation separately, prohibit hooks by default, restrict network and credentials, and define explicit file ownership.
2. Schedule edits into per-task worktrees from a pinned base. Verify per-task outputs and file scopes, integrate accepted commits serially into a dedicated branch, report trial merge conflicts and preserve conflicting branches for human resolution. Exercise overlapping and nonoverlapping edits, crash recovery and atomicity.
3. Carry deterministic artifact checks through the task and review contracts. Record exit code, tool version, invocation provenance and the reviewed commit. Re-run approved checks on integrated content before any keep operation.
4. Restore the existing QMD command with authorization for the relevant installation. Use a project-scoped collection, bounded read-only queries, and provenance. Surface retrieved snippets before provider transmission and refresh source files before applying a stale result.
5. Add interoperable local backend adapters with explicit loopback registration, then test connection loss, context capabilities and memory pressure. Benchmark code editing and tool reliability before widening defaults.
6. When provider settings and usage gates allow, run live cloud and cross-provider acceptance tests using synthetic fixtures. Add typed limit events, cooldown resets and project-specific routing metrics based on independently verified outcomes.
7. Add a run history browser, retention controls, task artifacts, a durable queued runner, and an approved pause/resume model for offline continuation.
