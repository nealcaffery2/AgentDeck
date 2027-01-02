# Checks what install.ps1 backs up, on a throwaway folder: user data is copied, rebuildable folders are not. Installs nothing.
$ErrorActionPreference = 'Stop'
$source = Get-Content -Raw (Join-Path $PSScriptRoot 'install.ps1')
# Runs the installer's own rules and functions, cut out of install.ps1, so this cannot drift from it.
$from = $source.IndexOf('$skipDirs = '); $to = $source.IndexOf('$programCount = Copy-Backup')
if ($from -lt 0 -or $to -lt $from) { throw 'install.ps1 changed shape; update the markers in this check.' }
. ([scriptblock]::Create($source.Substring($from, $to - $from)))
$work = Join-Path ([IO.Path]::GetTempPath()) ('agentdeck-backup-check-' + [guid]::NewGuid().ToString('N'))
$keep = 'agentdeck.db', 'factory\reel.json', 'agents\a\tools\notes.md', 'agents\a\cache\x.txt', 'hermes-profiles\AB\config.yaml', 'hermes-profiles\AB\memories\m.md',
  'hermes-profiles\AB\sessions\s.json', 'hermes-profiles\AB\cache\scratch\s.txt', 'GodsEye\g\.env', 'webview\EBWebView\Default\Network\Cookies', 'bid-workspaces\b\src\main.cs'
$drop = 'models\m.txt', 'worktrees\w\a.cs', 'hermes-profiles\AB\installs\1\venv\a.py', 'hermes-profiles\AB\tools\python\a.py', 'hermes-profiles\AB\cache\uv\a.py',
  'GodsEye\g\src\a.ts', 'GodsEye\g\dist\a.js', 'GodsEye\g\node_modules\n\a.js', 'bid-workspaces\b\node_modules\n\a.js', 'webview\EBWebView\Default\Cache\Cache_Data\f_1',
  'webview\EBWebView\Default\Code Cache\js\a', 'factory\voice.onnx', 'ollama-inference.lock'
try {
  foreach ($file in $keep + $drop) {
    $path = Join-Path "$work\from" $file
    [void][IO.Directory]::CreateDirectory((Split-Path $path)); [IO.File]::WriteAllText($path, $file)
  }
  $count = Copy-Backup "$work\from" "$work\to" $true
  foreach ($file in $keep) { if (-not (Test-Path -LiteralPath "$work\to\$file")) { throw "Not backed up: $file" } }
  foreach ($file in $drop) { if (Test-Path -LiteralPath "$work\to\$file") { throw "Should be skipped: $file" } }
  if ($count -ne $keep.Count) { throw "Copied $count files, expected $($keep.Count)." }
  # The program folder is copied whole.
  if ((Copy-Backup "$work\from" "$work\all" $false) -ne $keep.Count + $drop.Count) { throw 'The unfiltered copy left files out.' }
  Write-Output 'PASS install backup'
} finally { Remove-Item -LiteralPath $work -Recurse -Force -ErrorAction SilentlyContinue }
