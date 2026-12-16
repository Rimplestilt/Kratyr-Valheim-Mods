param(
    [string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Valheim',
    [string]$ProfileDir = "$env:APPDATA\com.kesomannen.gale\valheim\profiles\1.0-modded",
    [switch]$Install
)
$ErrorActionPreference = 'Stop'
& dotnet build (Join-Path $PSScriptRoot 'KratyrTaming.csproj') -c Release --nologo "-p:GameDir=$GameDir" "-p:ProfileDir=$ProfileDir"
if ($LASTEXITCODE) { throw 'Kratyr Taming build failed.' }
if ($Install) {
    $plugins = Join-Path $ProfileDir 'BepInEx\plugins'
    $installed = @(Get-ChildItem -LiteralPath $plugins -Filter 'KratyrTaming.dll' -File -Recurse)
    if ($installed.Count -gt 1) { throw 'Multiple installed copies of KratyrTaming.dll.' }
    $target = Join-Path $plugins 'LiminalModding-Kratyr_Taming\KratyrTaming.dll'
    if ($installed.Count -eq 1) { $target = $installed[0].FullName }
    [IO.Directory]::CreateDirectory([IO.Path]::GetDirectoryName($target)) | Out-Null
    $replacement = Join-Path ([IO.Path]::GetDirectoryName($target)) ([Guid]::NewGuid().ToString('N') + '.tmp')
    try {
        [IO.File]::Copy((Join-Path $PSScriptRoot 'bin\Release\net48\KratyrTaming.dll'), $replacement)
        if ([IO.File]::Exists($target)) {
            [IO.File]::Replace($replacement, $target, [NullString]::Value)
        } else {
            [IO.File]::Move($replacement, $target)
        }
    } finally {
        if ([IO.File]::Exists($replacement)) { [IO.File]::Delete($replacement) }
    }
    Write-Host "Installed $target"
}
