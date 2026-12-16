# Kratyr Tweaks

Search game and mod controls in one menu, see which pieces improve comfort while building, and restore your equipped gear after recovering a tombstone. Customize the stamina and Eitr bars and choose which modpack fixes to enable.

## All Keybinds

Pause the game and choose **All Keybinds** below Quit. Search by action, key or mod. Filter by keyboard or controller, spot shared keys and rebind supported actions. Some actions intentionally share a key in different contexts.

Save named profiles, restore defaults for one action or a whole mod, and adjust the window width, text size and columns. Some mods need a restart before a changed binding takes effect.

## Compatibility and installation

The modpack fixes were developed against **Valheim 1.0.32** with **BepInExPack Valheim 5.4.2360**. BepInExPack is the only required dependency. Install on clients for the HUD tweaks. For multiplayer auto-equip and content compatibility fixes, install the same build on the host or dedicated server and participating clients.

## Configuration

### Comfort HUD

Equip a building tool to see your current comfort, shelter and contributing pieces. Search for "comfort" in the build menu. Each badge shows the piece's potential rating. Green means an improvement, grey means a tie or no shelter, and muted red means a stronger piece already counts. Hover a piece to see its potential gain. A lower-rated piece does not reduce your current comfort. A fire must be lit to count.

This client display uses the vanilla 10 m range and checks around your character. The game still handles Rested and comfort scoring. Adjust the panel, badges, search and refresh interval under [Comfort HUD]. If ComfortMe is enabled at startup, its HUD takes precedence. Restart after changing providers.

After first launch, edit `BepInEx/config/com.kratyr.tweaks.cfg`.

| HUD setting | Default | Effect |
| --- | --- | --- |
| `AlwaysShowStamina` | true | Keep the vanilla stamina bar visible while the HUD is active. Set to false for normal visibility. |
| `AlwaysShowEitr` | true | Keep the vanilla Eitr bar visible while the HUD is active and your maximum Eitr is above zero. Set to false for normal visibility. |

### Modpack compatibility

Use the host's `[Compatibility]` settings for the send budget. Restart after changing these settings. The fixes activate when the relevant mods are installed.

| Setting | Default | Effect |
| --- | --- | --- |
| `SendBudget` | `PreferNetworkPerformanceSystem` | Keep the adaptive send window when enabled. `PreferSteadyFrame` selects SteadyFrame's enabled portal send boost and keeps NPS's other networking features. `UseModSettings` lets both mods apply their own patches. SteadyFrame's early object delivery has its own setting. |
| `SkipMissingPapayonRecipes` | true | Skip cheese and fish fermenter recipes when Papayon ingredients or products are missing. |
| `TweakStatsShutdown` | true | Skip the Tweak Stats inventory refresh during world shutdown. |
| `FixFurnitureBlackMetal` | true | Use the vanilla BlackMetal item for FurnitureReborn's Blackmetal ingredient. |
| `FixEliteSkeletonWeapons` | true | Let Elite Creatures Pack read the original weapons saved by Balrond Humanoid Randomizer. |
| `FixMagicSupremacySeekerBroodLoot` | true | Resolve the Seeker Brood loot rule to the current vanilla prefab when present. |
| `RetryMagicSupremacyServingTray` | true | Retry adding tray foods when the item database copies its contents and the Feaster is available. |
| `FixBalrondFlooring` | true | Include nine Balrond Constructions tiles in Cartur's current shelter and rain settings. |
| `FixZephyrfitMountRegistry` | true | Support validated Zephyrfit mount registries above 256 species within the existing transfer limit. Report invalid host-generated entries and exclude them from the registry. Install on the host and clients for multiplayer. |

The local `[Creature Name Compatibility]` settings combine Zephyrfit's naming and sex presentation with StarLevelSystem and Elite Creatures Reborn modifiers. Choose `SexSpecific`, `SpeciesWithSex`, or `OriginalSpecies` and restart to apply.

### Boss loot

`[Boss Loot] LimitWeaponCopies` defaults to on. A weapon with one single-copy boss drop entry stays at one copy when stars multiply its quantity. Drop chances, multiple independent entries, per-player rewards and other loot stay unchanged. Use the same setting on the host and all clients.

### Portal pins and gear acquisition

`[Portal Pins] Enabled` marks player-built portals using their tags. Open the full map to refresh the shared portal list, including distant portals added, renamed, or removed by other players. The host and the player opening the map both need an updated Kratyr Tweaks for the shared list.

Enable `[Gear Auto Equip] Enabled` to equip newly acquired gear in empty slots as it enters your inventory. `EquipArmor` and `EquipAccessories` are enabled within that feature by default. `EquipHeldGear` is available separately and fills empty hands.

### Tombstone auto-equip

Set `Enabled = true` under `[Tombstone Auto Equip]` in the host's config. In single-player, use your local config.

| Setting | Default | Effect |
| --- | --- | --- |
| `Enabled` | false | Enable recovery of equipped gear from your own tombstone. |
| `RestoreWornGear` | true | Restore armor, capes, utility items and trinkets worn at death. |
| `RestoreHeldGear` | false | Restore weapons, shields and tools equipped at death. |
| `EquipCarryWeightGear` | true | Equip recovered carry-weight gear such as Megingjord when its slot is free. |
| `IncludeManualTakeAll` | true | Include the **Take All** button in an open tombstone. |

Settings sync from the host. Worn gear is recorded on graves created with the feature enabled. Auto-equip acts on gear that makes it into your inventory during recovery and leaves occupied slots alone. Players without a compatible build can still join and use vanilla recovery.

The tombstone settings were inspired by [Cartur's UI HUD](https://github.com/jekkle/cartur-ui-hud).

Development and documentation used AI assistance. Maintained by **liminalroar**.

Join the [Kratyr Discord](https://discord.gg/EtU3YtV97t) for releases and discussion.
