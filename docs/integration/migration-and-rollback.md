# Migration and rollback

## What migrates

Nothing has to. The integration adds state and never rewrites existing state.

- Existing settings, chats, agents, routines, track record (`route-outcome` journal) and preferences are read as before.
- `route-policy` is missing on first start, so the default policy (prior 2, 30 days) applies, which is exactly the old behavior. The gate may promote a new policy later, once at least 20 held-out results exist.
- `Settings.LocalServers` is missing from settings saved by older builds and reads as off.
- There is one scheduler. No sidecar, no second service, no new port.

## How to enable

| Feature | How |
|---|---|
| Local OpenAI-compatible servers | Settings, Agents and models, Providers, Local servers: click "Find servers running on this PC" or type one address per line (for example `http://127.0.0.1:1234/v1` for LM Studio), then Save. Models show as `LM Studio · <model>` |
| Learned routing policy | Automatic at start. `/routing policy` shows it and the last gate decision |
| Saved preferences | Type "Remember Codex is better at SQL" or "From now on use Claude for docs". `/routing prefs` lists them |
| Local-only | `/routing local` or "Use only local models"; `/routing auto` turns it off |
| MCP delegation | Already on for agents AgentDeck starts; tools `delegate_task` and `list_agents` |

An example of the new Settings fields, without secrets, is in [example-settings.json](example-settings.json).

## How to roll back

| What | Rollback |
|---|---|
| A promoted routing policy | `/routing policy rollback` (swaps active and previous) |
| Local servers | Clear the Local servers box and Save. The models leave the roster at the next refresh |
| A saved preference | `/routing forget <words>` |
| The whole build | Install the earlier release from https://github.com/nealcaffery2/AgentDeck/releases. Old builds ignore the new keys and the `LocalServers` field, so no data cleanup is needed |
| Code | `git revert -m 1 <merge commit>` on main (never reset or force push) |

## Checked

- Smoke suite: a fresh store with no `route-policy` keeps the default policy; a saved policy and its previous copy survive reopening the store; too few results never change the policy.
- Settings saved without `LocalServers` load with the feature off (`LocalServerChecks`, "off by default").
