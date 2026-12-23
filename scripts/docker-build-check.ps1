$ErrorActionPreference = 'Stop'
$targets = & (Join-Path $PSScriptRoot 'check-docker-restore.ps1') -PassThru
if ($LASTEXITCODE) { exit $LASTEXITCODE }
Push-Location (Join-Path $PSScriptRoot '..\backend')
try {
  foreach ($target in $targets) {
    docker build -f $target.Dockerfile -t $target.Image .
    if ($LASTEXITCODE) { throw "docker build failed for $($target.Image)" }
  }
} finally { Pop-Location }
Write-Host "OK: built $($targets.Count) backend images."
