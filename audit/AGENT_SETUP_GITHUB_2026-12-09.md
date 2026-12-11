# Agent setup and GitHub verification, 2026-12-09

Preview 0.6.0 extends the existing charcoal/mint WPF interface. No new frontend dependency was added.

- 375 full smoke checks passed, including existing connector, layout, worktree, routing, scheduler and protocol regressions.
- Two additional live checks passed: named GitHub CLI account discovery/API identity validation and repository listing (42 repositories for the existing account). No account tokens were printed, and no account was switched during those reads.
- Disposable Git fixtures verified real commits, selection review invalidation, unrelated staged-file preservation, credential and environment-file blocking, clean fast-forward updates, rejected divergence, dirty-work preservation and account mismatches.
- Native chat-handler checks verified a real `github_status` response and denial when the repository's account binding changes during an active task.
- WPF captures and bounds checks covered GitHub at 960, 1440 and 3440 DIP. Rendered screens were inspected at the minimum width and in the agent editor. The token expander contrast and visible field labels were corrected during review. Progress and cancellation are placed before the form, and form sections lock during an operation.
- Agent tests verified repository inheritance, a name-only setup response followed by a role, real baseline instruction loading, preserved owner edits and Markdown handling in the editor.
- Model-download fixtures verified streamed progress, explicit success acknowledgement and honest failure on disconnected streams. Incomplete GGUF shard lists, zero-size files and occupied GPU memory no longer produce false ready/fit claims. No large model was downloaded for this test.
- Source builds completed with zero warnings/errors. Impeccable detection returned no findings for the changed UI targets; native rendering and behavior checks provide the main evidence for WPF.
- The self-contained desktop package built successfully. Its actual stdio MCP process exposed 17 tools, including correctly marked mutating GitHub sync operations.

Reproduce with `dotnet run --project tests/AgentDeck.Smoke`. Use `--github` for focused Git/model checks or `--github-live` for read-only discovery through existing owner credentials. Set `AGENTDECK_AUDIT_IMAGES` to a local output folder for WPF captures.

Unverified: a new browser OAuth sign-in, two real GitHub accounts used in the panel, live publication through the panel, a large/gated HF download, and live Hermes/email/phone actions. Research and remaining Hermes runtime work are recorded in [Models and agents](../docs/MODELS_AND_AGENTS.md). [GitHub sync](../docs/GITHUB_SYNC.md) documents limits and recovery behavior.
