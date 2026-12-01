# AgentDeck

AgentDeck 0.1.1 is a Windows 11 x64 preview of a unified development workspace. It connects the installed Codex app-server and Ollama service to a WPF conversation and supports a bounded senior-to-local handoff. Claude Code is a second senior adapter and starts paused.

## Open the app

Double-click **AgentDeck** on the Windows desktop. The shortcut points to the self-contained executable under `artifacts/desktop/0.1.1-self-contained`. Keep the published folder together. AgentDeck uses the Windows SQLite library and stores its database, attachment copies, and activity logs under the current user's local application data directory. Codex, Claude Code, Ollama, and Git are separate installations.

To republish from a checkout with the .NET 8 SDK, run:

```powershell
./scripts/Install-Desktop.ps1 -Launch
```

## Run a task

1. Choose a project, or add one with **+ Add project**. Set or change its directory in **Project tools**.
2. Open **Settings** to choose a routing mode or Ollama model. **Automatic balanced** uses a rolling seven-day frontier workload estimate and a 50/50 target. **Favor GPT** and **Favor Claude** shift that target to 75/25. Pause switches remove providers from routing. The monitor shows assignments and reported token counts separately.
3. Attach a PNG or JPEG for model input. Other supported image types can be previewed. Paste screenshots from Windows Snipping Tool with Ctrl+V. A text attachment can add bounded context. **Attach project file** checks the chosen path against the project root and screens common credential files.
4. Open **Skills** to search installed capabilities and select up to three portable instruction-only skills. Project and provider-specific capabilities are listed with their compatibility. Plugin and MCP entries are inventory only.
5. Enter a prompt and select **Run task**. Enable **Ask a senior agent to delegate to Ollama** to ask the selected senior agent for a structured handoff. The worker reports in the same conversation. Exact-response validation is available for literal-answer tasks. General handoffs carry criteria for human review.

**Project tools** can show Git status, the latest commit, and staged and unstaged diffs. Creating a worktree requires approval. The app checks out a new branch from the selected local branch and can open it as a separate project. Model requests use the app's provider workspace and the content explicitly supplied in the conversation. Ordinary runs return proposals as text. To let local workers apply a change, set a project folder at a Git repository root, optionally save a validation command such as `dotnet test` in **Project tools**, and check **Let local workers edit files in a new Git worktree**. The senior agent plans up to eight dependent tasks, a tool-capable Ollama model edits files only inside a new worktree, and a review card shows the diff with **Keep** or **Discard**. Your checkout is never changed. Workers cannot touch hidden folders, credential files, or build definitions.

## Use AgentDeck from Claude Code or Codex

Local runs automatically retrieve up to three relevant compact skills from `%USERPROFILE%/LocalAI/skills`. The 25-skill library is shared with the isolated local Claude and Codex homes. The loader checks approved file hashes, bounds the added context, ignores attached source when choosing skills, and leaves ordinary runs available if the catalog is missing or invalid. The execution monitor and MCP result footer report the selected skill names. This adds instructions at inference time; it does not train model weights or grant tools and permissions.

The local Qwen 9B model remains the everyday default. Additional installed quantizations are available as `qwen36-coding-q3`, `qwen38-reasoning-iq3`, and `gemma4-creative-q6`. Their 4K default contexts are conservative; AgentDeck uses its own bounded context settings for worker calls. Model weights, runtime overhead and context cache all consume memory. The isolated Local AI Agents launcher uses the tested `qwen9b-agent` 64K profile.

`src/AgentDeck.Mcp` is a stdio MCP server that lets either CLI hand a bounded job to a local Ollama model from any project. It exposes `delegate_local` (task text plus up to six screened text files under a project root) and `list_local_models`. One local job runs at a time, and results are marked unverified.

```powershell
./scripts/Publish-Mcp.ps1
claude mcp add -s user agentdeck -- "$PWD\artifacts\mcp\AgentDeck.Mcp.exe"
codex mcp add agentdeck -- "$PWD\artifacts\mcp\AgentDeck.Mcp.exe"
```

## Provider configuration

- **Codex** uses the installed app-server over stdio. Sign in with `codex login` using ChatGPT. The app checks reported subscription windows before a turn and keeps work read-only. Official percentages are shown when available.
- **Ollama** uses the loopback HTTP service and discovers completion, vision, and other metadata through the installed model inventory. Start Ollama if the service is unavailable. Cloud model entries are excluded.
- **Claude Code** uses the unmodified installed CLI. When ready, sign in via `claude auth login`, verify in Claude Code that usage credits are off, then unpause Claude in AgentDeck and confirm the corresponding Settings checkbox. The preview adapter streams text with tool access disabled. Live Claude execution still needs verification with an active login.

Provider references are [Codex app-server](https://learn.chatgpt.com/docs/app-server), [Claude Code CLI automation](https://code.claude.com/docs/en/headless), [Anthropic authentication and usage policy](https://code.claude.com/docs/en/legal-and-compliance), [Ollama chat API](https://docs.ollama.com/api/chat), and the [Agent Skills specification](https://agentskills.io/specification).

## Verification commands

```powershell
dotnet build tests/AgentDeck.Smoke
dotnet run --project tests/AgentDeck.Smoke
# Optional live checks. These use the installed tools and active ChatGPT subscription.
dotnet run --project tests/AgentDeck.Smoke -- --local --codex
dotnet run --project tests/AgentDeck.Smoke -- --workflow
dotnet run --project tests/AgentDeck.Smoke -- --execute --claude --plan-codex --plan-claude
```

The smoke harness uses disposable local directories and exercises the installed skill inventory. See [HANDOFF.md](HANDOFF.md) for the verified machine state and remaining milestones.
