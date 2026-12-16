# Keep the original Thunderstore ZIP intact. Only the recommendation link and FAQ differ.
function Set-HexiumRecommendation($Release, $PackagePath, $WorkingDirectory) {
    $other = switch ($Release.Package) {
        'Kratyr_Taming' { 'Kratyr_Companions' }
        'Kratyr_Companions' { 'Kratyr_Taming' }
        default { return $PackagePath }
    }
    $source = "(https://thunderstore.io/c/valheim/p/LiminalModding/$other/)"
    $target = "(https://valheim.hexium.gg/mods/LiminalModding/$other)"
    $zip = [IO.Compression.ZipFile]::OpenRead($PackagePath)
    try { $text = Read-ReleaseEntry $zip 'README.md' } finally { $zip.Dispose() }
    if (-not $text.Contains($source)) { return $PackagePath }
    if ($PackagePath -eq $Release.PackagePath) {
        $PackagePath = Join-Path $WorkingDirectory ([IO.Path]::GetFileName($PackagePath))
        [IO.File]::Copy($Release.PackagePath, $PackagePath)
    }
    $zip = [IO.Compression.ZipFile]::Open($PackagePath, 'Update')
    try {
        $stream = $zip.GetEntry('README.md').Open()
        try {
            $bytes = [Text.UTF8Encoding]::new($false).GetBytes($text.Replace($source, $target))
            $stream.SetLength(0)
            $stream.Write($bytes, 0, $bytes.Length)
        } finally { $stream.Dispose() }
    } finally { $zip.Dispose() }
    Write-Host "Hexium recommendation $target"
    return $PackagePath
}

function Copy-HexiumFaq($PreviousZip, [string]$Build, [string]$Output) {
    $entries = @($PreviousZip.Entries | Where-Object { $_.FullName -match '^faq[/\\]' -and $_.Name })
    if (-not $entries.Count) { return $Build }
    [IO.File]::Copy($Build, $Output)
    $dest = [IO.Compression.ZipFile]::Open($Output, 'Update')
    try {
        $seen = @{}
        foreach ($entry in $entries) {
            $name = $entry.FullName
            if ($name -cnotmatch '\Afaq/([^/\\]+/)*[^/\\]+\z' -or $name -match '(^|/)\.{1,2}(/|$)|[:\x00-\x1f]' -or
                $seen.ContainsKey($name) -or $dest.GetEntry($name)) { throw 'Unsafe or conflicting FAQ path. Inspect the previous release.' }
            $seen[$name] = $true
            $stored = $dest.CreateEntry($name)
            $stored.LastWriteTime = $entry.LastWriteTime
            $writer = $stored.Open()
            try {
                $reader = $entry.Open()
                try { $reader.CopyTo($writer) } finally { $reader.Dispose() }
            } finally { $writer.Dispose() }
        }
    } finally { $dest.Dispose() }
    Write-Host "Carried forward $($entries.Count) Hexium FAQ files."
    return $Output
}

function New-HexiumPackage($Release, [string]$WorkingDirectory) {
    $cfg = Get-HexiumConfig $Release
    $latest = Read-RegistryJson "$($cfg.Repository)/api/experimental/package/$($Release.Namespace)/$($Release.Package)/" -AllowMissing
    if ($null -eq $latest) { return Set-HexiumRecommendation $Release $Release.PackagePath $WorkingDirectory }
    if ($latest.owner -cne $Release.Namespace -or $latest.full_name -cne "$($Release.Namespace)-$($Release.Package)" -or
        'valheim' -cnotin $latest.community_listings.community) { throw 'Existing Hexium package owner or community mismatch.' }
    $version = $latest.latest.version_number
    if ($version -cnotmatch '\A[0-9]+\.[0-9]+\.[0-9]+(?:-(?:alpha|beta|rc)\.[0-9]+)?\z') { throw 'Invalid previous Hexium version.' }
    Assert-RegistryVersion $latest.latest Hexium $Release.Namespace $Release.Package $version
    $previous = Join-Path $WorkingDirectory 'previous.zip'
    try {
        # Bypass local/proxy caches since authors can edit the FAQ on the site between releases.
        Invoke-WebRequest -UseBasicParsing -Uri $latest.latest.download_url -Headers @{'Cache-Control'='no-cache'} -OutFile $previous -MaximumRedirection 0 -TimeoutSec 120 -ErrorAction Stop
        $zip = [IO.Compression.ZipFile]::OpenRead($previous)
        try {
            $manifest = Read-ReleaseEntry $zip 'manifest.json' | ConvertFrom-Json
            if ($manifest.name -cne $Release.Package -or $manifest.version_number -cne $version) { throw 'Invalid previous manifest.' }
            $staged = Copy-HexiumFaq $zip $Release.PackagePath (Join-Path $WorkingDirectory ([IO.Path]::GetFileName($Release.PackagePath)))
        } finally { $zip.Dispose() }
        return Set-HexiumRecommendation $Release $staged $WorkingDirectory
    } catch { throw 'Could not preserve the latest Hexium FAQ. Inspect the current package before publishing.' }
}

function Invoke-HexiumPost($Client, [string]$Path, $Body, [string]$Token) {
    # The bearer is attached only to control requests to the fixed Valheim origin.
    $request = [Net.Http.HttpRequestMessage]::new([Net.Http.HttpMethod]::Post, "https://valheim.hexium.gg/api/experimental/$Path")
    try {
        $request.Headers.Authorization = [Net.Http.Headers.AuthenticationHeaderValue]::new('Bearer', $Token)
        $request.Content = [Net.Http.StringContent]::new(($Body | ConvertTo-Json -Depth 6 -Compress), [Text.Encoding]::UTF8, 'application/json')
        $response = $Client.SendAsync($request).GetAwaiter().GetResult()
        try {
            if (-not $response.IsSuccessStatusCode) {
                $errorResponse = [InvalidOperationException]::new('Hexium rejected the upload request.')
                $errorResponse.Data['HexiumHttpStatus'] = [int]$response.StatusCode
                throw $errorResponse
            }
            $bodyText = $response.Content.ReadAsStringAsync().GetAwaiter().GetResult()
            if ($bodyText) { ConvertFrom-Json -InputObject $bodyText -ErrorAction Stop }
        } finally { $response.Dispose() }
    } finally { $request.Dispose() }
}

function Send-HexiumPart($Client, $Part, [IO.BinaryReader]$Reader) {
    $url = [uri]$Part.url
    if (-not $url.IsAbsoluteUri -or $url.Scheme -ne 'https' -or $url.UserInfo -or -not $url.IsDefaultPort) { throw 'Invalid upload part URL.' }
    $buffer = $Reader.ReadBytes($Part.length)
    if ($buffer.Length -ne $Part.length) { throw 'Incomplete upload part.' }
    $content = [Net.Http.ByteArrayContent]::new($buffer)
    try {
        $md5 = [Security.Cryptography.MD5]::Create()
        try { $content.Headers.ContentMD5 = $md5.ComputeHash($buffer) } finally { $md5.Dispose() }
        # Signed chunk URLs receive bytes and checksum only, with no token or automatic redirect.
        $response = $Client.PutAsync($url, $content).GetAwaiter().GetResult()
        try {
            if (-not $response.IsSuccessStatusCode) {
                $errorResponse = [InvalidOperationException]::new('Hexium rejected the chunk.')
                $errorResponse.Data['HexiumHttpStatus'] = [int]$response.StatusCode
                throw $errorResponse
            }
            if (-not $response.Headers.ETag.Tag) { throw 'Unconfirmed chunk.' }
            return @{ PartNumber = $Part.part_number; ETag = $response.Headers.ETag.Tag }
        } finally { $response.Dispose() }
    } finally { $content.Dispose() }
}

function New-HexiumHttpClient {
    $handler = [Net.Http.HttpClientHandler]::new()
    $handler.AllowAutoRedirect = $false
    [Net.Http.HttpClient]::new($handler)
}

function Publish-HexiumPackage($Release, [string]$File, [Security.SecureString]$PromptedToken) {
    $cfg = Get-HexiumConfig $Release
    if ($null -ne $PromptedToken) {
        $token = [Net.NetworkCredential]::new('', $PromptedToken).Password
    } else {
        $token = [Environment]::GetEnvironmentVariable('HEXIUM_AUTH_TOKEN', 'Process')
        if ([string]::IsNullOrWhiteSpace($token)) { $token = [Environment]::GetEnvironmentVariable('HEXIUM_AUTH_TOKEN', 'User') }
    }
    if ([string]::IsNullOrWhiteSpace($token)) { throw 'HEXIUM_AUTH_TOKEN is required.' }
    $client = New-HexiumHttpClient
    $submitting = $false
    $uuid = $null
    $stage = 'opening the release ZIP'
    try {
        $reader = [IO.BinaryReader]::new([IO.File]::OpenRead($File))
        try {
            $size = $reader.BaseStream.Length
            $stage = 'initiating the upload'
            $upload = Invoke-HexiumPost $client 'usermedia/initiate-upload/' @{filename = [IO.Path]::GetFileName($File); file_size_bytes = $size} $token
            $uuid = [guid]::Parse($upload.user_media.uuid).ToString()
            $stage = 'transferring the chunks'
            $parts = @(foreach ($part in ($upload.upload_urls | Sort-Object offset)) {
                if ($part.offset -ne $reader.BaseStream.Position -or $part.length -le 0 -or $part.length -gt ($size - $part.offset)) { throw 'Invalid upload range.' }
                Send-HexiumPart $client $part $reader
            })
            if (-not $parts.Count -or $reader.BaseStream.Position -ne $size) { throw 'Incomplete upload ranges.' }
        } finally { $reader.Dispose() }
        $stage = 'finalizing the upload'
        $null = Invoke-HexiumPost $client "usermedia/$uuid/finish-upload/" @{parts = $parts} $token
        $metadata = @{
            author_name = $cfg.Namespace
            communities = @($cfg.Community)
            community_categories = @{ valheim = $cfg.Categories[$Release.Package] }
            categories = @()
            has_nsfw_content = $false
            upload_uuid = $uuid
        }
        $submitting = $true
        $stage = 'submitting the package'
        $result = Invoke-HexiumPost $client 'submission/submit/' $metadata $token
        $stage = 'confirming public visibility'
        if ($result.hidden -ne $false -or 'valheim' -cnotin $result.available_communities.community.identifier) { throw 'Release visibility unconfirmed.' }
        Assert-RegistryVersion $result.package_version Hexium $Release.Namespace $Release.Package $Release.Version
        $public = Get-KratyrRegistryVersion Hexium $Release.Namespace $Release.Package $Release.Version
        if (-not $public -or $public.download_url -cne $result.package_version.download_url) { throw 'Public download unconfirmed.' }
        return $public.download_url
    } catch {
        $status = $_.Exception.Data['HexiumHttpStatus']
        $detail = if ($status -is [int]) { " (HTTP $status)" } else { '' }
        if ($uuid -and -not $submitting) {
            try { $null = Invoke-HexiumPost $client "usermedia/$uuid/abort-upload/" @{} $token } catch { }
        }
        # Never surface native HTTP diagnostics, response bodies, credentials, or signed part URLs.
        throw "Hexium upload unconfirmed. Stopped while ${stage}${detail}. Check the team and version status before retrying."
    } finally { $client.Dispose() }
}
