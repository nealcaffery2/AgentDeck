# AgentDeck

AgentDeck is a Windows 11 x64 workspace for Codex, Claude Code, and Ollama. It supports resumable multi-provider text objectives and Qwen-powered edits in isolated Git worktrees.

Open [the preview release site](site/index.html) locally for the illustrated workflow and version-specific downloads. The static site includes its font, 3D film, and poster and needs no build step.

## Open the app

Download the Windows x64 desktop ZIP from [GitHub Releases](https://github.com/ToolerPrime/AgentDeck/releases), extract it, and open `AgentDeck.exe`. Keep the extracted folder together. If you installed from source, use the **AgentDeck** desktop shortcut. AgentDeck uses the Windows SQLite library and stores its database, attachment copies, and activity logs under the current user's local application data directory. Codex, Claude Code, Ollama, and Git are separate installations.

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

For a multi-step text objective, choose **Orchestrate**. AgentDeck plans a dependency graph, routes independent work to eligible providers, and requests independent review of the result when another provider is available. Follow task and provider status in **Execution**. Use **Cancel** to stop and **Resume objective** to continue a saved run. See [Getting started](audit/GETTING_STARTED.md) for setup and verification.

**Project tools** shows Git status and diffs and lets you configure a validation command. **Build** asks for approval before local workers edit an isolated worktree and presents the diff for review. An eligible tool-capable Ollama model can plan and execute the edit when cloud providers are paused. **Full** can keep changes on the worktree branch after the configured validation passes. Use an approved validation command for trusted projects because it can execute project code.

The composer picker labels each model badge with its full name. **Refresh health** loads the installed Codex CLI catalog. New replies and the sidebar show the model reported by the provider when available.

## Agent memory and routines

Select a saved agent to use `/remember <fact>` and `/memory`. Create a routine with `/routine`. Routines run in Ask mode for the project where you created them, while AgentDeck is open and the composer is idle. Click an enabled routine in Overview to run it now. Enable an older routine in the project you want it to use to assign it to that project.

## Browser tabs

Open **Browser** in the Monitor and use **+** to add a tab. Select a tab by its title or use its close button. The address bar and navigation controls operate on the selected tab. Agent browser tools list and switch between the same tabs.

## Project file sync

Open **Project file sync** under Chats and choose the working project folder.

- **Google Drive** and **Dropbox** use a folder managed by the provider's desktop sync client. AgentDeck works directly in that folder.
- **Shared folder** works with a shared project directory or its local replica in a file sync client.
- **Composing PC** uses an existing Windows share. Set the project to the local path on the host and the share path on the other PC. Use the same project directory on both.
- **GitHub** uses a local checkout with an upstream configured. **Pull updates** fast-forwards a clean checkout. **Push commits** sends commits to the tracking branch after confirmation. Commit your selected changes in Git before pushing.

For the folder-based methods, choose **Also sync team chat and worker requests in this folder** to reuse that folder for the team. If you choose GitHub, team chat and worker requests continue to use the separate team folder from Project settings.

## Compute mesh

Open the same team project on both PCs and select **Compute mesh** in Overview, or type `/workers`. Pick a local model and choose **Offer this PC**. Leave **Worker ID** blank to route to a compatible peer with the fewest pending jobs, or enter a worker ID to assign the job yourself. Capacity expires when a peer stops checking in, and every incoming job requires approval.

- **Text answer** sends the prompt to the worker's local model. This needs no cloud plan.
- **Git coding job** matches peers on the same commit and needs a tool-capable local model. The worker runs in an isolated worktree. They can allow the locally configured validation command. The requester opens the proposed files in a separate review worktree, reviews and commits the diff, then can approve a fast-forward merge into a clean branch still on the job's original commit.
- **Cloud review** can go to a peer who offers Codex or Claude. **Queue cloud review** starts that step from a completed job. The reviewer explicitly approves sending the displayed prompt to their chosen provider. AgentDeck does not send the project directory or enable its browser, terminal, or connector tools for the review.

The queue displays assignments, running jobs, results, cancellations, and interrupted jobs. Cancel or retry from your own jobs. Use a shared folder limited to the intended teammates. Both peers should use this version for code and cloud review jobs.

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
