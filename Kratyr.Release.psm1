#Requires -Version 5.1

Add-Type -AssemblyName System.IO.Compression, System.IO.Compression.FileSystem, System.Net.Http

function Read-ReleaseEntry($Zip, [string]$Name) {
    $entries = @($Zip.Entries | Where-Object FullName -CEQ $Name)
    if ($entries.Count -ne 1) { throw "The release ZIP must contain exactly one root $Name." }
    $reader = [IO.StreamReader]::new($entries[0].Open(), [Text.UTF8Encoding]::new($false, $true))
    try { $reader.ReadToEnd() } finally { $reader.Dispose() }
}

function Get-KratyrRelease([string]$Project, [string]$Version) {
    $projects = @{
        KratyrTaming = @{ Folder = 'KratyrTaming'; Package = 'Kratyr_Taming' }
        KratyrCompanions = @{ Folder = 'KratyrCompanions'; Package = 'Kratyr_Companions' }
        KratyrLegendarySkills = @{ Folder = 'KratyrLegendarySkills'; Package = 'Kratyr_Legendary_Skills' }
        KratyrTweaks = @{ Folder = 'KratyrTweaks'; Package = 'Kratyr_Tweaks' }
    }
    $projectInfo = $projects[$Project]
    if (-not $projectInfo) { throw 'Unknown Kratyr project.' }
    $namespace = 'LiminalModding'
    $package = $projectInfo.Package
    $metadata = Join-Path $PSScriptRoot "$($projectInfo.Folder)\thunderstore"
    $configPath = Join-Path $metadata 'publish.toml'
    if (-not $Version) {
        $Version = (Get-Content -Raw -LiteralPath (Join-Path $metadata 'manifest.json') | ConvertFrom-Json).version_number
    }
    if ($Version -cnotmatch '\A(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)\z') {
        throw "Invalid release version for $Project."
    }
    $packagePath = Join-Path $PSScriptRoot "dist\liminalroar-$package-$Version.zip"
    if (-not (Test-Path -LiteralPath $packagePath -PathType Leaf)) {
        throw "Build the $Project $Version release ZIP before publishing."
    }

    $config = Get-Content -Raw -LiteralPath $configPath
    foreach ($setting in @("namespace = `"$namespace`"", "name = `"$package`"", 'repository = "https://thunderstore.io"', 'communities = ["valheim"]')) {
        if ($config -cnotmatch "(?m)^[ \t]*$([regex]::Escape($setting))[ \t]*\r?$") {
            throw "The publish config for $Project must target the existing Valheim package on Thunderstore."
        }
    }

    $file = [IO.File]::OpenRead($packagePath)
    try {
        $hash = (Get-FileHash -LiteralPath $packagePath).Hash
        $zip = [IO.Compression.ZipArchive]::new($file, 'Read', $true)
        try {
            $manifest = Read-ReleaseEntry $zip 'manifest.json' | ConvertFrom-Json
            $readme = Read-ReleaseEntry $zip 'README.md'
            $changelog = Read-ReleaseEntry $zip 'CHANGELOG.md'
        } finally { $zip.Dispose() }
    } finally { $file.Dispose() }
    if ($manifest.name -cne $package -or $manifest.version_number -cne $Version) {
        throw "The ZIP manifest does not match $Project $Version."
    }
    $invite = 'https://discord.gg/EtU3YtV97t'
    if ($manifest.website_url -cne $invite -or -not $readme.Contains("]($invite)")) {
        throw "The packaged $Project manifest and README must both link to the current Kratyr Discord invite. Rebuild the ZIP."
    }
    $title = [regex]::Match($readme, '(?m)^#[ \t]+([^\r\n]+)').Groups[1].Value.Trim()
    if (-not $title) { $title = $manifest.name.Replace('_', ' ') }
    $versionHeading = [regex]::Escape($Version)
    $section = [regex]::Match($changelog, "(?ms)^##[ \t]+$versionHeading[ \t]*\r?\n(.*?)(?=^#{1,2}[ \t]|\z)").Groups[1].Value.Trim()
    if (-not $section) { throw "The packaged $Project changelog is missing its $Version section." }
    $valheim = @([regex]::Matches($readme, '\*\*Valheim ([0-9]+\.[0-9]+(?:\.[0-9]+)?(?:\s*(?:,|/|\band\b|\bto\b|[-\u2013])\s*(?:Valheim\s+)?[0-9]+\.[0-9]+(?:\.[0-9]+)?)*)\*\*') |
        ForEach-Object { $_.Groups[1].Value } | Select-Object -Unique)

    [pscustomobject]@{
        Identity = "$namespace-$package-$Version"
        Namespace = $namespace
        Package = $package
        Version = $Version
        Dependencies = $manifest.dependencies
        Title = $title
        Changelog = $section
        Valheim = $valheim -join ', '
        PackagePath = $packagePath
        Hash = $hash
        ConfigPath = $configPath
        Page = "https://thunderstore.io/c/valheim/p/$namespace/$package/v/$Version/"
        Download = "https://thunderstore.io/package/download/$namespace/$package/$Version/"
    }
}

function Limit-DiscordText([string]$Text, [int]$Length, [string]$Suffix = '...') {
    if ($Text.Length -le $Length) { return $Text }
    $end = $Length - $Suffix.Length
    if ([char]::IsHighSurrogate($Text[$end - 1])) { $end-- }
    $Text.Substring(0, $end).TrimEnd() + $Suffix
}

function New-KratyrReleaseEmbed($Release, [System.Collections.IDictionary]$Downloads, [string]$Icon, [string]$PrimaryPlatform = 'Thunderstore') {
    $page = $Release.Page
    if (-not $Downloads.Thunderstore -and ($Downloads.Hexium -or $PrimaryPlatform -eq 'Hexium')) {
        $page = "https://valheim.hexium.gg/mods/$($Release.Namespace)/$($Release.Package)"
    }
    $platformLinks = foreach ($platform in 'Thunderstore', 'Hexium') {
        if ($Downloads[$platform]) { "[$platform ZIP]($($Downloads[$platform]))" }
    }
    $links = if ($platformLinks) { "`n`n" + ($platformLinks -join ' | ') } else { '' }
    $embed = [ordered]@{
        title = Limit-DiscordText "$($Release.Title) $($Release.Version)" 256
        url = $page
        description = (Limit-DiscordText $Release.Changelog (4096 - $links.Length)) + $links
        color = 0x14B8A6
    }
    if ($Release.Valheim) {
        $embed.fields = @(@{ name = 'Supported Valheim'; value = Limit-DiscordText $Release.Valheim 1024; inline = $true })
    }
    if ($Icon) { $embed.thumbnail = @{ url = $Icon } }
    return @{ embeds = @($embed); allowed_mentions = @{ parse = @(); replied_user = $false } }
}

function Get-ThunderstoreReleaseIcon($Release) {
    $base = 'https://thunderstore.io/api/experimental/package'
    try {
        $info = Invoke-RestMethod -Uri "$base/$($Release.Namespace)/$($Release.Package)/$($Release.Version)/" `
            -UseBasicParsing -TimeoutSec 8 -MaximumRedirection 0 -ErrorAction Stop
        $icon = $null
        if ($info.full_name -ceq $Release.Identity -and
            [uri]::TryCreate($info.icon, [UriKind]::Absolute, [ref]$icon) -and $icon.Scheme -eq 'https' -and
            $icon.IsDefaultPort -and -not $icon.UserInfo -and $icon.Host -in 'thunderstore.io', 'cdn.thunderstore.io', 'gcdn.thunderstore.io', 'ccdn.thunderstore.io' -and
            -not $icon.Query -and -not $icon.Fragment) {
            return $icon.AbsoluteUri
        }
    } catch {
        # Version metadata can lag the upload. The release page and confirmed download URL still work.
    }
}

function Get-KratyrWebhookUri {
    $value = [Environment]::GetEnvironmentVariable('KRATYR_DISCORD_WEBHOOK', 'Process')
    if ([string]::IsNullOrWhiteSpace($value)) {
        $value = [Environment]::GetEnvironmentVariable('KRATYR_DISCORD_WEBHOOK', 'User')
    }
    if ([string]::IsNullOrWhiteSpace($value)) { return }
    $uri = $null
    if ([uri]::TryCreate($value.Trim(), [UriKind]::Absolute, [ref]$uri) -and
        $uri.Scheme -eq 'https' -and $uri.IsDefaultPort -and -not $uri.UserInfo -and
        $uri.Host -in 'discord.com', 'discordapp.com', 'canary.discord.com', 'ptb.discord.com' -and
        $uri.AbsolutePath -cmatch '\A/api/(?:v[0-9]+/)?webhooks/[0-9]+/[A-Za-z0-9_-]+/?\z' -and
        -not $uri.Query -and -not $uri.Fragment) {
        return $uri
    }
}

function Invoke-DiscordWebhook([uri]$Webhook, $Payload, [string]$MessageId) {
    $handler = [Net.Http.HttpClientHandler]::new()
    $handler.AllowAutoRedirect = $false
    $client = [Net.Http.HttpClient]::new($handler)
    try {
        $client.Timeout = [TimeSpan]::FromSeconds(15)
        $target = [UriBuilder]::new($Webhook)
        if ($MessageId) {
            if ($MessageId -cnotmatch '\A[0-9]+\z') { throw 'Invalid Discord message ID.' }
            $target.Path = $target.Path.TrimEnd('/') + "/messages/$MessageId"
        }
        if ($null -eq $Payload) {
            $response = $client.GetAsync($target.Uri).GetAwaiter().GetResult()
        } else {
            $method = [Net.Http.HttpMethod]::Post
            if ($MessageId) { $method = [Net.Http.HttpMethod]::new('PATCH') } else { $target.Query = 'wait=true' }
            $json = ConvertTo-Json -InputObject $Payload -Depth 8 -Compress
            $content = [Net.Http.StringContent]::new($json, [Text.Encoding]::UTF8, 'application/json')
            $request = [Net.Http.HttpRequestMessage]::new($method, $target.Uri)
            $request.Content = $content
            try { $response = $client.SendAsync($request).GetAwaiter().GetResult() }
            finally { $request.Dispose() }
        }
        try {
            if (-not $response.IsSuccessStatusCode) {
                return @{ Confirmed = $false; Status = [int]$response.StatusCode }
            }
            $body = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult() | ConvertFrom-Json
            return @{ Confirmed = [bool]($body.id -match '\A[0-9]+\z' -and (-not $MessageId -or $MessageId -ceq $body.id)); MessageId = $body.id; Embeds = $body.embeds; Status = [int]$response.StatusCode }
        } finally { $response.Dispose() }
    } catch {
        # The exception and response body can contain the credential-bearing URL.
        return @{ Confirmed = $false; Status = 0 }
    } finally { $client.Dispose() }
}

function Test-KratyrWebhook {
    $uri = Get-KratyrWebhookUri
    if (-not $uri) { throw 'KRATYR_DISCORD_WEBHOOK is missing or invalid for this Windows user.' }
    $result = Invoke-DiscordWebhook $uri
    if (-not $result.Confirmed) {
        $reason = if ($result.Status) { "HTTP $($result.Status)" } else { 'connection or response error' }
        throw "Discord webhook test failed ($reason)."
    }
    Write-Host 'Discord accepted the webhook credential. No message was sent.'
}

function Get-KratyrReceiptDirectory {
    Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Kratyr\release-announcements'
}

function Send-KratyrReleaseAnnouncement($Release, [System.Collections.IDictionary]$Downloads, [switch]$ExistingOnly, [string]$LegacyMessageId) {
    if (-not $Downloads.Count) { throw 'Missing confirmed download.' }
    $receiptDir = Get-KratyrReceiptDirectory
    $receiptPath = Join-Path $receiptDir "$($Release.Identity).receipt"
    if (-not [IO.File]::Exists($receiptPath)) {
        if ($LegacyMessageId) { throw 'A legacy announcement receipt is required to link a message.' }
        if ($ExistingOnly) { return }
    }
    $uri = Get-KratyrWebhookUri
    if (-not $uri) {
        Write-Warning 'Discord announcement skipped. KRATYR_DISCORD_WEBHOOK is missing or invalid for this Windows user.'
        return
    }
    $icon = if ($Downloads.Thunderstore) { Get-ThunderstoreReleaseIcon $Release }
    $payload = New-KratyrReleaseEmbed $Release $Downloads $icon
    [void][IO.Directory]::CreateDirectory($receiptDir)
    try {
        $receipt = [IO.File]::Open($receiptPath, 'CreateNew', 'ReadWrite', 'None')
    } catch [IO.IOException] {
        if (-not [IO.File]::Exists($receiptPath)) { throw }
        $receipt = [IO.File]::Open($receiptPath, 'Open', 'ReadWrite', 'None')
        try {
            $reader = [IO.StreamReader]::new($receipt, [Text.Encoding]::ASCII, $false, 1024, $true)
            try { $status = $reader.ReadToEnd() } finally { $reader.Dispose() }
            if ($status -ceq 'PS' -and $LegacyMessageId) {
                $message = Invoke-DiscordWebhook $uri $null $LegacyMessageId
                $embed = @($message.Embeds)[0]
                if (-not $message.Confirmed -or $embed.url -cne $Release.Page -or
                    -not ([string]$embed.description).Contains("($($Release.Download))")) {
                    throw 'The Discord message does not match the original version announcement.'
                }
                $suffix = " $LegacyMessageId Thunderstore" + [char]10
                $bytes = [Text.Encoding]::ASCII.GetBytes($suffix)
                $receipt.Write($bytes, 0, $bytes.Length)
                $receipt.Flush($true)
                $status += $suffix
            }
            if ($status -cmatch '\APS ([0-9]+) (Thunderstore|Hexium)\n\z' -and $Downloads.Count -eq 2) {
                $messageId = $Matches[1]
                $result = Invoke-DiscordWebhook $uri $payload $messageId
                if ($result.Confirmed) {
                    # Append only. A lost PATCH response can safely repeat the same edit.
                    $receipt.WriteByte([byte][char]'B')
                    $receipt.Flush($true)
                    Write-Host "Updated Discord with both download links for $($Release.Identity)."
                } else { Write-Warning 'Discord message edit unconfirmed. The original receipt was retained.' }
            } elseif ($status -cnotmatch '\APS [0-9]+ (Thunderstore|Hexium|Both)\nB?\z') {
                Write-Warning "Existing Discord receipt for $($Release.Identity) has no editable message ID. Check the channel and receipt."
            }
        } finally { $receipt.Dispose() }
        return
    }
    try {
        # Reserve the version durably before sending, including across crashes and legacy publishers.
        $receipt.WriteByte([byte][char]'P')
        $receipt.Flush($true)
        $result = Invoke-DiscordWebhook $uri $payload
        if ($result.Confirmed) {
            $platform = if ($Downloads.Count -eq 2) { 'Both' } elseif ($Downloads.Hexium) { 'Hexium' } else { 'Thunderstore' }
            $bytes = [Text.Encoding]::ASCII.GetBytes("S $($result.MessageId) $platform" + [char]10)
            $receipt.Write($bytes, 0, $bytes.Length)
            Write-Host "Discord announced $($Release.Identity)."
        } elseif ($result.Status -ge 400 -and $result.Status -lt 500) {
            $receipt.WriteByte([byte][char]'R')
            Write-Warning "Discord rejected $($Release.Identity) (HTTP $($result.Status))."
        } else {
            Write-Warning "Discord delivery for $($Release.Identity) could not be confirmed. Check the channel before attempting it again."
        }
        $receipt.Flush($true)
    } finally { $receipt.Dispose() }
}

Export-ModuleMember -Function Read-ReleaseEntry, Get-KratyrRelease, New-KratyrReleaseEmbed, Test-KratyrWebhook, Send-KratyrReleaseAnnouncement
