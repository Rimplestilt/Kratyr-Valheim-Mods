#Requires -Version 5.1
# Offline regression checks. HTTP and Discord transports are replaced inside the module scope.
$ErrorActionPreference = 'Stop'
Import-Module (Join-Path (Split-Path $PSScriptRoot) 'Kratyr.Release.psm1') -Force
$work = Join-Path ([IO.Path]::GetTempPath()) ("Kratyr-test-" + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($work)
try {
    & (Get-Module Kratyr.Release) {
        param($work, $root)
        . (Join-Path $root 'Kratyr.Registry.ps1')
        . (Join-Path $root 'Kratyr.Hexium.ps1')
        function Assert($Condition, $Label) { if (-not $Condition) { throw "Failed: $Label" } }
        function Write-Zip($Path, $Files) {
            $zip = [IO.Compression.ZipFile]::Open($Path, 'Create')
            try {
                foreach ($name in $Files.Keys) {
                    $entry = $zip.CreateEntry($name).Open()
                    try { $bytes = $Files[$name]; $entry.Write($bytes, 0, $bytes.Length) } finally { $entry.Dispose() }
                }
            } finally { $zip.Dispose() }
        }
        # Exercise the real store copy without building or publishing any binaries.
        $invite = 'https://discord.gg/EtU3YtV97t'
        foreach ($project in 'KratyrCompanions','KratyrTaming','KratyrTweaks','KratyrLegendarySkills') {
            $dir = Join-Path $root "$project/thunderstore"
            $manifest = [IO.File]::ReadAllText((Join-Path $dir 'manifest.json')) | ConvertFrom-Json
            $readme = [IO.File]::ReadAllText((Join-Path $dir 'README.md'))
            Assert ($manifest.website_url -ceq $invite -and $readme.Contains("]($invite)")) "$project Discord links"
            Assert ($readme.Contains('**Valheim ') -and $manifest.description.Length -le 250) "$project listing metadata"
            $partner = switch ($project) {
                'KratyrCompanions' {'Kratyr_Taming'}
                'KratyrTaming' {'Kratyr_Companions'}
            }
            if (!$partner) { continue }
            $intro = $readme -split '\r?\n\r?\n'
            $source = "https://thunderstore.io/c/valheim/p/LiminalModding/$partner/"
            $target = "https://valheim.hexium.gg/mods/LiminalModding/$partner"
            Assert ($intro[1] -notmatch 'highly recommend' -and $manifest.description -notmatch 'highly recommend' -and
                $intro[2].Contains($source) -and $intro[2].Contains('highly recommend')) "$project recommendation follows opening"
            $copy = Join-Path $work "$project-copy.zip"
            Write-Zip $copy @{'README.md'=[Text.Encoding]::UTF8.GetBytes($readme)}
            $converted = Set-HexiumRecommendation @{Package=$manifest.name;PackagePath='original'} $copy $work
            $archive = [IO.Compression.ZipFile]::OpenRead($converted)
            try { $hex = Read-ReleaseEntry $archive 'README.md' } finally { $archive.Dispose() }
            Assert ($hex -ceq $readme.Replace($source,$target)) "$project Hexium changes only the partner link"
        }
        $name = 'Kratyr_Companions'
        $version = '1.2.3'
        $public = @{
            namespace = 'LiminalModding'; name = $name; version_number = $version
            full_name = "LiminalModding-$name-$version"; is_active = $true
            download_url = "https://cdn.hexium.gg/upload/123/$version.zip"
        }
        $build = Join-Path $work 'build.zip'
        $release = [pscustomobject]@{
            PackagePath = $build; Namespace = $public.namespace; Package = $name; Version = $version
            Identity = $public.full_name; Title = 'Fixture'; Changelog = 'Fixture changes'
            Page = "https://thunderstore.io/c/valheim/p/LiminalModding/$name/v/$version/"
            Download = "https://thunderstore.io/package/download/LiminalModding/$name/$version/"
        }
        $utf8 = [Text.Encoding]::UTF8
        $files = @{
            'manifest.json' = $utf8.GetBytes('{"name":"Kratyr_Companions","version_number":"1.2.3"}')
            'BepInEx/plugins/test.dll' = [byte[]](0,255,13,20); 'README.md' = $utf8.GetBytes('[Taming](https://thunderstore.io/c/valheim/p/LiminalModding/Kratyr_Taming/)')
            'CHANGELOG.md' = $utf8.GetBytes('Changes'); 'icon.png' = [byte[]](1,2,3)
        }
        $faq = @{'faq/Topic/page.md' = [byte[]](239,187,191,35,13,10); 'faq/.order.json' = $utf8.GetBytes('["Topic/page.md"]')}
        Write-Zip $build $files
        $old = Join-Path $work 'old.zip'
        $remoteFiles = $faq.Clone()
        $remoteFiles['unrelated.dll'] = [byte[]](9)
        Write-Zip $old $remoteFiles
        $zip = [IO.Compression.ZipFile]::OpenRead($old)
        try { $staged = Copy-HexiumFaq $zip $build (Join-Path $work 'staged.zip') } finally { $zip.Dispose() }
        $zip = [IO.Compression.ZipFile]::OpenRead($staged)
        try {
            $expected = $files + $faq
            Assert ($zip.Entries.Count -eq $expected.Count) 'Only original files plus FAQ are staged'
            foreach ($key in $expected.Keys) {
                $reader = [IO.BinaryReader]::new($zip.GetEntry($key).Open())
                try { $actual = $reader.ReadBytes($expected[$key].Length + 1) } finally { $reader.Dispose() }
                Assert ([Convert]::ToBase64String($actual) -ceq [Convert]::ToBase64String($expected[$key])) "Byte identity of $key"
            }
        } finally { $zip.Dispose() }

        $linked = Set-HexiumRecommendation $release $staged $work
        $zip = [IO.Compression.ZipFile]::OpenRead($linked)
        try {
            Assert ((Read-ReleaseEntry $zip 'README.md') -ceq '[Taming](https://valheim.hexium.gg/mods/LiminalModding/Kratyr_Taming)') 'Store-specific recommendation'
            Assert ($null -ne $zip.GetEntry('faq/.order.json')) 'FAQ retained with recommendation'
        } finally { $zip.Dispose() }
        $zip = [IO.Compression.ZipFile]::OpenRead($build)
        try { Assert ((Read-ReleaseEntry $zip 'README.md').Contains('thunderstore.io')) 'Original ZIP retained' } finally { $zip.Dispose() }

        # Exercise the real chunk request builder with an in-memory client and synthetic responses.
        $calls = [Collections.Generic.List[string]]::new()
        $state = @{ reject = $false; hidden = $false; seenBytes = 0 }
        $fixtureToken = 'fixture-credential'
        function New-ResponseTask($Body) {
            $response = [Net.Http.HttpResponseMessage]::new([Net.HttpStatusCode]::OK)
            $response.Content = [Net.Http.StringContent]::new(($Body | ConvertTo-Json -Depth 6))
            $response.Headers.ETag = [Net.Http.Headers.EntityTagHeaderValue]::new('"fixture"')
            $completion = [Threading.Tasks.TaskCompletionSource[Net.Http.HttpResponseMessage]]::new()
            $completion.SetResult($response)
            $completion.Task
        }
        function New-HexiumHttpClient {
            $mock = [pscustomobject]@{}
            $mock | Add-Member ScriptMethod SendAsync {
                param($request)
                $url = $request.RequestUri
                Assert ($url.Host -ceq 'valheim.hexium.gg') 'Control host'
                Assert ($request.Headers.Authorization.ToString() -ceq "Bearer $fixtureToken") 'Isolated Hexium bearer'
                $data = $request.Content.ReadAsStringAsync().Result | ConvertFrom-Json
                $calls.Add($url.Segments[-1].TrimEnd('/'))
                switch ($calls[$calls.Count - 1]) {
                    'initiate-upload' {
                        $size = $data.file_size_bytes
                        return New-ResponseTask @{
                            user_media = @{uuid = 'c248e86d-c263-41a5-ab33-44f8508c671c'}
                            upload_urls = @(
                                @{part_number=2; offset=8; length=$size-8; url='https://storage.invalid/part2'}
                                @{part_number=1; offset=0; length=8; url='https://storage.invalid/part1'}
                            )
                        }
                    }
                    'finish-upload' {
                        Assert ($data.parts.Count -eq 2 -and $data.parts[1].PartNumber -eq 2 -and $data.parts[0].ETag -ceq '"fixture"') 'Chunk completion metadata'
                        return New-ResponseTask @{}
                    }
                    'submit' {
                        Assert ($data.author_name -ceq 'LiminalModding' -and $data.communities[0] -ceq 'valheim') 'Submission identity'
                        Assert ('Valheim 1.0' -cin $data.community_categories.valheim) 'Submission categories'
                        return New-ResponseTask @{ hidden=$state.hidden; available_communities=@(@{community=@{identifier='valheim'}}); package_version=$public }
                    }
                    'abort-upload' { return New-ResponseTask @{} }
                    default { throw 'Unexpected HTTP request.' }
                }
            }
            $mock | Add-Member ScriptMethod PutAsync {
                param($url,$content)
                if ($state.reject) { throw 'Sensitive diagnostic fixture-credential' }
                $bytes = $content.ReadAsByteArrayAsync().Result
                $md5 = [Security.Cryptography.MD5]::Create()
                try { Assert ([Convert]::ToBase64String($content.Headers.ContentMD5) -ceq [Convert]::ToBase64String($md5.ComputeHash($bytes))) 'Chunk checksum' }
                finally { $md5.Dispose() }
                $state.seenBytes += $bytes.Length
                New-ResponseTask @{}
            }
            $mock | Add-Member ScriptMethod Dispose {}
            $mock
        }
        function Get-KratyrRegistryVersion { return $public }
        $previousToken = $env:HEXIUM_AUTH_TOKEN
        try {
            $env:HEXIUM_AUTH_TOKEN = $fixtureToken
            $link = Publish-HexiumPackage $release $staged
            Assert ($link -ceq $public.download_url -and $state.seenBytes -eq (Get-Item $staged).Length) 'Confirmed full Hexium transfer'
            Assert (($calls -join ',') -ceq 'initiate-upload,finish-upload,submit') 'Submission order'
            foreach ($case in 'hidden', 'reject') {
                $state[$case] = $true
                $failure = $null
                try { Publish-HexiumPackage $release $staged } catch { $failure = $_.Exception.Message }
                Assert ($failure -like 'Hexium upload unconfirmed.*' -and -not $failure.Contains($fixtureToken)) "No success or raw diagnostics for $case"
                $state[$case] = $false
            }
            Assert ($calls[$calls.Count - 1] -ceq 'abort-upload') 'Incomplete chunk upload aborted'
            $env:HEXIUM_AUTH_TOKEN = 'different-environment-fixture'
            $entered = ConvertTo-SecureString $fixtureToken -AsPlainText -Force
            try {
                $link = Publish-HexiumPackage $release $staged $entered
                Assert ($link -ceq $public.download_url -and $env:HEXIUM_AUTH_TOKEN -ceq 'different-environment-fixture') 'Masked token takes precedence and stays out of the environment'
            } finally { $entered.Dispose() }
        } finally { $env:HEXIUM_AUTH_TOKEN = $previousToken }

        function Get-KratyrReceiptDirectory { return $work }
        function Get-KratyrWebhookUri { return [uri]'https://discord.invalid/fixture' }
        function Get-ThunderstoreReleaseIcon { return }
        $discord = [Collections.Generic.List[string]]::new()
        function Invoke-DiscordWebhook($Webhook, $Payload, $MessageId) {
            $op = if (-not $Payload) { 'GET' } elseif ($MessageId) { 'PATCH' } else { 'POST' }
            $discord.Add($op)
            if ($op -eq 'PATCH') {
                Assert ($MessageId -ceq '123' -and $Payload.embeds[0].description.Contains($public.download_url)) 'Edit exact message with second link'
            }
            if ($op -eq 'POST') {
                Assert (-not $Payload.embeds[0].description.Contains('Hexium')) 'Initial message only claims successful destination'
            }
            return @{Confirmed=$true; MessageId='123'; Embeds=@(@{url=$release.Page; description="ZIP ($($release.Download))"})}
        }
        $links = @{Thunderstore=$release.Download}
        Send-KratyrReleaseAnnouncement $release $links -ExistingOnly
        Assert ($discord.Count -eq 0) 'No announcement of a previous release without a receipt'
        Send-KratyrReleaseAnnouncement $release $links
        $links.Hexium = $public.download_url
        Send-KratyrReleaseAnnouncement $release $links
        Send-KratyrReleaseAnnouncement $release $links -ExistingOnly
        Assert (($discord -join ',') -ceq 'POST,PATCH') 'Retries edit once and never post twice'
        $receipt = Join-Path $work "$($release.Identity).receipt"
        foreach ($status in 'P', 'PR', 'PS') {
            [IO.File]::WriteAllText($receipt, $status)
            Send-KratyrReleaseAnnouncement $release $links
        }
        Assert ($discord.Count -eq 2) 'Uncertain and legacy receipts block duplicate sends'
        Send-KratyrReleaseAnnouncement $release $links -ExistingOnly -LegacyMessageId '123'
        Assert (($discord -join ',') -ceq 'POST,PATCH,GET,PATCH') 'Verified legacy receipt edits the original post'

        & {
            # Simulate one registry failing, retrying it alone, then repeating the entire selection.
            $registries = @{ Thunderstore = $false; Hexium = $false }
            $uploadAttempts = [Collections.Generic.List[string]]::new()
            $announcements = [Collections.Generic.List[string]]::new()
            function Test-KratyrRegistry {}
            function New-HexiumPackage { return $build }
            function Get-KratyrRegistryVersion($platform) {
                if ($registries[$platform]) { return @{ download_url = $links[$platform] } }
            }
            function Publish-ThunderstorePackage {
                $registries.Thunderstore = $true
                $uploadAttempts.Add('Thunderstore')
                return $release.Download
            }
            function Publish-HexiumPackage {
                $uploadAttempts.Add('Hexium')
                if ($uploadAttempts.Count -eq 2) { throw 'Fixture failure.' }
                $registries.Hexium = $true
                return $public.download_url
            }
            function Send-KratyrReleaseAnnouncement($release, $downloads, [switch]$ExistingOnly, $LegacyMessageId) {
                $announcements.Add((@($downloads.Keys | Sort-Object) -join '+') + "/$ExistingOnly")
            }
            $targets = 'Thunderstore', 'Hexium'
            $null = Invoke-KratyrRelease $release $targets $false
            Assert ($uploadAttempts.Count -eq 0 -and $announcements.Count -eq 0) 'Read-only mode'
            $failed = @(Invoke-KratyrRelease $release $targets $true)
            Assert ($failed.Count -eq 1 -and $failed[0] -ceq "Hexium/$($release.Identity)") 'Partial failure is returned'
            $failed = @(Invoke-KratyrRelease $release 'Hexium' $true)
            Assert ($failed.Count -eq 0) 'Independent retry succeeds'
            $null = Invoke-KratyrRelease $release $targets $true
            Assert (($uploadAttempts -join ',') -ceq 'Thunderstore,Hexium,Hexium') 'Existing versions never re-uploaded'
            Assert (($announcements -join ',') -ceq 'Thunderstore/False,Hexium+Thunderstore/False,Hexium+Thunderstore/True') 'Only verified platforms reported across retries'
        }
    } $work (Split-Path $PSScriptRoot)
    Write-Host 'Offline release workflow checks passed.'
} finally {
    foreach ($file in [IO.Directory]::EnumerateFiles($work)) { [IO.File]::Delete($file) }
    [IO.Directory]::Delete($work)
}
