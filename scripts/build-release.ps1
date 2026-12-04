<#
.SYNOPSIS
Compiles raccoonwatch in Release and produces a single-file Windows executable.

.DESCRIPTION
Runs `dotnet publish` for src\raccoonwatch\raccoonwatch.csproj. The default output
directory is artifacts\build\<runtime>. This script is also used by update.ps1 for
in-app updates.

.PARAMETER Configuration
Build configuration. Defaults to Release.

.PARAMETER Runtime
Target runtime identifier. Defaults to win-x64.

.PARAMETER SelfContained
Publishes the .NET runtime together with the executable. The default is
framework-dependent.

.PARAMETER Version
Version stamped into the assembly. Defaults to 1.1.0.

.PARAMETER OutputDirectory
Directory that receives the published executable.

.EXAMPLE
./scripts/build-release.ps1

.EXAMPLE
./scripts/build-release.ps1 -SelfContained -Version 1.2.0
#>
param(
    [string]$Configuration = 'Release',
    [string]$Runtime = 'win-x64',
    [switch]$SelfContained,
    [string]$Version = '1.1.0',
    [string]$OutputDirectory = ''
)

$ErrorActionPreference = 'Stop'

$repoRoot = Split-Path -Parent $PSScriptRoot
$project = Join-Path $repoRoot 'src\raccoonwatch\raccoonwatch.csproj'

if (-not (Test-Path $project)) {
    throw "Project not found: $project"
}

if ([string]::IsNullOrWhiteSpace($OutputDirectory)) {
    $OutputDirectory = Join-Path $repoRoot "artifacts\build\$Runtime"
}

New-Item -ItemType Directory -Force -Path $OutputDirectory | Out-Null

$arguments = @(
    'publish', $project,
    '--configuration', $Configuration,
    '--runtime', $Runtime,
    "--self-contained", $SelfContained.IsPresent.ToString().ToLowerInvariant(),
    '-p:PublishSingleFile=true',
    '-p:IncludeNativeLibrariesForSelfExtract=true',
    '-p:DebugType=None',
    '-p:DebugSymbols=false',
    "-p:Version=$Version",
    '--output', $OutputDirectory,
    '--nologo'
)

Write-Host "Building raccoonwatch $Version ($Configuration, $Runtime, SelfContained=$($SelfContained.IsPresent))..."
& dotnet @arguments
if ($LASTEXITCODE -ne 0) {
    throw "dotnet publish failed with exit code $LASTEXITCODE"
}

$executable = Join-Path $OutputDirectory 'raccoonwatch.exe'
if (-not (Test-Path $executable)) {
    throw "Expected executable was not produced: $executable"
}

$item = Get-Item $executable
Write-Host "Built: $($item.FullName) ($([math]::Round($item.Length / 1MB, 2)) MB)"
