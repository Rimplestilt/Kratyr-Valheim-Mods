# Kratyr Companions

**For the full experience, we highly recommend installing [Kratyr Taming](https://thunderstore.io/c/valheim/p/LiminalModding/Kratyr_Taming/) alongside this mod.** Tame and breed more creatures, keep them fed with troughs, and outfit eligible mounts with saddles and saddlebags. Kratyr Companions also works on its own.

Kratyr Companions brings four companion classes to Valheim. Sustain magical summons as a **Summoner**, train and ride tamed animals as a **Beastmaster**, put tamed enemies to work as a **Warden**, or build and maintain golems as an **Artificer**. Use the roster to claim and lend companions, issue group orders, and track Trust and Bond. Open a companion’s Creature Page to check its health, train attributes, and review its personality traits.

Join the [Kratyr Discord](https://discord.gg/YzpbN4sZ) for releases and discussion.

## Compendium

Open **Compendium** beside Settings to search 17 guides to taking a first companion, staff orders, wellbeing, classes and Chronicle milestones. Back or Escape returns from an article to the guide index, then to your previous menu view. **Settings → Menus → Show Compendium button** controls its visibility.

## Player Chronicle

Combine topic, class and award filters in **Milestones**. Deeds grant one medal. Short tracks only grant the rarities shown. Five core medals complete a regular track, even when an optional sixth Mythic challenge remains. Open any card for the actual reward of each stage. The default rewards are 20, 50, 100, 200, 500 and 1,000 MP from Bronze through Mythic.

Journey and loan time counts active travel together. For **A Bond Without Borders**, reach 100 personal Bond as the borrower after at least one hour of active travel and ten new Bond points above your previous best. Co-op challenges appear during multiplayer. Archived medals remain credited. Update the server and clients together and back up your character before upgrading to the new Chronicle save format.

Open **Player → Chronicle** in the Companion Menu to view your character’s recorded companion history across worlds. Select a headline number, class or milestone on Overview to explore its details. Earned tiers remain in your history when an optional tracking source is unavailable. Milestone stages credit Medal Points once. In your own world, or on a server with **[Chronicle] → Trust portable medal saves = true**, open **Milestones → Claim Rewards**, enter an amount or select **Claim all**, choose Soul Essence or Anima Dust, and confirm. Each point grants one unit. Medals and lifetime earned points stay with your character. The currency goes to the wallet in the current world. Toggle local milestone notifications and sound in Companion Menu settings.

### Hall of Companions

Open **Player → Chronicle → Hall of Companions** to compare records, choose earned titles and treasure up to 24 companions. Memorial keeps confirmed losses, with a grayscale portrait and the cause of death when known. Only link older records if you recognize them as the same companion.

## Compatibility and installation

Back up your world and characters before upgrading. The expanded Chronicle and training records require the new version. To downgrade, restore the matching backup.

This release targets **Valheim 1.0.32** and **BepInExPack Valheim 5.4.2360**. BepInExPack is required. Install the same release on the host or dedicated server and every participating client. Keep prefab exclusions and extra summon lists consistent across peers.

The health bridge validates StarLevelSystem 1.34.0, 1.35.0, 1.36.0, 1.36.1, and 1.37.1. A provider mismatch or pending multiplayer settings sync can pause HP recalculation. Saved creature progression is retained, and valid bonuses are recalculated when support returns.

### Optional integrations

| Mod | What it adds |
| --- | --- |
| [Jötunn 2.30.2](https://thunderstore.io/c/valheim/p/ValheimModding/Jotunn/v/2.30.2/) | Required for Leadership, Summoner, Beastmaster, Warden, Artificer, the Staff of Recall, and the Creature Recall Monument. Install it on all peers to use those features. Without Jötunn, disable `[Leadership] Enabled` on the host to use the fixed follower cap, or set `BaseFollowerSlots` to the desired level-zero cap. |
| Kratyr Taming | Adds taming, breeding, feeding troughs, saddles and ground riding. Use the same versions on all peers. With either legacy taming provider installed, Kratyr Taming stays in catalog mode. |
| Balrond Extra Skills | With Leadership registered, earned Taming levels can grant Leadership XP. |
| LetMeTameYou and Zephyrfit Taming | Compatibility with their taming and mounting providers. If LetMeTameYou supplies food taming, leave Zephyrfit food taming on **Inherit** for the same creatures. |
| Adventure Backpacks 2.4.8 | When both mods use **I**, the creature inspector takes priority while aiming at a tame or summon. |
| MagicPlugin | Supported Neck Totem summons can eat prepared Raw Fish to recover health. The totem keeps its own per-caster summon cap, which is based on upgrade level. |
| Cartur's Feeding Trough | Meals provided through Valheim's normal consumption event count toward loyalty and feeding effects. Prepared Raw Fish can also be fed to supported Neck summons. |

Use one mod to issue follow and claim orders. Disable ImprovedTames and Cartur's Follow Command if they manage the same creatures. Kratyr supports eligible `Tameable` creatures with compatible AI. Scripted attacks, custom AI, or unsupported summons can behave differently.

## Creature controls

| Default input | Action |
| --- | --- |
| **C** | Open the aimed creature's Ability page, or open the roster with no creature targeted. |
| **Q / E** | Turn pages in an open Creature Book, cycle roster tabs without an open book, or change filters in the Command Staff menu. |
| **Shift+Q / Shift+E** | Switch between Following, Claimed, Nearby, Summons and Player while browsing a Creature Book in the roster. |
| **Shift+C** or **I** | Open the aimed creature's Overview page. |
| **Shift+N** | Claim the unclaimed companion you are looking at. Follow orders stay unchanged. Release claims in the Creature Book. |
| **N** | Follow or unfollow the creature you are looking at, or accept an available loan. |
| **E** | Use the normal pet interaction on supported permanent tames. |
| **F9** | Open the tactical Command menu. Rebind `CommandMenu` if another mod uses F9. |
| **Right mouse button** or **Esc** | Close the creature roster or inspection. |

Keyboard movement remains active in the roster and inspection. The mouse controls the menu while gameplay clicks and camera look are blocked. Editing a nickname pauses gameplay input. Press **Enter** to save or **Esc** to cancel and return to the Creature Page.

- **Unfollow all** frees the follower slots used by your active followers in command range. **Auto Fill** fills available slots with the nearest eligible tames you claimed or summons you cast. Active loans and open loan offers are skipped.
- **Aggressive** engages wild creatures regardless of faction or species. Wild creatures can target companions in return. Enable **Ignore Deer** on an individual companion to spare deer. **Passive** holds attacks, including tactical Attack orders. **Defensive** retaliates against hostile creatures that hit the companion. **Guard Player** responds to hostile creatures that hit the nearby player the companion currently follows, including a borrower. **Guard Followers** responds when a hostile hits another nearby follower of the same handler.
- **Assist Player** engages only nearby enemies the companion's current handler has damaged. This can include several enemies at once, and each stays eligible while alive. An enemy hitting the player or companion does not qualify it. Use the same Companions version on the host and all clients.
- Set combat mode and **Aggressive target priority** at the bottom of Overview. **Closest** uses normal targeting. **Prioritize weak** favors lower maximum HP and skips bosses. **Prioritize strong** favors higher maximum HP. The **Details** tab shows damage and the calculation of companion stats and bonuses.

### Command Staff

Craft the **Command Staff** at a level 1 Workbench with 6 Wood, 2 Deer Hide, 2 Leather Scraps, and 2 Greydwarf Eyes. It weighs 1 and grants no combat bonuses.

Hold right mouse and press **Jump** to dodge with the Command Staff equipped. A regular right-click opens the command menu.

- Left-click to mark or unmark targets in command range. Leadership extends command range and creatures can have their own range bonuses. The staff has three shared object marks, separate from companion selection. Your selected summons are purple, beasts green, Wardens rust red and constructs blue. Resources, items and chests use aqua. Look within 5° of straight down for **Clear marks**, then left-click. Look within 5 degrees of straight up to mark your active followers in command range automatically. Companion marks stay until the lost-distance boundary. The staff menu shows each marked companion’s distance and command range. Out-of-range companions skip commands, including calls while fading, and become eligible again when they return.
- A yellow plus marks one friendly target for support abilities. Left-click another player, another player's companion, an unclaimed tame or a friendly creature. Clicking a new friendly moves the plus. Click your own companion to select who acts, then use an ability with the matching plus.
- An orange-red crosshair on the ability wheel, hotbar or ability tile means it accepts enemy marks. Mark a companion and up to three enemies, then right-click and choose the ability. Cripple, Blood Scent and Intimidate select the closest eligible enemy to each companion within 18 m of both companion and caster. Pack Hunt chooses the closest mark reachable by at least two ready beasts and sends them to the same enemy. Blood Scent ends when its target dies. Enrage prioritizes each surviving mark in turn and resumes its usual rampage once none are in reach.
- Right-click a companion in command range to open its command menu, or right-click after marking multiple companions to command the group.
- Middle-click walkable ground in command range to place a red X and send marked companions there. Companions with a Hold order move their hold point when they arrive. Other companions resume their previous behavior. Companions that are disobeying ignore the order.
- The command menu combines Leadership and abilities for all marked companion types. The **All** checkbox shows disabled abilities and their requirements. Clear the checkbox to show only abilities you can use. Filter by Leadership or a specialization represented in the selection. A new selection opens on **All** categories. Pack Hunt requires two ready marked beasts.
- Soul Ward and Subsume charge per eligible marked summon, with the total shown on the ability tile. When resources cover only part of the selection, earlier marks take priority. Failed targets refund their share. Bind Circle uses one cast for eligible nearby summons, including unmarked ones. Soul Link heals eligible marked summons in one cast. Subsume and group dismissal require confirmation.
- You can mark a fallen companion during its fading window and call it without reviving it or resetting its timer. Call Followers uses separate landing spots and each follower's own cooldown. Enrage and Guardian use one player cooldown per group cast.
- The menu shows selected names, abilities, follow distance, combat mode, and target priority. Mixed settings stay in place until you choose a value. Issue successive orders from the same window, then close it with Escape, right-click, or a click outside it.
- With the staff equipped, select workers and cast **Work Detail** on a marked or aimed tree, sapling, log, damageable boulder or ore deposit. With resource marks and no workers selected, the wheel sends all eligible nearby tamed enemies. Followers split up their first targets where possible, then choose the nearest remaining job. Work Detail starts with 1 job and 20 seconds, gains 1 job per rank up to the staff's 3 slots, and gains 5 seconds per rank up to 180 seconds. Confirmed work orders clear their resource marks.
- Mark a dropped item for **Haul**, a chest for **Stockpile**, or a hostile creature for **Pack Hunt** or **Intimidate**. Existing ability unlocks, cooldowns, and permissions still apply. The host and all clients need the same Companions version.
- Select **Rename** on the Creature Page to edit a claimed companion's nickname in place. **Show modifiers** controls the companion's modifier names or golem material prefix.
- **Make loanable** parks a companion and offers it to another player. A borrower can issue orders until the loan is returned or recalled. Unfollowing frees a follower slot while preserving an active loan.
- Active tames, summons, and borrowed creatures share follower slots. When a supported staff permits a cast but all follower slots are occupied, the default setting lets the new summon roam until recruited.
- **Summons** shows your summons across the world, including unloaded summons. It groups them as Following, Lost, Not following, or Loaned. Living summons in all four groups occupy staff capacity for their original caster.
- Purple rows are summons, green rows are tamed beasts, and orange rows are tamed enemies. Creatures you claim or lead have brighter rows. Customize prefab classification with `ExtraBeastPrefabs` and `ExtraEnemyTamePrefabs` under `[Interface]`.
- A yellow outline marks your selection on every roster tab.
- Open the map and select **Follower color** in the upper right to choose a highlight for your followers on the map and minimap. **Same as name** is checked by default. Uncheck it to save a separate map color for your own followers. Other players' markers use their shared name colors when map coloring is enabled. The map has separate switches for your followers, other players' followers, and their marker colors. All three start enabled. Active followers use colored diamond markers in place of their Cartur or Zephyrfit pins.
- Active companion statuses appear on separate lines above the overhead name and on the follower HUD. Blue **Repairing** marks a golem receiving HP repair. Blue **Maintaining** marks a Warden approaching or servicing a golem.
- Use **Follower HUD** in the upper-left corner of the roster to show current and maximum HP at the bottom right of the screen, including while the roster or Creature Page is open. Red text shows active moods and Lost followers. A red circled X means the follower is unavailable for regular commands. The letter beside each row shows its combat mode (A for Aggressive, D for Defensive, P for Passive, GP for Guard Player, GF for Guard Followers, or AS for Assist Player). Check **Simple** beside the HUD toggle to hide the letters. The host supplies the last recorded HP, status and combat mode of unloaded followers.
- The Command menu offers **Follow**, **Hold**, **Attack**, **Retreat**, and **Rally** for one or all eligible followers in range. Aim at a hostile creature before opening the menu to use **Attack**. Leadership and companion Discipline can extend the command range.
- The Creature Page remembers its tab when you inspect another creature or reopen the menu.

## Follower travel

Nearby active tames and summons can follow you through linked portals and dungeon entrances or exits. Travel starts with a **15 m** departure radius and adds **0.25 m per Leadership level**, reaching **40 m** at level 100 and **65 m** at level 200. Set `BaseRadius`, `LeadershipMinimumLevel`, and `MetresPerLeadershipLevel` under `[Follower Travel]`. The base radius applies through the minimum level, and each level above it adds the configured distance. Portals and dungeons have separate switches. The HUD shows arrivals in green and out-of-range followers in red. Followers need clear space at the destination.

Followers left behind by a completed trip are marked **LOST** if they are outside command range at the destination. On foot, a follower must stay separated for 12 continuous seconds. The threshold is the largest of 150 m, twice its command range, the host's configured lost distance, and its follow spacing plus 10 m. Surefooted Joints increase the incline a golem can climb and recover part of its lost uphill speed. Their seven tiers grant 10%, 20%, 30%, 40%, 50%, 60%, and 75% to climbable grade and uphill speed recovery. The Regroup Joint augment gives a golem 5% to 35% extra movement speed while following its handler back from beyond command range. Lost followers roam while loaded and resume following when their handler returns within command range. They stay on the Following tab and hold their slot until you return or choose **Remove from Following**. Removing a lost follower keeps its claim or loan. Managed summons can remain at a distance while this feature is enabled, and their staff capacity still follows the caster. Configure `EnableLostFollowers` and `LostFollowerDistance` under `[Follower Travel]`.

Stuck ground followers try wider routes around both sides of an obstacle and recent points along your route. They can move farther from you while finding a way around, then resume their usual follow distance. They keep trying the native path while waiting to probe another detour. Jump-capable creatures can hop up low terrain ledges. Non-passive followers can clear small wild saplings directly blocking them, with planted trees, structures, and ward permissions respected. The host can toggle `EnableFollowerDetours`, `EnableFollowerHops`, and `ClearWildSaplings` under `[Movement]`. Each creature's network owner finds the route locally.

Regular commands start at **40 m** and add **0.5 m per Leadership level** by default, including above level 100. Set `NearbyRange`, `CommandLeadershipMinimumLevel`, and `CommandMetresPerLeadershipLevel` under `[General]`. Golems use this same radius for commands and Nearby, with bonuses from Artificer and Discipline. The tactical menu keeps its own settings and grows until its configurable `MaximumRange`.

Use **Call Follower** from a follower's Ability tab, or aim at a follower and cast it from the Ability Wheel or Hotbar. The follower must be actively following you, within regular command range, and on the same side of any transition between the surface and a dungeon. The ability starts unlocked. A successful call starts a **5-minute cooldown** for that follower at rank 1. Upgrades cost one Leadership point and reduce the cooldown by **5 seconds** per rank, down to **30 seconds** at rank 55.

### Player resurrection

By default, a lethal hit leaves you **Downed** for two minutes. Press **Interact** to revive yourself, or have another player hold **Interact** for three seconds within 3 m. The reviver spends one health mead after completing the hold, preferring Minor, Medium, then Major. Revival restores 25% of your maximum HP. **Resurrection Sickness** shows the remaining cooldown. A lethal hit during the cooldown causes normal death. Hold **Run + Interact** for two seconds to give up early.

The host can adjust these rules under `[Player Resurrection]`. Use `[Fading] Enabled` to control companion resurrection independently. Kratyr defers player resurrection to Balrond SecondChance when it is installed. To use Kratyr player resurrection together, disable Balrond SecondChance on the host and every client. To defer to another provider, add its plugin GUID to `ExternalRevivalPluginGUIDs` and restart. Update the host and clients together.

## Creature training

Eligible creatures earn individual training from validated combat, sustained following, and recovery. Surviving hostile physical hits trains Fortitude, which retains previous Resilience progress. Hostile elemental hits train the new Resilience. Healing and revival train Recovery. Strength boosts melee attacks and Precision boosts ordinary projectile attacks. Potency increases Rest healing and Focus shortens future Rest cooldowns. Ingenuity speeds up harvesting strikes without increasing yield. Verified tree damage can train Ingenuity. Training levels award points the registered owner can allocate in **Creature Page → Attributes**. Use **+** to preview a point and **−** to undo a pending point. The counter shows the points left to allocate, and Total shows the effective level after overflow. **Spend** saves the allocation, and **Cancel** clears the preview. Choose **Reset allocations** and confirm to return all allocated TP for 100 Soul Essence or 100 Anima Dust for a golem. Natural ranks, XP, stars and other TP purchases stay unchanged. **Traits/Modifiers** lists Kratyr personality traits first, followed by any StarLevelSystem modifiers and Elite Creatures Reborn mutations on that creature.

The default natural cap is 100 levels per attribute. Allocated points add to the total separately. For example, 100 natural Strength and 5 allocated points give a total of 105. The XP fraction shows progress toward the next natural level.

**Recovery** increases healing received through regeneration, meals that heal, Rest, and Soul Link. The default is +0.5% per effective point, capped at +100%. Overview shows whether the creature can eat dropped food, whether it is hungry, and which foods it accepts.

**Discipline** trains from verified meals, carried-out tactical orders, and successful calming. Before training modifiers, a meal grants 2 natural Discipline XP, a tactical action grants 1.5 XP at most once per minute per creature, and successfully calming a disobedient companion grants 6 XP by petting or 3 XP by command. Discipline increases command range and adds up to 25% to Work Detail damage and the Pack Hunt follow-up bonus by default. The healing and task-power curves are configurable under `[Training Attribute Effects]`.

Creature training points are shown as **TP**. Owners can spend 5 TP to reroll a trait or 3 TP to add a trait in **Traits/Modifiers**, up to three total. Both rolls use the creature’s eligible trait pool. In **Overview**, 1 TP raises Reliability by up to 10, to a maximum of 100. In **Attributes**, adding a star costs 5 TP for the first purchased star, 10 for the second, 15 for the third, and so on. Existing stars do not increase the initial price. Buying a star refreshes combat stats while keeping the same percentage of current HP. On the host, `[Creature Personality] AllowTraitRerolls` toggles rerolls, and `[Individual Training] MaxTrainedStars` defaults to 50. Set it to 0 to disable star purchases.

Offspring start with their own training. Unrolled personality traits are revealed at adulthood and saved juvenile traits carry over. For a tame you know was born from tamed parents and grew up with an unverified origin, enable `devcommands` as the local host, aim at your own or an unclaimed tame, and run `kratyr_record_offspring`.

When offspring roll at least one trait, `[Creature Personality] InheritanceChance` controls their chance to draw one trait from eligible parental traits. The default is 15%. Remaining slots roll from the usual pool. Mobility traits can depend on species or movement type. For example, Web-Footed can appear on Necks and crocodiles.

**Amphibious** gives a creature the ability to swim and improves its swim speed and acceleration. It has the normal trait weight for Necks and crocodiles and 12% of that weight for other companions. **Heavy-Footed** reduces jump height by 15% and stagger buildup and knockback taken by 5%. Rank 2 changes those reductions to 25% and 10%, and rank 3 changes them to 40% and 20%. Ranked traits roll at 80%, 17%, and 3% after the trait is selected, including when inherited. The Traits tab displays (2) and (3) for the higher ranks. Existing Heavy-Footed creatures keep rank 1 and gain its resistance.

With `[Breeding] EnableOffspringStarInheritance` on, verified domestic parents pass down a star roll to direct births and eggs, including LetMeTameYou Neck eggs. Defaults are 78% within the parents' range, 20% one or two stars below the lower parent where the species floor allows it, and 2% one star above the higher parent. Adjust `BelowParentChance` and `AboveParentChance` on the host. Newly laid eggs store the roll. Eggs laid before the update use their original hatch rules.

## Mount mobility

With Kratyr Taming 0.7.11 or later, eligible summons and golems use the riding profile of their source creature. Fit ordinary riding gear in the Mount tab. Dismissal, expiry, reclaim or permanent death drops the gear at the creature. Fading preserves it. Aim at any stranded cargo and use `kt_cargo_recover` to recover the contents as the keeper.

With Kratyr Taming active, open **Creature Book → Mount** to compare stats and innate rolls or change gear by dragging or Shift-clicking. Controlled travel earns one creature Riding XP per 20 metres by default. Successful paid jumps train Agility, which lowers the cost of future jumps. Swimming trains Endurance. Jumping in place adds no forward movement.

With active Kratyr Taming, Shift + E mounts a saddled creature from its body. While riding, press Shift + E to switch Manual and Auto, E to interact or mark your mount with the Command Staff when no usable object is targeted, or Ctrl + E to dismount. Steering overrides Auto until you release movement.

Press your usual jump button on a ground mount. `R` toggles mounted auto-sprint by default. `[Mount Mobility]` has host toggles for jumping and swimming and a local `AutoSprintShortcut`. Mounts still need a compatible saddle from the game or a mounting provider. Remove Balrond Mount Jumping to use Kratyr’s jump and sprint controls.

Lox, bears, boars, and moose have low jumps. Ulv leap faster and farther than wolves. Asksvin have a fast, low pounce, ticks have a short pounce with medium height, and blobs such as Growths leap high with little forward speed. Necks and crocodiles swim faster than boars. Kratyr Taming gives other ground mounts a small hop and preserves native swimming.

Use `PrefabOverrides` with `Prefab=jump height,swim speed,forward speed,max forward reach`. Heights and reach use metres, and speeds use metres per second. For example, `Asksvin=0.95,1.35,9,7.5`. Older two-value entries keep the preset forward speed and reach. A swim speed of zero keeps native swimming. Forward reach is a limit, and actual distance also depends on the terrain and airtime.

Newly tamed unstarred Trolls, Vile, and Abominations start at 5–15 Trust and 8–22 Reliability. Summons average 85 Trust, with most starting between 75 and 95. Tune species defaults through the `[Loyalty] Species` overrides.

Agility, mobility traits, and up to 8% additional height at 100 Bond with the rider modify jump height. Endurance and swim traits modify mounted swim speed. Jumping spends a small amount of mount stamina. The Attributes tab previews the contribution of training points for applicable species.

In a locally hosted test world, enable `devcommands` and aim at a living companion. Use `kratyr_train_attribute Vitality 5` to add natural Vitality levels or `kratyr_train_level 3` to award overall training levels and their points. Dev-command tames normally use the `NaturalTames` training setting. A successful grant can also enable test training on a dev-command tame when that setting is off. The grants are saved on the creature.

## Leadership, loyalty, and moods

Tamed creature progression defaults on in new configurations. Use the same build on the host and all players when testing. The host generates `BepInEx/config/KratyrCompanions/TamedCreatureStats.yaml`. Shared YamlDotNet enables YAML overrides. The 25% default star scaling blend uses one quarter of the difference between zero-star and star-scaled tame stats.

The generated YAML includes species-specific domestication bonuses, such as +100% HP and +40% damage for Neck and +25% HP and +10% damage for Troll. The global fallback is +50% HP and +20% damage, with existing Warden defaults where applicable. The host's existing YAML takes precedence over the generated template. The registered owner's Taming adds up to 50% HP and 25% damage at level 100. Trust and the owner's Bond each add up to 50% HP and 25% damage. The owner's Bond also adds up to 10% ground movement speed and 5% attack animation speed while unmounted. Trust stat bonuses default on for tames and off for summons. Bond stat bonuses default on for both. The host can switch each independently. The Zephyrfit health bridge supports Taming 0.1.67, 0.1.70, and 0.1.71.

The **Combat** tab shows current HP separately from the applied maximum, with the base and Kratyr contribution when a bonus is active. Summons calculate trait and training HP from their full provider baseline. Epic Loot gear can give same-star summons different starting HP. Attribute caps apply to attribute points, and traits contribute their own signed bonuses to the total.

Loans use the registered owner's Taming and Bond for stats. Borrowers build their own Bond over time. A tame's owner can transfer the claim directly to the borrower if they have room. Summons can be loaned and stay bound to their original caster. Trust drives mood behavior and carries over from existing Loyalty saves. Under `[Bond]`, the host can tune `GraceDays` and `LossPerDay`. The defaults are three in-game days of grace and five points lost per day thereafter.

With Jötunn installed, Leadership starts at one follower slot by default. Earn experience by travelling with active followers, having an actively handled companion kill a wild creature, or gaining Taming levels with Balrond Extra Skills. Default milestones increase capacity from two slots at Leadership 3 to 15 slots at Leadership 120. Claims start at ten, with one additional slot per 20 Leadership levels.

Care through nearby following, riding, feeding, and petting builds Trust. Damage and neglect can lower it. Species and stars influence starting Trust. A creature's fixed Reliability influences mood risk even at full Trust. Moods can temporarily interrupt following or combat orders. **Reassure** can help with mild moods. At zero Trust the bond breaks. With dynamic behavior enabled, food and care can improve emotional state. The current handler's Bond, Leadership and the creature's Trust and Reliability affect its chance to disobey. A meal can grant Content under the legacy mood system.

### Temperament and the creature book

The Creature Book's **Audio** slider controls one creature for your character in this world. **Steps** further adjusts that creature's footsteps. Set Audio to 0% to mute it for yourself. Use the same updated build on all players and the host so multiplayer sounds such as Fuling laughter carry the correct creature ID.

If your own followers appear only while editing the HUD, enable **Settings > Follower HUD > HUD compatibility mode** on the affected client. Leave **Show follower HUD** enabled. This mode draws the cards directly during gameplay and hides them while native menus are open. Closing the HUD settings logs a short **Follower HUD check** in BepInEx for troubleshooting.

New profiles enable the temperament system. Open the creature's Overview or Temperament page to see its personality, current mood, active benefits and recent experiences. An approaching episode can give a warning before behavior changes. The HUD offers Simple, Detailed and Compact layouts in the local presentation settings. An Artificer golem shows mechanical condition and maintenance needs. A magical summon responds to its handler, combat and travel.

Use **Sleep** to settle or wake a companion. Parked companions can sleep automatically, summons can go dormant and golems can enter standby. Change automatic sleep in each Creature Book. Active work, feeding or danger can interrupt sleep.

Everyone within the host’s `NearbyRange` of a companion (40 metres by default) gets an alert the first time each episode reaches Severe or Extreme. Hostile and destructive moods in classic mode and broken bonds also warn nearby players. Early warnings stay with the companion’s caretakers.

Install the same version on the host and clients. Settings already saved in a profile take precedence over new defaults. To adopt the new defaults from a development build, stop the game and back up `BepInEx/config/com.kratyr.companions.cfg`. Under `[Temperament]`, enable `EnableFoundation`, `EnableShadowSimulation`, `EnableDynamicEpisodes`, `EnableResponsiveCare`, `EnableImmersion` and `EnableOriginProfiles`. Each player can enable `[Interface.HUD] TemperamentPresentation` and `[Interface] ShowFollowerHud`. Leave deliberate opt-outs in place. Set `[Loyalty] BaseMisbehaviorChance` to zero to stop new disobedience while keeping mood information.

Before upgrading, copy the stopped world, characters, plugin versions and profile configuration, including the per-world experience archive in `BepInEx/config/KratyrCompanions`. Restore that complete set together for an exact rollback.

## Specialization skills

Leadership governs general handling and Taming governs recruitment. **Summoner** trains with magical companions, **Beastmaster** with animal tames, **Warden** with tamed enemies, and **Artificer** with golems. A summoned Neck and a naturally tamed Neck advance different skills. The Creature Page shows the host's assignment. The local roster color overrides are cosmetic.

Earn player XP from damage dealt by active companions in a completed encounter, genuine shared movement, authorized mounted travel, verified feeding, successful reassurance, and Beastmaster births with verified feeder attribution. XP goes to the current authorized handler or rider. A loaned companion trains the active borrower's skill. The default group bonus is 10% per additional qualifying companion, capped at +100%. Six wolves that took part give a 1.5× multiplier. Mixed combat groups share one difficulty-weighted budget based on damage contribution. Individual creature training XP uses its own rates.

The host manages XP and exact prefab or provider overrides in `BepInEx/config/KratyrCompanions/CompanionSpecializations.yaml`. Under `[Specializations]`, set `Enabled` to control XP and `LogExperience` to inspect awards during a playtest. Provider overrides apply only when the named BepInEx plugin is loaded on the host. Exact prefab overrides take precedence over provider entries, and known summon or natural tame origin takes precedence when distinguishing those origins.

With `EnableGameplayBenefits` enabled, each skill improves Bond gain, creature training, order and portal range, Trust retention and obedience for its own companions. The Combat tab shows the current handler's benefits and the authorized rider's saddle benefits. Level 100 grants the full listed bonus. By default the scale reaches 1.4× at raw level 500. Set `Scaling` to `Capped`, `Diminishing` or `Linear`. `DiminishingCeiling`, `Benefits`, `EffectLimits`, `SummonTraitWeights` and `AllowWardenBreeding` control the details. Existing YAML files use defaults for missing fields.

- **Summoner** speeds up supported passive healing and reduces the Staff of Recall cooldown when a summon arrives successfully. At level 100 the lowest-quality staff goes from ten minutes to five. The Staff and Monument retain world-wide reach. New summons roll 0, 1, 2 or 3 traits at 50%, 40%, 9% and 1% odds by default.
- **Beastmaster** improves saddle stamina capacity, use and recovery, supported passive healing, hunger, reassurance and starting Trust for new offspring. The starting Trust bonus is set at pregnancy and carried through eggs and juvenile growth. Existing breeding and gestation timers keep their provider settings.
- **Warden** improves reassurance and mood recovery, and extends threat memory for Guard and defensive Hold. New Warden pregnancies are disabled by default in Valheim and Zephyrfit. Configure domestication HP and damage by prefab in `TamedCreatureStats.yaml`. Explicit prefab values and customized global values take precedence over the built-in Warden profiles.
- **Artificer (work in progress)** uses the Golem Workbench to build golems. Inspect a golem directly or select it in the roster to open the silver-blue Creature Page. It adds Repair and Modifications to the six standard tabs. Following golems appear on the Follower HUD and support Leadership abilities, roster-wide orders, and Command Staff orders. In multiplayer, use the same build on the host and clients. HP Repair and feeding automatically request service control when another peer is simulating the golem. Part repairs and replacements use the Take service control button.

Use the golem Ability tab, Command Staff, wheel, or hotbar to select an operating mode. Normal is free. Defense trades mobility for protection. Speed increases movement and part wear, especially at the joints. Attack trades protection for damage. Overdrive burns pocket wood first, then coal, up to the limit set on that golem. On the golem’s Ability tab, enable **Auto heal below X% HP** to use one resin or coal from Pockets. Enabling it on a golem without Pockets lets it take one from your inventory while you are within 5 m. The threshold starts at 50% and reaches 90% at Repair rank 9. Discharge spends core durability on a fire blast, and Recharge powers nearby summons from Pockets.

The right-side Golem Workbench has **Craft**, **Golem Assembly**, **Repair / Mod**, **Augment**, **Unbind Golem**, and **Bench Storage** tabs. Discover a creature's trophy to reveal its form, then spend one trophy as its **Image** when crafting. All types accept the same discovered wood, stone, and metals. Optional plating takes the full metal count shown for the form. A full copper set adds 10% max HP and 10% Defense at full form condition. Iron gives 18% of each. Mixed sets average their metals. Form wear reduces plating Defense proportionally. Golem Details shows current Defense from plating and joints. Existing Greydwarf frames and kits carry their original recipe. Joints require five Resin and four hides or leather pieces. Golems begin with full Trust and Reliability, zero Bond, and zero stars.

| Form | Raw materials | Optional plating | Base HP |
| --- | ---: | ---: | ---: |
| Neck Golem | 15 | 3 | 60 |
| Greydwarf | 25 | 5 | 200 |
| Greydwarf Brute | 50 | 10 | 300 |
| Skeleton | 50 | 5 | 160 |
| Greydwarf Shaman | 50 | 8 | 180 |
| Draugr | 50 | 8 | 250 |
| Draugr Elite | 60 | 10 | 350 |
| Stone Golem | 100 | 20 | 800 |

The form blend and Core modify those HP values before Artificer and training bonuses apply. Replacement form must match the golem's body type. Animation Cores and joints work across all eight types.

**Use nearby** defaults to on and remembers your preference. Workbench crafting uses your backpack first, then accessible, unused chests within 10 metres of the bench. Under **Craft → Form**, the Modules controls below Plating buy slots in addition to the base recipe. **Repair / Mod** lets you expand a finished Form by paying for each intervening slot. The rare Extra Module augment grants one extra slot, or two when Gilded. On **Golem Assembly**, place a Form to reveal its module rows. Use **Craft plan** beside **Clear** to assemble from a component plan. **Show player inventory** lets you drag a part into a highlighted slot. On **Repair / Mod**, use the same inventory to choose a part to restore or scrap. Salvage returns roughly half the materials from an intact part and up to 8% from a broken part, rounded down. Deposit a finished Form, Joints or Core in **Bench Storage**, then select it on **Augment**. The first roll costs 100 Anima Dust. Reaugment replaces all properties for 200. Refine rerolls one tier for 200 and can lower it. An additional property costs 200, 400, 800 or 1,600 Dust. Each component holds up to five unique properties. Roll results and component tooltips show the effect and tier. New and legacy components begin with full Integrity. Augment and Reaugment each spend 1 Integrity. Refine and Additional each spend 2. Ordinary repairs restore durability only. With 100 starting Integrity, a first roll and 99 full rerolls are possible.

Fallen golems credit Anima Dust to the same persistent player ledger shown beside Soul Essence on the Player tab. Companion Training XP determines the payout, including the usual borrower share. You keep Dust on player death. Both currencies convert at the workbench with 90% efficiency by default, rounded down.

Host balance settings are in **Golem Augmentation**. Each named property's first number is its selection weight and the next seven are its tier values. Count and tier weights normalize independently. Defaults give a 95% chance of native affinity. Elemental properties are native to both Forms and Cores. Optional lucky crafting is disabled by default. When enabled, crafting sends the finished component to Bench Storage for its free, single-use roll. If storage is busy or full, the item stays with you and the roll can be resolved later on Augment.

**Core Infusion** is an Artificer passive. Rank 1 is free and allows one optional Infusion ingredient per Core. Each upgrade costs three Artificer points and adds one slot, up to ten. Fitting an already fabricated Core does not require its crafter’s rank.

**Personal golem storage** is an Artificer passive that costs three ability points per rank. Each rank adds three slots, up to 150 at rank 50. Ground pickups fill available component slots first. Use the **Parts** button on your inventory to show or hide storage. **Open storage** on the ability tile opens it on its own, including from an assigned wheel or hotbar slot. The inventory panel defaults to the right, while the ability opens centered with a separately movable player inventory. Both layouts remember their positions. At the workbench, showing player inventory also shows personal component storage underneath. Hover a part for its details. Drag the **Component storage** header to position it. Click an item and then a slot to move it, or Ctrl-click to transfer between inventories. When a chest is open, Ctrl-clicking your backpack uses the chest. **All** includes kits and can be sorted. The four type filters let you arrange parts separately. The contents and panel position are saved with your character.

**Bench Storage** holds up to 256 components and kits at each workbench. Players with access to the bench can use it at any Artificer level. The Artificer ability **Module Crafting** unlocks module fabrication. Click a stored item to take it, click or Ctrl-click a carried part or kit to deposit it, or drag items to place them in specific slots. **Deposit all components and kits** stores everything eligible that fits. **Sort** orders kits, form, joints, then cores. Hover over a component or kit to inspect its materials, condition, and stats. Destroying or dismantling the bench drops its contents. The bench saves the items with the world and uses the same shared access as a ward-protected chest.

Hover shows the damage of the most worn part. Below 80%, 60%, 40%, and 20% condition, the Follower HUD shows Slightly damaged, Damaged, Very Damaged, and Critical respectively. A core below 5% takes priority with a catastrophic failure warning. Modules do not affect these thresholds. Broken joints reduce movement to 10% without increasing damage taken. A broken form cuts movement by 30%, doubles incoming damage before armor, and exposes the core to much more wear. A failed core destroys the golem and all its parts in a burst. Other deaths drop the installed parts with their remaining condition. Field repair takes 5 seconds per part at rank one and 0.1 seconds less per additional rank. Damage to the handler or golem interrupts the repair before payment. Each rank gives a 1% chance to spare the materials. Use Repair to restore a part in place or remove a broken form or set of joints.

On each part tab, choose **Plan from materials** or **Use inventory part**. The arrows cycle through matching parts you carry. You can finish an existing blank or craft a fully fitted part to keep. **Assemble portable kit** accepts three complete slots in any combination of materials and inventory parts. It consumes the selected parts and charges for any fittings and unbuilt parts in your plan.

An hour of active ground running in Normal mode uses about 80% of basic joint condition. Hits wear the form and cause one eighth as much joint wear in Normal mode. Falls also wear the form, and hits and harmful statuses can wear the core. The Repair tab shows condition and the materials needed to restore it. Repair costs scale with wear up to the original recipe. **Repair** uses your inventory. **Repair from nearby** uses loose drops and accessible closed chests within 7 m of the golem. Feed resin or coal to restore HP over time and earn Artificer XP. On Modifications, open **Show player inventory** and drag a white-outlined eligible part onto the corresponding replacement panel to compare condition and stats. Select **Replace part** to install it and recover the previous part.

**Reclaim Golem** costs three Artificer points to unlock. Empty your golem's Pockets and end any loan before reclaiming it. The kit keeps training and goes to personal component storage, then your backpack, then the ground if both are full. Reclaiming has a five-minute cooldown and pays no Anima Dust. On **Repair / Mod**, select a kit and drop a compatible part onto its row to swap. Replacement Forms must match the creature and fit all installed modules.

At the Golem Workbench, **Unbind Golem** lists the kits in your inventory. Choose a kit to see its parts and condition before disassembling it. The form, Core, joints, and any fitted Storage Module go back into your inventory. You need two free slots, or three if the kit has a module.

A Core uses one to five Heart materials, three Structure materials, three Protection materials, and optional Infusions. The workbench shows each ingredient’s contribution and the total for the selected mix. Wear changes how quickly condition falls, while maximum durability changes how much wear the Core can absorb. Older single-source Cores retain their legacy recipe.

Use a kit to throw it. A clear landing deploys the golem and claims it using a regular claim slot. A blocked deployment leaves the kit on the ground. Use **Shift+C** and select **Claim** to claim a released golem. Deployment saves the creator's Artificer level permanently for the creation bonus. The bonus reaches +30% max HP and +10% melee damage at 100, then +100% max HP and +30% melee damage at 500. The current handler's Artificer skill separately improves Bond, individual XP, range, and healing. Loan and transfer use the Overview tab.

Golems treat players, tames, summons, and other golems as allies. A player can damage another player's golem only when both players have PvP enabled.

Use **E** to check a golem's condition or the Follow shortcut to change its orders. **Shift+Right Click** applies one resin as oil, adds a little Bond, and gives +2% movement speed for five minutes (six minutes and fifteen seconds when oiled by a Mechanist). Use **Rename** on the Creature Page for a nickname. A plated golem can be **Copper plated Wood Bobby**, with **Show modifiers** controlling the material prefix.

Golems use the same table. Available attributes depend on their abilities and installed tools. Endurance reduces joint wear and Recovery improves fuel healing. Golems die permanently, and passive HP recovery is disabled by default. Hosts can opt in with `[Artificer (WIP)] PassiveHealingPercentPerMinute`.

Golems start at zero stars. Their form blend sets their color and mass. Lighter golems swim more easily and take more knockback. Their own traits appear on the **Aspects** tab. Spend TP to add stars and increase their size, or use **Resize** to restore the base size. A recovered component with some durability left can go into a new kit at that condition. Repair broken components at the workbench first.

Assembled golem kits appear bright gold in inventory and on the ground. Unassembled forms stay pale.

Unlock **Tinker** for three Artificer ability points to assemble a kit from three finished parts away from a workbench. Click parts in your inventory to fill their Tinker slots. Each slot has a Clear button. Assembly takes ten seconds at rank one. Each additional rank saves 0.2 seconds, up to rank nine. Each rank adds a 1% chance to spare one unaugmented, full-Integrity part on completion. Golem kits prefer an open hotbar slot on pickup. You move at Valheim's armor-equipping pace and can close the panel while assembly continues. A damaging attack interrupts the cast. Tinker has no cooldown.

Use **Module Crafting** to fabricate modules at the Golem Workbench. The first five ranks unlock module tiers. Ranks 6–10 reduce material costs and ranks 11–30 improve the chance to craft a Gilded module. The Form determines how many modules a golem can carry. Buy slots when crafting the Form or expand it at the bench. Fitted Storage Modules contribute to a shared Pockets inventory up to 60 slots. Open **Pockets** to transfer items and set pickup filters or access. Use **Collect items** to pick up loose or marked items.

### Warden golem abilities

**Animate Golem** and **Maintain Golem** each cost 3 Warden ability points. Select a following tamed enemy from its Ability tab, aim at it with the ability wheel or hotbar, or select it with the Command Staff.

Animate Golem throws one finished golem kit from Haul. All thrown kits need a free claim slot. The deployed golem follows its handler when a follower slot is available and roams when those slots are full. Maintain Golem lets an idle Warden look for golems you control within 24 m and run into service range. It can use one resin or coal for HP repair, repair installed parts at or below 90% condition for their usual material cost, and renew expired oil for one resin. It draws supplies from Haul first, then from the golem's Pockets.

### Soul Essence

When a trained companion dies permanently, its owner receives Soul Essence in that world. If an unclaimed tame was actively following you, you receive the payout. The amount is based on total Training XP across all levels, including XP received from Soul Essence. The default return is 50%, rounded down to whole Essence. Fading that ends in revival, ordinary summon expiry, dismissal, and voluntary abandonment yield no Essence. Hosts can set `[Training] SoulEssenceFraction` to zero to disable it.

For a companion on loan, both players share one payout. The borrower gets 10% of the payout at 20% Bond and half at 100% Bond. The owner receives the remainder. Open **Attributes** on a claimed companion in range. Choose **Give Anima Dust** for a golem or **Give Soul Essence** for any other companion. Use the slider, type an amount or choose **All** to give Training XP across multiple levels. One unit of either resource gives one Training XP and levels grant their normal TP. Transferred XP counts toward the next death payout. Natural attributes advance through their usual activities.

The **Player** tab shows your balance. Choose **Use Soul Essence**, select Leadership, Summoner, Beastmaster, Warden or Artificer, then buy an unspent ability point. The default cost is 400 Essence per point. Purchases leave skill levels and practice progress unchanged. Hosts can adjust `[Training] SoulEssencePerAbilityPoint`.

Permanent tames restore 0.25% of maximum HP per loaded minute outside combat when hungry. A lit fire adds 0.25 percentage points and feeding restores the faster native fed rate. The Recovery attribute and handler bonuses can improve the result. Hosts can change both passive rates under `[Recovery]`.

Before testing the integrated build with a standalone Artificer save, back up the world and character and remove the standalone DLL from the test profile. The integrated build uses the same Artificer skill ID, golem and item prefab IDs, and saved Golem fields. Use a disposable copy of the save until you have confirmed the migration in game.

| Skill | Numeric ID for Legendary Skills overrides |
| --- | --- |
| Summoner | `939069446` |
| Beastmaster | `783958857` |
| Warden | `1424368791` |

## Player classes and abilities

Ability cards show the permanent Leadership level required for each purchase. The host can change these milestones. Previously learned ranks remain usable. Leadership XP can earn bonus ability points.

**Clear Orders** asks companions to stop active assignments. **Regroup** brings followers back on foot, **Console** helps a distressed companion settle, and **Focus Fire** directs followers to a marked hostile. Their default Leadership requirements are 10 for Regroup, 20 for Console and 40 for Focus Fire. Clear Orders is free.

**Forage** unlocks at Leadership 10 by default. Toggle it on a following beast to gather nearby wild food when safe. Combat and other orders take priority. The first rank gives three food slots and a 14 m search radius. Each additional rank adds one slot and 1 m, up to 12 slots and 23 m. Open **Ability > Forage pack** to transfer food within 5 m, even with Forage off. The host's wild plant list only limits automatic gathering.

**Spirit Recall** unlocks at Leadership 30 by default. It permanently dismisses one owned summon for 90% to 100% of eligible Soul Essence depending on rank. Review the estimated return before confirming. The host cancels the cast if the initial payout would be zero. **Subsume** unlocks at Leadership 40 by default.

**Treasure Hunter** sends a beast searching around its handler and uses Valheim's Wishbone signals. Rank 1 detects targets at 80% of Wishbone range, rank 5 matches it, and higher ranks gradually extend the range. **Iron Climb** improves uphill movement for beasts, including ridden mounts. Both abilities start at 30 seconds with a three-minute per-creature cooldown. Each additional rank adds five seconds of duration and removes five seconds of cooldown.

**Haul** picks up items for five seconds per cast. **Auto-pickup** defaults on after the owner unlocks Haul. Use **Pickup Settings** on a claimed tamed enemy's Ability tab to choose what it collects. **All** takes eligible drops, **Carrying** takes items already in cargo, and **Marked** waits for you to target a drop and use Haul. Marked items take priority, subject to the selected exclusions and host allowlist. Haul skips food offered by Cartur's Feeding Trough.

Unlock **Rations** on the Warden abilities page. Aim at a claimed or borrowed tamed enemy to use it from the wheel or toolbar, or use its Creature Page or the Command Staff menu. Manual casts consume one eligible food from your inventory, using the highest available tier. If you carry no eligible food, the companion uses its highest-tier food from Haul. The preview shows the food source. The companion can keep moving and attacking. Recovery and cooldown start at 30 seconds and reach zero at rank 31 with the default settings.

Enable **Auto eat** on the Creature Page's Ability tab to use Rations automatically below 50% HP at rank one. Each extra rank adds 5 percentage points, up to a 90% threshold. Auto eat consumes food from Haul only and uses the same recovery and cooldown rules and requires a nearby handler who has unlocked Rations. It can consume a ration that restores more than the missing HP, and healing stops at full HP. The host can change the rank-one threshold with `[Abilities.Rations] AutoEatHealthFraction`.

Change food prefab lists, tier multipliers, healing, and timing under `[Abilities.Rations]` on the host. The defaults include vanilla foods and recognize raw and cooked turtle meats from Sea Animals if it is installed.

Unlock **Revival Duty** on the Warden abilities page. Use it from a following tamed enemy's Ability tab, the Command Staff, the wheel, or the hotbar. Aim at a casualty or select them with a yellow staff mark, or let the follower choose the nearest eligible casualty within 18 m. Choose any combination of **Owner or borrower**, **Other players**, **Your companions**, and **Other companions** on the creature's Ability tab. **Automatic revival** and **Other companions** start off.

The follower must reach the casualty and uses one eligible health mead from Haul, preferring Minor, then Medium, then Major with the default potion list. The per-follower cooldown starts at five minutes and drops by five seconds per rank to a minimum of 15 seconds. Player targets use Kratyr's **Downed** rules and companion targets use **Fading**. Both retain their usual revival cooldowns.

Open **Player** in the companion roster to choose Summoner, Beastmaster, Warden, or Artificer. The class is saved per character and can be changed at any time. Your class skill earns **10% more XP**. Matching creatures following you earn **10% more training level XP** toward spendable creature points. The roster reopens on the last tab that character used.

The Player tab fills the panel below the roster tabs. Its three specialization columns show point balances, ability costs, and readiness. Use and upgrade abilities here. Select **Edit Ability menus** to edit either the **Ability Wheel** or **Ability Hotbar**. Drag color-coded abilities from the library into slots, between slots to swap, or back into the library to remove them. Wheel positions number clockwise from the top. Click **Done editing** or close the roster to finish. For targeted abilities, aim before opening the roster or the ability wheel. Hold **U** to open the wheel and click a ready ability. Darker cards show why an ability is unavailable. Release U or right-click to close it.

Press **Left Alt** to toggle the alternate ability bar and cast with **1–9**. By default, slots 1–8 mirror the wheel in clockwise order from the top. Turn off **Hotbar follows wheel** to activate your custom layout and ninth slot. **Show all** in the editor includes locked abilities so you can plan your layout. An ability use returns control to the tool hotbar by default. Set `[Abilities] KeepToolbarOpen = true` to keep the ability bar active until you press the toggle again. Use **Enable Ability Hotbar** in the Player tab to turn off the alternate bar and its shortcut. Both shortcuts are under `[Keybinds]`. The host can disable abilities with `[Abilities] Enabled`.

Each specialization grants one point per new highest whole level reached. Regaining a level after death yields zero extra points. Each starter is free, and each later unlock or rank upgrade costs three points from the ability’s branch. There are no separate skill level requirements. Existing ranks and highest levels carry over, and older purchases use the new pricing when calculating your available points. The **Command menu** button opens Leadership commands.

### Classes and subclasses

Open **Player → Classes** and choose the slot you want to fill or replace. Each active class grants its usual +10% class XP and matching follower training XP. Your original class stays in the first slot. Leadership 100 opens the second class slot.

Subclass slots unlock at Leadership **10, 30 and 60**. You can mix subclasses independently of both active classes. Filling a new slot is immediate. Replacing an occupied slot uses one shared cooldown saved on your character across sessions. The switch timer uses your current Leadership.

| Leadership | 10 | 20 | 30 | 40 | 50 | 60 | 70 | 80 | 90 | 100 | 120 | 150 | 200 | 300 | 400 | 500 |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Cooldown (minutes) | 15 | 14 | 13 | 12 | 11 | 10 | 9 | 8 | 7 | 6 | 5 | 4 | 3 | 2 | 1 | 0 |

- **Conjurer** reduces summon casting costs and cooldowns by 5% and increases summon HP and damage by 5%.
- **Soulweaver** increases Soul Link healing, Soul Ward absorption, lifetime refreshes and maximum summon lifetime by 10%. Active Sustain also returns one second of lifetime every ten seconds, up to the maximum.
- **Channeler** increases augmentation power and duration by 10% and range by 5%. This applies to Subsume, Soulbond and Conduit. Subsume resolves instantly.

Trainer improves raising beasts and their trait rolls. Huntmaster improves beast attacks and Hunting abilities. Ranger improves movement, riding and Explorer abilities. Conditioning consumes two accepted foods to boost a nearby beast’s Training and Attribute XP, including a beast claimed by another player. Cripple slows the selected enemy on the beast’s first successful strike. Its movement slow starts at 40% and gains 1% per additional rank, up to 100% including Huntmaster. Its base attack-speed slow is 20%. Blood Scent tracks one target for bonus pursuit speed and attack damage until it dies or the effect expires.

Industrialist improves Work Detail, Haul and Stockpile. A Warden can carry 300 lb at Haul rank one, plus 50 lb for each additional rank, before its movement speed falls by 80%. Industrialist raises that limit by 20%. Manual cargo transfers allow overweight loads. Golem Pockets have no weight limit.

Commander improves Warden strength, health, stagger damage and discipline. Its Combat abilities are Intimidate and Rally. At rank one Rally inspires allies within 10 m for 60 seconds, granting 15% stagger resistance, 25% faster negative mood recovery and 20% lower disobedience chance. Companions keep the buff when they leave the area. Golems receive 1.5× the stagger resistance (22.5% at rank one). Each additional rank adds five seconds to the duration and removes five seconds from the five-minute cooldown, down to one minute. Quartermaster improves Rations, Revival Duty, Animate Golem and Maintain Golem. Healing and repair gain 10% once per effect.

Tinkerer-crafted form, cores and joints have 10% more durability and 5% greater performance contributions. Quality stays with each part through replacement, repair and kit disassembly. When crafting parts or modules, each raw ingredient unit has a 5% chance to be spared. Savings are capped separately at 5% of each ingredient, rounded up. For example, 30 wood and 5 resin can spare at most 2 wood and 1 resin. Bring the full recipe to craft.

Mechanist gives the current handler’s golems 5% more movement speed, attack speed and maximum HP, and reduces component wear by 10%. Mechanists repair 10% more effectively and oil lasts 25% longer when they apply it. Speed, Attack and Defense mode bonuses are 10% stronger. Runesmith is visible as a work in progress.

Use Companions 0.19.0 on the server and all clients for synchronized subclass bonuses and summon effects. Open **Player → Abilities** for the Leadership, Summoner, Beastmaster, Warden and Artificer grids.

- **Soulbond** searches up to five seconds for a tamed beast or tamed enemy within 20 m (+1 m per additional rank). Multiple summons prefer separate partners. The summon assists its partner in combat. A purple line and Soul-bonded labels identify the pair. The tame gains 10% extra spirit damage (+1 percentage point per additional rank) and 5% damage reduction. The base cost is 40 Eitr and 20% max HP, falling by 2 Eitr and one percentage point per additional rank to a minimum of 10 Eitr and 5%. Each additional marked summon adds 10 Eitr and 10% max HP.
- **Conduit** grants nearby players +10% Eitr regeneration (+2 percentage points per additional rank) within 20 m (+2 m per additional rank). One summon costs 15 Eitr and 10% max HP. Each additional marked summon costs 8 Eitr and 5% max HP.
- Both abilities last 30 seconds plus five seconds per additional rank. Each summon recovers after the effect ends for 120 seconds minus ten seconds per additional rank, down to 30 seconds. Without summon marks, the cast targets the nearest eligible summon. Overlapping Soulbonds use the strongest bonus. For Conduit, each player receives the strongest aura in full plus half of every other distinct summon’s aura. Three ordinary rank-one Conduits grant +20% Eitr regeneration.

Ranked abilities can continue to upgrade. Sustain is a one-time unlock for three Summoner points. Each specialization’s earned XP also advances a repeatable extra point. The first extra point costs 1,000 XP, and each later one costs 100 XP more, even after the skill itself stops levelling. The Player tab shows that progress, the ability’s current effects, and the changes at its next rank.

Successful uses grant specialization XP once per cast. A staff refill that adds time grants one tenth of a regular ability’s XP.

Press **C** while aiming at a creature to open its **Ability** tab. Use **Shift+C** for **Overview**, including the **Claim** button on an eligible unclaimed companion. With no creature targeted, **C** opens the roster. Abilities still depend on ownership, follower status, and range. For abilities that need a chest, resource, or enemy, aim before opening the roster, then select the companion.

Leadership earns one point for each new whole skill level. The Player tab lets you spend one point to unlock **Resize**. Use it within 8 m from the **Ability** tab of your eligible companion or an unclaimed tame that is idle or following you. Dismount before resizing. **Normal size** uses the standard zero-star scale and changes the physical size of the creature. **True size** restores its actual scale. Stars and combat stats stay the same.

**Hold**, **Enrage**, and **Guardian** each cost one Leadership point to unlock. Each rank of Enrage and Guardian costs one more point. Cast from the Creature Page or aim at your companion and cast through the ability controls. These orders require ownership and an inactive loan.

- **Hold** keeps the creature in its Following slot at the assigned position, including when you travel away. Its combat mode still applies, so an Aggressive follower can attack enemies that come within reach. Right-click the Command Staff and choose **Hold** to order your marked followers to stay behind at portals and dungeon entrances. With a mixed group, followers already holding stay put. When all eligible marked followers are holding, **Hold** resumes following. Use Hold again on an individual or choose **Resume following** from the roster to release it. Enable **Resume upon taking damage** on its Ability tab to release Hold automatically when it loses HP. Enable **Movement command overrides** in the same section to release Hold when a staff move is accepted. The creature travels to the destination and resumes following. With this option off, it holds at the new spot. Both options default to off.
- **Enrage** lasts two minutes. Rank 1 gives +5% damage and attack speed and +10% damage taken. It prioritizes nearby enemies but may attack allies and players. It can follow its owner through portals. Petting has a small chance to calm it. The caster cooldown starts at 15 minutes. Each rank removes 15 seconds and adds 1 percentage point of damage and attack speed and 2 of damage taken. Each creature needs 30 minutes between casts.
- **Guardian** draws nearby hostile attention. With a yellow mark, a guardian within 12 m of the ally draws nearby attackers targeting or recently hurting that ally. Rank 1 lasts 20 seconds and reduces damage taken by 10%, with 20% less movement speed and outgoing damage. Each rank adds 1 second and 1 percentage point of defense. Cooldown starts at 5 minutes and drops 10 seconds per rank to a minimum of 30 seconds.

Abilities with resource costs get 0.16% cheaper per level in their matching specialization, up to an 80% discount at skill 500. Eitr costs follow the world Eitr rate, and HP costs use the caster's maximum HP. The caster must have enough HP to survive the payment.

- **Soul Link** heals all nearby eligible wounded summons with one payment. Rank 1 costs 25 Eitr and 25% of the caster's max HP, heals in five portions over 8 seconds, and has a 40-second cooldown. A summon with 250, 1,000 or 4,000 max HP can recover 40, 80 or 160 HP respectively before Recovery bonuses. Healing scales with the square root of maximum HP, so smaller summons recover a larger share of their health. At 1,000 max HP each of the first two upgrades adds 5 HP and shortens the cooldown by half a second. Later upgrades give diminishing returns. The focused cast on the Creature Page shares the cooldown and starts at 20 Eitr and 20% max HP. Both casts have minimum costs of 5 Eitr and 5% max HP.
- **Bind Circle** costs 25 Eitr and 25% max HP at rank 1. It adds one normal sustain refill to eligible summons within 24 m, up to their lifetime caps, and has a 60-second cooldown. Each rank adds 5 percentage points of sustain power and removes 1 second of cooldown, down to 0 seconds.
- **Soul Ward** costs 25 Eitr and 10% max HP at rank 1. It shields an eligible summon within 30 m for 10% of its max HP for up to 20 seconds. Each rank adds 2 percentage points of shield and 1 second of duration. The caster has a 45-second cooldown. A purple shell shows the active ward.
- **Sustain** pauses the timers of your eligible owned or borrowed summons within 20 m. Cast it while stationary with the **Resting** status active. You can look around. Moving, taking damage, or losing Resting ends your local cast. A summon on **Hold** in the warmth of a lit fireplace stays Sustained when you stop Resting or leave. Its timer resumes if the fire goes out, it leaves the warm area, Hold ends, or the summon takes damage. Cast again to pause it. Affected summons have light cyan names and a **Sustaining** label. The ability costs no resources and has no cooldown.
- **Subsume** permanently consumes a living summon you own within 30 m. Aim at the summon before using an ability slot, or use **Subsume** on its Creature Page and confirm. Rank 1 costs 10 Eitr before discounts, restores up to 10% of the summon’s remaining HP, and has a 60-second cooldown. Each rank adds 1 percentage point of healing and removes 1 second of cooldown. Subsume also returns 80% of eligible Soul Essence at rank 1 and 1 more percentage point per rank, up to 95%, rounded down to whole Essence. The usual staff slot reservation applies. End active loans before using it.
- **Rest** settles idle beast followers within 18 m. Rank 1 lasts 12 seconds, restores 0.5% of max HP per second, and has a 120-second cooldown. Each upgrade adds 2 seconds and 0.1 percentage points of max HP healed per second, and reduces the cooldown by 3 seconds to a minimum of 5 seconds. Bond with the player who orders Rest adds up to 10% healing at 100 Bond. Recovery also applies. Resting beasts have green overhead names, and the Creature Page shows the countdown beside the name. The cooldown starts when the order is issued, and Rest costs no resource. A fight, a movement order, or leaving range interrupts it. Healing a verified injury grants Recovery XP.
- **Trailblaze** improves nearby beasts' travel speed and saddle stamina efficiency for 25 seconds. Cooldown is 60 seconds per beast.
- **Pack Hunt** orders at least two attack-capable beasts against the aimed hostile target. One beast opens the target up for one stronger hit from a second beast. Cooldown is 40 seconds per beast.
- **Prevent Breeding** is a Beastmaster starter ability available immediately for free. Aim at a tame you control within 18 m, open its ability page, or select several beasts with the Command Staff. Switching it on prevents mating and holds delivery, including egg laying. In a mixed selection it turns prevention on for every eligible beast. Use it again to allow breeding. The setting is saved on each beast and starts off. A pregnancy already due can deliver on the next breeding check after you turn prevention off.
- **Work Detail** normally sends one nearby idle tamed enemy to the resource you aim at. Select a group with the Command Staff to send those eligible workers together. Workers can share a deposit and use the remaining time to mine other exposed chunks of that deposit. Work lasts up to 20 seconds at rank 1, increases by 5 seconds per rank up to 180 seconds, and has a 30-second cooldown per worker. The companion can work without a gathering weapon. Ranks supply tool tier 1 through 4, or the equipped gathering tool supplies its own tier if higher. Native resource and ward checks still apply.
- **Haul** sends one claimed Warden follower to pick up nearby drops. Aim at a drop to pick it up first and collect matching items. Claimed Warden tames have three cargo slots, with up to 32 based on the owner's Haul rank. The cargo grid wraps after eight square slots. Loans retain the owner's capacity. Transferring ownership drops existing cargo and uses the new owner's capacity. Anyone inspecting the companion can open **View haul**. Owners and borrowers can edit cargo within 5 m. The current keeper can enable **Let others manage** to grant that access to nearby players. That setting resets when the ownership or loan changes. **Show player inventory** opens a local panel. Click a stack, then click a slot in either inventory to place it. Click a matching stack to merge, or **Ctrl-click** to transfer automatically, filling matching stacks first. **Shift-click** a stack in Haul, golem Pockets, or the adjacent player inventory to pick up half. Drag the half or click a destination slot to place it. For odd stacks, the extra item stays in the original slot. Drag cargo outside both windows to drop the held amount at the companion's feet. Cargo can still be removed while Fading. Remaining cargo drops at the feet of the companion on final death. The host can restrict pickup with the `[Abilities] HaulItemPrefabs` allowlist. Cooldown is 25 seconds per follower.
- **Intimidate** sends a Warden follower to stagger one aimed enemy. Trolls also frighten some weaker nearby enemies. Bosses are immune. Cooldown is 75 seconds per follower.
- **Stockpile** sends a Warden carrying Haul cargo to a marked, accessible player-built chest. The Warden keeps anything that does not fit. Aim at the closed chest before opening the wheel or using a hotbar slot.

## Summon sustain

Host `[Summon Sustain] Enabled` controls lifetime and sustain. It defaults to on for new configurations. If you previously left the Phase 3 playtest off, the saved setting still applies. Summon sustain and Fading require Jötunn.

**Soul Anchor** is a free Summoner toggle for a living summon with a lifetime. An active anchor drains lifetime at double speed, including while its handler rests. Fallen companions within 7 m (plus 1.5 m per additional rank) lose Fading time at half speed. A second anchor reduces the rate to one quarter. This also protects other players’ fallen companions. Use the ability again to turn it off.

Persistent summons from the Dead Raiser and compatible MagicPlugin single-prefab totems can sustain. At staff capacity, a completed cast refreshes living matching summons within 100 m of their original caster. Supported MagicPlugin totems also refill those summons while their creation cooldown is active and there is room on the roster. A refill uses the staff’s usual resource costs and has no cooldown. An existing summon keeps its stars, traits, progression, HP, loan and staff slot. Unsupported summons, including timed combat summons and unverified provider paths, use their existing lifecycle.

Lifetime starts at 10 minutes plus 15 seconds per raw Summoner level. Bond with the original caster increases this maximum by up to 10% at 100 Bond. A staff refill adds 60 seconds plus 1 second per raw level, up to the current maximum. At level 100 that is 35 minutes of lifetime at 0 Bond, 38 minutes 30 seconds at 100 Bond, and up to 2 minutes 40 seconds per refresh. The bottom of the Creature Page shows remaining time alongside the maximum. The optional Follower HUD and the Following, Nearby and Summons lists also show the countdown. The remaining time turns red at two minutes or less. When a summon begins Fading, those views show its revival window. The countdown pauses when the solo game is paused, when the authorized keeper is offline, and across server downtime. World saves preserve the remaining time even when Valheim assigns the summon a new object ID on load. Supported summons without a matching timer in an older save enroll when the host can first read the caster's raw skill.

The host's `CompanionSpecializations.yaml` accepts a `SummonSustain` mapping with `Defaults`, `RefreshRange`, `Providers` and `Prefabs`. The fields `BaseSeconds`, `SecondsPerLevel`, `RefreshSeconds`, `RefreshPerLevel` and `MaximumSeconds` are inherited in that order from defaults, provider and exact prefab. A `MaximumSeconds` of 0 uses the full skill-and-Bond duration as the cap. Provider keys are `Valheim` and `MagicPlugin`.

## Soul Link and dismissal

The original caster or active borrower can open a supported living summon’s Creature Page and use **Soul Link** on that creature within **30 m**. The area cast uses the same radius and can heal other players’ supported summons. Both casts skip full-health and Fading summons. Recovery improves the heal, and healing a verified injury also trains Recovery.

The original caster can choose **Dismiss summon…** and confirm. Its place counts against that caster's staff limit for **120 seconds of server uptime**, including across logout and world saves. Other staff families keep their own slots. With a two-slot staff and two summons, dismissing one leaves one living summon and one reserved slot until the delay ends. Confirmed abandonment of a Fading summon has the same delay. The MagicPlugin 2.2.2 unsummon shortcut opens this confirmation for supported summons.

Use host `[Summon Actions] SoulLinkEnabled` to toggle healing. The host can tune both actions in `CompanionSpecializations.yaml`. For example, this sets a lower heal cost and a longer replacement delay while leaving the other defaults in place.

```yaml
SummonActions:
  SoulLinkEitr: 15
  SoulLinkHealFraction: 0.10
  SoulLinkRange: 30
  SoulLinkCooldownSeconds: 30
  DismissalSlotHoldSeconds: 180
```

## Fading and revival

With host `[Fading] Enabled`, eligible claimed and unclaimed tames and verified persistent summons become **Fading** after lethal damage. Verified summon expiration also enters Fading if the individual revival cooldown is ready. While Fading, a creature keeps its identity, equipment, progression and reservations. Its name turns red, and its AI and animation pause while it can still fall or slide under gravity. It accepts revival or confirmed abandonment. Wild creatures, scripted bosses, temporary summons and unsupported summon providers use their usual lifecycle.

The registered owner or active borrower can aim at the creature and hold **Interact** within **3 m** for **3 seconds**. You can look around once the hold starts. Any nearby player can revive an unclaimed tame, which keeps its existing ownership state. Moving out of range, releasing the key, taking damage, dying, teleporting, or opening a menu interrupts the attempt. A completed revival costs **20% of the reviver's maximum HP** for a summon or **10%** for a tame. The reviver must survive the cost. The creature recovers a fraction of its resolved maximum HP, starting at **20%** at specialization level zero and declining to **5%** by the deadline.

The owner's raw specialization and Bond set the Fading window when it starts. The default skill window begins at **120 seconds**, gains **3 seconds per skill level** and caps at **900 seconds**. Bond can add up to **300 more seconds**. The individual revival cooldown starts at **30 minutes**, drops by **6 seconds per skill level** and bottoms out at **5 minutes**. Fatal damage or summon expiration during that cooldown is permanent.

Fading runs while the server is up, including when the owner disconnects. Cooldown runs while the authorized handler is online by default. Server downtime pauses both. A revived summon resumes its remaining lifetime after combat damage. After expiration it regains 20% of its current maximum, plus up to 55 percentage points from the original caster’s Summoner skill and up to 25 from their Bond. Each contribution caps at 100 in its respective stat. The host can tune the Fading windows, health, costs, and offline rules in `CompanionSpecializations.yaml`.

The Creature Page shows potential revived HP, the duration breakdown and the revive cost. The roster and Follower HUD show Fading and cooldown status. A **red-orange X** follows your companion throughout Fading and disappears on revival. Permanent death leaves a **crimson X** at the final location. Golems go directly to crimson. The owner sees these markers. For an unclaimed tame, the player it was actively following sees them.

The expanded map's **Follower color** menu can hide both types. **Clear death markers** and the expiry setting affect only crimson Xs. Death markers last one minute by default. Set `[Fading] MarkerDurationSeconds` to a custom duration in seconds or zero to keep them until cleared.

The owner can choose **Abandon companion…** and confirm permanent loss. A tame that is unloaded at its deadline is permanently lost at that point and runs native death and cargo cleanup when it next loads. Expired summons use native unsummoning.

Select a permanently lost companion and choose **Remove** to hide it from your roster and Follower HUD. The choice is saved for your character in that world.

## Recall tools

With Jötunn, craft the **Staff of Recall** at a Forge with 5 Surtling Cores, 20 Ancient Bark, 10 Iron, and 20 Crystal. Use its primary attack on clear ground to recall active followers outside normal command range, including eligible unloaded followers. At Blood Magic 0, a successful cast costs 20 health and 40 Eitr by default. Blood Magic lowers both costs. The staff starts with a ten-minute cooldown and three minutes of Magic Sickness. Upgrades shorten both effects.

Build the **Creature Recall Monument** in the hammer's Misc menu near a Forge with 20 Iron, 50 Stone, 10 Surtling Cores, and 20 Ancient Bark. Deposit Surtling Cores and select active followers, parked claims, or summons. Recall costs 1 core for 1–3 arrivals, 2 for 4–6, 3 for 7–10, 4 for 11–15, or 5 for 16 or more. Each use can recall up to 32 companions, depending on landing space. The tools relocate existing creatures and preserve their state. Actively ridden creatures stay in place.

## Configuration

For hitch diagnosis, `[Diagnostics] LogSlowFrames` logs frame gaps of at least 500 ms and companion roster or priority target scans of at least 20 ms. Enable it on the affected client or host for a test session.

After first launch, edit `BepInEx/config/com.kratyr.companions.cfg`. Gameplay rules come from the host. Interface and keybind preferences are local. Restart all peers when changing startup, summon classification, or prefab exclusions.

| Section | Settings |
| --- | --- |
| `General`, `Ownership`, `Limits` | Enable the mod, set command range (40 m by default), allow claims and unclaimed followers, and configure base claims and the fixed follower cap used with Leadership disabled (6 by default). |
| `Leadership` | Set base slots, ordered `level:total-slots` milestones, claim bonuses, and the three XP rates. |
| `Movement`, `Combat` | Allow individual follow distances and combat mode changes. Default spacing is 3 m, with 2–20 m options by default. |
| `Summons` | Enable summon commands and the follower-slot check on cast. Set explicit summon prefabs and the Neck Totem healing rates. A hungry Neck meal heals up to 20% by default. Passive healing is off by default. |
| `Recall` | Change the staff's base health and Eitr costs. |
| `Loyalty` | Tune care gains, damage losses, neglect, pet cooldown, species overrides, and mood roll frequency and risk. Set `BaseMisbehaviorChance` to 0 to disable new mood rolls. |
| `Moods` | Tune Content duration and cooldown and configure destructive moods. Default `EnvironmentOnly` protects player-built structures. |
| `Individual Training`, `Training Attribute Effects`, `Training Combat XP`, `Creature Personality` | Set training eligibility, XP curves, points per level, attribute effects, combat XP, and trait weights. |
| `Tactical Commands` | Enable the command menu and set base range, the Leadership bonus, and the maximum range. |
| `Compatibility`, `Interface`, `Keybinds` | Exclude prefabs, control follower body collision including Zephyrfit pass-through, enable inspection logs, toggle hover help, the menus and the Follower HUD, and rebind C, I, N, or F9. |

Development and documentation used AI assistance. Maintained by **liminalroar**. Recall visuals reuse Valheim models at runtime.

