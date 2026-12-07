# Getting started

Run the following in PowerShell from this branch's worktree, with the .NET 8 SDK and Windows desktop runtime available.

```powershell
dotnet build src/AgentDeck.Mcp
dotnet run --project src/AgentDeck
```

1. Open a project in AgentDeck. Use **Settings** to choose providers and confirm their usage restrictions. Ollama uses `127.0.0.1:11434`. For automatic local selection in Orchestrate, install or select an existing compatible model explicitly if the installed set does not contain `qwen3.5:9b`.
2. Choose **Orchestrate**. Enter a text objective, attach only the needed source excerpts, and run it. Use the Execution pane to follow the assignments, dependencies, fallbacks and remaining call budget.
3. Use **Cancel** to cancel active calls. To continue the latest interrupted objective, open the same project and click **Resume objective**. AgentDeck carries forward completed steps and their outputs. Check current source before acting on a result from an old context snapshot.
4. Use **Ask** for direct responses and **Plan** to prepare an edit plan for approval. **Build** asks before creating the worktree and provides a review card. When cloud providers are paused, leave automatic routing enabled or select Ollama with **Manual assignment** to have a tool-capable Qwen model both plan and execute the edit. **Full** can keep changes on the worktree branch after configured validation. Use Build or Full only on projects whose Git configuration and validation command you trust.
5. Use **Manual assignment**, **Local-first**, **Quality-first**, or **Subscription-saving** in Settings to modify provider selection. Configure one to three simultaneous text assignments. A single enabled provider can produce a draft and will report that independent review is unavailable.

Run the checks from the same worktree:

```powershell
dotnet run --project tests/AgentDeck.Smoke
dotnet run --project tests/AgentDeck.Smoke -- --objective-local --execute
dotnet build src/AgentDeck.Mcp
python tests/mcp_smoke.py src/AgentDeck.Mcp/bin/Debug/net8.0-windows/AgentDeck.Mcp.exe (Get-Location).Path
```

The second and fourth commands need the installed Ollama service and Qwen 9B model. A build of this project does not update an already registered MCP executable. Follow the repository README if you intend to publish and point a client at this build.

The existing optional smoke switches for cloud adapters are `--codex`, `--claude`, `--plan-codex`, `--plan-claude` and `--workflow`. These switches can contact providers directly. Run them only after confirming subscription usage and credit settings. The current branch's full mixed-provider flow is covered by simulated provider tests.
