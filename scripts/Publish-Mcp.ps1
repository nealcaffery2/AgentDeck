# Publishes the AgentDeck MCP server to artifacts/mcp while Claude Code or Codex sessions still have it open.
# Windows allows renaming a running executable, so locked files are moved aside instead of overwritten.
# Running sessions keep the old copy until they restart; new sessions start the new one.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$out = Join-Path $root 'artifacts\mcp'
if (Test-Path $out) {
    Get-ChildItem $out -Filter *.old | ForEach-Object { try { Remove-Item $_.FullName -ErrorAction Stop } catch { } }
    $stamp = Get-Date -Format yyyyMMddHHmmss
    foreach ($name in 'AgentDeck.Mcp.exe', 'AgentDeck.Mcp.dll', 'AgentDeck.dll') {
        $file = Join-Path $out $name
        if (Test-Path $file) { Rename-Item $file "$name.$stamp.old" }
    }
}
dotnet publish (Join-Path $root 'src\AgentDeck.Mcp') -c Release -r win-x64 --self-contained false -o $out
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE." }
