# Kratyr release workflow

For a new Companions chat, start with [the development handoff](docs/codex/README.md) and check current local changes before editing. Refresh local project memory (`docs/codex/MEMORY.md`) after significant changes or releases. Keep secrets and personal data out of these notes.

Install local Valheim test builds in the `1.0-modded` Gale profile at `%APPDATA%\com.kesomannen.gale\valheim\profiles\1.0-modded`. Use its `BepInEx\LogOutput.log` for diagnostics. The `Artificer-Dev` profile is discontinued.

Use the root [Thunderstore and Hexium workflow](THUNDERSTORE.md) for Companions, Legendary Skills, Tweaks, and Taming. Preserve the `LiminalModding` namespace, existing package names, and plugin GUIDs.

- Update the plugin version and the matching version section of its `thunderstore/CHANGELOG.md`. Keep the Kratyr Discord invite and documented Valheim versions in each packaged `thunderstore/README.md`.
- Before packaging an upload, check the last version of that mod uploaded to Thunderstore or Hexium. Fold all changes since that version, including intervening local test builds, into one concise, player-facing section under the new version in `thunderstore/CHANGELOG.md`. Group related changes, describe their final behavior, and preserve earlier uploaded release entries.
- Build with `package-thunderstore.ps1`, then preview the exact ZIPs with `publish-thunderstore.ps1 -DryRun`. Builds and previews have no publication or announcement effects.
- Obtain explicit authorization for the target versions and platforms before running `publish-thunderstore.ps1 -Publish`. Use `-Platform Thunderstore`, `Hexium`, or `Both`. The shared flow announces confirmed downloads and can edit the original message after a retry.
- Read `KRATYR_DISCORD_WEBHOOK` at runtime from the process environment, then the Windows User environment. Run under the publishing Windows account so its User settings and local announcement receipts are available. The standalone `-TestWebhook` checks the credential without posting.
- For each mod release, commit the corresponding source, package metadata, changelog, and tests to Git and push to the configured GitHub repository. Verify the remote commit.
- For a terminal Thunderstore upload, entering the masked token approves the displayed versions and destinations. With a saved token, confirm with Y. Supply the Hexium team credential through `HEXIUM_AUTH_TOKEN` or the Hexium-only `-PromptForHexiumToken` masked prompt. Keep webhook URLs, tokens, raw request diagnostics, and local receipts out of source and packages. Discord failures are warnings after a successful upload. If delivery is uncertain, inspect the channel and receipt before taking any further action.
