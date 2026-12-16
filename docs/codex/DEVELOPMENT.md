# Developing Companions

Use Windows PowerShell at the Git root. [Status.ps1](Status.ps1) checks Git, source and local DLLs. The Valheim 1.0.32 baseline uses BepInExPack 5.4.2360. Check the actual pack and logs when mods change.

## Source guide

Paths below are relative to `KratyrCompanions/`. Many features use partial classes. Search the whole project for call sites.

| Area | Start here |
| --- | --- |
| Startup, patch registration, settings | `Core/Plugin.cs`, `Core/GameAccess.cs`, `Core/CompanionConfig.cs` |
| Claim, follow, loan, combat | `Core/CompanionState.cs`, `Networking/CompanionNetwork.cs`, `Networking/RosterIndex.cs` |
| Hold, movement, travel | `Networking/LeadershipOrders.cs`, `Networking/StaffGroundOrders.cs`, `Networking/FollowerTravel.cs`, `Patches/BehaviorPatches.cs`, `Patches/FollowerNavigation.cs` |
| Trust, Bond, moods and recovery | `Core/Loyalty.cs`, `Core/CompanionBond.cs`, `Core/CompanionMood.cs`, `Core/MoodRules.cs` |
| Classes and progression | `Core/PlayerClasses.cs`, `Core/SubclassProgress.cs`, `Core/AbilityProgression.cs`, `Networking/TrainingNetwork.cs`, `Core/TamedProgression.cs` |
| Integrations and sizing | `Patches/ProviderCompatibility.cs`, `Patches/ProgressionPatches.cs`, `Patches/ZephyrHealthBridge.cs`, `Core/MountProfiles.cs` |
| Creature Book, HUD and map | `UI/CompanionMenu.cs`, `UI/CreatureBook.cs`, `UI/OverviewControls.cs`, `UI/FollowerHud.cs`, `UI/FollowerMapPicker.cs` |
| Golems and items | `Artificer/ConstructWorkbench.cs`, `Artificer/ConstructAssembly.cs`, `Artificer/KitEditor.cs`, `Artificer/ModuleCatalog.cs`, `Artificer/AugmentCatalog.cs`, `Artificer/PersonalGolemStorage.cs` |
| Death, revival, currencies | `Networking/CompanionFading.cs`, `Networking/CompanionLoss.cs`, `Networking/SoulEssence.cs`, `Networking/GolemAugmentWallet.cs` |

Track the player issuing a command, claim owner, current handler or borrower, host and peer simulating the creature separately. Inspect the request, validation, apply and result paths. Check both saved and native AI state when movement differs from the UI. A ZDO is Valheim's replicated object record. Its network owner can change during play. Keep keys, enum values, RPC layouts and existing saves compatible. Review the protocol in `CompanionNetwork.cs` when changing the wire format.

For example, `SubclassProgress` stores fractional ranks in the character's `m_customData` and syncs selected values to the player ZDO. `CompanionState` reads creature ZDO keys. Check the project file for embedded defaults such as `CreatureLoyaltyTuning.csv` and `TamedCreatureStats.yaml`. Inspect actual runtime overrides before assuming defaults are active.

## Build and test locally

Use the .NET Framework 4.8 targeting pack and an SDK supporting the `net11.0` compatibility runner. The build reads Steam's managed assemblies, BepInEx, Harmony, Jotunn and YamlDotNet from the game and profile. The [build script](../../KratyrCompanions/build.ps1) checks paths. Set the following variables in one session.

```powershell
$ErrorActionPreference = 'Stop'
$gameDir = 'C:\Program Files (x86)\Steam\steamapps\common\Valheim'
$profileDir = "$env:APPDATA\com.kesomannen.gale\valheim\profiles\1.0-modded"
$dll = '.\KratyrCompanions\bin\Release\net48\KratyrCompanions.dll'
.\KratyrCompanions\build.ps1 -GameDir $gameDir -ProfileDir $profileDir
dotnet run --project .\KratyrCompanions\Tests\RulesTests.csproj -c Release
if ($LASTEXITCODE) { throw 'Rule checks failed' }
dotnet run --project .\Tests\CompatibilityContracts.csproj -c Release "-p:ProfileDir=$profileDir" -- $gameDir $profileDir --companions $dll
if ($LASTEXITCODE) { throw 'Compatibility checks failed' }
git diff --check
if ($LASTEXITCODE) { throw 'Review the diff' }
$testedHash = (Get-FileHash $dll).Hash
```

Add deterministic regression cases to `KratyrCompanions/Tests/RulesTests.cs`. Check its project file for linked sources and stubs. The root compatibility suite inspects game and plugin contracts. Neither suite simulates a full multiplayer session.

When installing a local test build, keep the plugin version in `Core/Plugin.cs`, `thunderstore/manifest.json` and the changelog aligned. Run in the same session after the checks above. This rebuilds and replaces the Gale DLL. Restart Valheim to load it.

```powershell
.\KratyrCompanions\build.ps1 -GameDir $gameDir -ProfileDir $profileDir -Install
$installed = @(Get-ChildItem "$profileDir\BepInEx\plugins" -Recurse -File -Filter KratyrCompanions.dll)
if ($installed.Count -ne 1 -or (Get-FileHash $installed[0].FullName).Hash -ne $testedHash) { throw 'Check installed DLL' }
```

## Diagnose in-game

- Gale log and configs are under `$profileDir\BepInEx` in `LogOutput.log` and `config`. Unity logs are `%USERPROFILE%\AppData\LocalLow\IronGate\Valheim\Player.log` and `Player-prev.log`. Check timestamps and the startup plugin versions first. The profile manager can display package metadata from an older release.
- Record who hosted, who handled the creature, which client saw the issue and the time. Compare logs from both sides. Keep raw logs local and redact secrets before quoting.
- Use backed-up characters and a copied world for destructive tests. Check reconnect, zone unload, ownership migration and optional mod presence. See the [compatibility audit](../../VALHEIM-1.0.32-COMPATIBILITY.md) and [manual scenarios](../../KratyrCompanions/Tests/) for historical cases.
