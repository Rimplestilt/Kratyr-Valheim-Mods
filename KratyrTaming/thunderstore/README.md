# Kratyr Taming

**For the full experience, we highly recommend installing [Kratyr Companions](https://thunderstore.io/c/valheim/p/LiminalModding/Kratyr_Companions/) alongside this mod.** Train your mounts, see how their attributes affect riding, and use the Command Staff to direct your companions. Kratyr Taming also works on its own.

Tame a wolf, raise a herd or take a saddled boar exploring. Kratyr adds diets, breeding, feeding troughs and ground riding for eligible Valheim creatures and compatible creatures from other mods.

Join the [Kratyr Discord](https://discord.gg/YzpbN4sZ) for help and releases.

## Installation

This release targets **Valheim 1.0.32**. Install **BepInExPack Valheim 5.4.2360**, **Jötunn 2.30.3** and **ValheimModding YamlDotNet 16.3.1**. Use the same Taming version and skill provider on every client and the host or dedicated server. For a manual installation, merge the ZIP's BepInEx folder into the Valheim installation after installing the dependencies.

**Already using Zephyrfit Taming or LetMeTameYou?** Read the migration section below first. While either is loaded, Kratyr Taming stays in catalog mode to avoid two mods managing the same creatures. The new taming rules, riding and trough require active mode.

On a fresh installation, expanded taming and ground riding are enabled by default. The host generates the configuration on first use.

## Tame and feed a creature

Check the creature's hover information for suitable food. Drop food within reach, move away and give the animal time to calm down. Wild food and food after taming can differ. A wild Neck accepts raw fish or raspberries. A tame Neck wants raw fish. Many hostile creatures prefer cooked meats.

Build **Kratyr Feeding Trough** with the hammer under **Misc**, **Storage** or **Furniture**. It costs **12 Wood** and requires no workbench. The trough takes up about 1.6 by 0.8 metres. Fill the eight slots, close the inventory and leave a clear path for hungry creatures. Each meal uses one item. Wild creatures can also eat from it, so place it away from visitors you do not want to tame. Equip the standard hammer and run `kt_trough` in the console to check recipe availability.

Eligible animals have persistent male and female markers. Feed compatible adults, keep them healthy and calm and leave room for young. Some species lay eggs. Tamed offspring stay tame as they grow.

## Your first ride

Craft a **Makeshift Saddle** at a level 2 workbench with four Deer Hide, six Leather Scraps, four Wood and one Copper bar. Put it on the hotbar, aim at a tamed adult Boar or Wolf and use the item. Larger or upright creatures may need other equipment. Lox use Kratyr saddles. If your Lox already wears a vanilla saddle, remove it through Creature Book > Mount or use `kt_unfit` without Companions. Asksvin keep their native saddles.

**Mount placements** are included for 35 creatures and compatible variants. Optional creatures only load when installed. Custom host placements take priority over bundled defaults.

**Mount Lab** is an optional fitting editor for local hosts. Set `MountFitLab = true` under `[Development]`, restart Valheim and use `ktf help` in a locally hosted world. Save fit stores a local preset. Review staged edits before applying them to the host.

| Default control | Action |
| --- | --- |
| Shift + E on a saddled creature | Mount from the body |
| Shift + E while mounted | Switch Manual and Auto |
| Ctrl + E while mounted | Dismount |
| Ctrl + E or Alt + E on foot | Open the targeted creature’s saddlebags |
| Space | Jump if the mount has enough stamina |
| R | Toggle auto-sprint |
| Alt + E while mounted | Open fitted saddlebags |
| Left Alt + Y or U | Ask a compatible mount for its primary or secondary attack |
| E while mounted | Interact with the targeted object. With no usable target, the Command Staff marks or unmarks your mount. |

With Companions 0.32.0, eligible managed summons and golems use their original creature's riding profile and independent rolls. Fit normal gear, then use Shift + E. Dismissing or reclaiming the creature drops its gear at its position. Use Ctrl + E to dismount above the seat when clear. A ground exit is used if necessary.

### Riding balance v3

New hosts start with v3. On existing worlds, add `balanceVersion: 3` under `riding` in `KratyrTaming/Mounts.yaml` on the host. Set it to 0 for the previous curves. Keep all peers on the same Taming release. A creature keeps its individual rolls when the host changes balance.

Player and creature Riding improve ground movement together. Jump height and stamina cost vary independently. Agility reduces jump cost, Endurance and Riding help with swimming, and Fortitude reduces drowning damage. Adult Necks specialize in river travel when their skeleton supports a safe saddle fit. The safe distance shown in the Creature Book reserves a quarter of a full bar in still water.

**Seats** affect ground handling. Makeshift saddles and carriers reduce speed by 7%. Wayfarer is neutral and Mistbound adds 4%. Craft the three grades at Workbench 2, Forge 2 and Black Forge 1 respectively. All seats have 20 cloth colors. New matching bags hold 8, 12 or 20 slots. Existing containers keep their saved size. Native saddles keep their equipment rules.

**Protection** reduces damage to the rider after armor and blocking. Deer give 3-7%, wolves 10-18%, bears 20-32% and lox 30-45% in v3. A Kratyr seat accepts one accessory. Choose cargo or a Hide, Bronze, Iron, Silver, Black metal or Carapace guard. Guards absorb 10-75% of remaining damage. Combined protection can exceed 60%. Heavier guards slow land travel and increase running and swimming costs. Empty and close bags before swapping, and remove the accessory before the seat.

Manual puts you in control. Auto lets the mount act on its own until you steer. A stationary jump goes straight up. Moving jumps keep your momentum within the species limits. Jumping spends mount stamina and an exhausted mount cannot sprint. Left-click for primary melee or bow attacks and right-click to block with compatible gear. Rider attacks cost extra stamina. Auto-pickup follows your mount when enabled.

Enter a portal while riding to arrive on foot with the mount nearby. The mount needs clear ground at the destination. Close the bags and remove restricted items before travel.

Use `kt_gear` to check loaded recipes and equipment settings. Empty your saddlebags before removing them. Remove gear in Creature Book > Mount. Without Companions, aim at the creature and run `kt_unfit`. Permanent death drops the fitted saddle or carrier and its accessory. Fading keeps gear equipped. Cargo stays in its own container. Aim at stranded cargo and use `kt_cargo_recover` as its keeper to retrieve the contents.

## Other Kratyr mods

- **Kratyr Companions** adds the Creature Book, group orders, Prevent Breeding and creature training. Open **Mount** to compare innate rolls and change equipment. Controlled travel trains Riding, jumps train Agility and swimming trains Endurance.
- **Kratyr Legendary Skills** lets signed player Riding levels affect speed and handling.
- **Balrond Extra Skills** can provide the Taming skill. Kratyr provides its own when needed. Match the provider across peers.
- Active Kratyr Taming disables conflicting MagicPlugin riding controls by default while keeping magic and summons. Remove Balrond Mount Jumping if you want Kratyr to handle jumping.

## Host settings

- `BepInEx/config/com.kratyr.taming.cfg` contains the standalone switches. Check **ExpandedTaming** and **ExpandedGroundMounts** on older profiles. Restart after changing these switches.
- `BepInEx/config/KratyrTaming/Species.yaml` controls wild and maintenance foods, taming and breeding rules. Use the exact prefab names from **SpeciesCatalog.tsv**.
- `BepInEx/config/KratyrTaming/Mounts.yaml` controls supported equipment, placement, handling and training. The host shares its policy with clients. Use `kt_reload` for tuning edits. Reload the world for structural changes.

## Migration and backups

1. Keep the original mods installed while you prepare. Back up the world, characters, profile and Kratyr data together. Run `kt_migration_preview` on the host and on each joining character. Keep these reports private.
2. Work on a separate copy. Recover legacy equipment and all bag contents through the original provider. Check eggs, pregnancies and taming timers. Missing item prefabs and unresolved legacy data may be lost if you remove the old provider too early.
3. If replacing **Cartur's Feeding Trough**, run `kt_troughs` on the host in each affected world. Collect loose food, empty and dismantle old troughs, save and reload with Cartur still installed. Verify zero old troughs before removing Cartur. The new trough does not convert stored items automatically.
4. Once recovery is complete, try active mode on the copy without the legacy taming providers. Check creatures, inventories, gear and skills after saving, reloading and reconnecting. Keep the original setup and backup until you are satisfied.

Back up the host's **KratyrTaming** configuration folder with the matching world, including **Lifecycle** and **Cargo**. Restore related files together when rolling back.

Maintained by **LiminalModding**. Development, artwork and documentation used AI assistance.
