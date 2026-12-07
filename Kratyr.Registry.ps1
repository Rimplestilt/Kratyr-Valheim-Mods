$hexiumTeamApprovalMessage = 'Hexium has disabled uploads for LiminalModding pending moderator verification of Thunderstore team ownership. Wait for team approval before retrying.'

# Public, credential-free requests. Only a real HTTP 404 means a package is absent.
function Read-RegistryJson([string]$Url, [switch]$AllowMissing) {
    try {
        $http = Invoke-WebRequest -UseBasicParsing -Uri $Url -MaximumRedirection 0 -TimeoutSec 30 -ErrorAction Stop
    } catch {
        if ($AllowMissing -and $_.Exception.Response -and [int]$_.Exception.Response.StatusCode -eq 404) { return }
        throw "Registry lookup failed for $Url. Check connectivity and the listing before retrying."
    }
    if ($http.StatusCode -ne 200 -or $http.Content.TrimStart() -notlike '{*') { throw "Invalid registry response for $Url." }
    ConvertFrom-Json -InputObject $http.Content -ErrorAction Stop
}

function Get-HexiumConfig($Release) {
    $config = Import-PowerShellDataFile -LiteralPath (Join-Path $PSScriptRoot 'hexium-publish.psd1')
    if ($config.Repository -cne 'https://valheim.hexium.gg' -or $config.Community -cne 'valheim' -or
        $config.Namespace -cne $Release.Namespace -or -not $config.Categories[$Release.Package]) {
        throw 'Invalid Hexium release configuration.'
    }
    $config
}

function Assert-RegistryVersion($Info, $Platform, $Namespace, $Package, $Version) {
    if ($Info.full_name -cne "$Namespace-$Package-$Version" -or $Info.namespace -cne $Namespace -or
        $Info.name -cne $Package -or $Info.version_number -cne $Version -or
        $Info.is_active -isnot [bool] -or -not $Info.is_active) {
        throw "$Platform returned an inactive or mismatched version for $Namespace-$Package-$Version."
    }
    if ($Platform -eq 'Hexium') {
        $expected = '\Ahttps://cdn\.hexium\.gg/upload/[0-9]+/' + [regex]::Escape($Version) + '\.zip\z'
        if ($Info.download_url -cnotmatch $expected) { throw 'Unrecognized Hexium version download URL.' }
    } elseif ($Info.download_url -cne "https://thunderstore.io/package/download/$Namespace/$Package/$Version/") {
        throw 'Unrecognized Thunderstore version download URL.'
    }
}

function Get-KratyrRegistryVersion($Platform, $Namespace, $Package, $Version) {
    $repo = if ($Platform -eq 'Hexium') { 'https://valheim.hexium.gg' } else { 'https://thunderstore.io' }
    $info = Read-RegistryJson "$repo/api/experimental/package/$Namespace/$Package/$Version/" -AllowMissing
    if ($null -ne $info) {
        Assert-RegistryVersion $info $Platform $Namespace $Package $Version
        return $info
    }
}

function Test-KratyrRegistry($Release, $Platform) {
    foreach ($dependency in $Release.Dependencies) {
        if ($dependency -cnotmatch '\A([A-Za-z0-9_]+)-([A-Za-z0-9_]+)-([0-9]+\.[0-9]+\.[0-9]+)\z') { throw 'Invalid packaged dependency.' }
        $info = Get-KratyrRegistryVersion $Platform $Matches[1] $Matches[2] $Matches[3]
        if (-not $info) { throw "$Platform is missing the pinned dependency $dependency." }
        Write-Host "$Platform dependency verified: $dependency"
    }
    if ($Platform -eq 'Hexium') {
        $cfg = Get-HexiumConfig $Release
        $team = $Release.Namespace
        $page = Invoke-WebRequest -UseBasicParsing "$($cfg.Repository)/teams/$team" -MaximumRedirection 0 -TimeoutSec 30 -ErrorAction Stop
        if ($page.StatusCode -ne 200 -or $page.Content -cnotmatch "<h1\b[^>]*>\s*$team\s*</h1>") { throw 'Hexium team could not be verified.' }
        $teamText = [Net.WebUtility]::HtmlDecode(($page.Content -replace '<[^>]+>', ' ')) -replace '\s+', ' '
        if ($teamText -match 'Uploads are disabled until a moderator has verified ownership and approved this team') {
            throw $hexiumTeamApprovalMessage
        }
        $catalog = Read-RegistryJson "$($cfg.Repository)/api/experimental/community/valheim/category/"
        foreach ($category in $cfg.Categories[$Release.Package]) {
            if ($category -cnotin $catalog.results.slug) { throw "Unknown Hexium Valheim category $category." }
        }
        Write-Host "Hexium team $team / valheim / $($cfg.Categories[$Release.Package] -join ', ')"
    }
}

function Invoke-KratyrRelease($Release, $Targets, [bool]$Live, [string]$DiscordMessageId, [Security.SecureString]$HexiumToken) {
    $downloads = @{}
    $newUpload = $false
    $failures = @()
    foreach ($target in $Targets) {
        $scratch = $null
        try {
            Test-KratyrRegistry $Release $target
            $remote = Get-KratyrRegistryVersion $target $Release.Namespace $Release.Package $Release.Version
            if ($remote) {
                $downloads[$target] = $remote.download_url
                Write-Host "$target already has $($Release.Identity). Skipping upload."
                continue
            }
            $file = $Release.PackagePath
            if ($target -eq 'Hexium') {
                $scratch = Join-Path ([IO.Path]::GetTempPath()) ([guid]::NewGuid().ToString('N'))
                [void][IO.Directory]::CreateDirectory($scratch)
                $file = New-HexiumPackage $Release $scratch
            }
            Write-Host "$target ready for $($Release.Identity) SHA256 $((Get-FileHash -LiteralPath $file).Hash)"
            if ($Live) {
                $downloads[$target] = if ($target -eq 'Thunderstore') { Publish-ThunderstorePackage $Release } else { Publish-HexiumPackage $Release $file $HexiumToken }
                $newUpload = $true
                Write-Host "$target confirmed $($Release.Identity)."
            }
        } catch {
            # Upload exceptions may contain native diagnostics. Output only known, safe messages.
            $reason = $_.Exception.Message
            if ($reason -cne $hexiumTeamApprovalMessage -and $reason -notmatch '\A(?:Hexium upload unconfirmed\..*|HEXIUM_AUTH_TOKEN is required\.|Thunderstore CLI exited with code -?\d+\.|Thunderstore did not confirm the exact release\..*|Could not preserve the latest Hexium FAQ\..*|(?:Hexium|Thunderstore) is missing the pinned dependency [\w.-]+\.)\z') {
                $reason = 'Registry check or upload could not be confirmed. Inspect the public listing before retrying.'
            }
            Write-Warning "$target $($Release.Identity): $reason"
            $failures += "$target/$($Release.Identity)"
        } finally {
            if ($scratch -and [IO.Directory]::Exists($scratch)) {
                foreach ($name in 'previous.zip', [IO.Path]::GetFileName($Release.PackagePath)) {
                    [IO.File]::Delete((Join-Path $scratch $name))
                }
                [IO.Directory]::Delete($scratch)
            }
        }
    }
    if ($Live -and $downloads.Count) {
        # An independent publish or retry can add a link to an already public release on the other registry.
        foreach ($other in 'Thunderstore', 'Hexium') {
            if ($other -in $Targets) { continue }
            try {
                $remote = Get-KratyrRegistryVersion $other $Release.Namespace $Release.Package $Release.Version
                if ($remote) { $downloads[$other] = $remote.download_url }
            } catch { Write-Warning "Could not verify the optional $other link." }
        }
        try { Send-KratyrReleaseAnnouncement $Release $downloads -ExistingOnly:(-not $newUpload) -LegacyMessageId $DiscordMessageId }
        catch { Write-Warning "Discord announcement unconfirmed for $($Release.Identity). Check the channel and receipt." }
    } elseif (-not $Live) {
        New-KratyrReleaseEmbed $Release $downloads -PrimaryPlatform @($Targets)[0] | ConvertTo-Json -Depth 8 | Write-Host
    }
    return $failures
}
