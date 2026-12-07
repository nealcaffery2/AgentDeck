# Usage: python tests/mcp_smoke.py <path to AgentDeck.Mcp.exe> <absolute repo root>
# Checks a real delegate_local call, a denied outside-project file, and model listing over stdio.
import json, os, subprocess, sys
exe, root = sys.argv[1], sys.argv[2]
msgs = [
    {"jsonrpc": "2.0", "id": 1, "method": "initialize", "params": {"protocolVersion": "2025-06-18", "capabilities": {}, "clientInfo": {"name": "t", "version": "1"}}},
    {"jsonrpc": "2.0", "method": "notifications/initialized"},
    {"jsonrpc": "2.0", "id": 3, "method": "tools/call", "params": {"name": "delegate_local", "arguments": {
        "task": "In one sentence, what does this file say AgentDeck is?", "project_root": root, "files": [root + "\\README.md"]}}},
    {"jsonrpc": "2.0", "id": 4, "method": "tools/call", "params": {"name": "delegate_local", "arguments": {
        "task": "x", "project_root": root, "files": [os.path.expanduser("~/.codex/config.toml")]}}},
    {"jsonrpc": "2.0", "id": 5, "method": "tools/call", "params": {"name": "list_local_models", "arguments": {}}},
    [],
    {"jsonrpc": "2.0", "id": 6, "method": 42},
    {"jsonrpc": "2.0", "id": 7, "method": "ping"},
]
p = subprocess.run([exe], input="".join(json.dumps(m) + "\n" for m in msgs), capture_output=True, text=True, encoding="utf-8", timeout=300)
p.check_returncode()
responses = [json.loads(line) for line in p.stdout.splitlines()]
by_id = {r["id"]: r for r in responses if r["id"] is not None}
assert by_id[1]["result"]["serverInfo"]["name"] == "agentdeck"
assert not by_id[3]["result"]["isError"]
assert by_id[4]["result"]["isError"]
assert "inside the selected project" in by_id[4]["result"]["content"][0]["text"]
assert not by_id[5]["result"]["isError"]
assert [r["error"]["code"] for r in responses if r["id"] is None] == [-32600, -32600]
assert by_id[7]["result"] == {}
for r in responses:
    if r["id"] in (3, 4, 5):
        c = r["result"]
        print(r["id"], "error" if c["isError"] else "ok", c["content"][0]["text"][:300].replace("\n", " | "))
print("stderr:", p.stderr[:300])
