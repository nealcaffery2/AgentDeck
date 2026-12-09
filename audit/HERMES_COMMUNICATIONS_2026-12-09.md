# Hermes and communication integration, 2026-12-09

Release 0.7.0 starts from Tyler's `unions` head 09b3445, a descendant of 0.6.0 main 152f14f. His browser tabs (aa05f47, 14:32 CT), folder sync (3ec8e80, 14:33 CT), mesh handoff (72f715a, 14:36 CT) and merge preserving earlier mesh history (09b3445, 14:36 CT) remain intact. No history was rewritten or force-pushed.

## Verification

- Final combined run: 401 passing checks, including three live Hermes checks. The earlier standard run had 396 checks; subsequent native-account and adapter guards are included in the final combined run.
- Actual upstream Hermes revision 06a58459d61dd6a7a7cec80d6e50ae74434ff402 was installed into an isolated managed Python 3.14 environment with locked dependencies and the MCP extra. The library imported successfully.
- Live Hermes with installed Ollama model `huihuiqwenvl:latest` executed the authenticated AgentDeck routine-list tool and returned the saved fixture routine. A separate no-tools invocation translated an ordinary text request. Profiles and environment changes remained isolated from the owner's default Hermes state.
- A strict schema check caught upstream progressive-discovery wrapper tools. Disabling progressive disclosure for AgentDeck's bounded task surface exposes only the actual allowed MCP schemas; the check remains enforced.
- The model's saved 16K serving window was below upstream Hermes' 64K requirement. AgentDeck now verifies architectural capacity and requests 64K per task through Hermes' Ollama options. The original model's parameters are preserved. The requirement and extra memory cost appear in settings.
- Communication REST fixtures verified authentication, owned identity discovery, exact email/SMS/call payloads, selected sender/voice agent, recording disabled for calls, disabled-account denial and credential-redacted errors. These fixtures made no real external sends or calls.
- Native UI layouts and captures covered 960, 1440 and 3440 DIP. Existing charcoal/mint styling was retained. The email/phone and Hermes settings screens were inspected. The UI detector reported no findings.
- The smoke WPF App previously entered production startup when its dispatcher pumped. With the real desktop app already open, the single-instance guard closed the test windows and their named pipes. The harness now explicitly suppresses desktop startup, preserving the real app and database. This reproduced with the old 0.6.0 build too; it was not evidence of a Tyler-specific regression.
- Tool hosts now have per-window pipe identities captured in task sessions, and owned connections stop with the window. Current-user-only pipe access and expiring task tokens remain enforced.
- The self-contained 0.7.0 package includes the Hermes bridge and pinned installer. Its actual stdio process exposed 18 MCP tools with communication actions marked mutating. Focused communication checks passed after final response-key redaction; the final suite additionally checks that personal Chrome and hosted connectors retain compatible adapters.

The owner chose to connect AgentMail and AgentPhone in AgentDeck. No corresponding credentials or test number were available during this run. Live account verification, email/SMS receipt and actual phone-call delivery remain pending that owner setup. The UI provides connection checks, selected identity assignment, approved send tests and message/call history. Submitted/queued responses are not marked delivered.

See [setup and limits](../docs/HERMES_AND_COMMUNICATIONS.md). Managed installation requires Git and uv; runtime update support is pinned rather than silently replacing local edits. Inbound processing uses polling/routines while the app is open, not a new public webhook listener. Voice calls use an already attached provider voice agent.
