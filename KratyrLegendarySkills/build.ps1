param(
	[string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Valheim',
	[string]$ProfileDir = "$env:APPDATA\com.kesomannen.gale\valheim\profiles\1.0-modded",
	[switch]$Install
)
$ErrorActionPreference = 'Stop'
$managed = Join-Path $GameDir 'valheim_Data\Managed'
$gameAssembly = Join-Path $managed 'assembly_valheim.dll'
if (-not (Test-Path $gameAssembly)) {
	$gameAssembly = Join-Path $managed 'Assembly-CSharp.dll'
}
foreach ($required in @($gameAssembly, (Join-Path $managed 'UnityEngine.dll'), (Join-Path $managed 'UnityEngine.CoreModule.dll'), (Join-Path $managed 'Splatform.dll'), (Join-Path $managed 'assembly_utils.dll'), (Join-Path $managed 'assembly_guiutils.dll'), (Join-Path $managed 'UnityEngine.UI.dll'), (Join-Path $managed 'UnityEngine.UIModule.dll'), (Join-Path $managed 'Unity.TextMeshPro.dll'),
	(Join-Path $ProfileDir 'BepInEx\core\BepInEx.dll'), (Join-Path $ProfileDir 'BepInEx\core\0Harmony.dll'))) {
	if (-not (Test-Path $required)) { throw "Missing required compile reference: $required" }
}
if (-not (Get-Command dotnet -ErrorAction SilentlyContinue)) { throw 'Install the .NET SDK (and .NET Framework 4.8 targeting pack) first.' }
Write-Host 'Compiling against:' $gameAssembly
& dotnet build (Join-Path $PSScriptRoot 'KratyrLegendarySkills.csproj') -c Release --nologo `
	"-p:GameDir=$GameDir" "-p:GameAssembly=$gameAssembly" "-p:ProfileDir=$ProfileDir"
if ($LASTEXITCODE -ne 0) { throw 'Compilation failed. Do not install anything.' }
$dll = Join-Path $PSScriptRoot 'bin\Release\net48\KratyrLegendarySkills.dll'
if (-not (Test-Path $dll)) { throw "Build finished without expected output: $dll" }
Write-Host 'Compiled:' $dll
if ($Install) {
	$balrond = Get-ChildItem -Path (Join-Path $ProfileDir 'BepInEx\plugins') -Filter 'BalrondNegativeSkills.dll' -Recurse -ErrorAction SilentlyContinue
	if ($balrond) { throw 'Disable Balrond Negative Skills before installing Legendary Skills.' }
	$oldBridge = Get-ChildItem -Path (Join-Path $ProfileDir 'BepInEx\plugins') -Filter 'KratyrUnifiedSkills.dll' -Recurse -ErrorAction SilentlyContinue
	if ($oldBridge) { throw 'Disable the old Unified Skills plugin before installing Legendary Skills.' }
	$oldExpanded = Get-ChildItem -Path (Join-Path $ProfileDir 'BepInEx\plugins') -Filter 'KratyrExpandedSkills.dll' -Recurse -ErrorAction SilentlyContinue
	if ($oldExpanded) { throw 'Disable Expanded Skills before installing Legendary Skills.' }
	$uncapped = Get-ChildItem -Path (Join-Path $ProfileDir 'BepInEx\plugins') -Filter 'UncappedSkills.dll' -Recurse -ErrorAction SilentlyContinue
	if ($uncapped) { throw 'Remove/disable UncappedSkills from this test profile before installing.' }
	$target = Join-Path $ProfileDir 'BepInEx\plugins\LiminalModding-Kratyr_Legendary_Skills'
	$targetDll = Join-Path $target 'KratyrLegendarySkills.dll'
	$existing = Get-ChildItem -Path (Join-Path $ProfileDir 'BepInEx\plugins') -Filter 'KratyrLegendarySkills.dll' -Recurse -ErrorAction SilentlyContinue
	foreach ($oldDll in $existing) {
		if (-not [string]::Equals($oldDll.FullName, $targetDll, [StringComparison]::OrdinalIgnoreCase)) {
			throw "A KratyrLegendarySkills.dll is already installed at $($oldDll.FullName). Remove that older DLL before -Install, to avoid duplicate plugins."
		}
	}
	New-Item -ItemType Directory -Path $target -Force | Out-Null
	Copy-Item $dll $targetDll -Force
	Write-Host "Installed to profile: $target"
}
