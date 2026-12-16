#Requires -Version 5.1
[CmdletBinding(DefaultParameterSetName = 'DryRun')]
param(
    [Parameter(ParameterSetName = 'DryRun')]
    [Parameter(ParameterSetName = 'Publish')]
    [ValidateSet('All', 'KratyrCompanions', 'KratyrLegendarySkills', 'KratyrTweaks', 'KratyrTaming')]
    [string]$Project = 'All',

    [Parameter(ParameterSetName = 'DryRun')]
    [Parameter(ParameterSetName = 'Publish')]
    [string]$Version,

    [Parameter(ParameterSetName = 'DryRun')]
    [switch]$DryRun,

    [Parameter(ParameterSetName = 'DryRun')]
    [Parameter(ParameterSetName = 'Publish')]
    [ValidateSet('Thunderstore', 'Hexium', 'Both')]
    [string]$Platform = 'Thunderstore',

    [Parameter(ParameterSetName = 'DryRun')]
    [switch]$CheckRemote,

    [Parameter(ParameterSetName = 'Publish')]
    [switch]$PromptForHexiumToken,

    [Parameter(ParameterSetName = 'Publish')]
    [ValidatePattern('\A[0-9]+\z')]
    [string]$DiscordMessageId,

    [Parameter(Mandatory, ParameterSetName = 'Publish')]
    [switch]$Publish,

    [Parameter(Mandatory, ParameterSetName = 'Test')]
    [switch]$TestWebhook
)

$ErrorActionPreference = 'Stop'
Import-Module (Join-Path $PSScriptRoot 'Kratyr.Release.psm1') -Force

if ($TestWebhook) {
    Test-KratyrWebhook
    return
}

. (Join-Path $PSScriptRoot 'Kratyr.Registry.ps1')
. (Join-Path $PSScriptRoot 'Kratyr.Hexium.ps1')

if ($Project -eq 'All' -and $Version) { throw 'Use -Version with a single project.' }
if ($DiscordMessageId -and ($Project -eq 'All' -or -not $Version)) { throw 'Select one project and exact version to link a legacy Discord message.' }
if ($PromptForHexiumToken -and ($Platform -ne 'Hexium' -or -not $Publish)) { throw 'Use -PromptForHexiumToken with -Publish -Platform Hexium.' }
$selected = if ($Project -eq 'All') { 'KratyrCompanions', 'KratyrLegendarySkills', 'KratyrTweaks', 'KratyrTaming' } else { $Project }
$releases = foreach ($name in $selected) { Get-KratyrRelease $name $Version }
function Publish-ThunderstorePackage($Release) {
    $Cli = (Get-Command tcli -CommandType Application -ErrorAction Stop).Source
    # Capture native output because upload diagnostics can include signed URLs.
    $ErrorActionPreference = 'Continue'
    $output = @(& $Cli publish --repository https://thunderstore.io --config-path $Release.ConfigPath --file $Release.PackagePath 2>&1)
    $exitCode = $LASTEXITCODE
    if ($exitCode -ne 0) { throw "Thunderstore CLI exited with code $exitCode." }

    $success = "Successfully published $($Release.Namespace)-$($Release.Package)"
    $download = "It's available at $($Release.Download)"
    $lines = @($output | ForEach-Object { ([string]$_ -replace '\x1b\[[0-?]*[ -/]*[@-~]', '').TrimEnd() })
    $confirmed = $lines | Where-Object { $_.EndsWith($success, [StringComparison]::Ordinal) } | Select-Object -First 1
    if (-not $confirmed -or $download -cnotin $lines.TrimStart()) {
        throw 'Thunderstore did not confirm the exact release. Check the listing before retrying.'
    }
    return $Release.Download
}

$targets = @('Thunderstore', 'Hexium' | Where-Object { $Platform -eq 'Both' -or $Platform -eq $_ })
if (-not $Publish) { Write-Host 'DRY RUN' }
foreach ($release in $releases) {
    Write-Host "$($release.Identity) -> $($targets -join ' + ')"
    Write-Host "ZIP $($release.PackagePath) SHA256 $($release.Hash)"
    if ('Hexium' -in $targets) {
        $cfg = Get-HexiumConfig $release
        Write-Host "Hexium categories: $($cfg.Categories[$release.Package] -join ', ')"
    }
}
if ($Publish -and $Platform -eq 'Hexium' -and -not $PromptForHexiumToken) {
    $approval = (@($releases | ForEach-Object Identity) -join ', ') + " -> $($targets -join ' + ')"
    Write-Host "To authorize these releases, type the following line exactly:"
    Write-Host $approval
    if ((Read-Host 'Approval') -cne $approval) { throw 'Publication was not approved.' }
}
if (-not $Publish -and -not $CheckRemote) {
    foreach ($release in $releases) {
        $preview = @{}
        if ('Thunderstore' -in $targets) { $preview.Thunderstore = $release.Download }
        if ('Hexium' -in $targets) { Write-Host 'Hexium supplies the version download URL. Use -DryRun -CheckRemote to check the registry and FAQ.' }
        New-KratyrReleaseEmbed $release $preview -PrimaryPlatform @($targets)[0] | ConvertTo-Json -Depth 8
    }
    return
}

$savedToken = $env:TCLI_AUTH_TOKEN
$hexiumToken = $null
try {
    if ($Publish -and 'Thunderstore' -in $targets) {
        if ([string]::IsNullOrWhiteSpace($env:TCLI_AUTH_TOKEN)) {
            $env:TCLI_AUTH_TOKEN = [Environment]::GetEnvironmentVariable('TCLI_AUTH_TOKEN', 'User')
        }
        if ([string]::IsNullOrWhiteSpace($env:TCLI_AUTH_TOKEN)) {
            Write-Host "Entering your Thunderstore token approves the releases and destinations listed above."
            $prompt = Read-Host 'Thunderstore service-account token (blank cancels)' -AsSecureString
            try {
                if (-not $prompt -or $prompt.Length -eq 0) { throw 'Publication canceled.' }
                $env:TCLI_AUTH_TOKEN = [Net.NetworkCredential]::new('', $prompt).Password
                if ([string]::IsNullOrWhiteSpace($env:TCLI_AUTH_TOKEN)) { throw 'Publication canceled.' }
            } finally { if ($prompt) { $prompt.Dispose() } }
        } elseif ((Read-Host 'Publish the listed releases using the saved Thunderstore token? [y/N]') -notin 'y', 'yes') {
            throw 'Publication canceled.'
        }
    }
    if ($PromptForHexiumToken) {
        Write-Host "Entering the LiminalModding team token and pressing Enter approves publishing these versions to Hexium now:"
        foreach ($release in $releases) { Write-Host "  $($release.Identity)" }
        $hexiumToken = Read-Host 'Hexium API token (blank cancels)' -AsSecureString
        if (-not $hexiumToken -or $hexiumToken.Length -eq 0) { throw 'Publication canceled.' }
    }
    $failures = @(foreach ($release in $releases) {
        # Serialize retries on the publishing account and keep the approved ZIP stable during upload.
        $lock = [Threading.Mutex]::new($false, "Local\Kratyr-$($release.Identity)")
        try {
            try { $held = $lock.WaitOne(0) } catch [Threading.AbandonedMutexException] { $held = $true }
            if (-not $held) { throw "Another release operation is active for $($release.Identity)." }
            try {
                $stream = [IO.File]::OpenRead($release.PackagePath)
                try {
                    if ((Get-FileHash -LiteralPath $release.PackagePath).Hash -cne $release.Hash) { throw 'The previewed ZIP changed. Run the preview again.' }
                    Invoke-KratyrRelease $release $targets ([bool]$Publish) $DiscordMessageId $hexiumToken
                } finally { $stream.Dispose() }
            } finally { $lock.ReleaseMutex() }
        } finally { $lock.Dispose() }
    })
} finally {
    if ($hexiumToken) { $hexiumToken.Dispose() }
    $env:TCLI_AUTH_TOKEN = $savedToken
}
if ($failures.Count) { throw "Unconfirmed targets: $($failures -join ', ')." }
