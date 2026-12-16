# Kratyr Companions

Start with the [development handoff](../docs/codex/README.md) for current build and test commands, or the [packaged guide](thunderstore/README.md) for gameplay.

## Historical development notes

The following notes describe earlier builds. Check current source for versions, protocols and paths.

The [local 0.4.3 compatibility build](bin/Compatibility/KratyrCompanions.dll) targets Valheim 1.0.32, BepInEx 5, HarmonyX and .NET Framework 4.8. It adds the Expand World Prefabs ownership fix to the 0.4.2 build and uses companion protocol 14. Jotunn registers the Leadership skill and recall items when installed. See the [compatibility audit and playtest](../VALHEIM-1.0.32-COMPATIBILITY.md) for the dependency matrix.

The [0.5.2 Creature Page and Command playtest](Tests/CREATURE-PLAYTEST.md) uses companion protocol 15 and has a separate workspace build.

## 0.2.4 update

The roster groups Nearby creatures by ownership and follow status, marks close or following claims, and shows host-counted usage on Following and Claimed. Inspecting a distant loaded creature shows its details and the command range. The first launch migrates the old F8 shortcut to N and preserves custom shortcuts. C can conflict with Valheim's Toggle Walk binding.

## Build (Windows)

Extract this folder. Open PowerShell in it. Use a **copied mod profile, copied world and backed-up characters**. Disable ImprovedTames and Cartur's Follow Command in the copied profile (keep The Greatest Portal). Do not load the original world during testing.

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

Defaults use the Steam Valheim installation and Gale `1.0-modded`. Use a copied profile/world for testing. Override paths as needed:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1 -GameDir 'D:\SteamLibrary\steamapps\common\Valheim' -ProfileDir "$env:APPDATA\com.kesomannen.gale\valheim\profiles\1.0-TEST" -Install
```

The build uses Jotunn from the profile's plugins directory and writes `bin\Release\net48\KratyrCompanions.dll` by default. Use the same build on the host and clients.

Config appears after first load: `BepInEx\config\com.kratyr.companions.cfg`.

## Controls

* E: original pet interaction on supported permanent tames; the native commandable flag is temporarily suppressed. Native rename interaction retained for owners/free tames.
* C: roster (Following, Claimed, Nearby, Summons). Works while holding movement or sprint keys.
* I: look at a tame or summon to open its Creature Page. Select a creature in the roster to open the same tabs.
* F9: open the Command menu. Select one active or tactically stationed follower, or all followers in range.
* N: look at a supported companion to toggle follow or stay. The command works for your companions, available unclaimed tames, and available loans.
* Escape / C / I / Close: close menus. C, I and N use configurable BepInEx shortcuts.

The roster shows loaded creatures, their Trust, and their personal Bond with you. The Summons tab lists the original caster's summons. The selected creature panel and Inspect show per-attack damage estimates before target defenses and conditional combat modifiers. The progression breakdown shows native HP, applied extra HP, and the contributions from domestication, skills, Trust, and your Bond when you own the creature.

The **Following** tab has group orders for creatures following you within the host's command range. **Stay all** parks them at their current positions. **Aggressive**, **Passive**, **Defensive**, and **Guard** set the combat mode of your active followers. This includes tames, summons, and followers loaned to you. The host reports how many followers confirmed the order. Group orders require 0.2.18 or later on both the requester and the host.

**Auto Fill** fills free follower slots, nearest first, with eligible nearby tames you claimed and your own summons. Creatures on loan or offered for loan are skipped. Auto Fill requires 0.2.19 or later on both the requester and the host. You can move with the keyboard while the creature roster or inspection is open. The mouse controls the menu and right-click closes it.

Claim a tame before selecting **Make loanable**. For a supported summon, the summoner can make it loanable directly. Offering a loan tells the companion to stay. Another player can then press **N** or select **Borrow and follow**. The loan stays with that player if they tell the companion to stay. **Return loan** makes the companion available to borrow again. **Recall loan** ends it and tells the companion to stay.

## Natural tame progression

Use the same build on the host and all players when testing. Progression defaults on for new configurations. An existing `Enabled = false` under `[Tamed Creature Progression]` in the host's `BepInEx/config/com.kratyr.companions.cfg` continues to opt out. The host pauses progression until peers report support.

| Bonus source | Maximum health | Attack damage |
| --- | ---: | ---: |
| Domestication | +50% | +20% |
| Owner Taming at level 100 | +50% | +25% |
| Owner Leadership at level 100 | 0% | 0% |
| Trust at 100% | +50% | +25% |
| Registered owner's Bond at 100% | +50% | +25% |

These percentages add to **200% health and 95% damage** at the default maximum for natural tames. The owner's Bond also gives up to 10% movement speed on foot and 5% attack animation speed while unmounted. The existing animation pauses and AI attack cooldowns still apply. Increase the optional Leadership values in YAML to make Leadership contribute directly to stats. Taming and Leadership scale linearly up to their configured reference levels. Negative skill levels give zero bonuses.

Loans use the registered owner's skill and Bond for stats. The owner can transfer a loaned tame to its current borrower after confirming, subject to the recipient's claim capacity. Transfers keep Trust, saved Bonds and the existing follow or stay order. Recall or return the loan before releasing a claim. Releasing keeps domestication and Trust and clears the owner-linked contributions. Changes in maximum HP preserve the creature's health percentage.

Managed summon relationship bonuses use their native scaled stats. The original caster retains ownership and staff capacity through loans. The host can control the four bonuses independently under `[Tamed Creature Progression]`.

| Setting | Default |
| --- | --- |
| `TameTrustBonuses` | On |
| `TameBondBonuses` | On |
| `SummonTrustBonuses` | Off |
| `SummonBondBonuses` | On |

The existing `SummonTrustAndBondBonuses` switch still gates both summon bonuses. These settings govern stat bonuses. Trust still governs moods and the roster still displays both relationships.

The bonus base for a starred creature is `zero-star + (star-scaled − zero-star) × StarScalingBlend`. For 100 base HP, 500 star-scaled HP, and a 50% bonus, blends of 0, 0.25, 0.5, and 1 give **550, 600, 650, and 750 HP**. Default blend is **0.25**. Health uses the creature prefab's own HP and its external maximum HP with Kratyr's recorded contribution removed. Damage starts with the attack's pre-level damage and uses its actual level multiplier. The local build verifies the StarLevelSystem 1.34.0 and 1.35.0 health hooks before enabling HP bonuses.

The Zephyrfit 0.1.67 and 0.1.70 integration keeps the sex-based health adjustment separate from Kratyr's bonus. Saves with evidence of the 0.4.0 health feedback loop retain the existing recovery path. Recalculations preserve the living creature's HP percentage. The Epic Loot 0.16.0 summon health multiplier contributes to the external baseline when its setter patch is present. Kratyr pauses the affected HP bonus when an installed health contract cannot be verified.

The host generates `BepInEx/config/KratyrCompanions/TamedCreatureStats.yaml` from the bundled species balance when the file is absent. Changes are checked every four seconds and synchronized. The last valid values stay active if a reload fails. Shared YamlDotNet is needed on the host to load the YAML. Built-in values work without it. Under `Creatures`, edit the entry for the exact prefab ID. Omitted fields inherit global defaults. A juvenile without its own profile can inherit its adult prefab's percentages. For example, this Neck profile customizes three fields:

```yaml
Creatures:
  Neck:
    StarScalingBlend: 0.20
    Domestication:
      HealthBonus: 0.75
    TamingSkill:
      MaxDamageBonus: 0
```

The `TrustAndBond` YAML section sets the same maximum health and damage contributions for each relationship stat. Existing `Loyalty` sections are accepted as an alias. The new Bond speed bonuses are separate from the reserved speed fields in the older YAML. Balrond Extra Skills 0.4.6 supplies Taming when enabled. With Balrond absent, Jötunn can register Kratyr's persistent Taming skill. With Balrond installed and Taming disabled, opt in to the fallback explicitly on all peers and restart. The two skills keep separate progress. Standalone XP defaults to 10 for taming completion, 0.25 for a progress tick, 0.5 for feeding a hungry creature, and 2 for breeding. It uses verified player food drops and genuine events. In this build, awards require the responsible player to be nearby and simulating the event locally. Ordinary interactions and trough meals without player attribution grant zero standalone XP.

Older tames with a compatible prefab and a saved completed taming timer can be adopted. Live births and eggs use evidence from the native reproduction process. Offspring inherit an owner when the parents agree and roll their own starting loyalty. Marked eggs with matching inherited ownership can stack. Growth recalculates health using the adult prefab and preserves the juvenile's health percentage, loyalty, and validated skill for the same owner. Legacy tames or custom spawning paths without reliable origin evidence are left unverified.

Set `[Compatibility]` `LogCreatureInspection = true` to log diagnostics from Inspect or run `kratyr_inspect_creature` while looking at a creature. The report includes gameplay owner, network owner, origin, displayed name, HP baselines, and active progression bonuses.

Keep creature diets with your food-taming provider. The ordinary Neck accepts the exact prefab ID `FishRaw` when it is in the LetMeTameYou Neck diet. This expansion adds no meal-healing rules for natural tames.

## Staff of Recall

Craft at a Forge with 5 Surtling Cores, 20 Ancient Bark, 10 Iron, and 20 Crystal. Equip the staff and use primary attack on clear ground. It recalls your active followers beyond the host's nearby range, including saved followers outside loaded areas and companions currently loaned to you. Staying creatures remain eligible for the monument. This build uses Valheim's skeleton staff model.

A successful cast costs 20 health and 40 Eitr at Blood Magic 0. Blood Magic reduces both costs by up to one third. The host can tune the base costs under `[Recall]` with `StaffBaseHealthCost` and `StaffBaseEitrCost`. The staff has a ten-minute real-time cooldown and applies Magic Sickness for three minutes. While sick, health and Eitr regenerate at 10% of their usual rates. Each upgrade trims 30 seconds from cooldown and 10 seconds from sickness. Quality 19 removes sickness, and quality 20 reaches the 30-second cooldown floor.

Lower upgrades use Ancient Bark and Crystal at the regular Forge. The Forge of Potential uses one weapon idol (`Upgrader0Weapon`) per upgrade.

## Creature Recall Monument

Build under **Misc** in the Hammer menu near a Forge with 20 Iron, 50 Stone, 10 Surtling Cores, and 20 Ancient Bark. Press **E** to open the monument. Deposit one or five cores from inventory, select your own active followers, staying claims or summons, then use **Recall selected**. The bank belongs to the monument and persists in the world's save. This build uses the carved ward stone model.

| Creatures recalled | 1–3 | 4–6 | 7–10 | 11–15 | 16+ |
| --- | ---: | ---: | ---: | ---: | ---: |
| Surtling Cores | 1 | 2 | 3 | 4 | 5 |

The monument charges for the number that arrives. Both tools relocate the existing creature and preserve its name, health, loyalty, orders and slot usage. Actively ridden creatures stay in place. The monument preserves active loans by omitting creatures borrowed by another player. Use open ground for large batches. Each use supports up to 32 companions, subject to usable landing space.

## Neck summon recovery

MagicPlugin's Neck Totem summons eat the prepared Raw Fish item from the ground or through Cartur's Feeding Trough. Process caught fish at the food preparation table first. After combat, tell the Neck to stay near the food. A meal restores up to 20% of max health when hungry, then keeps the summon fed for five minutes of world time. Meals still count as ordinary loyalty care.

The host controls both settings under `[Summons]` in `com.kratyr.companions.cfg`. `NeckMealHealPercent` defaults to `20`. `NeckPassiveHealPercentPerDay` defaults to `0`. Set it to `25` to recover a quarter of max health during one game's day length of loaded time outside combat. These Necks use these rates in place of the game's fed regeneration. Ordinary tames retain their usual healing.

## Leadership

By default, earn one base XP per minute near an active follower, 0.25 base XP when a companion lands the killing blow on a wild creature, and two base XP per level earned in Balrond's Taming skill when Balrond Extra Skills is installed. A kill credits the current handler, then the borrower or owner if the companion is staying. This applies to tames and summons. The host supplies the XP rates and uses the raw Leadership level for capacity. Valheim and installed skill mods govern the skill curve and death loss.

| Leadership level | ≤ 0 | 3 | 6 | 10 | 15 | 20 | 30 | 40 | 50 | 60 | 70 | 80 | 90 | 100 | ≥ 120 |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Follower slots | 1 | 2 | 3 | 4 | 5 | 6 | 7 | 8 | 9 | 10 | 11 | 12 | 13 | 14 | 15 |

Each threshold applies until the next listed level. Configure the host in `BepInEx/config/com.kratyr.companions.cfg`.

| Setting | Effect |
|---|---|
| `[Leadership] BaseFollowerSlots` | Minimum capacity at any level, including zero and below. Use -1 for unlimited. |
| `[Leadership] FollowerMilestones` | Ordered `level:total-slots` pairs, such as `5:2, 15:4, 50:8`. Levels must increase and slot totals must stay level or increase. An empty list uses the base at every level. |
| `[Limits] MaxClaimedCreatures` | Base claim capacity, ten by default. |
| `[Leadership] LevelsPerClaimBonus`, `ClaimSlotsPerBonus` | By default, add one claim slot per 20 levels. |
| `[Leadership] XpPerMinuteWithFollower`, `XpPerCompanionKill`, `XpPerTamingLevel` | Set a rate to zero to disable that source. |

Disable Leadership to use the fixed `MaxTameFollowers` setting.

## Trust, Bond, moods and Guard

Trust retains the saved Loyalty value and drives moods and reliability. Personal Bond starts at zero. Each creature remembers up to eight players, protecting its current owner and borrower and replacing the longest-inactive unprotected entry when needed. Bond grows by 0.3 points per minute within 16 metres of the creature while it is loaded, 0.25 for a qualifying combat action near its handler every 30 seconds, 0.5 for an attributable hungry meal, and 0.75 on the existing pet cooldown. A player who hurts the creature loses their own Bond. Offspring start new Bonds and keep them as they grow.

Under `[Bond]`, set `GraceDays` and `LossPerDay` on the host. The defaults are three in-game days of grace followed by five points lost per day. At those settings, 80 Bond becomes 60 after seven days away. Set `LossPerDay = 0` to disable absence decay. The calculation uses elapsed game time since the last positive contact, including time while a player is offline or a creature is unloaded.

Nearby active following, riding, meals and pets build loyalty. The default pet cooldown is ten minutes per creature. Ordinary damage costs 0.8 points per full health bar lost before species modifiers, with an additional six points for a damaging hit from the owner, borrower or handler. Neglect starts after two hours without care and can lower loyalty to 30%. The mod accounts for elapsed world time when the creature loads again.

New tames draw starting Trust and Reliability from the built-in [creature roster](CreatureLoyaltyTuning.csv). A boar starts with 52–68 Trust and 90–100 Reliability. Trolls, Vile, and Abominations start with 5–15 Trust and 8–22 Reliability when tamed. Each star subtracts four starting Trust points from these tames. Trust rolls cluster around the middle of each starting range. New summons average 85 Trust at every star level, with most starting between 75 and 95. Creatures keep their saved Reliability through maturation and retaming. Legacy creatures with a missing Reliability value roll it once. Recruitment times in the roster are reference and proposal values for taming providers.

An active follower rolls every 180 seconds spent near its handler while unridden and in a normal mood. Higher Reliability and Leadership lower incident risk. Lower Trust also makes severe incidents more likely. Telling a companion to stay leaves its current mood and timer in place. The assigned combat mode resumes after the mood.

| Mood | Behavior | Recovery |
|---|---|---|
| Scared | Flees a nearby enemy for 6–20 seconds | 55% on pet, 35% on valid command, or timeout |
| Lazy | Idles for 10–25 seconds | 90% on pet, 85% on valid command, or timeout |
| Distracted | Takes a short detour for 10–30 seconds | 55% on pet, 20% on valid command, or timeout |
| Independent | Gives up its follower slot and wanders for 1–3 minutes | Accepts a new Follow order after timeout |
| Vicious | Tries for one native attack on a nearby player or follower | Finishes its attack, times out, or calms when petted |
| Rebellious | Attacks a nearby player or follower for 5–15 seconds | Petting has a chance to calm it |
| Angry | Acts hostile for 2–10 minutes while remaining tamed | A pet or defensive stagger can calm it. At critical loyalty, a handler hit can break the bond. |
| Destructive | Approaches an eligible prop and damages it for up to 10 seconds | Ends on timeout |

**Reassure** in Inspect counts as a command for the three mild moods. There are five seconds between attempts per creature. Hostile moods can override Passive while active. Zero loyalty breaks the bond, drops claim and loan, and frees the follower slot. A mounted creature goes wild after dismount. A wild summon still counts against the original summoner's staff limit while it exists. See [mood tuning](CreatureMoodTuning.csv) for frequencies and cooldowns.

Feeding a tame can make it Content for 30–120 seconds, scaled by Reliability. Content lowers mood risk and has a ten-minute cooldown between starts by default. Feeding keeps granting ordinary care during that cooldown. Creatures with low Reliability get shorter and weaker protection.

The host can set `BehaviorCheckSeconds`, `BaseMisbehaviorChance` and `Species` under `[Loyalty]` in `com.kratyr.companions.cfg`. A risk setting of zero disables new mood rolls. For species overrides use `prefab:start-min,start-max,reliability-min,reliability-max,gain,loss[,risk-multiplier]` and separate entries with semicolons. The older four-number format still works. The old generated Troll default migrates to the built-in roster. `[Moods]` contains Content durations and cooldown, `EnableDestructiveMood`, and `DestructiveTargets`. `EnvironmentOnly` protects player-built pieces. `CraftingStations` adds player-built crafting stations, and `PlayerStructures` includes other player-built pieces. Destructive strikes apply direct damage to eligible props.

**Guard** responds to creatures that damage the companion's nearby owner. Unclaimed followers use their active controller. **Defensive** responds to creatures that damage the companion itself. Both modes keep the actual attacker as their target for up to 12 seconds.

## Taming and riding providers

For broad taming and selective riding, use [LetMeTameYou](https://thunderstore.io/c/valheim/p/Meldurson/LetMeTameYou/) for species, diets, times and progression gates. Leave Food taming on **Inherit** in [Zephyrfit Taming](https://thunderstore.io/c/valheim/p/Zephyrfit/Taming/) for those species. Choose rideable prefabs in `Zephyrfit.Taming.cfg` under `[Mount Bridge] Allowed riding prefabs`. Zephyrfit's guard systems yield on recognized Kratyr-managed creatures.

Kratyr's local `[Compatibility] KeepFollowerCollision = true` setting keeps the primary body collider solid for tames and summons, including replicas simulated on another peer. It disables Zephyrfit's separate follower pass-through. Mounted collision continues to use the saddle behavior.

After first launch, edit `BepInEx/config/LetMeTameYou_DefaultTameList.yml` and any installed `LetMeTameYou_*.yml` presets on the host. To exclude a creature, replace its enabled entry with `removeTameable: true` under its prefab ID. The seven main bosses in the shipped file use `Eikthyr`, `gd_king`, `Bonemass`, `Dragon`, `GoblinKing`, `SeekerQueen` and `Fader`. Extra packs may also define modded bosses. Zephyrfit's administrative tame list is under `[Administrative Taming] Forbidden prefabs`.

LetMeTameYou's converted noncombat animals support following, mild moods and Destructive. A hostile mood roll on one of these animals becomes Independent. Cartur's trough serves meals through Valheim's normal consume event, which Kratyr uses for loyalty and Content. Keep `MoreTameableAnimals = false` and `ExtraTameables` empty in `cartur.feedingtrough.cfg` when LetMeTameYou manages those species.

## Implemented in source

* Compatible Tameable + MonsterAI creatures, no fixed species whitelist; native summon detection uses positive maxInstances, unsummon distance/logout fields, a persistent summon flag and optional explicit prefab list.
* Ownership and active controller stored independently, under namespaced ZDO keys. Ownership persists when stopping follow; releasing a claim preserves follow when host allows unclaimed followers.
* The host validates identity, eligibility, range, permissions and limits, then reserves slots while the creature's simulation owner applies the command. Managed tames and summons restore their follow target by character ID.
* Host counts claims/followers using world ZDOs, including unloaded saved creatures and prior native follow assignments where recognized. It scans on command, not each frame. Dead/removed ZDOs no longer count once removed. No forced eviction.
* Active summons and borrowed creatures use follower slots. Permanent tames use their owner's claim slots. Supported staff casts check capacity per caster and summon creature type before spawning. The host also counts saved summons in unloaded areas. Loans, roaming and wild bonds retain the staff attribution. A cast at staff capacity is blocked or dismissed if the host sees additional saved summons.
* The MagicPlugin Neck Totem uses the equipped totem's upgrade level as its per-caster cap. Its configured cooldown scales from full duration at Blood Magic 0 to half duration at skill 100.
* With `[Summons] RequireFollowerSlotOnCast = true`, a summon admitted by the staff check roams when follower slots are full. Once a follower slot opens, use N or **Follow me** to recruit it. Staff distance and logout rules still apply.
* Stay sets a native patrol point where the creature is standing. Follow clears that point. Permanent tames update the native saved follow name. Older summons with no stored caster ID fall back to the native saved name when that name is unique.
* Basic rename protection for recognized RPC signature. Petting, feeding, riding, damage, other mods' interactions are NOT all protected yet.

## Important limitations / risk areas

* The Release build and rules tests pass against the local setup. In-game FPS, multiplayer and individual staff interactions still need playtesting.
* Summon commands require a recognized `Tameable` with `MonsterAI` and an identifiable summoner. `ExtraSummonPrefabs` accepts exact prefab names for tames with custom summon indicators. Enable `LogCreatureInspection` for classification details.
* Aggressive uses native AI. Passive prevents new native attacks. Defensive and Guard use actual damage to identify retaliation targets. Mod-specific scripted attacks can follow their own combat logic.
* Per-creature follow distance is stored in centimeters. New managed creatures and Default resets use the host default dynamically. During normal follow movement, the simulation owner approaches or steps back to within half a meter of the configured horizontal spacing where the terrain allows a path. This uses Valheim's pathfinding. Disabling individual distance uses the stock follow behavior. Clients wait for host settings before applying overrides.
* Kratyr claims from previous versions keep their IDs. Old claims can show a player ID while the owner is offline until the owner's name is saved with a command. ImprovedTames uses separate claim data. Adoption of legacy native follows requires a unique character name.
* A creature may be unloaded when giving an ordinary roster command, or ownership may transfer during the command. The host times out after 12 seconds. The staff and monument can relocate saved companions with their existing state.
* Claims and controller slots persist while offline. The monument can list eligible unloaded claims and summons. The regular roster continues to list loaded creatures. Removing the mod leaves existing saved companion data in place.
* Restart all peers after changing startup or compatibility settings. The host supplies follow-distance settings, command range and roster capacity. Keep prefab exclusions consistent across peers. Existing companions keep their assignments when a limit is lowered.

## Layout

`Core/Plugin.cs` lifecycle; `CompanionConfig.cs` settings; `CompanionState.cs` data + pure rules; `GameAccess.cs` native/private API adapter; `Networking/CompanionNetwork.cs` host validation and owner dispatch; `Patches/CreaturePatches.cs` interaction guard; `Patches/BehaviorPatches.cs` combat, distance and restoration; `UI/CompanionMenu.cs` menu and inputs. `Tests/RulesTests.csproj` is an independent rules harness using a minimal ZDO test double.

Run rule tests on Windows after installing the targeting pack:

```powershell
dotnet run --project .\Tests\RulesTests.csproj
```

See `Tests/PLAYTEST.md` for in-game checks.
