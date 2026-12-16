#Requires -Version 5.1
param(
    [ValidateSet('All', 'KratyrCompanions', 'KratyrLegendarySkills', 'KratyrTweaks', 'KratyrTaming')]
    [string]$Project = 'All',
    [string]$GameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Valheim',
    [string]$ProfileDir = (Join-Path $env:APPDATA 'com.kesomannen.gale\valheim\profiles\1.0-modded')
)

$ErrorActionPreference = 'Stop'
$projects = [ordered]@{
    KratyrTaming        = @{ Folder = 'KratyrTaming'; Guid = 'com.kratyr.taming' }
    KratyrCompanions    = @{ Folder = 'KratyrCompanions'; Guid = 'com.kratyr.companions' }
    KratyrLegendarySkills = @{ Folder = 'KratyrLegendarySkills'; Guid = 'com.kratyr.legendaryskills' }
    KratyrTweaks        = @{ Folder = 'KratyrTweaks'; Guid = 'com.kratyr.tweaks' }
}
$metadataNames = @('manifest.json', 'README.md', 'CHANGELOG.md', 'icon.png')
$manifestFields = @('name', 'version_number', 'website_url', 'description', 'dependencies')
$number = '(0|[1-9][0-9]*)'
$versionPattern = "$number\.$number\.$number"
$utf8 = [System.Text.UTF8Encoding]::new($false, $true)
$dist = Join-Path $PSScriptRoot 'dist'

function Assert-Version([string]$Version) {
    if ($Version -cnotmatch "\A$versionPattern\z") {
        throw "Expected a Thunderstore Major.Minor.Patch version, got '$Version'."
    }
    foreach ($part in $Version.Split('.')) {
        $value = 0
        if (-not [int]::TryParse($part, [ref]$value)) { throw "Version component '$part' is out of range." }
    }
}

function Assert-Manifest($Manifest) {
    if ($Manifest -isnot [pscustomobject]) { throw 'manifest.json must be a JSON object.' }
    $fields = @($Manifest.PSObject.Properties.Name)
    if ($fields.Count -ne $manifestFields.Count -or @($fields | Where-Object { $_ -cnotin $manifestFields }).Count) {
        throw "Expected manifest fields: $($manifestFields -join ', ')."
    }
    if ($Manifest.name -isnot [string] -or $Manifest.name -cnotmatch '\A[A-Za-z0-9_]{1,128}\z') {
        throw 'Invalid Thunderstore package name.'
    }
    if ($Manifest.version_number -isnot [string]) { throw 'version_number must be a string.' }
    Assert-Version $Manifest.version_number
    if ($Manifest.description -isnot [string] -or [string]::IsNullOrWhiteSpace($Manifest.description) -or $Manifest.description.Length -gt 250) {
        throw 'description must contain 1 to 250 characters.'
    }
    if ($Manifest.website_url -isnot [string]) { throw 'website_url must be a string.' }
    if ($Manifest.website_url -ne '') {
        $uri = $null
        if (-not [uri]::TryCreate($Manifest.website_url, [UriKind]::Absolute, [ref]$uri) -or $uri.Scheme -notin 'http', 'https' -or -not $uri.Host) {
            throw 'website_url must be empty or an absolute HTTP(S) URL.'
        }
    }
    if ($Manifest.dependencies -isnot [array]) { throw 'dependencies must be a JSON array.' }
    $seen = @{}
    foreach ($dependency in $Manifest.dependencies) {
        if ($dependency -isnot [string] -or $dependency -cnotmatch "\A[A-Za-z0-9_]+-[A-Za-z0-9_]+-$versionPattern\z") {
            throw "Invalid dependency '$dependency'. Expected Team-Package-Major.Minor.Patch."
        }
        $team, $package, $version = $dependency.Split('-')
        Assert-Version $version
        $key = "$team-$package"
        if ($seen.ContainsKey($key)) { throw "Duplicate dependency '$key'." }
        $seen[$key] = $true
    }
}

function Read-Manifest([string]$Json) {
    if ($Json -cnotmatch '\A\s*\{') { throw 'manifest.json must be a JSON object.' }
    $manifest = ConvertFrom-Json -InputObject $Json
    Assert-Manifest $manifest
    return $manifest
}

function Assert-Icon([string]$IconPath) {
    $stream = [System.IO.File]::OpenRead($IconPath)
    try {
        $image = [System.Drawing.Image]::FromStream($stream, $false, $true)
        try {
            if ($image.RawFormat.Guid -ne [System.Drawing.Imaging.ImageFormat]::Png.Guid -or $image.Width -ne 256 -or $image.Height -ne 256) {
                throw 'icon.png must be a 256x256 PNG.'
            }
        } finally { $image.Dispose() }
    } finally { $stream.Dispose() }
}

function Get-PluginVersion([string]$DllPath, [string]$ExpectedGuid) {
    $assembly = [Mono.Cecil.AssemblyDefinition]::ReadAssembly($DllPath)
    try {
        $plugins = @($assembly.MainModule.Types | ForEach-Object { $_.CustomAttributes } |
            Where-Object { $_.AttributeType.FullName -ceq 'BepInEx.BepInPlugin' })
        if ($plugins.Count -ne 1 -or $plugins[0].ConstructorArguments[0].Value -cne $ExpectedGuid) {
            throw "Expected exactly one plugin with GUID '$ExpectedGuid' in $DllPath."
        }
        $version = [string]$plugins[0].ConstructorArguments[2].Value
        Assert-Version $version
        return $version
    } finally { $assembly.Dispose() }
}

$GameDir = (Resolve-Path -LiteralPath $GameDir).ProviderPath
$ProfileDir = (Resolve-Path -LiteralPath $ProfileDir).ProviderPath
$cecil = Join-Path $ProfileDir 'BepInEx\core\Mono.Cecil.dll'
if (-not (Test-Path -LiteralPath $cecil -PathType Leaf)) { throw "Missing metadata reader from BepInExPack: $cecil" }
Add-Type -LiteralPath $cecil
Add-Type -AssemblyName System.Drawing, System.IO.Compression, System.IO.Compression.FileSystem

$selected = if ($Project -eq 'All') { @($projects.Keys) } else { @($Project) }
foreach ($name in $selected) {
    $spec = $projects[$name]
    $root = Join-Path $PSScriptRoot $spec.Folder
    $metadata = Join-Path $root 'thunderstore'
    $files = @(Get-ChildItem -LiteralPath $metadata -File -Force)
    foreach ($file in $metadataNames) {
        if ($file -cnotin $files.Name) { throw "Missing correctly named $file in $metadata." }
    }
    foreach ($document in 'README.md', 'CHANGELOG.md') {
        $content = $utf8.GetString([System.IO.File]::ReadAllBytes((Join-Path $metadata $document))).TrimStart([char]0xfeff)
        if ([string]::IsNullOrWhiteSpace($content)) {
            throw "$name $document is empty."
        }
    }
    Assert-Icon (Join-Path $metadata 'icon.png')
    $manifestPath = Join-Path $metadata 'manifest.json'
    $manifest = Read-Manifest ($utf8.GetString([System.IO.File]::ReadAllBytes($manifestPath)).TrimStart([char]0xfeff))

    # Reuse the existing Release build without the optional profile install step.
    & (Join-Path $root 'build.ps1') -GameDir $GameDir -ProfileDir $ProfileDir
    $dllName = "$name.dll"
    $dll = Join-Path $root "bin\Release\net48\$dllName"
    $version = Get-PluginVersion $dll $spec.Guid
    $versionChanged = $manifest.version_number -cne $version
    $manifest.version_number = $version
    Assert-Manifest $manifest

    New-Item -Path $dist -ItemType Directory -Force | Out-Null
    $output = Join-Path $dist "liminalroar-$($manifest.name)-$version.zip"
    $staged = Join-Path $dist ('.' + [guid]::NewGuid().ToString('N') + '.tmp')
    $runtimeEntry = "BepInEx/plugins/$dllName"
    $manifestJson = ($manifest | ConvertTo-Json -Depth 4) + "`n"
    try {
        $zip = [System.IO.Compression.ZipFile]::Open($staged, [System.IO.Compression.ZipArchiveMode]::Create)
        try {
            $manifestEntry = $zip.CreateEntry('manifest.json')
            $writer = [System.IO.StreamWriter]::new($manifestEntry.Open(), $utf8)
            try { $writer.Write($manifestJson) } finally { $writer.Dispose() }
            foreach ($file in $metadataNames | Where-Object { $_ -cne 'manifest.json' }) {
                [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, (Join-Path $metadata $file), $file)
            }
            [void][System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $dll, $runtimeEntry)
        } finally { $zip.Dispose() }

        $zip = [System.IO.Compression.ZipFile]::OpenRead($staged)
        try {
            $entries = @($zip.Entries.FullName)
            $expected = $metadataNames + $runtimeEntry
            if ($entries.Count -ne $expected.Count -or @($expected | Where-Object { $_ -cnotin $entries }).Count) {
                throw 'Unexpected ZIP contents.'
            }
            $reader = [System.IO.StreamReader]::new($zip.GetEntry('manifest.json').Open(), $utf8)
            try { $packaged = Read-Manifest ($reader.ReadToEnd()) } finally { $reader.Dispose() }
            if ($packaged.version_number -cne $version) { throw 'ZIP manifest and plugin versions differ.' }
        } finally { $zip.Dispose() }

        if ($versionChanged) { [System.IO.File]::WriteAllText($manifestPath, $manifestJson, $utf8) }
        if (Test-Path -LiteralPath $output) { [System.IO.File]::Replace($staged, $output, [NullString]::Value) }
        else { [System.IO.File]::Move($staged, $output) }
    } finally {
        if (Test-Path -LiteralPath $staged) { Remove-Item -LiteralPath $staged }
    }
    Write-Host "Packaged $output"
}
