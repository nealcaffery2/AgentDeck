# Hermes, agent email and phone

Preview 0.7.0 combines the 0.6.0 base with Tyler's `unions` branch (09b3445): browser tabs, folder sync, shared mesh jobs and reviewed worktree handoff. His original commits and mesh history remain ancestors of this release.

## Hermes

Open **Connectors → Hermes runtime**. Install the managed runtime, choose an installed local model or an OpenAI-compatible endpoint, enable Hermes, then save. **Run read-only model and tool check** verifies a real model response and an authenticated `routine_list` call; that test exposes no mutation tools. An import check alone is labeled as such.

The managed installer requires Git and uv. It downloads upstream NousResearch/hermes-agent at pinned revision `06a58459d61dd6a7a7cec80d6e50ae74434ff402`, then installs its locked Python 3.14 environment with the MCP extra. It preserves existing installs with different revisions or local edits by refusing to overwrite them. The source and interpreter can also be selected manually.

AgentDeck hosts upstream Hermes' `AIAgent` Python runtime directly in one child process per task. It no longer starts or takes over a shared gateway on port 8642. Each saved agent has a separate Hermes home; standalone chats get separate homes. A profile lease prevents simultaneous writers. Cancellation terminates the owned process tree, and credentials reach the model client through stdin rather than command arguments or profile files. The owner's default Hermes home and gateway are preserved.

Hermes receives only the current task's AgentDeck MCP bridge. Tool discovery is checked against the actual exposed schemas. Progressive tool-search wrappers are disabled for this small fixed surface. Browser, file, terminal, routine, GitHub and communication actions consequently use AgentDeck's tools, permission checks and visible panels. Profile, account and tool grants expire with the task.

Choose **Hermes** as a saved agent's thinker for explicit Hermes execution. Auto agents can use Hermes when the smart router selects an eligible local model with at least 64K advertised context. Provider pauses, strict routing modes and tool permissions remain binding. Image tasks, personal Chrome requests and hosted connectors such as personal Gmail retain a compatible existing adapter. Code editing continues through the established worktree flow; Hermes is not an unrestricted hidden shell.

This pinned Hermes version requires 64K context. For local Ollama, architectural capacity is checked first. AgentDeck prepares a reserved `agentdeck-hermes-…:64k` alias from the existing weights with a saved 64K window, then verifies the actual served context through `/api/ps`. These internal aliases are excluded from ordinary model discovery. The original model's parameters are preserved; no weight download is needed. More RAM/VRAM is needed than for an ordinary short chat. The app does not promise that a memory-fit estimate proves a particular model's reasoning or tool quality.

## Email and phone

Open **Connectors → Email and phone setup**. Paste an AgentMail or AgentPhone API key and click **Connect / verify**. Keys are encrypted for the current Windows account. A successful verification loads owned inboxes or numbers; it does not invent an identity or mark a failed request connected.

Select the identity and choose **Default for agents** or a particular saved agent, then **Save identity**. Selecting an agent also enables that service for the agent. Changing an account during a task invalidates that task's snapshot. Existing saved API keys migrate to the native account store without being printed. CLI-specific OAuth tokens cannot be silently reused as API keys.

AgentMail supports creating an inbox, listing/reading messages and sending plain-text email. AgentPhone supports reading messages/call history, sending text messages and initiating calls through an attached provider voice agent. Sending uses the selected inbox/number, never an arbitrary sender supplied by the model. Phone-number purchases, channel registration and voice-agent provisioning remain in the provider console. Inbound message history can be read in chat or routines while AgentDeck is open; this release does not add a public always-on webhook server or a native voice conversation client.

Email, SMS and calls always show the exact sender, recipient and content for one-time review, including in Full mode. Calls disable recording in the outgoing request. Account/message content is treated as untrusted data. Exact repeated outbound attempts in one task are not retried after a timeout or uncertain outcome. Submitted or queued results are not labeled delivered.

For live tests, enter an address or phone you control and use **Send approved email/SMS test**. Inspect **Read recent messages**, **Read recent calls**, and the provider console to confirm actual delivery or call state. SMS activation/registration and provider billing requirements still apply. No real accounts, messages, calls or numbers were created by the automated fixture tests.

## Verification

The full suite exercises Tyler's merged features and existing routing, GitHub, worktree and connector behavior. A live installed local model and the real upstream Hermes runtime have executed AgentDeck's authenticated routine tool and ordinary text chat from isolated profiles. REST fixtures verify AgentMail/AgentPhone authentication, identity selection, exact send/call payloads, credential redaction and disabled-account denial. Native layouts are checked at 960, 1440 and 3440 DIP.

The owner chose to enter email/phone credentials in AgentDeck. Live AgentMail/AgentPhone account validation and delivery are therefore pending that setup; fixture results are not live delivery evidence.

Primary references: [Hermes installation](https://hermesagent.com/docs/getting-started/installation), [Hermes MCP](https://hermesagent.com/docs/user-guide/features/mcp), [AgentMail onboarding](https://docs.agentmail.to/agent-onboarding), [AgentMail sending API](https://docs.agentmail.to/api-reference/inboxes/messages/send), [AgentPhone numbers](https://docs.agentphone.ai/api-reference/numbers/list-numbers-v-1-numbers-get), [AgentPhone SMS](https://docs.agentphone.ai/api-reference/messages/send-message-v-1-messages-post), [AgentPhone calls](https://docs.agentphone.ai/api-reference/calls/create-outbound-call-v-1-calls-post).
