<#
.SYNOPSIS
Rebuilds raccoonwatch in Release, replaces the running executable and restarts it.

.DESCRIPTION
Used by the "Update raccoonwatch…" tray action. The script waits for the old
raccoonwatch process to exit, publishes a fresh single-file executable with
build-release.ps1, copies it over the target path (keeping a .bak copy) and starts
the updated application. Progress is written to
%LOCALAPPDATA%\raccoonwatch\logs\raccoonwatch-update.log.

.PARAMETER ProcessId
Process id of the raccoonwatch instance that launched the update.

.PARAMETER TargetExe
Full path of the raccoonwatch.exe to replace and restart. Defaults to
artifacts\build\<runtime>\raccoonwatch.exe.

.PARAMETER NoRestart
Build and copy without starting the updated executable.

.EXAMPLE
./scripts/update.ps1 -ProcessId 1234 -TargetExe C:\tools\raccoonwatch.exe
#>
param(
    [int]$ProcessId = 0,
    [string]$TargetExe = '',
    [string]$Configuration = 'Release',
    [string]$Runtime = 'win-x64',
    [switch]$SelfContained,
    [string]$Version = '1.1.0',
    [switch]$NoRestart
)

$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$buildScript = Join-Path $PSScriptRoot 'build-release.ps1'
$logDirectory = Join-Path $env:LOCALAPPDATA 'raccoonwatch\logs'
$logPath = Join-Path $logDirectory 'raccoonwatch-update.log'
$stagingDirectory = Join-Path ([System.IO.Path]::GetTempPath()) ("raccoonwatch-update-" + [Guid]::NewGuid().ToString('N'))
$builtExe = Join-Path $stagingDirectory 'raccoonwatch.exe'

function Write-UpdateLog([string]$Message) {
    $line = "[{0:yyyy-MM-dd HH:mm:ss}] {1}" -f (Get-Date), $Message
    Add-Content -Path $logPath -Value $line
    Write-Host $line
}

if (-not (Test-Path $buildScript)) {
    throw "Build script not found: $buildScript"
}

if ([string]::IsNullOrWhiteSpace($TargetExe)) {
    $TargetExe = Join-Path $repoRoot "artifacts\build\$Runtime\raccoonwatch.exe"
}

$targetFullPath = [System.IO.Path]::GetFullPath($TargetExe)
$targetDirectory = Split-Path -Parent $targetFullPath
$restarted = $false

try {
    New-Item -ItemType Directory -Force -Path $logDirectory | Out-Null
    Write-UpdateLog "Update started. Old PID: $ProcessId. Target: $targetFullPath"

    & $buildScript -Configuration $Configuration -Runtime $Runtime -SelfContained:$SelfContained -Version $Version -OutputDirectory $stagingDirectory
    if ($LASTEXITCODE -ne 0) {
        throw "Build failed with exit code $LASTEXITCODE."
    }
    if (-not (Test-Path $builtExe)) {
        throw "Built executable not found: $builtExe"
    }
    Write-UpdateLog 'Build completed.'

    if ($ProcessId -gt 0) {
        Write-UpdateLog "Waiting for raccoonwatch (PID $ProcessId) to exit..."
        $deadline = (Get-Date).AddMinutes(10)
        while (Get-Process -Id $ProcessId -ErrorAction SilentlyContinue) {
            if ((Get-Date) -gt $deadline) {
                throw "Timed out waiting for process $ProcessId to exit."
            }
            Start-Sleep -Milliseconds 250
        }
    }

    if (-not [string]::Equals($builtExe, $targetFullPath, [System.StringComparison]::OrdinalIgnoreCase)) {
        if (Test-Path $targetFullPath) {
            $backupPath = "$targetFullPath.bak"
            Copy-Item -Path $targetFullPath -Destination $backupPath -Force
            Write-UpdateLog "Backed up the previous executable to $backupPath"
        }

        if (-not (Test-Path $targetDirectory)) {
            New-Item -ItemType Directory -Force -Path $targetDirectory | Out-Null
        }

        Copy-Item -Path $builtExe -Destination $targetFullPath -Force
        Write-UpdateLog "Copied the new executable to $targetFullPath"
    }

    if (-not $NoRestart) {
        Start-Process -FilePath $targetFullPath -WorkingDirectory $targetDirectory
        $restarted = $true
        Write-UpdateLog 'Restarted raccoonwatch.'
    }

    Write-UpdateLog 'Update completed successfully.'
}
catch {
    Write-UpdateLog "Update failed: $($_.Exception.Message)"
    if (-not $NoRestart -and -not $restarted -and (Test-Path $targetFullPath)) {
        try {
            Start-Process -FilePath $targetFullPath -WorkingDirectory $targetDirectory
            Write-UpdateLog 'Restarted the previous raccoonwatch executable.'
        }
        catch {
            Write-UpdateLog "Could not restart raccoonwatch: $($_.Exception.Message)"
        }
    }
    exit 1
}
finally {
    if (Test-Path $stagingDirectory) {
        Remove-Item -Path $stagingDirectory -Recurse -Force -ErrorAction SilentlyContinue
    }
}
