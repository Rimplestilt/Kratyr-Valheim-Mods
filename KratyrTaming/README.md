# Kratyr Taming 0.7.11

See the [player guide](thunderstore/README.md) for installation and controls. This file also contains the development history and test procedures.

Mounts can jump in place. Jumping no longer pushes a moving mount forward.

Mounts need stamina to jump and sprint. Jump & swim shows each mount's jump cost. With Companions, paid jumps train Agility and controlled swimming trains Endurance. The new default of 20 metres per creature Riding XP halves the previous rate.

Active Kratyr Taming disables MagicPlugin's conflicting riding controls by default. See [Riding](RIDING.md) for the local switch.

The custom tack uses matte leather.

Makeshift Saddles and Saddlebags now use matching leather models and inventory icons. Existing items keep their equipment and cargo identities. The Mount page shows the forward speed cap separately from vertical rise.

Saved saddles now reappear when creatures load. Solo players and hosts can open and recover saddlebags again. If an earlier attempt failed, use Open bags on the existing pair.

Expanded diets, supported ground mounts, saddle cargo and progressive handling are on for fresh installations. The supplied Neck profile enables egg laying. The host keeps existing YAML and config choices on upgrade. When either legacy taming plugin is installed, KT still enters catalog mode to protect the world.

See [Riding and the Mount page](RIDING.md) for controls, configuration, tests and rollback.

## Riding at different sizes

Use the same starred Wolf for both passes. Ride at true size, then dismount and switch Resize on for normal size. Compare starting, stopping and turning on the same level stretch and gentle hill. Run kt_mobility in each size to record scale, ground contact and movement. The rider's ground checks now account for enlarged capsules and use a scale-independent slope direction. The physical body stays full size, so large mounts still need enough space.

With Companions 0.30.8 the Creature Book and Command Staff share Resize and Shrink switches. Turning the active switch off restores true size. A mixed group first adopts the chosen size. Dismount before changing size. Gear fits at any size. Riding requires the minimum body height for that species. Speed rises from 35% at the minimum to full speed at 1.5 times that height.

## Riding baseline with Companions 0.30.8

In active mode, KT handles jumps, forward reach, swimming and auto sprint for its locally controlled rides. Press Space on land and R for auto sprint (or your Companions binding). Use kt_mobility while riding to inspect the provider and target values. Existing profile limits still apply. A zero jump height disables the profiled jump, and zero swim speed keeps native swimming.

The same built-in mobility defaults compile into both DLLs. KT needs no KC installation to run. Paired games read KC's synchronized Mount Mobility settings including two- and four-number overrides, training, bond, traits and stamina discounts. KC retains its fallback on other rides and when KT is inactive. Balrond Mount Jumping retains its control exclusion. No automatic configuration conversion or new species permissions. Keep existing Mounts.yaml placements. Update all peers together.

For live testing compare KT alone and the paired mods with the same fitted Wolf and Deer. Check one Space press, one stamina debit, reach after landing, sprint reset and swimming through a dismount. Check Greydwarf_Elite and StoneGolem as zero-jump controls if fitted. Repeat as a guest and interrupt a jump by dismounting or transferring control. Verify unmounted swimmers retain their usual bonuses.

## Feeding and mounted combat

In active mode, build a Kratyr Feeding Trough from the hammer's Misc category with 12 Wood. No workbench is required. The usage filters include Misc, Storage and Furniture. With the standard hammer equipped, run `kt_trough` to check registration, unlock requirements and availability. Its four columns and two rows use normal chest storage. Close the inventory and leave space to walk up to the trough. Calm, hungry creatures check nearby troughs on their normal food searches when they have no loose food target. Their usual search range applies up to 12 m. One meal uses one item. Unrelated items stay in storage. Wild creatures can start taming this way, so keep bait away from unwanted visitors.

The wild hover shows both diets when they differ. For example, wild Greydwarfs accept grilled neck tail, cooked boar or cooked deer. Once tamed they share the camp menu with many other enemy families. Serve grilled neck tail, cooked boar, deer, wolf, asksvin or moose meat, sausages or cooked fish. Natural animal diets and specialist mineral diets remain available. Use wildFoods and maintenanceFoods independently in Species.yaml. Explicit host entries have priority. Check SpeciesCatalog.tsv after loading.

Use primary attack while riding in Manual or Auto. Hold and release for bows or use a one-handed sword, knife, club, axe or spear with a standard melee attack. Mounted attacks and bow draw use 25% extra player stamina. Normal ammunition, durability and reach apply. Secondary attacks, thrown weapons, heavy weapons, area attacks and spells are excluded. Aim with the camera. The rider may briefly stand during an attack. The existing mount shortcuts and staff controls are unchanged.

Before removing Cartur, follow the trough checklist in MIGRATION.md. Catalog mode supports the audit only. Keep KT active on worlds with new troughs.

Local test build for Valheim 1.0.32. It includes persistent sex, breeding, ground riding, equipment and an in-game mount placement editor. The default host policy includes Neck alongside the expanded diets. A wild Neck accepts Raw Fish or Raspberries. After taming it accepts Raw Fish. The configured tame takes 900 seconds of eligible native progress. Feeding lasts 600 seconds and the native food search interval is 10 seconds. Boar, Wolf and unlisted creatures retain their existing behavior.

When Kratyr Companions 0.25.12 or later is active, custom breeding honors its per-beast **Prevent Breeding** toggle for either parent and holds a pregnant mother's next birth until breeding resumes. Eggs already laid and young already born continue their normal lifecycle.

The [Phase 8 report](PHASE8.md) includes measured authorization costs, receipt contention results, the historical gameplay baseline and outstanding live release gates.

## Before switching an existing save

Keep the original providers installed for the baseline. Run kt_migration_preview on the host and each joining character. Follow [backup, recovery and comparison](MIGRATION.md) before testing the switch on a separate copy. The active safeguards hold conflicting legacy equipment and pregnancies. They cannot restore missing item prefabs.

## Standalone host preset

Kratyr supplies its own diets, timers and ground profiles. The preset needs no imported policies, reports or legacy provider. The old providers trigger catalog mode if either is installed. Do the first active trial on a disposable world with a copy of the profile, matching KT versions on all peers and both old providers removed from that copy.

Both host options in BepInEx/config/com.kratyr.taming.cfg default to true. Older installations may still have false saved. Restart after changes.

[Standalone]

ExpandedTaming = true

ExpandedGroundMounts = true

The top-level enabled flag in BepInEx/config/KratyrTaming/Mounts.yaml also defaults to true. It is created on active world entry. Run kt_reload after changing the file. The server sends resolved entries to clients. Check the Standalone host line and SpeciesCatalog.tsv. Existing Species.yaml keys, native tames and mount placements win. The preset skips unsupported brains, young and summoned creatures. A global deny blocks diet expansion. Standalone taming uses a separate last-good file.

Known enemies and beasts follow the same food and timer process. The starter diets and pacing are provisional. For example, Greydwarfs eat cooked meat, Stone Golems take ore, and Goblins take cooked meat or sausages. No alternative recruitment, coins, or bareback riding are enabled. Unrecognized species can use explicit Species.yaml rules. Ground fits are computed separately for each supported rig, with two cargo rows by default. Editing one profile saves just its override alongside existing authored entries.

Test feeding through completion, claim and follow through Companions, then equip a saddle or Back Carrier. Check safe dismount, save and reconnect, and verify access from another player. Aquatic feeding, flight, and AnimalAI need separate testing or development. The optional Tests/test.ps1 -Standalone replay uses only catalog names and simulated mount placements. The separate -RigReplay test uses the 0.6.4 local capture when available.

## Passive animals and modded species

ExpandedTaming includes Deer and Hare (Carrot, Raspberry, Blueberries, Mushroom), Seal (FishRaw), and the blue, green, red, yellow and leatherback SA turtles (Carrot, Mushroom, Raspberry). These are candidates. Check BepInEx/config/KratyrTaming/PassiveAnimals.tsv after loading the world for actual AI compatibility and the Deer fit probe. The report also runs in catalog mode. A successful reference check does not verify behavior.

The adapter supports networked adult Character and Humanoid bodies with one standard AnimalAI, an animation synchronizer and no existing Tameable. Character-only animals retain native food search, single-item consumption and taming callbacks while skipping humanoid eating effects. Passive mounts skip combat controls. Check the Body and Passive adapter columns of PassiveAnimals.tsv after loading a world. Custom AI subclasses, juvenile growth, flying animals, summons and encounters stay outside the adapter. The prefab is left intact. A compatible spawn uses a single replacement controller for wild fleeing, calm feeding and domestic companion behavior. Companions 0.29.1 recognizes this controller for passive temperament and loyalty. Only Deer enters automatic ground fitting among these animals. A missing spine, unsuitable body or obstructed exit may still prevent riding.

Use exact species names to opt in other modded creatures. For example, add this entry under the existing species map in Species.yaml, replacing Mod_Alpaca with the registered prefab name.

~~~yaml
  Mod_Alpaca:
    passiveAnimal: true
    dietPreset: Grazers
    taming:
      durationSeconds: 1500
~~~

Omit passiveAnimal for normal MonsterAI. Presets are Grazers, FishEaters, Turtles, Foragers, River, Predators, Hunters, Marsh, Dead, Plains, Stone, Fire, Ocean, Mist, Ash and North. Explicit group and species fields override the preset. A global deny remains in place unless specifically overridden. Reload the world for structural changes. Use kt_dietpreview Mod_Alpaca Grazers for a review file without legacy inputs.

In an isolated active world test that a startled wild animal flees, refuses food until calm, eats and finishes taming, then follows and holds without attacking. Confirm the same animal after a reconnect, an owner transfer, and a save and reload. Verify no change to fawns, pups or existing native tames. Test Deer with a saddle only after its reference check succeeds.

## Optional legacy pack review in 0.6.15

With a populated catalog, run the following from the KratyrTaming directory in PowerShell. Choose a fresh output directory for each export. The in-game commands read the versioned pack directory below.

```powershell
$review = "$env:APPDATA\\com.kesomannen.gale\\valheim\\profiles\\1.0-modded\\BepInEx\\KratyrTaming-reports\\0.6.15\\pack"
.\\Tests\\test.ps1 -CoveragePath $review
```

- Coverage.tsv compares registered characters with LetMeTameYou_DefaultTameList.yml and Zephyrfit.Taming.cfg. Observed components can come from another provider. Zephyr's wildcard riding option can cover more creatures than its named list.
- Species.review.yaml expands default, ordered group and species food/timer/key rules. The same foods are proposed for maintenance. This does not import breeding, hostility, trading, commands, range, Zephyr-specific behavior, equipment or saves.
- Modded.review.yaml proposes diets for explicit modded enemies using similar creatures. Combined.trial.yaml merges these and the legacy proposals with the existing Species.yaml, keeping existing KT entries. Review custom defaults and progression before testing. Comments and formatting are not retained. No file is activated.
- With a staged Combined.trial.yaml, catalog mode checks the registered prefabs once when ReferenceChecks.tsv is absent. Run kt_review in a loaded world to refresh the generated checks and mount drafts manually. Keep manual edits elsewhere. Inspect ReferenceChecks.tsv for unresolved foods, incompatible AI and rig errors. Repeat without the old providers in an isolated test before adopting a policy. Reference checks cannot establish taming, travel or multiplayer behavior.
- GroundReview.txt lists candidate ground mounts. Run `kt_fitpreview Prefab Horizontal` or `kt_fitpreview Prefab Vertical` to try another creature. Only an unambiguous spine and a reachable seat produce an estimate. Mounts.review.yaml and Fit-* drafts start disabled with no new cargo. Merge successful entries into a test copy of Mounts.yaml, retaining existing fits. Check posture, clearance, dismount and permissions before enabling on a server.
- Named Draugr, Goblin and hostile Skeleton variants use explicit group references. Friendly and aspect Skeletons are omitted. The generator only expands observed names and reviewed roles. The additional ECP and aquatic proposals use analogous diets. Water movement and the ability to reach dropped food still require testing.
- kt_dietpreview TargetPrefab ModelOrDiet copies a built-in species or preset first, falling back to an enabled trial rule to a separate draft for an unlisted creature with compatible AI and no existing Tameable component. Review the result before use. This command does not apply the legacy forbidden list or activate anything.
- Each eligible Goblin or Draugr variant gets an independent ground fit check, up to 50 per named family. Mounts-*.review.yaml files contain successful estimates only. Empty files can mean no usable rig. Select entries within the limits of 256 species, 196608 characters and 256 KiB encoded.
- Active custom breeding retries a full 256-collider scan with 1024 slots and still defers on incomplete data. The cumulative crowdedScans and saturatedScans counters in kt_perf reset on world unload.

## Running the local build

Build with `powershell -ExecutionPolicy Bypass -File .\KratyrTaming\build.ps1` from the Git root. Add `-Install` for the designated Gale profile. The BepInEx plugin ID is `com.kratyr.taming`. Species and mount policies use schema version 1. The plugin requires BepInEx, Jötunn and the ValheimModding YamlDotNet package. The reference profile has Jötunn 2.30.3 and YamlDotNet 16.3.1. All active-session peers need the same KT build and skill provider.

The first launch creates `BepInEx/config/KratyrTaming/Species.yaml`. Entering a world writes `SpeciesCatalog.tsv` in the same directory with registered creature IDs, AI, native tameability, KT status and configured foods. With either Zephyrfit Taming or LetMeTameYou present, KT runs in catalog-only mode. The startup log identifies that mode. For gameplay tests use an isolated copy of the pack and a fresh disposable world with both legacy plugins disabled on every peer. Keep worlds containing legacy saddles, cargo and eggs with their original providers until migration is available.

## Ground riding and placement

**Quick test.** Duplicate the Gale profile and use a disposable local world. Disable Zephyrfit Taming and LetMeTameYou in the copy. Start the world once to create `BepInEx/config/KratyrTaming/Mounts.yaml`. The shipped [Mounts.yaml](Mounts.yaml) contains the six test profiles. All peers need KT 0.7.3. The server sends its accepted rules to joining clients.

At a level-one workbench, craft a Makeshift Saddle with six Leather Scraps and two Wood. Put it on the hotbar, aim at a tamed adult Boar or Wolf, and use the item. Aim anywhere on the fitted creature and press Shift + E to mount. E still works on the saddle. Once mounted, Ctrl + E dismounts. On foot, Ctrl + E on the body or saddle removes the bags first, then the saddle. Aim at the creature and run `kt_unfit` to recover gear that the interaction point no longer reaches. A full inventory leaves the equipped item on the animal. `kt_mountinfo` reports the target's physical height, equipment, seat and rider.

Each ride starts in Manual. WASD steers relative to the camera. Release movement to brake. Staff travel orders and compatible abilities can still direct a parked mount. Shift + E switches to Auto for normal movement, targeting and combat. Steering takes priority until released. Press E with the Command Staff equipped to toggle selection of your mount. E alone keeps you seated. The mount can swim with its rider and remains subject to stamina drain and drowning.

In active mode Kratyr controls tamed MonsterAI mounts with native saddles too, including Lox and Asksvin. Native gear placement, equipment ownership and attachment remain intact. The Mounts.yaml enabled switch controls additional saddle profiles. Native rides receive the controls even without extra profiles.

The host can add a top-level handling map to Mounts.yaml. All fields are optional. Omitted fields use the species or body type defaults. Reload with kt_reload and remount to try a change. Use kt_mountinfo to read the settings.

```yaml
handling:
  Wolf:
    jog: 5.8
    sprint: 12
    turn: 425
    response: 24
    acceleration: 23
    brake: 34
    climb: 53
    steps: 0.42
```

Jog and sprint are base metres per second (1-12 and 1-22). Turn is degrees per second (45-720) with 85% at sprint. Response controls how quickly steering catches up (1-60 per second). Acceleration and brake are speed changes in metres per second squared (1-60 and 1-80). Climb is the slope angle where sliding starts (20-60 degrees). Steps scales the rider's local mount footstep volume (0-1). Existing seat and scale settings remain separate.

| Profile | Rig evidence from installed assets | Equipment |
|---|---|---|
| Boar, Wolf | Both authored Spine1 paths were read from the vanilla prefabs. Wolf's reference bone has 1.5× world scale. | Makeshift or Riding Saddle |
| Bjorn | Spine_02 in the 100× armature. | Makeshift or Riding Saddle |
| Fox_TW | Monstrum's fox has MonsterAI, Tameable and a separate spine rig. Its base capsule is about 1.08 m tall. The profile requires 1.15 m of actual height. | Horizontal equipment, custom fit |
| Greydwarf_Elite, Troll | Upright spine paths verified on 75× and 130× armatures. Both need a valid tameable instance. | Back Carrier |
| Lox, Asksvin, Monstrum bears, Razorback and Prowler | Native seats use Kratyr steering and modes. | Existing native/provider equipment |

When using the expanded diets, Bjorn, Goblin, Greydwarf and Greydwarf_Elite already have food rules. Fresh installs include automatically fitted upright carriers. For older installs, check ExpandedGroundMounts and the enabled flag in Mounts.yaml. Restart after changing the preset switches. Use kt_mountinfo while looking at an adult to check its fit.

Mount eligibility and taming are configured separately. For an upright test, add the following entry under `species` in the copy's `Species.yaml`, reload the world, and tame a regular Greydwarf Brute. Bosses, temporary encounters, summons, juveniles and flying AI are excluded.

```yaml
  Greydwarf_Elite:
    taming: {policy: enable, wildFoods: [RawMeat], maintenanceFoods: [RawMeat]}
```

**Equipment.** The persistent item IDs are `Kratyr_MakeshiftSaddle`, `Kratyr_RidingSaddle`, `Kratyr_BackCarrier` and `Kratyr_Saddlebags`. KT derives the inventory item and its pickup behavior from the game's SaddleLox at runtime. The Riding Saddle shares the native mesh, materials and icon at runtime. The makeshift pad, carrier and bags retain procedural models. The client renders inventory icons from these models. Saddlebags gain persistent cargo in 0.6.0. Fitting, removal and death drops preserve the item's native serialized metadata.

**Authority and fit.** The creature owner validates proximity, a living tame, the equipment slot, KC claim/loan access, the rider and the exit. Equipment transfer runs on one peer that owns the creature and the player's inventory. A remote ownership request moves no items. KT stamps the native rider and a new session token before handing control to the rider. A release applies only to that rider and session. The native saddle supplies movement, stamina and player attachment. KC wakes the tame on a grant. Its voluntary AI update pauses for the active KT rider and resumes using the current orders. Portals require a clear dismount.

KT computes the saddle and seat from the unmodified prefab's bone matrix. Both follow the animated bone. It measures actual collider height and checks clearance in world space. The native rider attachment copies the seat's position and rotation. Repeated scale changes do not rescale the player. Singular, reflected and significantly sheared frames reject riding. A later unsafe size retains equipment and triggers a dismount check. A blocked voluntary exit keeps steering available until the rider reaches open ground.

**Placement editor.** Aim at an unridden tame and enter `kt_mount`. Choose Individual or Species. Select a rig bone with the arrows or enter its exact case-sensitive path. Use the sliders or numeric fields for saddle, rider, interaction, exit and cargo placement. Rotations use degrees, offsets and bounds use metres at the reference size, and model scale is a multiplier. The saddle, rider and cargo offsets start at the selected bone along the creature's reference axes. Interaction and dismount offsets start at the creature root. Native pose uses the installed Lox rider animation. The alternate pose uses the native chair animation.

The model and markers in preview have no colliders or network identity. Reset one axis, one group, or all defaults. Cancel discards the draft. Save validates the current revision and rejects changes to occupied mounts. Species edits require a host or server admin. Individual edits require creature permission and `individualOverrides: true`. An individual override takes precedence over its species profile. Export and Import use `Placement-<prefab>.yaml` in the local KT config directory. A species save updates the host's versioned `Mounts.yaml`. Individual changes, equipment and rider session state use `KT.Placement.v1`, `KT.Saddle.v1`, `KT.Bags.v1`, `KT.Ride.v1` and `KT.RideEpoch.v1` on the creature's ZDO. Keep world and character backups from the same save point when restoring equipped items.

**Verification.** The 0.5.0 offline suite passed 143 checks against the installed game and KC 0.25.0 assemblies. New checks cover absolute fits at 0.5×, 1× and 1.98× body scale, rotated/nonuniform reference matrices, stale grants and releases, occupied equipment slots, preview isolation, override precedence, native attachment and dismount, and KC compatibility signatures. The asset inspection established bone paths, reference scale, capsule size and existing saddle ownership. Copied-world camera and collider clearance, slopes, rendered alignment, simultaneous riders, disconnects, save/reload and farm frame timings still need a live run.

## Mounted combat and saddlebags

In an active test world, ride a fitted ground mount and aim at a visible enemy within the creature's native reach. The HUD shows the available attacks for the equipped creature weapon. The riding panel combines shortcuts, mode, name, stars, HP and stamina. It uses the trophy portrait when available and an initial otherwise. Disable Show controls for the original display. The Creature Book overview shows fitted gear and nearby bag occupancy for an authorized viewer.

| Default control | Action |
|---|---|
| Left Alt + Y | Primary creature attack |
| Left Alt + U | Secondary attack when the weapon and animator support it |
| Left Alt + I | Open the mounted creature's fitted bags |
| `kt_cargo` | Open bags on the creature under the crosshair, or on your current ride |
| `kt_cargo_recover` | Aim at stranded physical bags and request a 30-second recovery window from the host. Then interact with them. |

The local BepInEx **Riding** settings control the three shortcuts, panel visibility and scale. The shortcut handler yields to native menus, KC's wheel and book, and rejects overlapping riding shortcuts and native use, jump, inventory or numbered hotbar inputs. The creature needs an enemy, line of sight, valid native attack conditions, a fitted rider session and an attack animation on its current rig. A missing trigger in any random or chained variant hides that attack. A successful attack spends five native saddle stamina and uses the game's weapon and species cooldowns. Native movement handles sprint drain, recovery and exhaustion. Player-weapon attacks on KT-controlled mounts are deferred.

**Cargo persistence.** A species' `cargoRows` in the host's `Mounts.yaml` selects zero to four rows of four slots. Zero disables fitting new bags. The default gives eight slots. The host records capacity on first use and existing bags retain it after config edits. One persistent `Kratyr_SaddlebagCargo` container holds each issued bag inventory. Its native item serialization retains stack, durability, quality and custom data. The equipment item carries only its identity and originating world. KC Haul and Forage keep their own inventories.

The host writes a world-scoped receipt under `config/KratyrTaming/Cargo` before activating the container. Subsequent requests locate that container. A missing reserved object requires recovery. Nearby equipment follows ordinary mount movement while the chest is closed. A jump in position over 12 metres leaves the chest at its last physical location. Opening it from the mount is distance-limited. After a portal or storage transition, `kt_cargo` can report its world coordinates. At the bags, the host checks the current KC owner, or the recorded keeper for an orphan, before granting recovery. Standalone recovery belongs to the player who commissioned the bags. On a living paired mount, ordinary KC owner and loan checks still apply.

Close and empty the bags before voluntary removal, and open them locally first to take native container ownership. Death leaves the native chest in the world and returns the equipment item through the existing drop path. Transfers, stacking and Take All run inside the open native inventory. The former container owner must acknowledge the request, and the UI waits for local ownership and reloads the container before displaying it.

**Verification.** The 0.6.0 build passed 181 offline checks against the installed assemblies. Live attack animation and timing, grants between two peers, forced disconnect during transfer, recovery after death and save/reload, KC portal/storage behavior, and HUD alignment at different scales still need copied-world playtesting. The [migration guide](MIGRATION.md) covers legacy discovery, the copied-policy timer import and rollback.

## Species and configuration

The shipped [Species.yaml](Species.yaml) is both the default and a minimal working example. Exact, case-sensitive game prefab IDs identify species and foods. The order of precedence is defaults, groups from left to right, then the species entry. Lists replace earlier lists. Unlisted species inherit native behavior. The host owns the YAML. Clients receive the accepted revision and verify a SHA-256 fingerprint covering the rules, resolved species, native timings and both sets of foods.

| Taming field | Values and behavior |
|---|---|
| policy | `inherit` leaves native behavior in control. `enable` configures a reviewed networked MonsterAI with an existing Character. `deny` stops ordinary new taming and wild feeding in that path. Existing tames retain care. |
| wildFoods, maintenanceFoods | Lists of ItemDrop prefab IDs. Omission inherits the native diet. An explicit empty list permits no foods for that state. A newly enabled tameable requires a wild diet. |
| durationSeconds, fedSeconds, searchIntervalSeconds | Positive finite numbers, expressed in seconds. Omission preserves native values. A participating wild creature stores its initial duration after the first observed progress so a later edit preserves the basis of an ongoing tame. |
| maximumStars, minimumSkill | -1 allows all stars. Otherwise the limit applies to native level minus one. Minimum skill defaults to zero. A positive gate checks the closest living trainer within 30 m (a dead closest player cannot authorize taming). |
| requiredWorldKeys | List of global keys, all required. The rule applies to wild food and taming progress. |

Use `kt_reload` in the host console for diet, timing or gate edits. The loader keeps the last valid revision after an invalid edit. Adding/removing managed species and changing policy mode take effect on world reload. On a fresh install, unresolved entries are quarantined and reported. A late spawn can trigger one host retry for a configured missing creature prefab. Both peers must resolve matching content. The loader writes `Species.last-good.yaml` only after full validation.

In a copied pack, use a cataloged modded MonsterAI as a second case. For example, after verifying `GrizzlyBear_TW` in that session's catalog, add the following under `species`. This is an opt-in test candidate. Its attacks, scale and taming outcomes need an in-game check.

```yaml
  GrizzlyBear_TW:
    taming:
      policy: enable
      wildFoods: [FishRaw]
      maintenanceFoods: [RawMeat]
      durationSeconds: 90
      fedSeconds: 60
```

Unconfigured AnimalAI, bosses, starts-tamed prefabs and supported summon/encounter markers are excluded. KT uses the native dropped-food and taming callbacks. Cartur's trough uses the same consumption eligibility check. In standalone mode, hover shows the diet or blocking reason alongside native progress. The KC Creature Book reads the active maintenance list from MonsterAI.

## Sex and reproduction

In active mode a blue male or pink female symbol appears beside eligible overhead names. The icon reads the existing assignment and never creates one. Unknown, unassigned and sexless creatures have no symbol. With legacy providers loaded KT leaves the overhead display to them.

ExpandedTaming reads known Zephyrfit sex assignments in place for Bjorn, Wolf, Wolf_cub, Lox, Lox_Calf, Boar and Deer. Existing KT values take priority. See [migration options](MIGRATION.md) for overrides.

In an active KT world, the creature's network owner assigns a sex once and stores it under `KratyrTaming.Sex.v1`. Existing tames use the same initialization as wild creatures. Names, current owners and taming status do not enter the roll. Native growth transfers the stored sex to the spawned adult. Standalone inspection shows the value on hover. The matching KC build also reads it in the Creature Book. The reviewed defaults use the existing creature models.

| Species | Sex default | Reproduction default |
|---|---|---|
| Neck, Boar, Wolf, Lox, Deer, Bjorn, GrizzlyBear_TW and their listed young | Male/female with equal probability | Native. Fresh Neck profiles use the custom egg lifecycle. |
| Skeleton, StoneGolem, Wraith, Surtling | Sexless | Native |
| Chicken, Hen, Asksvin and other unclassified prefabs | Unassigned | Native |
| Explicit custom profiles | Configured by prefab or ordered group | LiveBirth uses gestation and a validated juvenile. DirectOffspring produces the juvenile on the next eligible check. Disabled suspends reproduction. |

**Copied-world Neck test.** Disable both legacy taming providers in the copied profile. Use the matching KT DLL on every peer. If using Companions, use a build with the offspring adapter. The installed KC 0.23.38 DLL already exposes this adapter, so a fresh copy of 1.0-modded has both required binaries. A KC build without the offspring adapter will still allow sex inspection but will defer custom mating. Put the following fields alongside the existing `taming` section under `species.Neck`, then reload the world. These shortened times are for testing.

```yaml
    sex: {mode: MaleFemale, maleChance: 0.5}
    breeding:
      mode: EggLaying
      radius: 12
      populationCap: 6
      count: 1
      minimumHealth: 0.8
      maturitySeconds: 0
      matingSeconds: 30
      gestationSeconds: 15
      incubationSeconds: 30
      growthSeconds: 60
```

For a live-birth test, an explicit `Boar` entry can use `breeding: {mode: LiveBirth, offspring: Boar_piggy, adult: Boar}`. The resolved juvenile must have a native Growup pointing to the configured adult. A named `mateGroup` permits eligible cross-species pairs within that group. By default each species mates with its own species. Other sex modes are `Sexless` and `Unassigned`. Changing a lifecycle mode or its prefabs requires a world reload. Keep the original reproductive profile while its offspring are still growing.

Two tamed, fed, calm and healthy adults must be awake to start mating. KT checks a bounded local physics buffer and defers a crowded query or a pen split across network owners. Pregnancy and parent cooldowns use game-world time. A sleeping mother can give birth. Losing a mate after conception does not change the snapshot. Unloading a mother defers delivery until she is loaded. Untaming pauses delivery and death removes the mother's uncommitted pregnancy. KT adds no breeding XP.

The female Neck lays a single non-stackable moss-green egg per configured offspring. Its world model uses enlarged chicken egg geometry. The canonical parent snapshot and sex travel in `ItemData.m_customData["KratyrTaming.Lineage.v1"]`. Stored eggs wait. A placed egg needs the native fire, roof and cover checks. Cooling or picking it up resets incubation. A hatched young Neck is smaller, has reduced base health, cannot attack and grows into a tamed adult Neck.

### Ownership, inheritance and recovery

The source owner stores the pregnancy, litter index, due time and pending stage on the source ZDO. The server validates the owner, world, due stage, source prefab and configured output. For each birth, hatch or growth it reserves one output ID and lineage digest in `BepInEx/config/KratyrTaming/Lifecycle/<world-id>/` before activating the new persistent ZDO. Only confirmation from the server can advance the litter or retire a source. A repeated request can acknowledge the same verified output. Ambiguous or damaged receipts preserve the source and log its identity. A duplicate restored egg cannot hatch again.

**Back up the host's Lifecycle directory together with the world.** If a result was removed, the world and receipts were restored to different points, or a pending source or output changed native ID during a reload, the stage can require manual recovery from a matched backup. A log entry beginning `Holding lifecycle source` includes the source and lineage-stage ID. Keep those receipts for the life of the world.

KC snapshots parent trait candidates and its configured offspring level at conception. New offspring start unclaimed. At growth the adapter carries the juvenile's existing claim, training, temperament, loyalty and bond. Without KC, the lower parental level supplies the initial level. SLS handles level corrections and approved modifier application through its public API. Growth captures the juvenile's modifier names and types and offers missing ones to SLS. KT does not multiply health or scale. The host's `BiologyApi.StageCommitted` event reports each newly created egg or creature with world, lineage, stage, source and output IDs, parental IDs, sex, level and trait candidates.

### Playtest evidence still needed

The December 14 local 0.3.0 build passed 78 offline checks against the installed game assemblies with zero compiler warnings. The repeated 10,000-identity test returned 5,002 males and 4,998 females at the default ratio. Valheim's item save/load methods preserved the complete egg record. The suite also checks malformed records, cross-world rejection, SLS modifier snapshots, lifecycle packets, immutable reservations and missing-output recovery. The matched Companions test assembly built separately and is staged beside the local KT DLL under `companion-playtest/KratyrCompanions.dll`. Run the following against a disposable world before enabling custom births in a long-running pack.

| Scenario | Evidence to record |
|---|---|
| One fed male/female Neck and one native control pair | One egg per litter member. Inspect the green egg, icon, collider, juvenile behavior, growth and unchanged chicken egg. Try same-sex, sleeping, hungry, unhealthy and capped pens. |
| Chest, quick-stack, tombstone, pickup/drop, cold and reheat | The same parent IDs and sex survive inventory and world reloads. A stored or cold egg cannot hatch. A duplicate restored item yields at most one hatch. |
| Host plus two peers | Move ownership during gestation, hatch and growth. Disconnect before and after a request, unload the zone, then replay. Count sources and resulting ZDOs. Check a saved world with pending stages. |
| KC with and without SLS, then standalone KT | Compare low/high levels, modifiers, KC trait candidates and claim status before and after growth. Check Book and hover, including native Boar/Wolf growth. |
| Busy farm | Compare frame timings, allocations and ownership behavior using the Phase 0 route. |

## Skill selection

| At launch | XP and level source |
|---|---|
| BES Taming enabled with recognized API | BES skill 15008 owns progress, completion and speed. KC retains its existing nearby-helper behavior. |
| BES absent or explicitly disabled, KC already owns the Kratyr fallback | Delegate skill 532355178 and XP to KC. |
| BES absent or explicitly disabled, KT registers the fallback | KT uses the existing Jötunn identifier `kratyr_natural_taming`. The closest living observer within 30 m earns up to 15 practice for observed progress and 10 for observed completion. In this build the standalone level serves as the optional eligibility gate. |
| Disabled BES and KT fallback opt-out | KT supplies no fallback. Resolve any separately enabled KC fallback setting before using this combination. |
| Unrecognized BES API or conflicting skill ID | KT reports the conflict and leaves its awards inactive. |

Use `kt_skill` in the active build for a read-only preview of the two native skill records, including fractional XP. Provider selection is a startup choice. A provider switch keeps each provider's existing record. KT carries a dormant record across native skill saves without merging levels, granting retroactive XP or creating a second skill row. Back up the character before the first switch. Native skill progression, death and other installed skill mods still govern the active record. The optional KC source adapter reads a KT-owned fallback for KC progression. Earlier KC builds can still own their original fallback or observe BES.

## Persistence and integration

- Native ZDOs retain taming completion, last feeding and remaining time. KT records `KratyrTaming.Duration.v1` (float seconds) after real progress and `KratyrTaming.Completed.v1` (bool) at the first ordinary managed tame completion. World and ZDO identity distinguish individuals.
- Player custom data stores a per-world, per-creature `KratyrTaming.Practice.v1.*` award high-water mark only when KT awards XP. Player ZDOs publish `KratyrTaming.TrainerLevel.v1` and `KratyrTaming.TrainerProvider.v1` on change when a skill gate needs them.
- `Kratyr.Taming.TamingApi` v1 exposes the selected provider, level, copied diet lists and the local owner-side `TameCompleted(ZDOID)` notification. Existing KC claims, native taming events and the existing feeding display continue through their own paths.

## Verification and remaining gate

Run `powershell -ExecutionPolicy Bypass -File .\KratyrTaming\Tests\test.ps1`. The offline suite uses the real YAML parser and Valheim ZPackage, verifies native hook signatures, and exercises ordered overrides, invalid revisions, provider IDs, award replay and saved skill records. The plugin compiles for net48. The offline runner uses modern .NET because the installed Valheim binary uses newer BitConverter methods than Windows desktop .NET Framework supplies.

| Copied-world test | Acceptance evidence to capture |
|---|---|
| Neck with BES absent, disabled and enabled, then KC alongside each | One Taming skill row. Record skill and accumulator before and after. Verify two different wild foods, a rejected maintenance Raspberry, accepted Raw Fish, natural progress and no unexpected claim. |
| Native Boar and Wolf, configured modded species, summon and Deer | Record identity, level, health, faction behavior and appearance before/after. Check the catalog reason for excluded AI. Compare KC Book diet with the item actually consumed. |
| Two peers and a trough | Begin with one unit. Move creature ownership during approach, have another player offer food, disconnect/reconnect, and reload. Count items, native feeding timestamp, completion and XP per player. Try mismatched provider, invalid host YAML and a client-side edit. |
| Performance | Repeat the Phase 0 route with matched versions and population. Compare Baseline frame percentiles, Timing and Allocations in matching modes. |

The December 14 catalog-only launch in 1.0-modded logged KT 0.1.0 and wrote 933 creature rows. Neck was MonsterAI without Tameable, GrizzlyBear_TW was MonsterAI with Tameable, and Deer was AnimalAI. These observations cover discovery alongside the legacy providers. Active-mode in-game acceptance and a matched performance delta are pending.
