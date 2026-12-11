# ADR 0003: OpenAI-compatible servers on this PC, off by default

Date: 2026-12-11. Status: accepted.

## Context

Tyler and the RX 9070 XT box may run models outside Ollama: LM Studio, AMD's Lemonade Server, or llama.cpp's `llama-server`. All three speak the OpenAI chat API. HANDOFF item 5 asked for this. OpenJarvis registers the same servers with default ports.

## Decision

- New setting `LocalServers` (list of base addresses). Empty or missing means the feature is off; this is the feature flag.
- Settings, Agents and models, Providers, "Local servers" fold: a text box (one address per line) and "Find servers running on this PC", which probes LM Studio `127.0.0.1:1234/v1`, Lemonade `127.0.0.1:13305/v1` and `127.0.0.1:8000/api/v1`, and llama-server `127.0.0.1:8080/v1`, and keeps only the ones that answer with a model list.
- Only loopback http or https addresses without credentials are accepted (`LocalServers.Parse`). Redirects are refused. A model whose address is changed to anything else is refused before a request is sent. This keeps local-only meaningful: a listed server can never become a cloud call.
- Discovered models join the roster as local models named `<profile> · <model id>`, text only, no tools. They share the one-GPU inference slot with Ollama and the GGUF runtime.
- A context overflow from the server is raised as a context limit (classified by `RouteFailure`), so routing moves on instead of retrying the same request. Tools are never dropped silently.

## Consequences

- AMD acceleration is whatever the chosen server provides (Lemonade and LM Studio ship Vulkan and ROCm builds for Windows). AgentDeck does not detect or choose a GPU backend itself. Not verified on the RX 9070 XT yet.
- Hermes, mesh sharing and Ollama model management ignore these models (`LocalModel.ViaOllama` is false).
- Tested against a fake loopback server only; a real LM Studio or Lemonade session is still to be checked.
