# Security review

## Boundaries verified

- The original checkout and saved provider settings were preserved. Competitive repositories were read as untrusted source and were never installed or executed.
- Orchestrate accepts bounded text and has no file mutation tools. Claude runs without tools and with an empty strict MCP configuration. Codex uses its existing read-only, no-network turn policy with shell and user MCP disabled. Ollama receives only the supplied prompt and schema.
- The desktop continues to require first-party subscription authentication and preserves existing usage-credit gates. Limit failures may trigger fallback only among eligible providers. No new paid account, API key or provider login mechanism was introduced.
- Local Ollama discovery rejects remote-backed entries. AgentDeck workers share a cross-process inference lease. The lease covers AgentDeck processes that use the same app-data directory.
- The worktree worker refuses traversal, private paths, unsafe extensions and build definitions. An unauthorized write now terminates the current task attempt before a completion summary can be accepted.
- Git commit scope is constrained to the reviewed paths with literal pathspecs and an explicit path-only commit. Real tests preserved an unrelated staged file.
- The MCP protocol returns errors for malformed envelopes and remains responsive. File screening precedes inference and a real outside-project request was denied.

## Residual risk

- Build and Full can run a user-approved validator under the logged-in Windows account. Build and test commands can execute agent-authored source. Folder checks cannot constrain code running inside the validator. Git checkout and staging may invoke configured filters. Treat both as trusted-project operations until process isolation is implemented.
- Local MCP trusts its stdio caller to choose the project root and requested files. It is intended for local trusted clients. Shared daemon or remotely exposed use requires root registration and client authorization.
- Pattern-based secret filtering cannot identify arbitrary sensitive documents. Keep SQLite checkpoints, diagnostic logs and project attachments within the local account boundary. Text-mode orchestration can pass supplied context and handoffs among enabled providers.
- Structured responses and independent review reduce accidental mistakes. Model-generated text remains untrusted. No source-level guarantees follow from a favorable model review.
- Request and response readers inherit some unbounded buffering in process adapters. Reported-token gating can overshoot across concurrent requests or when a provider omits usage. Call count and local completion limits provide separate safeguards.
