# AgentDeck development handoff

## Delivered milestone

Windows x64 preview 0.1.1. Repository is `C:\Users\Techn\router\AgentDeck`, separate from Flint. Desktop shortcut is `C:\Users\Techn\Desktop\AgentDeck.lnk`. The package is self-contained under `artifacts/desktop/0.1.1-self-contained`; provider tools remain separately installed. Source is on local `main`.

- `App.xaml`, `MainWindow*.cs`, and `Media.cs` implement the WPF workspace, setup, settings, attachment history, previews, skills, and project controls.
- `DeckStore.cs` uses Windows SQLite for settings, per-project histories, assignments, and run states. Interrupted runs are marked for review on the next launch.
- `CodexClient.cs`, `OllamaClient.cs`, `ClaudeClient.cs`, and `ProviderProcess.cs` implement restricted provider integrations.
- `Coordinator.cs` owns the rolling balancing and the bounded senior-to-local handoff. It uses recent assignment weights and provider availability rather than estimated subscription allowances.
- `CapabilityRegistry.cs` inventories installed skills, selected plugin and MCP locations, and agent definitions. It can load the text of explicitly selected portable skills. Native plugin, script, hook, and MCP execution remain future work.
- `ProjectFiles.cs` scopes explicit source attachments and creates separate Git worktrees. Worktree creation is opt-in. Checkout may use configured Git filters.
- `scripts/Install-Desktop.ps1` publishes the desktop build and writes the shortcut. `tests/AgentDeck.Smoke` covers storage, routing, project-file permissions, capability classification, Git isolation, and optional provider calls.

## Verified on this machine

- .NET 8 build and self-contained Windows x64 publish succeeded. The shortcut opened the app, and the final build restored first-run settings from SQLite.
- Live smoke runs returned a literal response from Codex 0.162.0 via ChatGPT Plus and from Ollama `qwen3.5:9b`. Codex exposed real usage-window percentages and token counts.
- A subsequent live workflow completed a structured Codex handoff, followed a selected portable instruction skill on Ollama, and analyzed a generated PNG through Ollama vision. That live handoff preceded the final version's additional pre-turn subscription gate.
- The installed final build ran text and image prompts through Ollama and displayed both results in the unified conversation. The image preview displayed 96 × 96 dimensions. Closing and reopening from the desktop shortcut restored the conversation, attached image, token counts, and Claude pause setting.
- Registry smoke found 92 entries with a fixture project, including 24 provider-specific plugins. The General project UI displayed 90 entries. The tests confirmed a portable project skill loaded and an invalid skill was classified Unsupported.
- The permissions smoke rejected an outside-project path and a private project file. A disposable Git worktree accepted changes and displayed their diff while the main checkout retained its original contents.
- An initial handoff failed when Ollama finished without text. The adapter now disables optional thinking on models that advertise it and includes the provider completion reason in that failure message. The live rerun passed.
- Claude Code 2.1.319 reported an expired login. It remains paused. No Claude inference call was made. Routing to Claude was tested with a ready fixture, and live streaming still needs a new subscription login.

## Remaining work

The next slice should implement a persisted dependency queue and bounded worker tools, with an explicit review step for file writes into app-managed worktrees. Add approved test commands, checkpoints, artifact review, and escalation policies around that path. Runs currently execute one at a time, the handoff contains one worker assignment, and complex acceptance criteria need review.

Then add provider-verified native capability loading, automatic skill ranking and routing, a portable MCP adapter, and practical model benchmarks and roles. Native plugins and MCP servers are inventory entries in this preview. The project presets identify their stacks and folders, with game-specific dependency staging, build workflows, and asset tools still open. Sprite grids and image generation or editing integrations are also open.

Verify Claude's live authentication and stream shape after sign-in. Verify modern provider quota behavior before enabling unattended calls. The app uses a portable context assembled from a short recent conversation instead of persistent native provider threads.
