# Codex app usage UI, reverse engineered (REA)

Target: Codex desktop app 26.1120.6357.0 (MSIX `OpenAI.Codex`), `app/resources/app.asar`, SHA-256 `c524092e7df40f372081771fe2afe1b2fdf4920c6df014c5432b4517a5330ba0`. Static only: REA `analyze_javascript_application` (summary Evidence `ev_a44c7a00bf4cfd302636c864e00650cde97ac3c50a3a336a5fbb5e53a2bd013e`, three renderer chunks selected) plus literal reads of the same asar chunks. Nothing was executed. Graph coverage is partial; claims below come from literal bundle text, not observed runtime.

## Where the data comes from (observed in bundle text)

- Desktop host talks to the Codex app-server JSON-RPC. Request `account/rateLimits/read` (no params) returns `{ rateLimits: {...} }`; push notification `account/rateLimits/updated` refreshes it (`.vite/build/app-server-host.js`).
- A snapshot has `primary` and `secondary` buckets, each `{ usedPercent, windowDurationMins, resetsAt }`, plus `credits`. Snapshots can be per model (`limitName`); the UI adds a "{modelName} limit:" heading for each non-default one.
- AgentDeck already calls the same `account/rateLimits/read` in `CodexClient.GetLimitsAsync`, so the panel reuses it.

## Where it shows (observed)

- Profile dropdown and composer mode menu: a "Usage remaining" menu item with "{N}% left" that opens a submenu of limit rows (chunk `webview/assets/async/944055.*.js`, components `v` and `I`).
- Composer status line: "{count}h limit", "{remaining}% left", "resets {time}", plus "Context window: {usage}% used" (chunk `993845.*.js`).
- Reset modal: "5 hour usage limit", "Weekly usage limit", "Resets {resetTime}", "{remainingPercent}% left" (chunk `878501.*.js`).
- Settings > "Usage & billing" (`settings.usage.*`, chunk `256522.*.js`).

## Layout (observed class names)

- Rows: a CSS grid, `grid-cols-[auto_1fr] gap-x-16 gap-y-1.5` (compact: `grid-cols-[minmax(0,1fr)_auto] gap-x-3`). Left cell is the window label in `text-default font-medium` ("5h", "Weekly"); right cell is right-aligned `text-codex-description` with percent left then reset time.
- Codex shows percent remaining, not percent used, and no progress bar in the menu.
- Row padding `px-[var(--padding-row-x)] py-1`; `--padding-row-x: calc(var(--spacing) * 2)`, `--spacing: .25rem`.

## Tokens (observed in `webview/assets/async/4ff0598cbb79.css`)

- `--text-sm: 12px`; font `-apple-system, BlinkMacSystemFont, "Segoe UI", sans-serif`.
- Radius bases: `xs .25rem`, `sm .375rem`, `md .375-.5rem`, `lg .5-.625rem`, `xl .75rem`.
- Secondary text `color-mix(foreground 65%, transparent)`; borders `color-mix(foreground 8%, transparent)`; dark hairline `#ffffff1a`.
- Surface colors are injected at runtime from the theme (`--app-color-background-surface`), so exact hex values are unknown statically.

## What AgentDeck takes from it

- Codex data source and bucket model as is.
- Codex's quiet row grid and 12px secondary text, in AgentDeck's own charcoal and mint palette (DESIGN.md keeps the colors).
- The panel itself follows Claude's "Plan usage limits" card (reference screenshot from Trevor, 2026-12-08): title with plan, rows of label, "Resets ...", percent used, thin bar.

## Unknowns

- Claude Code limit data: AgentDeck reads `rate_limit_event` lines from `claude --print --output-format stream-json` runs. Not verified live; the local Claude CLI login had expired on 2026-12-08. The panel marks Claude limits as "No limit data yet" until a run reports them.
- Codex runtime behavior (refresh cadence, per-model snapshots) not observed live.
