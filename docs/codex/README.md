# Kratyr Companions handoff

Open the **Kratyr-Valheim-Mods** Git checkout as the Codex workspace. On the development PC it lives under `%USERPROFILE%\Documents`. The sibling `Liminal-valheim-mods` contains an older source copy and separate planning material. Check `git rev-parse --show-toplevel` before editing.

## Start a new conversation

Paste this into a new Codex chat and add the task.

> Continue Kratyr Companions. Read AGENTS.md, KratyrCompanions/AGENTS.md and docs/codex/README.md. Read the handoff notes and run the read-only status check. Preserve local work. Use Gale for local tests. Only publish or push when I authorize a release. My task is ...

1. The local `MEMORY.md` file records decisions, local builds and what still needs live testing when available. Keep it outside source control. No previous chat or private Codex database is required.
2. [Development](DEVELOPMENT.md) maps gameplay to source and covers builds, tests, logs and multiplayer checks.
3. [Publishing](RELEASE.md) gives the single-mod commands and recovery steps. [Full release workflow](../../THUNDERSTORE.md) covers all four packages.
4. [Player guide](../../KratyrCompanions/thunderstore/README.md) and [changelog](../../KratyrCompanions/thunderstore/CHANGELOG.md) describe shipped features and local changes. The older project README and dated playtests contain historical versions.

From the Git root in Windows PowerShell, run this read-only check. It reads plugin metadata without loading the mods into Valheim. It does not check storefronts.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\docs\codex\Status.ps1
```

The command above applies the execution policy to that one process. For the other local scripts, if Windows blocks execution, use the temporary PowerShell session described in the [publisher guide](../../THUNDERSTORE.md#preview-and-publish).

## Keep this useful

When handing off significant work, refresh MEMORY.md with the latest local build, tests, unresolved issues and last confirmed release. Keep routine feature history in the changelog. Compare these notes against current source, Git status, installed DLLs and the actual startup log. A newer file on disk takes effect after restarting the game.

Keep private logs, world saves, credentials, receipts, personal chat exports and Codex databases outside this folder. Safe project notes can travel with the source once committed. A fresh clone only contains committed and pushed work.
