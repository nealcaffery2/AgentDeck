# Publishes AgentDeck as one exe, installs it for this user, and adds Start menu and desktop shortcuts.
# Data stays in %LOCALAPPDATA%\AgentDeck. Run again to update.
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$target = Join-Path $env:LOCALAPPDATA 'Programs\AgentDeck'
dotnet publish (Join-Path $root 'src\AgentDeck') -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o (Join-Path $root 'publish')
if ($LASTEXITCODE -ne 0) { throw 'Build failed; the installed AgentDeck was not changed.' }
Get-Process AgentDeck -ErrorAction SilentlyContinue | ForEach-Object { $_.Kill(); $_.WaitForExit(10000) }
New-Item -ItemType Directory -Force $target | Out-Null
Copy-Item (Join-Path $root 'publish\AgentDeck.exe') $target -Force
# The terminal page and the Hermes bridge are loose files the app loads from beside the exe.
Copy-Item (Join-Path $root 'publish\Terminal'), (Join-Path $root 'publish\Hermes') $target -Recurse -Force
# Whisper.net looks for its native DLLs beside the exe, not inside the single-file bundle.
$whisper = Join-Path $env:USERPROFILE '.nuget/packages/whisper.net.runtime/1.9.1/build/win-x64'
New-Item -ItemType Directory -Force (Join-Path $target 'runtimes\win-x64') | Out-Null
Copy-Item (Join-Path $whisper '*.dll') (Join-Path $target 'runtimes\win-x64') -Force
$exe = Join-Path $target 'AgentDeck.exe'
$shell = New-Object -ComObject WScript.Shell
foreach ($folder in @([Environment]::GetFolderPath('Programs'), [Environment]::GetFolderPath('Desktop'))) {
  $link = $shell.CreateShortcut((Join-Path $folder 'AgentDeck.lnk'))
  $link.TargetPath = $exe
  $link.WorkingDirectory = $target
  $link.IconLocation = "$exe,0"
  $link.Description = 'AgentDeck: Claude, Codex and local models in one workspace'
  $link.Save()
}
Write-Output "Installed $exe"
