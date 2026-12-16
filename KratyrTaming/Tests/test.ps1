param(
    [string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Valheim',
    [string]$ProfileDir = "$env:APPDATA\com.kesomannen.gale\valheim\profiles\1.0-modded",
    [string]$CoveragePath,
    [switch]$PreviewMigration,
    [switch]$RigReplay,
    [switch]$Standalone,
    [switch]$Stress,
    [string]$ReportPath,
    [string[]]$PolicyCommand
)
$ErrorActionPreference = 'Stop'
& dotnet build (Join-Path $PSScriptRoot 'KratyrTamingChecks.csproj') -c Release --nologo "-p:GameDir=$GameDir" "-p:ProfileDir=$ProfileDir"
if ($LASTEXITCODE) { throw 'Test build failed.' }
# Valheim's ZPackage uses BitConverter.SingleToInt32Bits, which desktop .NET Framework lacks.
[string[]]$mode = if ($RigReplay) { "--rig-replay" } elseif ($Standalone) { "--standalone" } elseif ($CoveragePath) { "--coverage"; $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($CoveragePath) } elseif ($PolicyCommand) { $PolicyCommand } elseif ($Stress) { "--stress" } elseif ($PreviewMigration) { "--preview-profile"; if ($ReportPath) { $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($ReportPath) } } else { "--checks" }
& dotnet exec --runtimeconfig (Join-Path $PSScriptRoot 'Checks.runtimeconfig.json') (Join-Path $PSScriptRoot 'bin\Release\net48\KratyrTamingChecks.exe') $GameDir $ProfileDir @mode
if ($LASTEXITCODE) { throw 'Kratyr Taming checks failed.' }
