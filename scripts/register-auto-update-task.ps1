$updateScript = Join-Path $PSScriptRoot 'auto-update-stack.ps1'
$action = New-ScheduledTaskAction -Execute 'powershell.exe' `
    -Argument ('-NoProfile -ExecutionPolicy Bypass -File "{0}"' -f $updateScript)
$trigger = New-ScheduledTaskTrigger -Weekly -DaysOfWeek Sunday -At 07:00
$settings = New-ScheduledTaskSettingsSet -StartWhenAvailable -DontStopIfGoingOnBatteries -AllowStartIfOnBatteries
Register-ScheduledTask -TaskName 'AbpAdminStackAutoUpdate' `
    -Action $action -Trigger $trigger -Settings $settings `
    -Description 'AbpAdmin 基础镜像每周自动更新（--pull 重建 web/host/migrator，健康检查失败自动回滚）' -Force | Out-Null
Write-Host 'TASK-REGISTERED'
