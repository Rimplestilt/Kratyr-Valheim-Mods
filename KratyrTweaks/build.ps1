param(
	[string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Valheim',
	[string]$ProfileDir = (Join-Path $env:APPDATA 'com.kesomannen.gale\valheim\profiles\1.0-modded'),
	[switch]$Install
)
$ErrorActionPreference = 'Stop'
$project = Join-Path $PSScriptRoot 'KratyrTweaks.csproj'
$managed = Join-Path $GameDir 'valheim_Data\Managed'
$core = Join-Path $ProfileDir 'BepInEx\core'
foreach ($reference in @(
	(Join-Path $core 'BepInEx.dll'),
	(Join-Path $core '0Harmony.dll'),
	(Join-Path $managed 'assembly_valheim.dll'),
	(Join-Path $managed 'assembly_utils.dll'),
	(Join-Path $managed 'Splatform.dll'),
	(Join-Path $managed 'UnityEngine.dll'),
	(Join-Path $managed 'UnityEngine.CoreModule.dll'),
	(Join-Path $managed 'UnityEngine.AnimationModule.dll'),
	(Join-Path $managed 'UnityEngine.AssetBundleModule.dll'),
	(Join-Path $managed 'UnityEngine.UI.dll'),
	(Join-Path $managed 'Unity.TextMeshPro.dll')
)) {
	if (-not (Test-Path -LiteralPath $reference -PathType Leaf)) {
		throw "Missing reference: $reference. Check -GameDir and -ProfileDir."
	}
}
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) {
	throw 'The .NET SDK is required. Install it, then reopen PowerShell.'
}
& dotnet build $project -c Release "-p:GameDir=$GameDir" "-p:ProfileDir=$ProfileDir"
if ($LASTEXITCODE -ne 0) {
	throw "dotnet build failed (exit $LASTEXITCODE)."
}
$dll = Join-Path $PSScriptRoot 'bin\Release\net48\KratyrTweaks.dll'
if (-not (Test-Path -LiteralPath $dll -PathType Leaf)) {
	throw "Expected build output missing: $dll"
}
Write-Host "Built: $dll"
if ($Install) {
	$plugins = Join-Path $ProfileDir 'BepInEx\plugins'
	$existing = @(Get-ChildItem -LiteralPath $plugins -Filter 'KratyrTweaks.dll' -Recurse -File)
	if ($existing.Count -gt 1) { throw "Duplicate KratyrTweaks.dll files: $($existing.FullName -join ', ')" }
	if ($existing.Count -eq 1) {
		$targetDll = $existing[0].FullName
	} else {
		$destination = Join-Path $plugins 'KratyrTweaks'
		New-Item -ItemType Directory -Path $destination -Force | Out-Null
		$targetDll = Join-Path $destination 'KratyrTweaks.dll'
	}
	Copy-Item -LiteralPath $dll -Destination $targetDll -Force
	Write-Host "Installed to: $targetDll"
}
