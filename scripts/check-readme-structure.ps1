$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$readme = Get-Content -Raw -Encoding UTF8 -LiteralPath (Join-Path $root 'README.md')
$section = [regex]::Match($readme, '(?ms)^## 仓库结构\s*\r?\n(.*?)(?=^## |\z)')
if (-not $section.Success) { throw 'README is missing its project structure section.' }

$links = @([regex]::Matches($section.Groups[1].Value, '\[[^\]]+\]\(([^()]+)\)') |
    ForEach-Object { $_.Groups[1].Value })
foreach ($link in $links) {
    if ($link -match '^[a-zA-Z][a-zA-Z0-9+.-]*:' -or $link.StartsWith('#')) { continue }
    $path = ($link -split '#', 2)[0]
    if (-not (Test-Path -LiteralPath (Join-Path $root $path))) {
        throw "README links to a missing project path: $link"
    }
}

[xml]$solution = Get-Content -Raw -LiteralPath (Join-Path $root 'backend/AbpAdmin.slnx')
foreach ($folder in $solution.Solution.Folder) {
    $path = 'backend/' + $folder.Name.Trim('/')
    if ($path -cnotin $links) { throw "README is missing the solution folder: $path" }
}
Write-Output "README project structure matches all $($solution.Solution.Folder.Count) solution folders."
