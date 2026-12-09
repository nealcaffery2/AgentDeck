# AgentDeck integration research (2026-12-09)

Target: AgentDeck, Windows WPF/.NET 8 cockpit running Codex CLI, Claude Code CLI, Ollama. Agents get tools via MCP servers and CLIs.

Key fact for every item below: none of these vendors ships a .NET SDK. For AgentDeck the cheapest path is almost always "write the MCP server entry into the agent's config" (Claude Code `.mcp.json` / `claude mcp add`, Codex `~/.codex/config.toml`) and let the CLI agent do the work. Use `HttpClient` for the few REST calls AgentDeck itself needs.

Research method: vendor docs and READMEs via WebFetch/WebSearch. Nothing signed up for or installed. Points marked "unverified" came from third-party pages or were missing from the docs.

---

## Ranked by value for effort

| # | Item | What AgentDeck gets | Integration | Auth | Cost | Windows | Effort |
|---|---|---|---|---|---|---|---|
| 1 | Composio | 1,000+ app connectors behind one MCP URL | Hosted MCP (session URL or Connect URL) + REST for connect links | Composio API key (`x-api-key`); end-user OAuth via Connect Link | Free tier (about 20K tool calls/mo, figures conflict); Pro $29/mo | Yes (hosted) | S |
| 2 | Obsidian | Shared memory across projects and agents | Plain markdown files, or the Local REST API plugin's built-in MCP at `127.0.0.1:27123/mcp/` | Plugin API key (only if REST/MCP) | Free | Yes | XS to S |
| 3 | Tailscale | Phone access to AgentDeck | `tailscale serve <port>` (tailnet only) | Tailscale login on each device | Free Personal plan (6 users, unlimited devices) | Yes | XS |
| 4 | AgentMail | Real inboxes for agents | Hosted MCP `https://mcp.agentmail.to/mcp` | OAuth or `x-api-key` (`am_...`) | Free: 3 inboxes, 3,000 emails/mo | Yes (hosted) | XS |
| 5 | Factory droid | Another agent runner in the deck | CLI `droid exec -o stream-json` (same pattern as Codex/Claude) | `FACTORY_API_KEY` | Free plan = bring your own inference; paid plans for managed models | Yes (`irm https://app.factory.ai/cli/windows \| iex`) | S |
| 6 | Voice (Whisper.net) | Push-to-talk prompts | `Whisper.net` NuGet (whisper.cpp, MIT) in-process | None | Free, local | Yes | S |
| 7 | Terminal embed | Real terminal panes | `EasyWindowsTerminalControl` / `CI.Microsoft.Terminal.Wpf` (Windows Terminal core + ConPTY), or ConPTY + xterm.js in WebView2 | None | Free | Yes | M |
| 8 | AgentPhone | Phone numbers, SMS, voice calls for agents | MCP (`npx agentphone-mcp`, hosted endpoint listed) + REST | API key (`ap_...`) | PAID: $5 free credit, then numbers from $3/mo, calls 13c/min, SMS 2c/segment | Yes (hosted) | XS |
| 9 | Orgo | Cloud VMs agents can drive (screenshot/click/bash) | REST `https://www.orgo.ai/api`, CLI `npx orgo`; hosted MCP mentioned but URL not documented | Bearer `ORGO_API_KEY` | PAID: pay-as-you-go with $3 starting credit, Starter $29/mo; Windows VMs cost extra | Yes (hosted) | S |
| 10 | phone-harness | Agent drives your own Android phone | CLI (`phone-harness`, Python 3.12 via uv) + skill; MCP only for their cloud phones | None locally (adb); cloud needs account | MIT; cloud is a paid account | Android: yes. iPhone: macOS only | S |
| 11 | T3 Code | A competing GUI for the same agents | Separate app with its own server; no public API documented | Agent logins | MIT | Yes (winget) | Reference only |
| 12 | OpenWhispr | Dictation app | Separate Electron app; API/MCP is a paid cloud feature | Account for API | MIT app; API needs paid plan | Yes | Not worth it |
| 13 | Ghostty | Terminal | No official Windows GUI | n/a | MIT | NO (upstream) | Skip; use item 7 |

Flags:
- Paid account needed: AgentPhone (after $5 credit), Orgo (after starting credit; Windows VMs extra), OpenWhispr API/MCP, phone-harness Cloud, Factory managed inference. Composio and AgentMail have usable free tiers.
- Doesn't work on Windows: Ghostty (no official Windows GUI), phone-harness iPhone mode (needs a Mac's iPhone Mirroring).

---

## 1. Composio (priority)

- What: a hosted connector platform. One "session" gives an agent tool discovery, account connection and execution across 1,000+ apps through a few meta tools, so app schemas load only when needed. https://docs.composio.dev/docs/tool-router/quick-start
- License/pricing: SaaS. Free tier exists. Reported figures are 20K tool calls/mo with a 10K cap on Composio-managed app calls, and Pro at $29/mo for 50K. Older pages say 100K free calls, which may only apply when you bring your own OAuth app. Confirm at https://composio.dev/pricing
- SDKs: Python `composio` (3.11+) and TS `@composio/core` (Node 22+). No .NET. REST API v3.1.

### Two ways to give agents one MCP endpoint

A. **Composio Connect (zero code, personal use).** A shared URL `https://connect.composio.dev/mcp`. Add it to Claude Code, open `/mcp`, click Authenticate, and finish Composio's OAuth in the browser. Composio says Claude Code and Codex users should prefer its native agent plugin (built on the Composio CLI) unless they need MCP. https://docs.composio.dev/docs/composio-connect
   - For AgentDeck this is the smallest path: write one MCP entry into each agent's config. Accounts get connected when the agent asks.
   - Unverified: the exact header for non-OAuth clients (`x-consumer-api-key` per search snippets) and the plugin install command.

B. **Tool Router session (AgentDeck owns the flow).**
   1. AgentDeck calls `POST https://backend.composio.dev/api/v3.1/tool_router/session` with header `x-api-key: <COMPOSIO_API_KEY>` and body `{"user_id": "<local user id>"}` (SDK: `sessions.create(user_id=..., mcp=True)`). Store the session id.
   2. Read `session.mcp.url` and `session.mcp.headers` from the response and write them into each agent's MCP config as an `http` server. Pass the headers through unchanged: `x-api-key` for a project key, `x-user-api-key` for a user key. https://docs.composio.dev/docs/sessions-via-mcp
   3. Connecting accounts (OAuth):
      - Agent-driven: when a tool needs an account, the `COMPOSIO_MANAGE_CONNECTIONS` meta tool returns a Connect Link. The user opens it, approves, and the agent retries. Composio handles redirects, token exchange and refresh. The connection persists for later sessions.
      - App-driven ("Connections" panel in AgentDeck): call `POST /api/v3.1/tool_router/session/{session_id}/link` with body `{"toolkit":"github","callback_url":"..."}`. Open the returned `redirect_url` in the default browser (`Process.Start` with UseShellExecute) or in a WebView2 window. Then poll `GET /api/v3.1/tool_router/session/{id}/toolkits?is_connected=true` until the toolkit shows connected. That endpoint also returns `connection.connected_account.id`. https://docs.composio.dev/docs/sessions/connections
      - For a desktop app, `callback_url` can be a page Composio hosts or `http://127.0.0.1:<port>/done` from a throwaway `HttpListener`. Polling alone also works.
      - Several accounts per toolkit: pass `connected_accounts={"gmail":["ca_..."]}` when creating the session. Without it, the most recently connected account is used.
- Security: the session headers carry the project credential. Keep them in DPAPI-protected settings and don't forward them to other origins.

## 2. Obsidian (shared memory)

- What: a markdown vault app. A vault is just a folder of `.md` files. https://obsidian.md
- Smallest path: treat the vault as plain files. Point every agent at one folder, for example with `CLAUDE.md`/`AGENTS.md` lines like "read/write notes in <vault>". No plugin or API key, and it works even when Obsidian is closed. Search with ripgrep, or with qmd, which is already in use on JARVIS.
- Richer path: the Local REST API plugin (coddingtonbear) now has a built-in MCP server. Enable the HTTP option and the endpoint is `http://127.0.0.1:27123/mcp/`. It needs the plugin's API key, needs Obsidian running, and blocks `.obsidian/`. Over HTTPS the plugin uses a self-signed certificate, so prefer HTTP on localhost. https://raw.githubusercontent.com/coddingtonbear/obsidian-local-rest-api/5.5.2/README.md
- Alternatives: cyanheads/obsidian-mcp-server https://mcpservers.org/servers/cyanheads/obsidian-mcp-server, and j-shelfwood/obsidian-local-rest-api-mcp https://www.npmjs.com/package/obsidian-local-rest-api-mcp. Both sit on top of the same plugin.

## 3. Tailscale (phone access)

- What: a WireGuard mesh VPN. `tailscale serve` exposes a local port to your tailnet only, with automatic HTTPS (`https://<machine>.<tailnet>.ts.net`) and identity headers (`Tailscale-User-Login`). `funnel` exposes the port to the public internet without identity headers. A port can be either serve or funnel, not both. https://tailscale.com/kb/1312/serve
- Pricing: the Personal plan is free (6 users, unlimited devices). https://tailscale.com/pricing
- Windows: yes. Serving files or directories needs an admin console. Proxying a port doesn't.
- Smallest path: AgentDeck hosts a small Kestrel (ASP.NET Core minimal API) or `HttpListener` web UI on `127.0.0.1:<port>`, and the user runs `tailscale serve <port>` once. Optionally, trust the `Tailscale-User-Login` header as auth. Don't use Funnel. A public agent cockpit is a remote-code-execution risk.

## 4. AgentMail

- What: an email API with real inboxes for agents. https://agentmail.to
- Pricing: Free tier is 3 inboxes, 3,000 emails/mo and 100/day, with no card required. Developer is $20/mo. https://agentmail.to/pricing
- Integration: hosted MCP `https://mcp.agentmail.to/mcp` with 24 tools, usable over OAuth or with an `x-api-key` header. REST at `https://api.agentmail.to/v0` with a Bearer key. Python and TS SDKs, a CLI, and websockets or webhooks for inbound mail. No .NET SDK. https://docs.agentmail.to/ai-onboarding
- Smallest path: one MCP entry per agent config. Done.

## 5. Factory (droid CLI)

- What: Factory's coding agent "Droid". `droid exec` is the non-interactive one-shot mode. https://docs.factory.com/cli/droid-exec/overview (docs moved from factory.ai to factory.com)
- Flags: read-only by default. `--auto low|medium|high` raises autonomy, and `--skip-permissions-unsafe` skips all prompts. `-o text|json|stream-json|stream-jsonrpc` sets output. `-m <model>` and `-r <effort>` pick model and reasoning effort. `--add-tools MCP:<server>` adds MCP tools. Bring-your-own models go in `~/.factory/settings.json` (`custom:` ids).
- Auth: `FACTORY_API_KEY`.
- Windows: `irm https://app.factory.ai/cli/windows | iex`. https://docs.factory.ai/reference/cli-reference.md
- Pricing: the Free plan is bring your own inference (sign in with ChatGPT, Copilot or OpenRouter, or your own keys). Pro, Plus and Max use Factory-managed inference. https://docs.factory.com/pricing/individuals.md
- Smallest path: add a third runner next to Codex and Claude that spawns `droid exec -o stream-json --auto low "<task>"` and parses NDJSON. That's the same pattern AgentDeck already uses. "Agent swarms" (Missions) were not researched further; the CLI covers the integration.

## 6. Voice to text (OpenWhispr vs local)

- OpenWhispr: https://github.com/OpenWhispr/openwhispr. MIT, cross-platform desktop dictation (Windows .exe), local Whisper (whisper.cpp) and Parakeet (sherpa-onnx). Its "Public API & MCP" is listed under paid Cloud plans. It's a separate app, not an embeddable component.
- Recommendation: run it in-process with **Whisper.net** (MIT, whisper.cpp bindings, NuGet `Whisper.net` + `Whisper.net.Runtime` or `.Cuda12`/`.Vulkan`, ggml models from Hugging Face). Record with NAudio or `WaveInEvent`, transcribe locally, and drop the text into the prompt box. https://github.com/sandrohanea/whisper.net and https://www.nuget.org/packages/Whisper.net
- Zero-dependency fallback: Windows' own Win+H voice typing already works in any WPF TextBox, at no cost and with no code. faster-whisper (Python) adds a Python runtime, so it's only worth it if one is already bundled. JARVIS already has a local Whisper script.

## 7. Terminal (Ghostty and alternatives)

- Ghostty: no official Windows GUI. Ghostty 1.4 coverage (It's FOSS, Oct 2026) says upstream dropped the Windows GUI from its roadmap and points to `libghostty` / `libghostty-vt`, which build on Windows. I couldn't confirm this in Ghostty's own docs. Community forks like winghostty (young, single maintainer) exist. https://itsfoss.com/news/ghostty-1-4-release.md and https://github.com/ghostty-org/ghostty/discussions/12290
- Best WPF embed: the Windows Terminal core control through **EasyWindowsTerminalControl** (NuGet). It wraps the unofficial `CI.Microsoft.Terminal.Wpf` with ConPTY and gives real Windows Terminal rendering. Caveat: WPF airspace means no WPF overlays on top of the terminal. https://www.nuget.org/packages/EasyWindowsTerminalControl and https://packages.nuget.org/packages/CI.Microsoft.Terminal.Wpf
- Alternative: ConPTY plus xterm.js in WebView2. It's more code (a JS bridge), but you get overlays, theming and links. The same xterm.js page can be reused for the Tailscale phone web UI, which is a good reason to pick it if remote access matters.
- If AgentDeck runs agents in headless JSON modes (`claude -p --output-format stream-json`, `codex exec --json`, `droid exec -o stream-json`), a terminal is only needed for interactive sessions.

## 8. AgentPhone

- The right product is AgentPhone (YC), https://agentphone.ai (agentphone.to redirects there). It's not "AgentCall", a different product.
- What: US and Canada numbers with voice calls, SMS, MMS and iMessage per agent, through one webhook. Python (`pip install agentphone`) and Node SDKs, REST, and MCP (`npx agentphone-mcp`, hosted `https://mcp.agentphone.ai/mcp` per directory listings). Docs at https://docs.agentphone.ai. Auth is an API key `ap_...`.
- Pricing: PAID after $5 free credit. Numbers from $3/mo, calls 13c/min, SMS 2c/segment.
- Smallest path: one MCP entry. Note the overlap with the existing Telnyx/Clozr SMS stack. Only add it if agents need their own numbers.

## 9. Orgo

- What: cloud desktops (Linux by default, Windows and Mac available) that agents control through screenshot/click/type/bash endpoints. https://docs.orgo.ai/quickstart
- Integration: REST `https://www.orgo.ai/api` with `Authorization: Bearer $ORGO_API_KEY` (create a workspace, create a computer, then call `/screenshot`, `/click`, `/bash`). An OpenAI-compatible chat endpoint at `/api/v1`, a CLI (`npx -y orgo@latest init`), and a Python SDK. A hosted MCP server is mentioned, but its URL isn't documented. Orgo is also a Composio toolkit, so item 1 covers it. https://docs.composio.dev/toolkits/orgo.md
- Pricing: PAID beyond $3 starting credit, which is about 54 hours of a Medium Linux machine. One computer at a time on free. Starter $29/mo. Windows VMs are Medium or larger and cost extra ($15/mo add-on or about $0.10/hr). https://www.orgo.ai/pricing.md
- Smallest path: reach it through Composio, or write a tiny MCP/CLI wrapper later. Value is low unless agents need a throwaway GUI desktop.

## 10. phone-harness

- What: lets Claude Code or Codex drive a real phone (tap, type, scroll, read screen). https://github.com/phone-harness/phone-harness (MIT)
- How: a `phone-harness` CLI runs short Python scripts with helpers (`open_app`, `tap_text`, `type_text`, `screen`). It installs with uv on Python 3.12 and registers a skill with `phone-harness skill`. Run `phone-harness doctor` to check setup.
- Windows: Android over adb works. iPhone needs macOS (iPhone Mirroring plus Vision OCR). The MCP server `https://mcp.phone-harness.com/mcp` is for their paid cloud phones only.
- Limits: OCR misses icons, there's no multi-touch, camera or Face ID, and the user must unlock the phone.
- Smallest path: none in AgentDeck. Agents run the CLI themselves. AgentDeck could at most show `phone-harness doctor` status.

## 11. T3 Code

- What: an open-source (MIT) "control plane for coding agents" from pingdotgg. It runs Claude Code, Codex, OpenCode and any ACP agent locally, lets you switch agents or models mid-thread, and has desktop, web, iOS and Android clients. Remote access is over LAN, Tailscale or T3 Connect. Install with `winget install T3Tools.T3Code`. About 94K stars. https://github.com/pingdotgg/t3code
- Integration: no public API is documented. It's essentially a competitor to AgentDeck, not a component.
- Use: as a design reference for "code switching" (handing a thread from one agent to another) and for the phone-client plus Tailscale pattern. It's also the zero-build option if AgentDeck's goal is just "agents from my phone".

## 12. Ghostty

See item 7. Skip it on Windows.

---

## Suggested build order

1. Write an MCP config for each agent (Claude `.mcp.json` / `claude mcp add --transport http`, Codex `config.toml`) from one AgentDeck "Connectors" list. That one feature gives Composio, AgentMail, AgentPhone and Obsidian MCP almost for free.
2. Composio Connect URL first. Move to a Tool Router session plus a Connections panel only if you need app-driven OAuth.
3. Point all agents at a shared Obsidian vault folder (plain files).
4. Local web UI plus `tailscale serve` for phone access.
5. A droid exec runner.
6. Whisper.net push-to-talk.
7. A terminal control, only if interactive TUI sessions are needed.
