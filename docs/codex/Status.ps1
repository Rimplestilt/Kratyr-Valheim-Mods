# Read-only handoff check. Does not run game code, contact services or read credentials.
[CmdletBinding()]
param([string]$ProfileDir = "$env:APPDATA\com.kesomannen.gale\valheim\profiles\1.0-modded")
$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$plugins = Join-Path $ProfileDir 'BepInEx\plugins'
$cecil = Join-Path $ProfileDir 'BepInEx\core\Mono.Cecil.dll'
"Checkout: $root"
git -C $root log -1 --oneline
git -C $root status --short --branch
"Profile: $ProfileDir"
if (Test-Path -LiteralPath $cecil) {
    Add-Type -Path $cecil
} else {
    Write-Warning 'No profile Mono.Cecil.dll. Plugin versions unavailable.'
}

function Get-KratyrPluginVersion([string]$Path) {
    if (!(Test-Path -LiteralPath $Path)) { return 'missing' }
    if (!('Mono.Cecil.AssemblyDefinition' -as [type])) { return 'unknown' }
    $assembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($Path)
    try {
        foreach ($type in $assembly.MainModule.Types) {
            foreach ($attribute in $type.CustomAttributes) {
                if ($attribute.AttributeType.FullName -eq 'BepInEx.BepInPlugin') {
                    return $attribute.ConstructorArguments[2].Value
                }
            }
        }
        return 'unknown'
    } finally {
        $assembly.Dispose()
    }
}

foreach ($project in 'KratyrCompanions','KratyrLegendarySkills','KratyrTweaks','KratyrTaming') {
    $manifest = Get-Content -LiteralPath "$root\$project\thunderstore\manifest.json" -Raw | ConvertFrom-Json
    $build = "$root\$project\bin\Release\net48\$project.dll"
    $installed = @(if (Test-Path -LiteralPath $plugins) {
        Get-ChildItem -LiteralPath $plugins -Recurse -File -Filter "$project.dll"
    })
    $version = 'missing'
    $match = 'unknown'
    if ($installed.Count -gt 1) {
        $version = 'multiple copies'
        $installed.FullName
    } elseif ($installed.Count -eq 1) {
        $version = Get-KratyrPluginVersion $installed[0].FullName
        if (Test-Path -LiteralPath $build) {
            $match = (Get-FileHash -LiteralPath $build).Hash -eq (Get-FileHash -LiteralPath $installed[0].FullName).Hash
        }
    }
    "$project | manifest $($manifest.version_number) | build $(Get-KratyrPluginVersion $build) | installed $version | same DLL bytes: $match"
}
