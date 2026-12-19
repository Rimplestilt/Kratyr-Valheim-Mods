# Kratyr Taming

Tame a wolf, raise a herd or take a saddled boar exploring. Kratyr adds diets, breeding, feeding troughs, ground riding and flight for eligible Valheim creatures and compatible creatures from other mods.

For the full experience, we **highly recommend** adding [Kratyr Companions](https://thunderstore.io/c/valheim/p/LiminalModding/Kratyr_Companions/) so you can train your mounts and direct them with the Command Staff. Both mods work independently.

Join the [Kratyr Discord](https://discord.gg/EtU3YtV97t) for help and releases.

## Installation

This release targets **Valheim 1.0.32**. Install **BepInExPack Valheim 5.4.2360**, **Jötunn 2.30.3** and **ValheimModding YamlDotNet 16.3.1**. Use the same Taming version and skill provider on every client and the host or dedicated server. For a manual installation, merge the ZIP's BepInEx folder into the Valheim installation after installing the dependencies.

**Already using Zephyrfit Taming or LetMeTameYou?** Read the migration section below first. While either is loaded, Kratyr Taming stays in catalog mode to avoid two mods managing the same creatures. The new taming rules, riding and trough require active mode.

On a fresh installation, expanded taming and riding are enabled by default. The host generates the configuration on first use.

## Tame and feed a creature

Check the creature's hover information for suitable food. Drop food within reach, move away and give the animal time to calm down. Wild food and food after taming can differ. A wild Neck accepts raw fish or raspberries. A tame Neck wants raw fish. Many hostile creatures prefer cooked meats.

Build **Kratyr Feeding Trough** with the hammer under **Misc**, **Storage** or **Furniture**. It costs **12 Wood** and requires no workbench. The trough takes up about 1.6 by 0.8 metres. Fill the eight slots, close the inventory and leave a clear path for hungry creatures. Each meal uses one item. Wild creatures can also eat from it, so place it away from visitors you do not want to tame. Equip the standard hammer and run `kt_trough` in the console to check recipe availability.

Each star adds 5% of the base taming time. A four-star creature with a 30-minute base takes 36 minutes of active taming before Trainer bonuses.

Only eligible beasts can start breeding. Keep adults fed, calm and healthy with room for offspring. Necks lay green eggs by default. Keep them warm under cover until they hatch. Tamed offspring stay tame as they grow.

## Your first ride

Craft a **Makeshift Saddle** at a level 2 workbench with four Deer Hide, six Leather Scraps, four Wood and one Copper bar. Put it on the hotbar, aim at a tamed adult Boar or Wolf and use the item. Larger or upright creatures may need other equipment. Lox use Kratyr saddles. If your Lox already wears a vanilla saddle, remove it through Creature Book > Mount or use `kt_unfit` without Companions. Asksvin keep their native saddles.

**Mount placements** are included for vanilla creatures and compatible variants. Optional creatures only load when installed. Custom host placements take priority over bundled defaults.

**Mount Lab** is an optional fitting editor for local hosts. Run `ktf enable` in a locally hosted world, then `ktf help`. Use `ktf disable` to turn it off. Both commands save the setting. Save fit stores a local preset. Review staged edits before applying them to the host.

| Default control | Action |
| --- | --- |
| Shift + E on a saddled creature | Mount from the body |
| Shift + E while mounted | Switch Manual and Auto |
| Ctrl + E while mounted | Dismount onto the seat when clear, or beside the mount |
| Ctrl + E or Alt + E on foot | Open the targeted creature’s saddlebags |
| Space | Jump if the mount has enough stamina |
| R | Toggle auto-sprint |
| Alt + E while mounted | Open fitted saddlebags |
| Hold Q / Alt + Q | Attack / cycle attacks in Manual with the Command Staff equipped |
| Double-tap Space | Start flight, toggle Drake glide, or stop Seeker flight |
| Space / Ctrl / Shift in flight | Climb / descend / boost |
| E while mounted | Interact with the targeted object. With no usable target, the Command Staff marks or unmarks your mount. |

Open older bags once to import their contents onto the animal. Use Alt + E within 10 m. Confirming removal of loaded bags drops their contents at the creature.

Drakes can hover and shoot. Gliding uses cruise stamina. Hold Ctrl during a glide to free fall. With stamina left, press Space to catch the fall or double-tap to fly above reserve. Seekers fly in bursts and glide before falling. Land to recover stamina. At 5% stamina, steer toward a safe landing. At zero stamina, the mount falls and can take impact damage.

Mounts vary in speed, handling, stamina and carrying strength. Overweight riders move at half speed on land, in water and in flight. Sprint and boost cost twice the usual mount stamina. Hold Shift to swim faster. Train your mount by riding it, jumping and swimming. With Companions installed, open the Creature Book's **Mount** page to compare effective stats, fit gear and change saddle colors. Eligible summons and golems can carry riders and drop their gear on dismissal.

## Host settings

Run **kt_biology_export** as the host to inspect resolved taming durations and breeding routes in **Biology.tsv**.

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
