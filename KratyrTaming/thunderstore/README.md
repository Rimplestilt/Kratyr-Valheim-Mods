# Kratyr Taming

Tame a wolf, raise a herd or take a saddled boar exploring. Kratyr adds diets, breeding, feeding troughs and ground riding for eligible Valheim creatures and compatible creatures from other mods. It works on its own or alongside **Kratyr Companions**.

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

Craft a **Makeshift Saddle** at a workbench with six Leather Scraps and two Wood. Put it on the hotbar, aim at a tamed adult Boar or Wolf and use the item. Larger or upright creatures may need other equipment. Native saddles still work on their own mounts.

| Default control | Action |
| --- | --- |
| Shift + E on a saddled creature | Mount from the body |
| Shift + E while mounted | Switch Manual and Auto |
| Ctrl + E while mounted | Dismount |
| Ctrl + E on foot | Remove bags first, then the saddle |
| Space | Jump if the mount has enough stamina |
| R | Toggle auto-sprint |
| Left Alt + I | Open fitted saddlebags |
| Left Alt + Y or U | Ask a compatible mount for its primary or secondary attack |
| E while mounted | Interact with the targeted object. With no usable target, the Command Staff marks or unmarks your mount. |

With Companions 0.31.5, eligible managed summons and golems use their original creature's riding profile and independent rolls. Fit normal gear, then use Shift + E. Dismissing or reclaiming the creature drops its gear at its position. Use Ctrl + E to dismount above the seat when clear. A ground exit is used if necessary.

**Protection** reduces the damage you take while mounted after armor and blocking. Check Mount > Stamina & load in the Creature Book. Deer give 5-10%, wolves 10-20%, bears 20-40% and lox 30-60%. The roll stays with each creature. The mount takes no transferred damage.

Manual puts you in control. Auto lets the mount act on its own until you steer. A stationary jump goes straight up. Moving jumps keep your momentum within the species limits. Jumping spends mount stamina and an exhausted mount cannot sprint. Left-click for primary melee or bow attacks and right-click to block with compatible gear. Rider attacks cost extra stamina. Auto-pickup follows your mount when enabled.

Empty your saddlebags before removing them. Aim at a creature and use `kt_unfit` if its gear is out of reach. Permanent death drops the fitted saddle or carrier and the bag item. Fading keeps gear equipped. Cargo stays in its own container. Aim at stranded cargo and use `kt_cargo_recover` as its keeper to retrieve the contents.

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
