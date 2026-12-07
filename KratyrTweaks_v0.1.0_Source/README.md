# Kratyr Tweaks v0.2.3

A BepInEx 5 plugin for Valheim and .NET Framework 4.8. Includes HUD settings, host-controlled tombstone auto-equip, and optional modpack fixes. See the [modpack configuration](thunderstore/README.md#modpack-compatibility) for the send-budget selector and content fixes.

## Build and install on Windows

Requires the .NET SDK, .NET Framework 4.8 targeting pack (or NuGet access for SDK reference assemblies), Valheim, and a BepInEx-enabled profile. Close the game first. Open PowerShell in this source folder.

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -Install
```

Defaults to the Steam game directory `C:\Program Files (x86)\Steam\steamapps\common\Valheim` and the r2modman profile `1.0-modded`. To choose other locations:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -GameDir "D:\SteamLibrary\steamapps\common\Valheim" -ProfileDir "$env:APPDATA\r2modmanPlus-local\Valheim\profiles\1.0-TEST" -Install
```

Omit `-Install` to build only. The output is `bin\Release\net48\KratyrTweaks.dll`. The installer updates an existing copy in place. For a new manual installation, copy the DLL into `BepInEx\plugins\KratyrTweaks\` in the target profile. Keep one copy of the DLL in the profile. Restart the game after installing or updating.

## Configuration

On first launch BepInEx generates `BepInEx/config/com.kratyr.tweaks.cfg`:

```ini
[HUD]
AlwaysShowStamina = true
AlwaysShowEitr = true

[Tombstone Auto Equip]
Enabled = false
RestoreWornGear = true
RestoreHeldGear = false
EquipCarryWeightGear = true
IncludeManualTakeAll = true

[Creature Name Compatibility]
Enabled = true
Mode = SexSpecific
```

The HUD options default to enabled and are local to each player. Use F1 ConfigurationManager, if installed, to toggle them live.

Install 0.2.0 on the host or dedicated server and the players who want tombstone auto-equip. Set `Enabled = true` in the host's config. The host sends its settings to compatible clients on join and when a setting changes. Single-player worlds use the local config. Clients on a host without this feature retain vanilla recovery.

| Setting | Default | Effect |
| --- | --- | --- |
| `Enabled` | false | Enable auto-equip after picking up your own tombstone. |
| `RestoreWornGear` | true | Restore previously worn armor, capes, utility items and trinkets. |
| `RestoreHeldGear` | false | Restore previously equipped weapons, shields and tools. |
| `EquipCarryWeightGear` | true | Equip recovered carry-weight gear, such as Megingjord, when its slot is free. This also works for gear carried unequipped at death. |
| `IncludeManualTakeAll` | true | Apply the same settings to the **Take All** button in your open tombstone. |

Only non-stackable gear moved into your inventory during that pickup qualifies. Previously worn items take priority, and occupied slots keep their current items. Worn gear is recorded on graves created with auto-equip enabled. Older graves can still supply carry-weight gear. The recovery uses Valheim's equip calls and inventory capacity rules. Use one auto-equip implementation if you also run Cartur's UI HUD.

### Creature name compatibility

These settings are local and take effect after a restart. The feature uses Zephyrfit's localized names and glyphs. StarLevelSystem and Elite Creatures Reborn supply modifier decorations when installed and configured to show them. Set `Enabled = false` in this section to restore the installed mods' original naming behavior.

| Mode | Example | Display |
| --- | --- | --- |
| `SexSpecific` | Brutal Regenerating Stag | Uses Zephyrfit's distinct species names where available. Other species and custom-named creatures retain Zephyrfit's glyphs. |
| `SpeciesWithSex` | Brutal Regenerating Deer ♂ | Uses the localized species or player name with Zephyrfit's glyph. |
| `OriginalSpecies` | Brutal Regenerating Deer | Uses the localized species or player name. Creature names omit the sex glyph. |

Zephyrfit's sex rules still govern appearance, health, breeding and genetics. Its pregnancy information and mount HUD indicators remain available.

## Design

`Core/Plugin.cs` owns configuration and Harmony lifetime. `Features/HudVisibility.cs` installs low-priority postfixes on the vanilla stamina and Eitr HUD updates. Tombstone handling runs at death and loot transfer. Host settings use Valheim's routed RPCs and leave the join checks to the game and other mods.

The animator visibility mechanism is corroborated by the publicly documented/decompiled HUD patches in Valesthor's MIT-licensed HSE Manager (https://github.com/valesthor/HSE-Manager); this plugin uses its own implementation and does not depend on or include HSE Manager.

## Playtest checklist

- In `BepInEx/LogOutput.log`, confirm `Kratyr Tweaks 0.2.0: 2/2 HUD patches installed.`
- With nonzero maximum Eitr, let stamina and Eitr fully recover; both bars should remain visible.
- Toggle each option off separately using F1; allow the usual vanilla fade time.
- Hide the HUD using the vanilla shortcut; confirm the overall HUD stays hidden.
- Test with zero maximum Eitr, respawn, and world reload. Confirm the normal availability of the resource and its bar are preserved.
- With the host setting enabled, die wearing armor and holding a weapon and shield. Carry a spare helmet and an unequipped Megingjord. Check quick pickup and the manual **Take All** button separately.
- Repeat with a spare helmet equipped before looting, a full inventory, and another player's tombstone. Check that only recovered gear from your own tombstone can equip and occupied slots are preserved.
- Have a multiplayer client join with opposite local settings. Toggle the host settings and verify the client uses the host policy. Rejoin a host without Kratyr Tweaks and verify local settings cannot enable auto-equip there.
- If another mod overrides the same HUD animators, test with that feature disabled. Avoid enabling other always-visible HUD mods at the same time.

## Verification status

The Windows build script uses the installed Valheim and BepInEx assemblies. Use the startup log and checklist to verify the patches and their in-game behavior.
