# Kratyr Companions creature training playtest

The [0.5.2 local DLL](../bin/CreaturePlaytest/KratyrCompanions.dll) was built against Valheim 1.0.32. Use a copied profile and world and replace Companions on the host and clients together. This playtest uses protocol 15, which adds host training and tactical settings, separate training requests, and tactical orders. Use it with Tweaks 0.2.3 when testing Zephyrfit's administrative taming and broad saddle support.

## Checking the developer-tamed boars

The modpack YAML sets +50% HP and +20% attack damage for domestication, with `StarScalingBlend = 0.25` by default and no Boar override. A normal one-star boar has 20 HP before external effects. With a 10-HP prefab and a 20-HP external baseline, Kratyr's domestication contribution is `(10 + (20 − 10) × 0.25) × 0.50 = 6.25 HP`. Trust and the other enabled bonuses can add to that value.

Native `tame` invokes `Tameable.Tame()` directly and skips the normal completion timer. Eligible creatures marked as dev-command tames get the domestication stats and a one-time personality roll from the natural tame pool. A successful training test command enables attribute effects and point spending for that creature. Test tames use explicit grants, with regular activity XP reserved for eligible ordinary companions.

In a locally hosted test world, enable `devcommands` in the F5 console and aim at a living companion. Run `kratyr_train_attribute Vitality 5` to add five natural Vitality levels within the host's natural attribute cap. Run `kratyr_train_level 3` to add three overall training levels and earn the configured points per level. Omit the number for a single level. Claim the creature, then open **I → Attributes** and allocate a point to test the regular spending flow. Use a fresh tame if the Creature Page reports an unverified origin. Grants persist on the creature.

To see a trait on every fresh test tame, temporarily set `ZeroTraitWeight = 0` under `[Creature Personality]` on the host and keep at least one nonzero weight for one to three traits. The default gives 30% of eligible creatures zero traits. Changing weights applies to future rolls and preserves already initialized personalities.

The session log records two male and one female assignment in the matching three-boar spawn. There are no per-creature HP snapshots for those boars. With a 10-HP base and a legitimate 10% Zephyrfit male bonus, 11 HP is consistent with applying the male trait before star scaling was reflected in the baseline. The native `tame` path does not write max HP.

To isolate the baseline, inspect each newly spawned boar before and after the developer command. Set `[Compatibility]` `LogCreatureInspection = true` and run `kratyr_inspect_creature` while aiming at the boar. Compare engine max, external baseline, Zephyrfit saved base and cap, and Kratyr HP contribution. The Creature Page labels current and maximum HP separately.

## Creature Page and commands

- Press **I** while aiming at a tame or summon, or select it in the roster. Overview opens with Claim, Follow or Stay, and Reassure as applicable. Combat, Care, Attributes, Traits and History have their own tabs.
- Press **F9** to open Command. Change the binding under `[Keybinds]` `CommandMenu`. Summons and tames appear when you actively control them and they're in range. Hold keeps them eligible in Command. Unassigned animals at the base stay outside the list.
- Send Follow, Hold, Rally, and Retreat to one follower and to all followers in range. Rally reapplies native following. Retreat disengages for up to eight seconds, then normal combat behavior resumes. Attack uses the enemy you were aiming at when you opened the menu. It requires a loaded hostile creature and expires after 20 seconds.
- Check the existing aggression modes, loan requests, loan recall, and claim transfer on Overview. Confirm a loaned companion accepts orders from the borrower and only its registered owner can spend permanent points. Check that a mounted creature is excluded.
- Give a claimed companion four points. Preview three Vitality points, use **−1** to restore one point, and add one point to Agility. Check the green stat gains and the balance of one unspent point. Cancel and check the balance returns to four with both attributes unchanged. Repeat, confirm, and reopen the Creature Page to check that both attributes and the new balance were saved.
- With no individual range bonus, the tactical range starts at 25 m and reaches 75 m at Leadership 100. Discipline and Disciplined extend it subject to the host cap. The range uses the acting controller's Leadership. Test against the distance displayed for a follower. Existing roster and ownership commands use their own range.

## Training and personality

- Check the default XP curves and point spending in Attributes. Compare natural and allocated levels and confirm both survive a save, reload and ownership transfer. Check growth from a documented juvenile, and confirm offspring begin with independent records.
- Compare a weak enemy with a high-HP enemy and test two followers assisting one another. A shared XP pool scales with the enemy's actual max HP and a cached weapon damage estimate when one is available. The health-only calculation applies when a suitable attack cannot be estimated.
- Verify training after sustained following and actual healing following a hostile injury. Check that training XP, stars and Trust appear as distinct values. Compare signed health traits on wounded animals. The Recovery XP hook observes native healing, with a 90-second award cooldown.
- Check traits across recall, transfer, growth and save/reload. Origin-specific trait masks use bits in this order. Hardy, Swift, Powerful, Frail, Resilient, Intelligent, SlowLearner, Disciplined, Devoted, Independent. The default summon mask excludes Devoted and Independent. Personality has its own switches and count weights.
- Settings are host-controlled in `com.kratyr.companions.cfg`. Use `[Individual Training]`, `[Training Combat XP]`, `[Training Attribute Effects]`, `[Creature Personality]`, and `[Tactical Commands]`. The default summon XP rate is 0.5, applied once per activity. `PrefabXPRates` replaces that origin rate for listed prefabs. `EnemyDifficulty` separately adjusts encounter reward by exact prefab ID. Both use comma-separated `Prefab=multiplier` entries.
- The encounter ledger defaults to 1,024 encounters, 32 participants per enemy and 120 seconds of inactivity. At capacity a new encounter or participant is skipped. Existing ledger entries continue. Set `[Individual Training]` `Diagnostics = true` to log counts. Use ValPerfMonitor with the same fights and configuration for a baseline build, this playtest with training disabled, and this playtest with training enabled.

## Playtest boundaries

Combat XP that depends on kills and assists currently requires the victim's simulation owner to be the host. The host can award that XP to companions simulated by other peers. Travel, injury recovery, and validated local stat updates run on the creature's simulation owner, subject to Valheim's normal ZDO trust model. Endurance stamina and Recovery healing-rate effects are inactive pending mounting and healing compatibility checks. Saved groups, additional tactical postures, and per-prefab trait pools are later work.

The release build and standalone rule tests cover compilation, persistence round trips, safe point spending, trait exclusion, XP pool sharing, bounded damage credit, signed HP contributions, and command eligibility. Live gameplay, dedicated-server ownership, and profiling are pending.
