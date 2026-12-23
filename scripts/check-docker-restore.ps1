param([switch]$PassThru)

$ErrorActionPreference = 'Stop'
$backend = (Resolve-Path (Join-Path $PSScriptRoot '..\backend')).Path

$projects = [ordered]@{
  'AbpAdmin.HttpApi.Host' = 'abp-admin-host'
  'AbpAdmin.DbMigrator' = 'abp-admin-migrator'
  'AbpAdmin.Member.Host' = 'abp-admin-member'
}

function Get-Rel([string]$full) { $full.Substring($backend.Length).TrimStart('\', '/').Replace('\', '/') }

function Get-Closure([string]$entryRel) {
  $seen = New-Object 'System.Collections.Generic.HashSet[string]'
  $stack = New-Object System.Collections.Stack
  $stack.Push((Join-Path $backend $entryRel))
  while ($stack.Count -gt 0) {
    $p = [IO.Path]::GetFullPath([string]$stack.Pop())
    if (-not $seen.Add((Get-Rel $p))) { continue }
    if (-not (Test-Path $p)) { throw "referenced csproj not found: $p" }
    [xml]$x = Get-Content -Raw -Encoding UTF8 $p
    foreach ($r in $x.SelectNodes('//ProjectReference')) {
      $inc = $r.GetAttribute('Include').Replace('\', [IO.Path]::DirectorySeparatorChar)
      $stack.Push((Join-Path (Split-Path $p) $inc))
    }
  }
  return $seen
}

$failed = $false
$targets = foreach ($project in $projects.Keys) {
  $dockerfile = "framework-app/$project/Dockerfile"
  $closure = Get-Closure "framework-app/$project/$project.csproj"
  $copied = New-Object 'System.Collections.Generic.HashSet[string]'
  Get-Content -Encoding UTF8 (Join-Path $backend $dockerfile) | ForEach-Object {
    if ($_ -match '^\s*COPY\s+(\S+\.csproj)\s') { [void]$copied.Add($Matches[1]) }
  }
  $missing = $closure | Where-Object { -not $copied.Contains($_) }
  $extra = $copied | Where-Object { -not $closure.Contains($_) }
  if ($missing) { $failed = $true; $missing | ForEach-Object { Write-Host "[FAIL] $dockerfile restore COPY missing: $_" } }
  if ($extra) { $extra | ForEach-Object { Write-Host "[warn] $dockerfile COPY not in closure: $_" } }
  Write-Host "${dockerfile}: closure=$($closure.Count) copied=$($copied.Count)"
  [pscustomobject]@{ Dockerfile = $dockerfile; Image = $projects[$project] }
}
if ($failed) { exit 1 }
Write-Host 'OK: restore COPY lists cover the ProjectReference closure.'
if ($PassThru) { $targets }
