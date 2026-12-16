# Kratyr releases on Thunderstore and Hexium

Run from the workspace root in Windows PowerShell with the .NET SDK and .NET Framework 4.8 reference assemblies available. Use Valheim **1.0.32** and a local profile with **BepInExPack Valheim 5.4.2360**. Companions also needs Jötunn in the build profile because its optional features compile against that API.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\package-thunderstore.ps1 -GameDir 'D:\SteamLibrary\steamapps\common\Valheim' -ProfileDir 'D:\ValheimProfiles\ReleaseTest'
```

The script builds all four projects by default. Use `-Project KratyrCompanions`, `-Project KratyrLegendarySkills`, `-Project KratyrTweaks`, or `-Project KratyrTaming` for one build. The manifest and ZIP version come from the compiled `BepInPlugin` attribute. Update the plugin version and the corresponding `thunderstore/CHANGELOG.md` for future releases. Review the resulting `dist/liminalroar-*.zip` files before running the shared publisher.

| Package | Required | Optional |
| --- | --- | --- |
| Kratyr Companions | BepInExPack | Jötunn 2.30.2 for Leadership and recall content. The package README lists the taming, feeding, and summon integrations. |
| Kratyr Legendary Skills | BepInExPack | Kratyr Companions, Balrond Extra Skills |
| Kratyr Tweaks | BepInExPack | None |
| Kratyr Taming | BepInExPack, Jötunn 2.30.3, YamlDotNet 16.3.1 | Companions, Legendary Skills, Balrond Extra Skills |

## Distribution review

- Each ZIP contains its plugin DLL under `BepInEx/plugins` and four root metadata files. BepInExPack supplies BepInEx and [HarmonyX](https://github.com/BepInEx/HarmonyX). The pack's [BepInEx fork](https://github.com/AzumattDev/BepInEx) and [Jötunn](https://github.com/Valheim-Modding/Jotunn) publish MIT licenses. Mono.Cecil comes from the local pack and is used only to read compiled metadata during packaging. These libraries are obtained separately.
- Legendary Skills implements negative skill progression, signed effects, and host settings sync in its own DLL. The README credits Balrond's original negative skill design.
- Companions embeds its creature loyalty tuning table and references base-game recall models at runtime. The release icons use the supplied Kratyr artwork at 256 × 256, with updated lettering for Legendary Skills. Verify publication rights for the supplied artwork before upload. The wide images are kept out of the ZIPs.

## Before uploading

- For Taming, use a clean profile without either legacy provider. Check that the standalone host starts and the trough builds with 12 Wood away from a workbench. Test a saddle, cargo, a jump and a reconnect. Verify catalog mode separately with a legacy provider. Keep personal YAML and world data out of the ZIP.

- Import each ZIP into a clean profile and check plugin startup on the compatibility baseline. Check Companions both with and without Jötunn, verify Companions group orders and Legendary Skills host sync with a host and client, and check both Tweaks HUD settings in-game.
- Select the team that owns the existing package. The Companions listing uses `LiminalModding`. Select **AI Generated** where available. The public READMEs disclose AI assistance. [Thunderstore global rules](https://wiki.thunderstore.io/moderation/global-rules)
- Keep metadata filenames case-sensitive and at the ZIP root. [Package requirements](https://wiki.thunderstore.io/mods/creating-a-package) · [BepInEx folder layout](https://wiki.thunderstore.io/mods/packaging-your-mods)

## Preview and publish

Use the root `publish-thunderstore.ps1` for both registries. Its default target is Thunderstore. Select `-Platform Hexium` for Hexium alone or `-Platform Both` for a coordinated release. The default project selection covers Companions, Legendary Skills, Tweaks, and Taming. Use `-Project` and `-Version` to select one exact ZIP.

If the Windows execution policy blocks local scripts, start a session from the workspace root with `powershell.exe -NoProfile -ExecutionPolicy Bypass` before using the commands below. Run `.\Tests\ReleaseWorkflow.ps1` in that session for offline regression checks with simulated registries and Discord.

```powershell
# Offline preview, including the reviewed build's SHA-256
.\publish-thunderstore.ps1 -DryRun -Platform Both

# Read-only registry, team, category, dependency, version and FAQ checks
.\publish-thunderstore.ps1 -DryRun -CheckRemote -Platform Both

# Independent read-only Discord credential check
.\publish-thunderstore.ps1 -TestWebhook

# After approval, choose one target selection
.\publish-thunderstore.ps1 -Publish -Platform Thunderstore
.\publish-thunderstore.ps1 -Publish -Platform Hexium
.\publish-thunderstore.ps1 -Publish -Platform Both

# Review the Hexium versions, then approve the batch with one masked team-token prompt
.\publish-thunderstore.ps1 -Publish -Platform Hexium -PromptForHexiumToken

# Retry just one destination with the same reviewed artifact
.\publish-thunderstore.ps1 -Publish -Platform Hexium -Project KratyrCompanions -Version 0.14.0
```

With `-PromptForHexiumToken`, review the displayed versions and submit the masked token to approve those releases on Hexium. Press Enter with a blank prompt to cancel. The token is held in memory for that run. For Thunderstore or Both, entering the masked Thunderstore token approves the displayed versions and destinations. A saved Thunderstore token uses a Y/N prompt instead. A blank response cancels the batch. Hexium-only runs with a saved credential retain the exact release confirmation. The publisher checks the public exact-version record before each upload. An active matching version is skipped. An unavailable registry, an inactive version, or an identity mismatch fails that target. Other selected targets can still complete. After an unconfirmed submission, inspect the listing and any pending moderation before retrying. Keep the reviewed ZIP in `dist` for retries.

**Thunderstore.** Create a service account under **Settings > Teams > LiminalModding > Service Accounts**. The publisher uses the existing TCLI configuration and `TCLI_AUTH_TOKEN` or a masked prompt. [TCLI publishing and authentication](https://github.com/thunderstore-io/thunderstore-cli/wiki)

**Hexium.** Supply the LiminalModding team token as `HEXIUM_AUTH_TOKEN` through the process environment or the publishing Windows account's User environment. The read-only preview checks the public team and package identities. Token authorization is checked by Hexium during an approved upload. Hexium supports TCLI's chunked submission protocol. TCLI 0.2.4 prefers a Windows User Thunderstore token over a process token, so the Hexium publisher uses the API directly. Only its control requests receive the Hexium bearer. [Hexium API](https://hexium.gg/api/docs/) · [TCLI credential lookup](https://github.com/thunderstore-io/thunderstore-cli/blob/1116dc7753c6ca89a8ade1da9a8532ba09e4be55/ThunderstoreCLI/Configuration/EnvironmentConfig.cs)

Thunderstore uses each project's `thunderstore/publish.toml`. Hexium uses the shared `hexium-publish.psd1`. The Thunderstore category `deep-north-update` maps to `Valheim 1.0`. Hexium currently has no equivalent for `ai-generated`, and the shared READMEs carry the disclosure. Each release also has these Hexium categories.

| Package | Additional Hexium categories |
| --- | --- |
| Companions | Taming, Creatures |
| Taming | Taming, Creatures |
| Legendary Skills | Skill, Progression |
| Tweaks | Quality of Life, User Interface |

The publisher checks the pinned dependency strings from the actual ZIP on each selected registry. Hexium supplies BepInExPack for Valheim and documents that it strips that dependency on upload. The original manifest stays in the reviewed ZIP. Optional integrations remain documented in the README. [Hexium packaging and dependencies](https://hexium.gg/packaging)

**FAQ preservation.** For Companions and Taming, Hexium staging points the README recommendation to the other mod on Hexium and leaves the original Thunderstore ZIP untouched. For subsequent Hexium uploads, the publisher reads the latest public package archive and carries its entire `faq/` tree, including `faq/.order.json`, into a temporary copy when needed. A failed fetch, corrupt archive, identity mismatch or FAQ path conflict stops that upload. The DLL, assets and remaining shared documents come from the reviewed ZIP. The remote dry run performs the same staging and prints its SHA-256. Coordinate web FAQ edits with uploads so changes are saved before staging begins. [Hexium FAQ packaging](https://hexium.gg/packaging)

## GitHub source

For each mod update, commit the release source, tests, and package metadata, including its changelog. Push to the configured GitHub repository and verify the remote branch points to the release commit.

## Discord announcements

Run under the same publishing Windows account for each release. The publisher reads `KRATYR_DISCORD_WEBHOOK` from the process, then the Windows User environment. It takes the changelog, supported Valheim versions, and Discord invite check from the packaged files. It collects confirmed download links after the selected targets finish, checks the other platform for single-target uploads, and sends one embed with mentions disabled. A partial success can announce the confirmed download. A later successful retry can add the second link by editing the same message.

Keep the version receipts in `%LOCALAPPDATA%\Kratyr\release-announcements`. New success receipts record the Discord message ID and included platforms. A run that finds only existing versions can update a recorded announcement. It skips creating a historical announcement. Discord failures leave the registry results intact. A pending receipt (`P`) marks uncertain delivery, and `PR` records rejection. Inspect the channel and receipt before intervening.

Older successful receipts contain only `PS`. To update one, copy the original Discord message ID and use the approved single-project command with `-DiscordMessageId <id>` and the exact `-Version`. The publisher verifies the original embed's release page and download URL via the same webhook before attaching the ID and editing. Without the ID, the old receipt continues to block duplicate posts.

Use the Gale profile at `%APPDATA%\com.kesomannen.gale\valheim\profiles\1.0-modded` for local tests. Install the test DLL in the existing plugin folder and leave package metadata to Gale. After publishing, update the packages through Gale when the new versions appear.
