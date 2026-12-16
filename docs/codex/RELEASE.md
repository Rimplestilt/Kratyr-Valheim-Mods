# Single-mod release checklist

Read [root instructions](../../AGENTS.md), [Companions instructions](../../KratyrCompanions/AGENTS.md) and the [shared publisher guide](../../THUNDERSTORE.md). Run from the Git root. The shared scripts default to all mods, so scope commands explicitly.

1. Check both storefronts for `LiminalModding-Kratyr_Companions` in Valheim. Record the last public version on each and check pending Hexium moderation. If one is behind, determine whether a retry of an existing ZIP is needed.
2. For a new release, agree the version, align plugin and manifest, and condense local changelog entries since the last public release into one player-facing section. Preserve older published sections, the Discord invite, Valheim versions and package identifiers. Run [development checks](DEVELOPMENT.md). Review the actual changed files, including untracked sources.
3. Package once and preview the exact ZIP. Run the offline release tests with `.\Tests\ReleaseWorkflow.ps1` if changing publish tooling. Verify the ZIP contents, dependency checks, SHA-256 and playtests. No upload or Discord announcement occurs during preview.

```powershell
$project = 'KratyrCompanions'
$version = (Get-Content ".\$project\thunderstore\manifest.json" -Raw | ConvertFrom-Json).version_number
.\package-thunderstore.ps1 -Project $project
.\publish-thunderstore.ps1 -Project $project -Version $version -Platform Both -DryRun
.\publish-thunderstore.ps1 -Project $project -Version $version -Platform Both -DryRun -CheckRemote
```

4. Obtain explicit approval covering the exact mod, version and destinations. The following is a **live upload** in the same session. Use the approved platform only. Keep all tokens out of chat, command arguments, files and logs.

```powershell
.\publish-thunderstore.ps1 -Project $project -Version $version -Platform Both -Publish
```

Thunderstore uses TCLI and `TCLI_AUTH_TOKEN` or a masked terminal prompt. Entering the token confirms the displayed targets. A saved Thunderstore token uses Y/N. Both requires `HEXIUM_AUTH_TOKEN` for Hexium. A Hexium-only run can use `-PromptForHexiumToken`. The publisher carries forward existing Hexium FAQ files. Keep the exact ZIP in `dist` for retries.

5. Verify each version independently. Hexium may need manual approval under the LiminalModding team. A public 404 or unconfirmed upload can mean moderation is pending. Check privately before retrying. If a retry is necessary and authorized, use the same version and ZIP with only `-Platform Hexium` or `-Platform Thunderstore`. Never bump a version just to retry.
6. The shared workflow uses `KRATYR_DISCORD_WEBHOOK` and local receipts under `%LOCALAPPDATA%\Kratyr\release-announcements`. Confirm one message per mod version with only verified links. A retry can edit the existing message. Inspect uncertain delivery before taking action. Keep receipts private and intact.
7. Update GitHub with the release. Review `git status --short`, stage only intended paths, inspect `git diff --cached`, commit source, tests, docs and metadata, then push the release branch to `origin`. Verify `git rev-parse HEAD` against `git ls-remote origin refs/heads/main` when on main. GitHub Desktop is also fine. Record each store's outcome, Discord status, remote commit and any outstanding moderation in the handoff.
