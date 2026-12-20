# Changelog

## 0.4.3

- Station upgrades now connect from at least 12 metres away and need only a quarter of their usual spacing. Adjust both settings under Building. Longer existing ranges are preserved.

## 0.4.2

- Modded sounds such as willow trees and straw now follow the Master and SFX sliders when bundled with a separate copy of the game’s audio mixer. To opt out, disable the fix under Audio and restart Valheim.

## 0.4.1

- Chests stay open when you interact at the edge of the prompt range. Walk away to close them as usual. Toggle this under Containers in the Tweaks config.

## 0.4.0

- Open **All Keybinds** from the pause menu to search Valheim and mod controls, filter by device, find shared keys and edit supported bindings.
- Save and load named profiles. Restore defaults for one control, a section or all editable bindings.
- Customize the window, text size, columns and grouping. The menu remembers your layout and reuses visible rows for faster scrolling and filtering.

## 0.3.2

- See which pieces contribute to room comfort while building, compare upgrades and search for comfort pieces in the hammer menu. The HUD steps aside when ComfortMe is enabled.
- Reduced routine compatibility messages at startup.

## 0.3.0

- Starred bosses drop at most one copy of each single-reward weapon, including Skullcrusher. Materials, trophies and per-player rewards keep their usual quantities.
- Skip missing Papayon cheese and fish recipes so fermenters no longer substitute Wood.
- Prevent Tweak Stats from refreshing a closing inventory when leaving a world.

## 0.2.12

- Adventure Backpacks now keeps each bag's equipped bonus separate and refreshes carried weight after loading or saving bag contents. The configured contents weight multiplier still applies.

## 0.2.11

- Tamed bears use Zephyrfit’s coat inheritance when they grow up. Other growing tames keep their material seed and matching Balrond fur variant when both life stages support it.

## 0.2.9

- Nearby portal renames and removals update after a host map snapshot. Full map rebuilds index nearby pins for duplicate checks.
- Recovery refreshes equipment effects and recalculates maximum eitr, health and stamina after the gear settles, including eligible gear another pickup hook already equipped.
- Pickup auto-equip uses the native Valheim 1.0.32 inventory notification, with a fallback for the older signature.

## 0.2.8

- Refresh worn equipment bonuses after automatic pickup or tombstone equipping, including Epic Loot's equipment cache when available.

## 0.2.7

- Fixed a multiplayer join error with Zephyrfit Taming 0.1.71. The client waits for the network world and server peer before querying the mount registry.

## 0.2.6

- Opening the full map requests the current list of player-built portals from an updated host. Pins include portals built by other players, and reflect renames and removals since the last map refresh.

## 0.2.5

- Refresh owned portal pins when a portal is created, destroyed or renamed, or when the map loads. Idle map updates no longer poll the portal list.

## 0.2.4

- Mark your player-built portals on the map and minimap and remove their markers when the portals are destroyed.
- Add optional auto-equip for newly acquired armor, accessories and held gear. Equipment goes into empty slots.

## 0.2.3

- Install the Zephyrfit registry fix on the snapshot validator so Harmony can leave the original registry builder's exception filter intact.
- Log the accepted registry size and whether it includes Boar and Deer.

## 0.2.2

- Repair Zephyrfit's effective mount registry in large packs while preserving its species validation and transfer limit.

## 0.2.1

- Compose Zephyrfit's creature names with StarLevelSystem and Elite Creatures Reborn modifiers in hover text and overhead names.
- Add the local `Creature Name Compatibility` switch and the `SexSpecific`, `SpeciesWithSex`, and `OriginalSpecies` modes.
- Let the host choose between NetworkPerformanceSystem's adaptive send window and SteadyFrame's portal send boost when both are installed.
- Resolve FurnitureReborn's BlackMetal requirement and let Elite Creatures Pack reuse the skeleton weapons saved by Balrond Humanoid Randomizer.
- Resolve Magic Supremacy's Seeker Brood loot target and retry serving tray registration when the Feaster is present.
- Apply Cartur's Flooring settings to nine confirmed Balrond Constructions floor tiles.

## 0.2.0

- Add host-controlled auto-equip for gear recovered from your own tombstone.
- Add separate switches for worn gear, weapons and shields, carry-weight gear, and the manual Take All button.

## 0.1.1

- Package the client-side stamina and Eitr visibility options for Thunderstore.
- Document the Valheim 1.0.21 and BepInExPack Valheim 5.4.2360 compatibility baseline.
