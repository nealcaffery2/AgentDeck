# AgentDeck buildout plan (2026-12-09)

Research: [swarm, Hermes, Cursor economics](research/swarm-hermes-cursor.md), [connectors and tools](research/connectors.md).

## Done in this pass
- Replies render **bold**, italics, `code`, headings and bullets.
- Agents drive AgentDeck's own Terminal and Browser tabs: `AgentDeck.exe --mcp` is an MCP server that Codex and Claude get on every run (terminal_run, terminal_read, browser_open, browser_read, browser_run_js). Ask and Plan modes ask before each terminal command. Codex runs with its own shell switched off, so this is now its shell.
- Markdown library: one shared folder (point it at an Obsidian vault in Settings). MAIN.md goes into every run. Each agent attaches library files and skills, and reads any extra .md in its own folder.
- Voice: mic button starts Windows voice typing (Win+H) in the composer.

## Decisions
- **Hermes Agent does not replace Ollama.** Hermes is an agent runtime; Ollama is the model server Hermes would use locally. Add Hermes later as an optional provider (ACP over stdio), one Hermes profile per AgentDeck agent.
- **Bubblewrap** (Hermes terminal sandbox) is Linux only. Not usable on Windows AgentDeck.
- **Ghostty** has no Windows build. The Terminal tab stays; an interactive ConPTY terminal (EasyWindowsTerminalControl or xterm.js in WebView2) is the upgrade path.
- **OpenWhispr** needs a paid plan for its API. Windows voice typing now; Whisper.net (local whisper.cpp) for push-to-talk later.
- **T3 Code** has no API and competes with AgentDeck; borrow ideas, do not integrate.
- **Tailscale:** `tailscale serve`, never `funnel` (funnel puts agent control on the public internet).

## Next phases (in order)
1. **Router rules from Cursor's swarm study** (S): thinker never edits, workers get fully specified tasks, cheapest route first and escalate one step only on model failure, cost per role, a planner-owned DECISIONS.md, a line-capped FIELD_GUIDE.md injected into every agent, reviewer on a different provider. Coordinate with the JEV routing branch (`claude/jev-routing`), which is changing the same router.
2. **Connectors panel** (M): one list that writes MCP entries into Codex and Claude configs. Composio first (hosted MCP + Connect links, API key in DPAPI), then AgentMail, Obsidian MCP, AgentPhone (paid), Orgo (paid).
3. **Swarm chat** (M): SwarmChat's idea in C#: append-only JSONL chat per swarm, typed messages (task, result, decision, review) with cost fields, read-after-next-request delivery, Codex `turn/steer` and Claude hooks to push messages into running agents, a group chat pane.
4. **Factory droid runner** (S/M): `droid exec -o stream-json` as another provider.
5. **Hermes provider** (M): optional, ACP stdio, advanced-delegation style named routes.
6. **Remote access** (M): local web UI behind `tailscale serve`.
7. **Local push-to-talk** (S): Whisper.net.
8. **Phone**: phone-harness is a CLI agents can run themselves (Android, adb); AgentPhone for agent phone numbers overlaps Telnyx/Clozr.
