$ErrorActionPreference = 'Stop'
$repo = Split-Path -Path $PSScriptRoot -Parent
Set-Location $repo

$logDir = Join-Path $repo 'logs'
New-Item -ItemType Directory -Force -Path $logDir | Out-Null
$log = Join-Path $logDir 'auto-update.log'

function Log([string]$msg) {
    $line = "[{0}] {1}" -f (Get-Date -Format 'yyyy-MM-dd HH:mm:ss'), $msg
    Write-Host $line
    Add-Content -Path $log -Value $line -Encoding UTF8
}

function Run-Docker([string[]]$dockerArgs, [switch]$Quiet) {
    $prev = $ErrorActionPreference
    $ErrorActionPreference = 'Continue'
    try {
        if ($Quiet) { $null = docker @dockerArgs 2>&1 }
        else { docker @dockerArgs 2>&1 | ForEach-Object { Log ("  " + $_) } }
        return $LASTEXITCODE
    }
    finally { $ErrorActionPreference = $prev }
}

$baseRefs = @(
    'mcr.microsoft.com/dotnet/sdk:11.0',
    'mcr.microsoft.com/dotnet/aspnet:11.0',
    'node:22-alpine',
    'node:22-bookworm-slim',
    'nginx:1.29-alpine'
)
$services = @('web', 'host', 'migrator')
$images = @{ web = 'abp-admin-web'; host = 'abp-admin-host'; migrator = 'abp-admin-migrator' }
$statePath = Join-Path $logDir 'base-digests.json'

Log "================ 自动更新开始 ================"

try {
    foreach ($s in $services) {
        docker tag "$($images[$s]):latest" "$($images[$s]):prev" 2>$null
        if ($LASTEXITCODE -ne 0) { Log "（$s 无现存镜像，跳过 :prev 标记）" }
    }

    $snapshot = @{}
    $pullFailedRefs = @()
    foreach ($ref in $baseRefs) {
        $rc = 1
        foreach ($attempt in 1..3) {
            $rc = Run-Docker @('pull', $ref) -Quiet
            if ($rc -eq 0) { break }
            if ($attempt -lt 3) { Start-Sleep -Seconds (10 * $attempt) }
        }
        if ($rc -ne 0) {
            $localId = docker images -q $ref
            if (-not $localId) { throw "docker pull $ref 失败且本地无此镜像，无法继续（下周自动重试）" }
            $pullFailedRefs += $ref
            Log "（$ref 远端拉取失败，按本地现有版本判定，下周重试远端）"
        }
    }
    foreach ($ref in $baseRefs) {
        $digest = docker images --digests --format '{{.Digest}}' $ref
        if (-not $digest -or $digest -eq '<none>') { throw "取不到 $ref 的 RepoDigest，快照对比不可靠，保留现栈不动" }
        $snapshot[$ref] = $digest
    }
    $previous = @{}
    if (Test-Path $statePath) {
        (Get-Content $statePath -Raw | ConvertFrom-Json).PSObject.Properties |
            ForEach-Object { $previous[$_.Name] = $_.Value }
    }
    $newRefs = @($baseRefs | Where-Object { -not $previous.ContainsKey($_) })
    $changedRefs = @($baseRefs | Where-Object { $previous.ContainsKey($_) -and $previous[$_] -ne $snapshot[$_] })
    $baseChanged = ($previous.Count -eq 0) -or ($changedRefs.Count -gt 0) -or ($newRefs.Count -gt 0)
    if ($pullFailedRefs) {
        Log "（本周未能确认远端版本的底座：$($pullFailedRefs -join ', ')——它们真有新版时会在下周拉取成功后被检出）"
    }

    if ($baseChanged) {
        if ($previous.Count -eq 0) {
            Log '底座快照缺失（首次运行），按有更新处理。'
        } elseif ($newRefs.Count -gt 0) {
            Log "监控清单新增底座：$($newRefs -join ', ')——按有更新处理以重建基线快照。"
        } else {
            Log "底座有新版本：$($changedRefs -join ', ')"
        }

        Log '==> compose build web host migrator'
        $rc = Run-Docker (@('compose', 'build') + $services)
        if ($rc -ne 0) { throw "compose build 失败（exit $rc）" }

        if (Get-Command trivy -ErrorAction SilentlyContinue) {
            foreach ($s in @('web', 'host')) {
                Log "==> trivy 扫描 $($images[$s]):latest"
                trivy image --severity CRITICAL,HIGH --exit-code 1 --quiet "$($images[$s]):latest"
                if ($LASTEXITCODE -ne 0) { throw "trivy 发现 $($images[$s]):latest 有 CRITICAL/HIGH 漏洞，保留旧栈不动" }
            }
        } elseif ($env:SKIP_TRIVY_GATE -eq '1') {
            Log "⚠ SKIP_TRIVY_GATE=1：本次跳过镜像漏洞门禁（trivy 未安装），带风险继续发布"
        } else {
            throw ("trivy 未安装，镜像漏洞门禁无法执行——按 NV-13 fail-closed 阻断发布。" +
                "安装 trivy（winget install Aquasecurity.Trivy）后自动恢复；" +
                "确要跳过请设 SKIP_TRIVY_GATE=1（风险自担）。")
        }
    } else {
        Log '基础镜像无新版本，跳过构建与 up -d，栈未动。'
        Log '================ 自动更新结束（无变化） ================'
        exit 0
    }

    Log '==> compose up -d'
    $rc = Run-Docker @('compose', 'up', '-d')
    if ($rc -ne 0) { throw "compose up 失败（exit $rc）" }

    if ($changedRefs) { Log "镜像更新完成，涉及底座：$($changedRefs -join ', ')" }
    else { Log '底座快照已建立（首次运行基线），栈已按当前底座重建。' }

    $health = ''
    $deadline = (Get-Date).AddMinutes(5)
    do {
        Start-Sleep -Seconds 15
        $health = docker inspect --format '{{.State.Health.Status}}' abp-admin-host-1 2>$null
        Log "host 健康：$health"
    } while ($health -ne 'healthy' -and (Get-Date) -lt $deadline)

    if ($health -ne 'healthy') { throw 'host 5 分钟内未达 healthy，执行回滚' }

    $snapshot | ConvertTo-Json | Set-Content -Path $statePath -Encoding UTF8

    Log '部署成功：'
    docker exec abp-admin-host-1 dotnet --list-runtimes 2>$null | ForEach-Object { Log "  $_" }
    Log '================ 自动更新结束（成功） ================'
    exit 0
}
catch {
    Log "!! 自动更新失败：$_"
    Log '==> 尝试回滚到 :prev 镜像'
    try {
        foreach ($s in $services) {
            docker tag "$($images[$s]):prev" "$($images[$s]):latest" 2>$null
            if ($LASTEXITCODE -ne 0) { Log "（$s 无 :prev 可回滚，跳过）" }
        }
        $rc = Run-Docker @('compose', 'up', '-d')
        if ($rc -ne 0) { throw "compose up 失败（exit $rc）" }
        Log '回滚完成（若 host 起不来，看 docker compose logs host）'
    }
    catch {
        Log "!! 回滚也失败：$_ —— 需要人工介入"
    }
    Log '================ 自动更新结束（失败） ================'
    exit 1
}
