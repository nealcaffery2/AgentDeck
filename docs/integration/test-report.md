# Test report

Machine used: Windows 11 Home 10.0.26300, AMD Ryzen 7 7445HS, 15.2 GB RAM, NVIDIA RTX 4050 Laptop GPU and AMD Radeon 740M, .NET SDK 8.0.428, Ollama 0.40.21 running. This is the work laptop, **not** the target RX 9070 XT desktop. No LM Studio, Lemonade or llama-server was running (ports 1234, 13305, 8000 and 8080 closed).

The installed AgentDeck held port 47821, so every run used `AGENTDECK_REMOTE_PORT=47891`.

## Results

| Run | Tree | Result |
|---|---|---|
| Full smoke, baseline | origin/main `e329a4e` | exit 0, 609 PASS, 0 FAIL |
| `--intent` | after `a651ca8`, `1214b0f` | exit 0 |
| `--routing` | after `16a4845` (gate) | exit 0, LearningGate checks pass |
| `--routing` | after `16063c1` (local servers) | exit 0, 11 LocalServerChecks pass |
| `--intent` | after `a03db21` (local-only paths) | exit 0, 7 new checks pass |
| Full smoke | after `a03db21` | exit 0, 666 PASS, 0 FAIL |
| Build | merged with main `5828b6c` | 0 warnings, 0 errors |
| Full smoke | merged with main `5828b6c` | exit 0, 670 PASS, 0 FAIL, 58 s |

Commands:

```powershell
$env:AGENTDECK_REMOTE_PORT='47891'
dotnet build tests/AgentDeck.Smoke
dotnet run --project tests/AgentDeck.Smoke --no-build
dotnet run --project tests/AgentDeck.Smoke --no-build -- --routing
dotnet run --project tests/AgentDeck.Smoke --no-build -- --intent
```

## Acceptance tests A01 to A20

| ID | Status | Evidence |
|---|---|---|
| A01 | Pass | Full suite above |
| A02 | Partial | "Simple request routes locally"; text answers end unverified |
| A03 | Partial, mock only | Overlap shown with mock workers; no live two-provider timing |
| A04 | Pass | "Dependency handoffs reached downstream worker", "Failure blocks dependents only" |
| A05 | Pass | "A model named in the message that cannot do the task is reported, not swapped silently", "/delegate to an unknown agent is reported, not swapped for another" |
| A06 | Pass | "Browser work excludes a cheaper text-only model" |
| A07 | Partial | Orchestrate retries only the failed branch; worktree plans still stop all remaining tasks |
| A08 | Pass (unit and source checks) | Seven local-only checks; no live run with every cloud provider signed in |
| A09 | Pass | Real MCP server stdio checks for loops and depth |
| A10 | Not met | No parallel worktree edit scheduler (remaining-work.md) |
| A11 | Partial | Resume exists; outbound attempts not persisted |
| A12 | Partial | Quota fallback; no token reservation |
| A13 | Pass | LearningGate: promotion on shifting data (held-out error 0.267 to 0.225), rejection of a jumpy candidate (0.139 vs active 0.090), persistence and rollback |
| A14 | Pass | "A saved preference survives closing and reopening the store (restart)" |
| A15 | Partial | Loopback pairing and revocation checks; no real second PC in this run |
| A16 | Partial | Parser and caller checks; no live injected browser content |
| A17 | Pass | Additive state, default policy equals old behavior, rollback documented |
| A18 | Partial | Route trace and inspector; no Queued or Verifying task states |
| A19 | Pass | THIRD_PARTY_NOTICES.md |
| A20 | Pass | requirements-traceability.md |

## Not run, and why

- Real LM Studio, Lemonade or llama-server: none installed on this laptop. Covered only by a fake loopback server. Not proof of compatibility with any specific server build.
- RX 9070 XT, Vulkan or ROCm acceleration: hardware not present here.
- Live Codex, Claude, Gemini or Grok runs: not started, to avoid spending provider usage. Their routing is covered by unit and source checks only.
- OpenJarvis suites: run by the audit (see openjarvis-comparison.md); 55 failures there are Windows or missing-extension issues in OpenJarvis, not AgentDeck.
