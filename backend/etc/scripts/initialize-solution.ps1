param([switch]$NewDatabase)

$ErrorActionPreference = "Stop"
$solutionRoot = (Resolve-Path (Join-Path $PSScriptRoot '../..')).Path

Write-Host "Building the solution..."
Set-Location $solutionRoot
dotnet build

if ($LASTEXITCODE -ne 0) {
    [Console]::Error.WriteLine("dotnet build FAILED with exit code $LASTEXITCODE")
    exit -1
}

$jobs = @()

$jobs += Start-Job -Name "InstallLibs" -ScriptBlock {
    $ErrorActionPreference = "Stop"
    Set-Location $using:solutionRoot
    dotnet tool exec Volo.Abp.Studio.Cli@4.0.0 install-libs -wd framework-app/AbpAdmin.HttpApi.Host

    if ($LASTEXITCODE -ne 0) {
        throw "abp install-libs exited with code $LASTEXITCODE"
    }
}

$initializeNewDatabase = $NewDatabase.IsPresent
$jobs += Start-Job -Name "DbMigrator" -ScriptBlock {
    $ErrorActionPreference = "Stop"
    if ($using:initializeNewDatabase) {
        $env:Modules__InitializationMode = "New"
    }
    Set-Location (Join-Path $using:solutionRoot 'framework-app/AbpAdmin.DbMigrator')
    dotnet run

    if ($LASTEXITCODE -ne 0) {
        throw "dotnet run (DbMigrator) exited with code $LASTEXITCODE"
    }
}

Wait-Job $jobs | Out-Null
$jobs | Receive-Job -ErrorAction Continue

$failed = @($jobs | Where-Object { $_.State -eq 'Failed' })
foreach ($job in $failed) {
    [Console]::Error.WriteLine("Job '$($job.Name)' FAILED")
}

Remove-Job $jobs
if ($failed.Count) { exit -1 }
exit 0
