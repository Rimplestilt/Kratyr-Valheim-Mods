# Kratyr compatibility audit for Valheim 1.0.32

The updated pack loaded 89 plugins, opened a Steam lobby, entered the world, and saved. The November 30 BepInEx and Unity logs confirm Valheim 1.0.32, Unity 6000.0.85f2, and network version 42. The November 26 Unity log records Valheim 1.0.21 and network version 41. Keep the game version and Companions build aligned across hosts and clients.

The local build fixes the confirmed Companions health and breeding integration failures. Tweaks adds optional creature name composition. Unified Skills built successfully against 1.0.32 and its startup log registered skill hooks and ServerSync. Runtime verification of the new builds is pending.

## Compatibility matrix

| Area | Inspected versions | Verified scope |
| --- | --- | --- |
| Valheim native methods | 1.0.32 | Built all three projects against Steam's native assemblies. The contract runner resolved their compiled game method and field references. |
| Previous Valheim | 1.0.21 | Previous logs reproduce the Zephyrfit birth and growth conflict. Current hooks use the same native entry points and accept the older dependency contracts. A separate 1.0.21 game assembly was unavailable locally. |
| StarLevelSystem | 1.34.0 and 1.35.0 | Identical health correction, damage factor, and replacement egg hatch IL. Automated native and patched spawn shapes passed with both dependency sets on 1.0.32. |
| Zephyrfit Taming | 0.1.67 and 0.1.70 | Identical inspected health, spawn wrapper, approved pairing, and name presentation contracts. |
| Elite Creatures Reborn | 3.36.1 | Confirmed its `Character.GetHoverName` decorator and separate overhead style patch. |
| Epic Loot | 0.16.0 | Confirmed separate saved summon HP and damage effects. The local Companions HP bridge uses the installed HP adjustment when its active setter patch resolves. |
| MagicPlugin | Installed profile DLL and CFG | The summon factory assigns configured base HP to its prefab. Use the section for each summoned species when checking its base, including the Neck Totem. |
| ValPerfPatcher, LetMeTameYou, Balrond Extra Skills | 1.0.32, 0.1.1, 0.4.6 | Inspected their relevant breeding patches. ValPerfPatcher adds a `Procreate` prefix, LetMeTameYou observes it afterward, and Balrond observes `MakePregnant`. |
| Adventure Backpacks, Balrond SecondChance | 2.4.8, 1.0.18 | Native tombstone entry points resolve. Backpack movement bypass runs around loot transfer. SecondChance can suppress the first death while the player is downed. |
| Balrond Negative Skills and Jotunn | 0.1.2, 2.30.3 | Unified Skills found the skill storage field and registered the integration on 1.0.32. Companions compiled against the installed Jotunn reference. |

## Companions health and damage

The old health guards excluded both new dependency versions. Comparison of the installed and cached assemblies showed the actual health paths are identical. Native `Character.SetupMaxHealth` uses `GetMaxHealthBase() × level`, including the native world-level adjustment in `GetMaxHealthBase`. StarLevelSystem derives an external target from base and per-level attributes, compares it with the current maximum, and updates HP on the network owner. Zephyrfit keeps a saved base and cap, applies its sex factor to the base, and rescales current health on a change. For the common male health trait, the inspected factor is 1.10. Zephyrfit handles visual scale and the other sex traits separately.

Companions verifies the active health call sites and keeps the prefab zero-star HP, external scaled maximum and saved Kratyr contribution distinct. Following a verified external correction, it writes the composed maximum and restores the creature's original health percentage. Periodic refresh continues to use the recorded contribution across save, reload and network ownership changes. When an unsupported health path is detected, Kratyr pauses the affected bonus and keeps the external mod in control. The existing feedback recovery remains limited to saves with evidence of the old compounding behavior.

Epic Loot's `Character.SetMaxHealth` prefix reads the saved `el-msh` adjustment for qualifying blood and elemental magic summons. Its damage bonus uses a separate saved value. The health bridge uses the active prefix's multiplier when composing a maximum and removes that multiplier from inputs that already include it. MagicPlugin's configured prefab HP remains a baseline input. Summons use the existing summon-only progression and relationship settings. Natural tames keep the existing domestication, Taming, Leadership, Trust, Bond and per-prefab `StarScalingBlend` rules.

Native `Attack.ModifyDamage(HitData, float)` still calls `GetLevelDamageFactor()` once. StarLevelSystem replaces the getter's result, so the Companions capture sees its actual multiplier, including its configured per-level scale and saved modifier. A changed or bypassed capture skips the Kratyr damage addition.

## Live births, eggs and growth

Native `Procreation.Procreate` and `Growup.GrowUpdate` each contain one generic `Instantiate<GameObject>(GameObject, Vector3, Quaternion)` call in 1.0.32. Zephyrfit replaces them with `BearBirth.Spawn` and `PreserveAdultSex.Spawn`. Both warnings also appeared on 1.0.21. ValPerfPatcher's late breeding prefix and shutdown unpatches rebuild Harmony wrappers, which explains the original repeat messages.

Companions accepts the native spawn or its verified Zephyrfit wrapper after other transpilers run. The hook receives the returned child and the exact source component. It also supports both native egg paths and StarLevelSystem's replacement `EggHatch.Hatch` prefix. A missing or ambiguous spawn shape disables that hook and logs a status change once.

Zephyrfit can approve mating through an RPC and call `MakePregnant` outside `Procreate`. It exposes both approved participants during that call. Companions uses those two creatures for eligibility, shared-owner inheritance and breeder XP attribution. Vanilla supplies a count of nearby eligible partners, so the existing conservative agreement rule remains in use for that path. The spawn capture leaves the external star assignment in place. Egg metadata, juvenile progression, growth Trust and Bond transfer, and companion records use their existing save keys.

## Creature names in Tweaks

StarLevelSystem's prefix can skip native `Character.GetHoverName` and return a decorated cached name. Zephyrfit's `DeerHoverName.Postfix` then replaces the entire result with its localized Stag or Doe. Elite Creatures Reborn's `HoverNamePatch.Postfix` decorates the current result at the default Harmony priority. Zephyrfit's deer overwrite also uses default priority, making its relative position with ECR matter. StarLevelSystem separately writes its overhead label in `UIHudControl.UpdateHudForAllLevels`. Zephyrfit's later `EnemyHud.UpdateHuds` postfix attaches a glyph to the displayed name.

Tweaks supplies the selected species or player name to StarLevelSystem's existing modifier builder and leaves ECR's own decorator in the `GetHoverName` path. The option handles native tame hover text and StarLevelSystem's separate overhead text. Each update starts from a fresh decorated name, with glyph insertion handled by Zephyrfit. The changes are confined to presentation.

The installed Zephyrfit CFG and the supplemental `ZephyrfitTaming/server-presets` were inspected. The presets contain mount geometry and style settings. Zephyrfit gives deer distinct names and uses its native sex-rule and glyph APIs for other species, including boar, wolf, hare, Bjorn, lox, moose, Asksvin and configured additional tameables. The mod determines which of those display a glyph under their current sex rules.

The local `com.kratyr.tweaks.cfg` settings take effect after restart.

| Section | Key | Default |
| --- | --- | --- |
| Creature Name Compatibility | Enabled | true |
| Creature Name Compatibility | Mode | SexSpecific |

`SexSpecific` uses Stag or Doe for unnamed deer and retains the glyph for other eligible species or custom names. `SpeciesWithSex` uses the normal localized species name or the custom name with a glyph. `OriginalSpecies` uses the normal species name or custom name without a glyph. The feature is inactive when Zephyrfit is absent. StarLevelSystem and Elite Creatures Reborn are optional.

## Remaining patch audit

The three builds resolve compiled native game references without the Valheim10Compatibility-injected assembly. The startup log shows no injected legacy target selected for a Kratyr patch. Reflection-only integrations still need the runtime startup check in the copied profile.

- **Tombstones.** Native `TombStone.Setup(string, long)`, `Container.RPC_TakeAllResponse(long, bool)` and `InventoryGui.OnTakeAll()` match Tweaks. Adventure Backpacks still wraps inventory protection and handles its own equipment behavior. A successful SecondChance revive suppresses the native death and produces no grave for Tweaks to mark. Verify a later real death, quick loot, manual loot and backpack contents.
- **Skills and Taming.** Native `Skills.Load(ZPackage)`, `GetSkillFactor(SkillType)` and `GetSkillLevel(SkillType)` resolve. The current pack reports Balrond sync registration and Unified Skills' host RPC registration. Repeat the negative-skill, death-floor and provider tests at runtime with a host and client.
- **Companion ownership and recall.** Current source uses the native owner and ZDO methods and retains protocol 14, record keys and packet layouts. The log confirms protocol registration. Loan, recall, delayed ownership release and peer migration require runtime confirmation.
- **Summons.** Staff casting and restoration continue to use the native summon lifecycle and recorded caster. Check MagicPlugin and Epic Loot together using a summon with an active health effect, including a reload or transfer of network simulation.
- **Elite traits.** ECR's health setter computes a fresh level, biome and trait baseline. Its `Attack.ModifyDamage` postfix disarms decoys. Check wounded elite tames and decoys in the copied profile to cover the runtime interaction.

## Third-party issues for follow-up

| Mod | Current evidence and next check |
| --- | --- |
| Expand World Prefabs 1.69 | Companions 0.4.2 rewrites the two owner assignments before Expand World Prefabs can match them. Companions 0.4.3 runs its recall-bank guard after Expand World Prefabs and retains delayed assignment for ordinary ZDOs. Verify host and client handoff and recall. |
| SteadyFrame 1.3.6 and NetworkPerformanceSystem 1.19.0 | Both patches target the same send budget. Tweaks 0.2.1 uses the host's `[Compatibility]` `SendBudget` setting to select one. With `PreferSteadyFrame`, keep SteadyFrame's `Send boost` enabled. Restart after changing the selection. Early object delivery has its own switch. |
| Elite Creatures Pack 0.12.11 | Balrond Humanoid Randomizer clears the live vanilla skeleton weapon list before Elite Creatures Pack reads it. Tweaks 0.2.1 gives those three lookups access to Balrond's saved originals. Verify eight skeleton variants and the Crypt Executioner register and keep their weapons. |
| FarLands 1.6.1 | Its replicated vegetation and sector lookup code flags the current native signatures. `PlaceVegetation` takes `Vector2s`. `FindSectorObjects` takes `Vector2s` and `SimulationDistance`. Report reproducible far-vegetation or distant-object discrepancies with those signatures. |
| ValPerfPatcher 1.0.32 | Its walk and turn send optimization skipped the changed `ZSyncAnimation.SetFloat` shape. NetworkPerformanceSystem reports one successful idle-creature rewrite in the same method. An upstream repro with each mod alone can distinguish a native mismatch from their rewrite interaction. |
| ValheimCommunityPatch 0.48.0 | The cooking slot fix declines native `CookingStation.SetSlot(int, string, float, Status, bool, long)`. Native cooking slot writes remain active. Include the six-argument signature in the upstream report. |

## Verification

The release builds and companion rule executable passed. The automated contract runner exercises the compiled spawn matcher with vanilla, verified Zephyrfit wrapper and modeled downstream StarLevelSystem rewrite shapes. It also checks the native and replacement hatch, rejected ambiguous spawns, stat and naming call sites, and direct game references. Both dependency sets ran against 1.0.32. The runner accepts an alternate game root and dependency DLLs for 1.0.21 when available.

From the workspace root, after building all three projects, run the following with the .NET 11 SDK.

```powershell
$game = 'C:\Program Files (x86)\Steam\steamapps\common\Valheim'
$profile = Join-Path $env:APPDATA 'r2modmanPlus-local\Valheim\profiles\1.0-modded'
dotnet run --project Tests/CompatibilityContracts.csproj "-p:ProfileDir=$profile" -- "$game" "$profile"
dotnet build KratyrCompanions/Tests/RulesTests.csproj -c Release
.\KratyrCompanions\Tests\bin\Release\net48\RulesTests.exe
```

For in-game verification, copy the r2modman profile and use a test world and character. Replace each existing DLL once in the copied profile. The [Companions 0.4.3 DLL](KratyrCompanions/bin/Compatibility/KratyrCompanions.dll) and the [Tweaks 0.2.1 DLL](KratyrTweaks_v0.1.0_Source/bin/Release/net48/KratyrTweaks.dll) are the local compatibility builds. Keep the same Companions DLL on the host and each client.

1. **Startup.** Confirm active Zephyrfit, StarLevelSystem and Epic Loot health bridges, live birth, egg and growth capture, the selected naming mode, and companion RPC protocol 14. Exit once and check for repeated offspring warnings.
2. **Names.** Compare wild zero- and higher-star deer, both sexes, boar and a second configured species. Use an SLS modifier and an ECR mutation individually and together. Check custom names on tames, a second language, colors, glyphs, stars, health bars, hover status, and repeated HUD updates. Restart in each of the three modes and once with the feature disabled.
3. **Natural HP and damage.** Enable Companions' local `[Compatibility]` `LogCreatureInspection` and run `kratyr_inspect_creature` while looking at each target. Tame zero- and high-star creatures and compare the prefab and scaled baseline with the default and one per-prefab blend. Check a sex-trait pair. Wound each subject before changing its level or ownership and compare its health percentage. Compare repeated hits with the same attack and target.
4. **Ownership and recall.** Claim and release the same tame at different Taming levels, then loan and transfer it to a second player. Compare gameplay and network owners. Save, reload, use recall and teleport or move far enough to transfer network simulation. Check that max HP stays stable and saved Trust and personal Bond persist.
5. **Breeding.** Test same-owner and different-owner natural parents, a nearby unrelated tame, and the Zephyrfit approved-mating path. Confirm ownership, origin, breeder XP, assigned stars, juvenile stats and the adult record. Repeat with a marked egg, verify egg stack boundaries and hatch, save and reload before growth, and confirm the juvenile's Trust and health percentage carry forward.
6. **Summons.** Cast a MagicPlugin summon with and without Epic Loot summon gear, and compare its HP and damage. Test the separate summon bonuses, recast limits and restoration. Confirm a summon with configured breeding components remains ineligible for natural progression.
7. **Equipment and skills.** Recover equipped armor, weapon, shield and Adventure Backpack by interacting with your tombstone and with the manual Take All button. Verify backpack contents and occupied slots. Repeat after a SecondChance revive and after a real death. Compare Unified Skills negative levels, host sync, skill cap and Taming provider selection.
8. **Multiplayer and load.** Join a host with the copied pack, inspect a loaded group of creatures while moving and changing targets, and transfer simulation ownership between players. Compare frame time with name compatibility enabled and disabled using the existing ValPerfMonitor. Save and review both logs.
