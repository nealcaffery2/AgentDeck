# Capability and compute routing implementation

Base: da11dc3. Branch: codex/capability-compute-routing.

## Acceptance contract

1. Capability routing: a fresh-web task excludes text-only models; images require vision; explicit provider restrictions remain respected; image generation requires a configured generator. Task goals and available context participate in requirements. Cheap eligible models precede escalation.
2. Compute: remote nodes are explicit saved settings, with protected pairing keys and bounded probes. Discovery identifies model capabilities, context, memory, loaded state and node availability. Selected-node inference and tool calling use that node's endpoint, while tools stay on the selected workspace machine.
3. Host: opt-in loopback service, suitable for Tailscale Serve, authenticates pairing keys, enforces advertised grants and model allowlists, limits concurrent requests and rejects arbitrary proxy destinations. Revocation takes effect for later calls. No implicit LAN/public listener.
4. Workspace tools: local tool-capable models and cloud adapters can use the same task-bound browser, files and terminal bridge. Every tool call produces visible activity. A stale task cannot execute against a newly selected project.
5. Browser target: requests for the user's browser select an eligible adapter and retain the existing explicit access controls. Internal browser tasks initialize the visible WebView before use. Remote browser/computer targets require separate owner grants.
6. Generation: an explicitly enabled compatible image provider produces a real image artifact. Missing configuration produces an actionable setup state. Tests use a local provider fixture, not paid calls.
7. UI: settings explain device sharing, targets, availability and privacy; routing status identifies model/device/tool destination and fallback reasons. Native layouts remain usable at the supported window sizes.
8. Verification: meaningful routing matrices, HTTP host/client fixtures, authentication and revocation checks, tool-loop scenarios, UI checks and the existing regression suite. Live cross-device use is reported separately from loopback protocol verification.
9. Routines: router-managed and agent-managed schedules, chat creation through a real tool, visible right-panel controls and persisted history, explicit project ownership, no lost composer draft or duplicate overdue runs. State whether the desktop/scheduler must be running.

## Work ledger

- [x] Inspect current routing, adapters, tool bridge and reference discussion.
- [x] Record the product direction and acceptance contract.
- [x] Add failing routing and compute protocol checks.
- [x] Implement model/node inventory, authenticated sharing and remote inference.
- [x] Implement requirements and eligible-model selection.
- [x] Integrate task-bound workspace tools, browser target selection and generation. Native desktop control remains excluded.
- [x] Build settings and routing visibility.
- [x] Add chat-created router routines, visible schedules and persisted run history.
- [x] Run protocol, tool, visual and regression verification; document exact limits.
- [ ] Manually verify Codex routine creation with an interactive approval, after user authorization.
- [ ] Pair actual home/work devices and verify real cross-device inference and browser ownership.
- [ ] Implement native computer control and an owner-configured scheduler that survives desktop exit.

## Rulings

- Remote inference sends work to a complete model on another machine. No claim of pooled RAM or tensor parallelism.
- Existing skills are instructions. Tool availability must be represented and checked independently.
- A research request must not enter the file-edit worktree flow solely because Full permission mode is selected.
- Device sharing and billable generation remain disabled until their owner enables and configures them. Implementing the feature does not itself expose a user's computer or authorize charges.


## Verification evidence (December 9, 2026)

- Build: no warnings or errors. Smoke run: 337 checks passed, including a live compatible local model creating a real routine in a disposable database.
- Actual MCP child process: authorized file read reached its intended desktop instance; an incorrect task token was rejected. Pipes are unique per desktop process and restricted to the Windows user.
- Local model inventory: the 14B custom aliases advertised tools but used a raw `{{ .Prompt }}` template. A live call claimed a saved routine with zero function calls. Discovery now strips that unsupported tool capability; repeated unexecuted action claims are rejected. A compatible vision/tool model completed the actual routine tool call.
- Remote protocol fixtures cover authenticated discovery, streaming inference, allowlists, context clamps, unauthorized computer control, key rotation, Tailscale identity headers and insecure URLs. No live home/work pairing was established and no sharing listener was exposed beyond the loopback fixture.
- UI measurements and rendered screenshots cover widths 960 through 3440 DIP, the device/generation panel, routine editor and routine overview. Existing chat, goal, attachment, diff, connector, worker and objective checks passed.
- Image generation used a local PNG response fixture. No paid generation call was made.
- Codex live routine check: automatic approval review rejected `routine_create` under the fixture's `never` approval policy. The tool did not execute. An interactive question handler has been added using the installed app-server schema; shell and file-change approvals remain declined and the sandbox remains read-only. The blocked action was not retried with relaxed permissions. Interactive verification remains pending a user's decision.
- Task classification is heuristic; metadata-based eligibility and actual tool results are checked separately. The router is not a reproduction of Cursor's proprietary implementation or a verified benchmark ranking.

Protocol reference: https://learn.chatgpt.com/docs/app-server (approval questions) and the installed Codex CLI's generated JSON schemas.


Additional approval findings:

- Trevor authorized the interactive fixture check. Its first attempt exposed the actual installed `mcpServer/elicitation/request` method; an unsupported-request response had been interpreted as a user rejection. AgentDeck now handles this method separately from `item/tool/requestUserInput`.
- MCP approvals show the active task, project, tool and full arguments and allow a one-time decision. Unknown forms and credential elicitation are declined. Read-only tool hints are distinguished from mutating routine operations.
- The native approval dialog was inspected through the computer-use API and brought forward. It remained pending an actual user selection. The agent did not click the permission button.
- The final focused routing/protocol checks passed after the approval-protocol changes. The full regression had 336 passing checks; the separate live local-model run had 337. Neither count represents a successful interactive Codex routine save while its approval remains pending.


Final preview checkpoint:

- 341 checks passed in the final full regression, including the legacy schedule-ownership migration guard. The focused routing/protocol run passed 53 checks; the separate live local-model routine run had passed earlier.
- The authorized Codex interactive fixture reached a correctly scoped native approval dialog with the exact routine arguments. The window was inspected and raised. No selection was made before its ten-minute deadline, so the check timed out without a saved Codex fixture routine. Its end-to-end result remains unverified; no permission button was automated.
- Preview 0.5.1 pauses legacy routines with unknown project ownership. The editor now exposes the project explicitly. No schedule is silently assigned to the currently open chat during migration.
