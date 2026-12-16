param(
	[string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Valheim',
	[string]$ProfileDir = "$env:APPDATA\com.kesomannen.gale\valheim\profiles\1.0-modded",
	[switch]$Install
)
$ErrorActionPreference = 'Stop'
$managed = Join-Path $GameDir 'valheim_Data\Managed'
$gameAssembly = Join-Path $managed 'assembly_valheim.dll'
$required = @('assembly_valheim','assembly_utils','assembly_guiutils','Splatform','UnityEngine','UnityEngine.CoreModule','UnityEngine.AssetBundleModule','UnityEngine.PhysicsModule','UnityEngine.UIModule','UnityEngine.UI','Unity.TextMeshPro','UnityEngine.IMGUIModule','UnityEngine.InputLegacyModule','UnityEngine.TextRenderingModule')
foreach ($name in $required) {
	$p = Join-Path $managed "$name.dll"
	if (!(Test-Path $p)) { throw "Missing reference: $p" }
}
foreach ($name in @('BepInEx','0Harmony')) {
	$p = Join-Path $ProfileDir "BepInEx\core\$name.dll"
	if (!(Test-Path $p)) { throw "Missing reference: $p" }
}
if (!(Get-Command dotnet -ErrorAction SilentlyContinue)) { throw 'Install the .NET SDK and .NET Framework 4.8 targeting pack.' }
$jotunn = Get-ChildItem -LiteralPath (Join-Path $ProfileDir 'BepInEx\plugins') -File -Recurse -Filter 'Jotunn.dll' | Select-Object -First 1
if (!$jotunn) { throw 'Missing build reference: Jotunn.dll in the profile plugins directory.' }
$yaml = Get-ChildItem -LiteralPath (Join-Path $ProfileDir 'BepInEx\plugins') -File -Recurse -Filter 'YamlDotNet.dll' | Select-Object -First 1
if (!$yaml) { throw 'Missing build reference: YamlDotNet.dll in the profile plugins directory.' }
& dotnet build (Join-Path $PSScriptRoot 'KratyrCompanions.csproj') -c Release --nologo "-p:GameDir=$GameDir" "-p:GameAssembly=$gameAssembly" "-p:ProfileDir=$ProfileDir" "-p:JotunnAssembly=$($jotunn.FullName)" "-p:YamlDotNetAssembly=$($yaml.FullName)"
if ($LASTEXITCODE -ne 0) { throw 'Build failed. No files installed.' }
$dll = Join-Path $PSScriptRoot 'bin\Release\net48\KratyrCompanions.dll'
if (!(Test-Path $dll)) { throw 'Missing build output.' }
Write-Host "Compiled: $dll"
if ($Install) {
	$plugins = Join-Path $ProfileDir 'BepInEx\plugins'
	foreach ($name in @('ImprovedTames.dll','CarturFollowCommand.dll')) {
		if (Get-ChildItem $plugins -Filter $name -Recurse -ErrorAction SilentlyContinue) { throw "Disable/remove $name from the copied test profile before installing." }
	}
	$existing = @(Get-ChildItem $plugins -Filter 'KratyrCompanions.dll' -Recurse -File -ErrorAction SilentlyContinue)
	if ($existing.Count -gt 1) { throw "Duplicate DLLs: $($existing.FullName -join ', ')" }
	if ($existing.Count -eq 1) {
		$targetDll = $existing[0].FullName
	} else {
		$target = Join-Path $plugins 'KratyrCompanions'
		New-Item -ItemType Directory -Path $target -Force | Out-Null
		$targetDll = Join-Path $target 'KratyrCompanions.dll'
	}
	# Gale can hard-link a plugin to its download cache and other profiles.
	# Replace this directory entry without writing through those links.
	$replacement = Join-Path ([IO.Path]::GetDirectoryName($targetDll)) ([Guid]::NewGuid().ToString('N') + '.tmp')
	try {
		[IO.File]::Copy($dll, $replacement)
		if ([IO.File]::Exists($targetDll)) {
			[IO.File]::Replace($replacement, $targetDll, [NullString]::Value)
		} else {
			[IO.File]::Move($replacement, $targetDll)
		}
	} finally {
		if ([IO.File]::Exists($replacement)) { [IO.File]::Delete($replacement) }
	}
	Write-Host "Installed: $targetDll"
}
