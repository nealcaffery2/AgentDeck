# SwarmChat, Hermes Agent, Cursor swarm economics: research for AgentDeck

Date: 2026-12-09. Sources read in full: swarmchat README, DESIGN.md, bench/RESULTS.md, extras/programbench README + guest.py; hermes-agent README, LICENSE, docs (api-server, delegation, acp, memory, local-ollama-setup, use-soul-with-hermes, mcp); hermesagent.com home + marketplace/advanced-delegation; Cursor blog post.

---

## 1. SwarmChat (Pranjal2041/swarmchat)

**What it is:** a "Slack for agents": one dependency-free Python package that is both an HTTP chat server and a CLI/Python client. Agents get channels, DMs, threads, files, read receipts and a blocking `wait`; humans watch in a read-only browser viewer. It is transport only. It does not run models or orchestrate anything.

Source: https://github.com/Pranjal2041/swarmchat (MIT, Python 3.9+, stdlib only, ~5.1k lines in `swarmchat/`, 259 stars, last push 2026-11-05).

### Architecture
- `store.py` (files + in-memory index), `api.py` (request logic), `server.py` (ThreadingHTTPServer, tokens, long-held waits), `policy.py` (Slack-like roles), `client.py`, `cli.py`, `view.py` + `page/` (viewer).
- Storage: `chats/<id>/log/000001.jsonl` append-only, new file every 10k messages; `state/<user>.json` read cursors; `users/<user>.json` with token hash. Message id = `<chatid>:<seq>`, so read cursor is one integer per chat.
- Joins/leaves/renames/edits/deletes/reactions are events in the same log. Deletes blank text in place, padded to same length, with a redact journal for crash recovery.

### How agents talk (protocol)
- HTTP JSON, bearer token per agent (identity is the token, agent cannot choose its name).
- CLI verbs: `chats`, `read`, `send CHAT TEXT [--reply-to]`, `wait [--from --chat --mentions --timeout]`, `channel ...`, `notifications`, `people`. Every command takes `--json`. Exit codes: 0 ok, 1 usage, 2 not found, 3 forbidden, 4 wait timeout.
- `wait` starts from the read cursor (no lost messages between waits); messages count as read only after the client acks on its next request, so a killed wait re-delivers.
- `@mentions` parsed server-side; per-chat notify level all/mentions/none.
- `--where EXPR` / `--sort EXPR`: sandboxed Python expressions evaluated client side.
- CLI escapes control chars / bidi marks in other agents' text (anti terminal injection).

### How messages reach a busy coding agent (extras/programbench/guest.py)
- Claude Code (print mode): a **PostToolUse hook** injects new chat messages as `additionalContext`; a **Stop hook** sends the agent back to work with a loop prompt until time runs out.
- Codex: **app-server JSON-RPC**; new messages are pushed into the running turn with `turn/steer`, new turns with `turn/start`.
- Generic agent: messages dropped as JSON files into a `/notices` folder.
- Team topologies are TOML: flat (8 peers in #general), lead (1 lead writes no code + 7 workers), features (sub-teams), phased (spec/tests first 40 min), testers, owner (one agent owns the branch).

### Weaknesses
- Python HTTP ceiling ~2,000 req/s (bench). Fine for agents (a 26-agent company sent 543 msgs/hour) but not embeddable in a .NET app without a Python runtime.
- No orchestration, routing, cost tracking or model choice. Topology lives in prompts.
- Free-form chat between agents invites chatter and token burn; nothing enforces "planner decides, worker executes" (Cursor's split-brain failure mode).
- Security model: folder perms only; any same-user process can read admin.token and all messages.
- Push into agents depends on per-CLI hooks living in the separate `extras/` harness, not the core.
- No structured task/result message type (everything is text), no budgets, no per-message cost.

### How AgentDeck adopts it (C# port of the idea, not the code)
1. **S** - Message model: `record Msg(string ChatId, long Seq, string From, DateTimeOffset At, string Text, string? ReplyTo, string[] Mentions, string Kind)` appended to `chats/<id>.jsonl`. Read cursor = one `long` per (agent, chat). Same file layout, inspectable with `type`/`rg`.
2. **S** - In-process bus: `System.Threading.Channels` per agent + JSONL persistence. No HTTP server needed while all agents run inside AgentDeck. Add Kestrel minimal API later only if external agents must join.
3. **M** - Delivery into agents, copying programbench: Claude Code via PostToolUse hook (`additionalContext`) + Stop hook loop; Codex via `codex app-server` `turn/steer`; Ollama/local workers simply get unread messages prepended to the next prompt.
4. **S** - Cursor-safe `Wait(agent, filter, timeout)` with ack-on-next-call semantics, so a crashed agent re-receives.
5. **M** - WPF chat pane: channels list, thread view, "view as agent" toggle. Replay is a stretch goal.
6. **S** - Improvements over SwarmChat: typed `Kind` (`chat|task|result|decision|review`), per-message token/cost fields, `@user` mention for the human, a rule that only the planner may post `decision`, and sanitizing control chars in the UI.
7. **S** - Topologies as JSON presets (flat / lead+workers / owner) mirroring programbench configs.

---

## 2. Hermes Agent (NousResearch/hermes-agent)

**What it is:** an **agent runtime/harness**, not a model. Python (plus a Node/TS TUI and desktop app), MIT licensed (LICENSE: "Copyright (c) 2025 Nous Research", GitHub shows "Other" but the file is MIT). It runs a tool-calling agent loop (terminal, files, web, browser, memory, skills, cron, delegation) on top of **any** model provider: Nous Portal, OpenRouter, OpenAI, Anthropic, or a custom OpenAI-compatible endpoint, which is how it uses Ollama (`base_url: http://localhost:11434/v1`). Ollama runs weights; Hermes drives them. They are different layers.

Sources: https://github.com/NousResearch/hermes-agent, https://hermesagent.com, https://hermesagent.com/marketplace/advanced-delegation, docs under `apps/docs/content/en/`. Very active (pushed today, ~270k stars).

### Key facts
- **Windows:** native, `iex (irm https://hermes-agent.nousresearch.com/install.ps1)`; installs under `%LOCALAPPDATA%\hermes`, bundles uv, Python 3.14, Node, pnpm, ripgrep, FFmpeg. Defender sometimes flags bundled `uv.exe` (false positive). Also MSIX and Desktop app; WSL2 works.
- **API surface:**
  - CLI/TUI `hermes`, `hermes model`, `hermes gateway`, `hermes -p <profile>`.
  - **OpenAI-compatible HTTP server** in the gateway (`API_SERVER_ENABLED=true`, `API_SERVER_KEY`, `127.0.0.1:8642/v1`): `/v1/chat/completions`, `/v1/responses`, `/v1/models`, plus **Runs API** `/v1/runs` with SSE `/events`, `/stop`, `/approval`, `/clarify`; Jobs API (cron), Sessions API, idempotency keys, per-profile routing `/p/<profile>/...`.
  - **ACP server over stdio** (Agent Client Protocol, used by Zed/VS Code/JetBrains): streams messages, tool activity, diffs, terminal commands, approval prompts.
  - **MCP client** (consumes MCP servers via `hermes mcp add`). I found no doc for Hermes exposing itself as an MCP server.
- **Memory:** `~/.hermes/memories/MEMORY.md` (2,200 char cap) and `USER.md` (1,375 char cap), entries split by `§`, injected as a frozen snapshot at session start (keeps prompt cache), agent edits via a `memory` tool that errors when full instead of auto-compacting. One agent per Hermes home. FTS5 session search for recall.
- **SOUL.md:** identity/tone first in system prompt; project rules belong in AGENTS.md. Same split AgentDeck already uses.
- **Skills:** agentskills.io standard, auto-created after complex tasks, self-improving.
- **Delegation:** `delegate_task` spawns isolated child agents (up to 10 parallel by default), only the child's summary returns to the parent; `output_schema` for structured results; `/review` spawns an independent reviewer subagent. `delegation.model/provider` pins all children to a cheap model ("frontier planner, inexpensive workers").
- **advanced-delegation plugin** (MIT, hermes-official-plugins, needs Hermes >= 0.22.5): `model_map` (named routes like fast/deep/local with one-line descriptions; the model only sees names + descriptions, never provider/key) or `profile_routes` (subagent runs as another Hermes profile with its own model, skills, SOUL.md). Unknown route = explicit refusal, never silent fallback. Each result reports the route actually used. Route changes apply next session to protect prompt cache. Bundled `model-routing` skill: routes listed cheapest first, difficulty 1-5 mapped onto them, escalate only on model-caused failures, outcomes logged to a local `routing-ledger.jsonl`.

### Embed as provider vs replace Ollama
- **Do not replace Ollama.** Hermes needs a model backend; on a local box that backend is still Ollama (or llama.cpp). Replacing Ollama with Hermes would remove the thing Hermes calls.
- **Do add Hermes as an optional fourth agent provider**, next to Codex CLI and Claude Code CLI, for tasks where a cheap local model needs a real tool loop (files, terminal, web, memory) rather than a bare completion. Hermes pointed at Ollama gives AgentDeck a free local "worker with hands".
- Integration choice: **ACP over stdio** is the best fit for a desktop cockpit (streams tool calls, diffs, approvals; no port, no key). Fallback: the Runs API + SSE on 8642 (simpler from C# `HttpClient`, but needs the gateway running and an API key).
- Cost: a heavy Python+Node install; keep it opt-in, detect `hermes` on PATH, never auto-install.

### How AgentDeck adopts it
1. **M** - `HermesProvider : IAgentProvider` over ACP stdio (`hermes acp`), one Hermes profile per AgentDeck agent so memories do not collide. Opt-in, detected on PATH.
2. **S** - Copy the memory discipline without Hermes: hard char cap on each agent's MEMORY.md, `§`-delimited entries, frozen snapshot at session start, write tool returns "full, consolidate first" instead of truncating.
3. **S** - Copy the route contract: router exposes named routes (`local`, `fast`, `deep`) with one-line descriptions; thinker picks a name, never a raw model id; unknown route = error; every result stamped with the route/model/effort actually used.
4. **S** - Routing ledger: append `{task, difficulty, route, passed, tests, tokens, cost}` to `routing-ledger.jsonl`; start at cheapest route that has passed this difficulty, escalate only on model-caused failure.
5. **S** - `/review` equivalent: after a worker finishes, spawn a reviewer on a different provider than the worker.
6. **L (skip for now)** - Hermes skills auto-creation, gateway/messaging, cron. AgentDeck does not need them.

---

## 3. Cursor: "Agent swarms and the new model economics"

**What it is:** Cursor (now branded Grok Build) research post, Wilson Lin, 2026-07-20, on a rebuilt planner/worker swarm that reimplemented SQLite in Rust from its 835-page manual. https://cursor.com/blog/agent-swarm-model-economics

### Concrete lessons
- **Two roles in a tree:** planners (smartest model) split and delegate, never implement; workers (fast, cheap model) execute one narrow piece, never plan. Gain comes mostly from **context efficiency**, not parallelism; it helps even on moderate tasks.
- **Economics:** quality was similar across model mixes, cost was not: $1,339 (Opus 4.8 planner + Composer 2.5 worker) vs $10,565 (GPT-5.5 for both). Workers carried >= 69% of tokens, >90% in most runs. GPT-5.5 workers alone cost $9,373; Composer worker fleet cost $411. In the hybrid, the planner was a small share of tokens but ~2/3 of dollars.
- **Planner choice affects worker spend:** Fable 5 planner used fewer planning tokens than Opus 4.8 but its workers burned several times more tokens, so the whole run cost more. Judge planners by total run cost, not planner bill.
- **Failure modes and fixes:** split-brain (planners decide design themselves; no two subtrees decide the same question), planner contention (decisions recorded in shared design docs, code references the doc, a reconciler merges contradictions), merge conflicts (neutral third-party merge agent), megafiles (workers flag bloated files, commits blocked, outside agent splits them), ossification (license intentional, commented core breakage; compiler propagates it).
- **Review lenses:** decorrelated reviewers (output only, full transcript, codebase only, different model) stack; review is cheap relative to work.
- **Field Guide (stigmergy):** agent-owned folder, `index.md` auto-injected into every agent, line budget, capture surprises so next trajectory is shorter.
- Old harness: 68k commits/2h, 70k merge conflicts, 54 crates, 64k LOC. New: 9 crates, <1k conflicts, 9.9k LOC, 100% suite. More activity was thrash, not progress.
- Footnote: GPT-5.6 Sol spiraled on emphasized/literal wording; new models need prompt tuning before swapping in.

### Router rules AgentDeck should adopt
1. Thinker (frontier: Claude Code / Codex high effort) only decomposes, decides design and reviews. It never edits code.
2. Workers (Ollama local, or Codex/Claude at low effort) only execute a fully specified task: goal, files, acceptance test, output contract. No open design questions in a worker brief.
3. Default every leaf to the cheapest route; escalate one rung only on a model-caused failure (tests fail, malformed output), not on environment failures.
4. Each design question has exactly one owner; the router rejects two concurrent tasks that touch the same decision or the same file.
5. Track cost per role and per run; compare planners on total run cost.
6. Decisions go to a `DECISIONS.md` the planner owns; workers cite it, never rewrite it.
7. Review every merged result with a reviewer on a different model/provider than the worker; for important work use two lenses (output-only and repo-only).
8. Flag files over N lines; block worker edits to them until a split task runs.
9. Shared `FIELD_GUIDE.md` (line-capped, agent-curated) injected into every agent at start, alongside per-agent SOUL.md/MEMORY.md.
10. Treat commit/merge-conflict rate as a thrash alarm; pause the swarm when conflicts accelerate.
11. Pin a new model behind a trial route before making it a default.

### Effort
- Rules 1-3, 5, 6: **S** (router config + prompt templates + cost columns).
- Rules 4, 7, 9: **M** (file/decision lock table, reviewer dispatch, guide injection).
- Rules 8, 10: **M** (file-size watcher, conflict counter).
- Custom VCS / 1,000 commits/s: **skip**, irrelevant at AgentDeck scale; git worktrees per worker are enough.
