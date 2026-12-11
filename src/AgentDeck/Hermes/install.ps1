param([Parameter(Mandatory=$true)][string]$Destination)
$ErrorActionPreference='Stop'
$revision='06a58459d61dd6a7a7cec80d6e50ae74434ff402'
$source=Join-Path ([IO.Path]::GetFullPath($Destination)) 'source'
$venv=Join-Path ([IO.Path]::GetFullPath($Destination)) 'python'
if (!(Get-Command git -ErrorAction SilentlyContinue) -or !(Get-Command uv -ErrorAction SilentlyContinue)) { throw 'Install Git and uv first, then retry. See git-scm.com and docs.astral.sh/uv.' }
if (!(Test-Path -LiteralPath $source)) {
    git init $source
    if ($LASTEXITCODE) { throw 'Hermes source download failed.' }
    git -C $source remote add origin https://github.com/NousResearch/hermes-agent.git
    git -C $source fetch --depth 1 origin $revision
    if ($LASTEXITCODE) { throw 'Pinned Hermes source download failed.' }
    git -C $source checkout --detach $revision
    if ($LASTEXITCODE) { throw 'Pinned Hermes revision was not available.' }
} elseif ((git -C $source rev-parse HEAD) -ne $revision -or (git -C $source status --porcelain)) { throw 'Existing runtime has a different revision or local edits. Choose a new installation folder.' }
$env:UV_PROJECT_ENVIRONMENT=$venv
Push-Location $source
try {
    uv sync --frozen --no-dev --python 3.14 --extra mcp
    if ($LASTEXITCODE) { throw 'Hermes dependency installation failed. Existing profiles were preserved.' }
} finally { Pop-Location }
Write-Output 'Hermes runtime installed. Select a model and check the runtime.'
