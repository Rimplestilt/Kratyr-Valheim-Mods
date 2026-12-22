# First playtest matrix

## Prevent Breeding (0.25.12)

- Test a fed pair with each parent paused in turn, then allow both to breed. Repeat with the pack's native/Zephyrfit route and in a copied world with Kratyr Taming custom breeding.
- Enable the setting during pregnancy, travel past the due time, change sector owner and reload. Delivery should wait until disabled and then complete once. Previously laid eggs should hatch normally.
- Staff-select mixed beasts while another player's tame is yellow-marked. Confirm the first cast pauses all eligible selected beasts, the second allows breeding, and the yellow-marked tame keeps its own setting.

## Friendly staff targets (0.25.11)

- On two peers, mark a controlled companion, the other player, their tame, an unclaimed tame, a hostile and a drop. Verify the shapes and colors, single yellow replacement, click-to-remove, and that group commands only reach controlled companions.
- Cast Guardian on your marked worker with a marked ally within 12 m. Check an enemy targeting the ally, an unrelated enemy, and an ally moving away. Repeat without a yellow mark to verify ordinary Guardian.
- Mark a downed player and another keeper's Fading companion in turn. Verify Revival Duty honors the medic's target settings, range and mead cost. A healthy marked target should block the cast. Check the ability page, creature tiles, wheel and hotbar.

## Downed HUD and Hold (0.25.10)

- Compare hostile and tame bars before being downed, during the revive window and after revival or death. Check that monsters still ignore the downed player.
- Hold two followers and enable Movement command overrides for one. A rejected staff move must leave both holding. After a valid group move only the enabled follower should resume following. Repeat as a client and verify persistence after reconnect, independent damage settings and reset on owner change.
- Verify the sustained summon timer appears first in both HUD modes while Dormant and Holding, including with secondary statuses off. Disable countdowns and verify the timer disappears.

## Group work and follower loss (0.25.8, protocol 97)

Use a copied world with the same build on the host and clients. Repeat with a remote player issuing the orders.

1. Select three idle, ready tamed enemies. Aim at copper without marking it, then cast Work Detail from the wheel. Check all three start and an unselected fourth stays put. Repeat with one mark from the staff menu. Verify a fighting worker sits out and the others still work.
2. Break a chunk yourself mid-order. Workers should use other exposed parts of the same deposit for the remaining time. Leave only one accessible face and verify workers can share it. Check an adjacent deposit, a warded face and a wall stay untouched. Follow Player's Work must still use the exact hit section.
3. Mark several deposits within the rank limit. Verify workers continue to valid queued deposits when one is exhausted. No new cooldown or extra duration on switching. With no marks or selection, verify the single-worker cast.
4. With 50% rewards and 173 unrecovered Training XP, let an unclaimed active follower die. Verify one death notice, one crimson X and exactly 86 Essence for its handler, including after reconnect. Repeat with Fading, checking the orange X persists. Revival must remove it and pay nothing.
5. Check a waiting or lost unclaimed tame pays nothing. Check a claimed tame pays its owner. At 100% Bond a loan should give 43 each to borrower and owner, once in total. Also check a legacy follower, a remote simulation owner and a Fading body outside loading range.

Record the exact game version, plugin version and LogOutput.log from host and remote players. Stop at the first critical failure. Keep an untouched backup and separate profile.

| Test | Expected |
|---|---|
| Start fresh copied test world | `Kratyr Companions 0.4.2 loaded`, protocol 14 registration, and recall item registration |
| Creature shortcuts | Aim at a tame and use I to inspect and N to follow or stay, both while standing still and while holding W or Shift. C opens the roster. If Adventure Backpacks 2.4.8 shares I, aim away from the tame and verify I opens the backpack. |
| Tamed boar/wolf, press E | Pet without changing following; original rename still available |
| Look at tame, I | Small menu, real HP/level/name; close restores input/cursor |
| N twice | Follow, then stay near the patrol point |
| C | Following and Nearby reflect change; tabs switch without errors |
| Hold W, then W + Shift, and tap C | The roster opens and closes. Repeat with a custom roster chord and verify it still requires its configured modifier. |
| Claim from I | Claimed tab shows it, hover lists the owner's character name, and movement continues as before |
| Release while following | Remains following if permitted; claim removed |
| MaxClaimedCreatures=1 | Second claim rejected, first unaffected |
| Leadership 0 or negative | Second follower rejected. After the first stays, the second can follow |
| Unclaimed followers disabled | Free tame cannot follow until claimed; release stops follow |
| Host and friend claim same tame simultaneously | At most one succeeds |
| Friend commands host's claimed tame | Host rejects; native E does not bypass; pet still works |
| Friend alone controls remote tame | Host validates via peer and owner's ZDO updates; both see same state |
| Friend renames claimed tame as owner | Works; other player cannot rename via normal input |
| Exit and reload world | Existing claim and controller retained; no duplicate slot |
| Leave claimed tame far away, claim others | Unloaded tame still consumes claim slot |
| Kill a test tame and wait for ZDO deletion | Frees appropriate slots |
| Change network simulation owner by moving away | Commands eventually succeed or timeout safely; no claim change |
| The Greatest Portal with follower travel enabled | Existing follow target is recognized; test both directions; no duplication |
| Vanilla skeleton staff, upgraded staff | Summons still follow after casting and appear in the roster |
| Following tab group orders | With two players, bring a tame, summon, and loaned follower belonging to your roster. Set each combat mode, then use Stay all. Only followers you control within host range should respond. Verify a creature outside range, an already staying creature, and the other player's followers stay as they were. |
| Auto Fill | Leave two free slots and park three eligible companions at different distances. Include a summoned creature and a claimed tame. Put loaned, offered for loan, and unclaimed creatures closer. The two nearest eligible companions should follow. Repeat as a client, with a full roster, and with another client simulating one of the candidates. |
| Roster input | Hold forward and open the creatures menu. With a melee weapon, click through the tabs and hold left-click on the panel while walking or running. Repeat with a bow and check that clicking and holding do not start a swing or draw. Check that the camera and zoom stay steady. Close with right-click, release any held mouse buttons, then click again to verify normal attack input resumes. |
| Wizardry/MagicPlugin/Magic Supremacy summons | Verify each prefab classification; add to ExtraSummonPrefabs or exclude if not detected; staff progression unaffected |
| Monstrum and TameableNeck | Verify follow/wander/petting and real stars |
| StarLevelSystem creature | Display actual HP and stars, no modification of stats |

| Permanent tame passive near enemies | No new native attack; follows or wanders; aggression restores normal AI |
| Follow distance 2 m, 10 m, 20 m, then 2 m | In open terrain, a following Neck summon and a converted tame adjust both outward and inward while the player stands still. Repeat with another client simulating the creature. |
| Native summon cap baseline at low/high staff upgrade | Check the equipped staff's limit with one caster, then with two |
| Summon I and N | I shows the summoner and available commands. N toggles follow/stay for the summoner |
| Summon passive + larger follow distance, recast past cap | The new cast is blocked or dismissed when staff capacity is full |
| Summon owner disconnect, distance, portal | Same native despawn/reconnect behavior as baseline; no additional capacity from companion actions |

Do not test summoning until the basic tame and multiplayer tests pass. Report the last successful test plus exact symptoms and full errors. For a failed API probe or build, provide `assembly_valheim.dll` and if needed `assembly_utils.dll` from the current game, plus the compiler output.

## Menu and loan checks

- Open I on a wolf, then C and select the same wolf. Check FPS for both views with the cursor inside and outside the window. Titles should remain cream throughout.
- Check that clicks and scrolling leave movement, camera, combat and zoom inputs alone. Close via button, Escape, C or I and check that game controls resume.
- Launch once with the old F8 default and verify N replaces it. Verify a custom binding survives the update.
- With two players, make a claimed tame loanable and press N as the borrower. Hover should change from `Loanable` to `Loaned to [player]`. Check stay/resume, return and recall. A third player should be unable to take over, including while the borrower has asked it to stay.
- Fill the follower slots and try to borrow a companion. It should remain available for someone with a free slot.
- Set defensive mode, place a hostile creature nearby, and check for retaliation after the companion takes damage. Repeat in passive and aggressive modes.
- Food lists and hunger appear for wolf/boar/lox and modded tames; summons without standard food show that explicitly.
- Host set min=4, max=12, default=6; client local config use deliberately different values. Verify slider and buttons show host bounds, Default resolves to 6, old out-of-range override clamps, and another client simulating AI respects host settings.
- Drag slider, release outside it, check single command and no per-frame RPC spam. Test both ends and exact +/-1.
- Restore min=2/max=20/default=3; old explicit values within range resume. Set maximum below minimum and confirm range collapses to minimum.
- Check staff capacity with an idle summon, a lost summon, a summon removed from Following, and a borrowed summon. Verify that the original caster's Summons tab shows each in its group and that a borrower sees their loan in Following while leading it. Check that the staff's logout timer still applies when configured.
- Leave a capped staff's summons in an unloaded area, then log out and return before casting again. For summons still in the save, the excess cast should be dismissed until one of the existing summons is removed. Repeat with a loan, a wild summon, and two casters using the same staff without sharing staff capacity.
- Travel with one follower in departure range and one outside it. Verify the first arrives and the second reserves its slot with a red LOST label. Return within command range to recover it. Repeat and remove it from Following while unloaded, then confirm its claim is intact. Repeat across a dedicated host and two clients.
- At the follower cap, cast a supported summon while an unrelated follower occupies the last slot. The summon should roam and appear in Summons. Tell the other follower to stay and verify the summon keeps roaming until you press N on it. Repeat while another peer simulates the new summon and confirm the slot decision reaches the caster.
- Check simultaneous casts and follow requests with a remote client. The host should assign only the available slots.
- Check slot bars, title clearance, Nearby section order and status markers. A distant claimed tame can be inspected and asks the player to move within the host's command range before giving commands.
- Check Leadership by spending a minute near an active follower, then with no followers. With the skill cap mod, set Leadership to 119 and 120 and confirm the roster changes from 14 to 15 slots.
- Set custom host follower milestones and check slot counts on both host and client. Set `XpPerMinuteWithFollower` to 0 and earn a Balrond Taming level. Only the player who gained the level should receive Leadership XP. Repeat with `XpPerTamingLevel` set to 0.
- Turn off nearby and Taming XP to isolate a companion kill. Let a following tame, a staying claimed tame and a Neck summon each kill a wild creature. Repeat with a two-player loan and swap which peer simulates the victim. Each death should give one host-configured reward to the current handler. Verify a player-delivered final blow, a slain tame and `XpPerCompanionKill = 0` give no reward.
- With host and client connected, change a host loyalty option. Verify the remote follower starts using the new setting on the next settings sync. Close and reopen the roster, then check that slot totals, follower orders and inspect details still update correctly.

## Loyalty, moods and Guard checks

- Host a copied world with two players. Log a tame's loyalty on both clients. Feed and pet it, repeat the pet before and after the cooldown, then move the creature far enough away to unload. Reload the world and verify its value, cooldown and claim persist.
- Repeat with the creature simulated by the other client. Set distinct host and client Loyalty rates and verify the host rules apply. Have a player mount and dismount it and confirm loyalty gains and normal saddle input.
- Compare a boar, a Troll, a higher-star Troll and several summons. Verify the starting Trust ranges, visible Reliability, and per-prefab overrides. Check that an existing creature keeps its saved Reliability through growth or retaming and rolls a missing Reliability value once.
- Shorten the host's check interval and increase the misbehavior setting. Compare an active nearby follower with a claimed tame that stays. Tell a follower to stay during a mood, transfer simulation ownership to the other client, and verify the mood and expiry persist. Repeat with an unload or reload during Angry.
- Compare repeated attempts to reassure or pet Lazy, Scared and Distracted creatures. Check reaction text and cooldowns. Verify Scared flees a nearby enemy, stays in its slot, and resumes its assigned order after the timer. Verify Independent frees the slot, keeps the claim and loan, and refuses Follow until the timer expires.
- Set Passive before triggering Vicious, Rebellious and Angry. Confirm Vicious can commit only one native attack, Rebellious can attack more than once, and a qualifying pet or owner stagger can end Angry. Test targets including the owner, a second player and another follower, with the other client simulating the companion. Confirm the prior mode resumes.
- Feed both a tame boar and a Troll while following. Compare Content duration and ensure a second meal can't refresh the buffer during cooldown. Check that the host controls the rules for both clients.
- Trigger Destructive near a player-placed wall, workbench, wild destructible prop and another player. Check `EnvironmentOnly`, `CraftingStations`, `PlayerStructures`, and `EnableDestructiveMood = false`. Destructive damage should reach eligible props only.
- Use a copied world to verify a permanent tame at zero loses its claim and follows native wild behavior. Test retaming it. Repeat with a summon and verify its original staff cap, distance and logout behavior.
- Set Guard on a tame. Have enemies hit its nearby owner while the creature is simulated by the other player. Then damage the tame alone and repeat in Defensive. Check that unrelated enemies and players remain outside each mode's target rules.
- Test newly tameable and rideable species one provider at a time, including a species such as Neck already configured by another mod. Compare mounting, feeding, commands and loyalty in the exact versions being considered.
- With LetMeTameYou and Zephyrfit enabled, test a converted deer, a combat tame and a large mount. Verify that Zephyrfit's guard orders yield once Kratyr manages the creature, mounted controls respond normally, and a trough-fed tame gains loyalty and can become Content. Verify a boss with a `removeTameable: true` entry stays wild.
- With Zephyrfit enabled, walk into a two-star follower with `KeepFollowerCollision` on and off. If changing it while connected, re-enable it while the creature is already following to exercise contact restoration. Mount and dismount a saddled tame to check rider collision.
- With two players, summon one Neck with a quality-1 Totem and three with a quality-4 Totem. The second caster can summon a fourth Neck. Each Summons tab shows only that player's own summons. Compare Blood Magic 0, 50 and 100 with the same base cooldown.
- Damage a hungry Neck Totem summon. Tell it to stay beside dropped Raw Fish, then repeat with a filled trough after it gets hungry again. A meal should restore up to 20% max HP, show Fed in Inspect, and grant ordinary loyalty care. Test with a remote client simulating the Neck and a different local heal config.
- With passive healing set to 0, the summoned Neck's health should hold steady after a meal. Set it to 25 on the host and verify recovery during loaded time outside combat. An ordinary tamed Neck and a fed boar should retain their usual diets and healing.
- Replicate a tame and a summoned Neck to another client. Check that players and a hostile Darkhorn can collide with them and damage them while each client simulates the creature. Compare the same route with the roster open and closed when checking for frame drops.

## Natural tame progression

Use the same 0.4.2 build on both peers in a copied world. Progression defaults on for a new config. Enable `[Tamed Creature Progression] Enabled` on the host if an existing config has it off. These cases require an in-world test.

| Test | Expected |
| --- | --- |
| Zero-star wild creature, ordinary Neck tame, MagicPlugin BMP_NeckFriendly, Wizardry or Magic Supremacy summons | Wild stats stay native. The naturally tamed Neck gets progression and shows natural origin. Managed summons gain caster Bond stats with the default config. A creature made friendly without taming stays unverified. |
| Zephyrfit 0.1.67 male and female starred boars | Check a newly tamed boar and an affected saved one. Verify the cap stabilizes across several Zephyrfit refreshes, zone reload, and a save/restart. Test an injured boar to confirm its HP percentage survives repair. |
| Relationship stat switches | Toggle Trust and Bond independently on tames and summons. HP and attack estimates reflect the new settings. Disabling Bond bonuses also removes the speed bonuses. The roster continues to show relationships. |
| Zero skill and loyalty | With the loyalty bonus disabled for the test, a fresh zero-star tame gains 50% base HP and 20% base attack damage. A legacy tame with a saved zero taming timer is adopted. |
| SLS 1.34.0 creature at high stars | For a creature with 100 base HP and 500 external HP, domestication alone yields 550, 600, 650, and 750 HP at blends 0, .25, .5, and 1. Wait through several native SLS updates. Check damage in both melee and ranged combat. |
| Damage, stars, disable, reload, recall | Wound a tame to a known fraction, change blend or star level, disable and re-enable progression, then unload/reload and recall. HP tracks the same fraction while the maximum changes. Confirm the bonus is applied once and dead creatures stay dead. |
| Owned sow and boar, egg layers, and modded offspring | Child uses its juvenile HP, inherits a shared owner, and rolls its own loyalty. Repeat with mixed parent owners and a summon nearby. Try stacking same-owner, different-owner, and unmarked eggs via pickup, inventory drag, container transfer, and on the ground. Split a same-owner stack, hatch an egg after dropping it, then check growth and network ownership handoff. |
| Taming and loyalty updates | Claim a wounded tame with a high-skill character and lend it to a low-skill character. The loan and returning it keep the same owner bonus. Disconnect the registered owner and move simulation ownership to a second client. Release the tame and confirm it keeps domestication and loyalty alone. Reclaim it with the other character and confirm the new bonus and original health percentage. Then gain and lose Taming levels and loyalty. |
| Personal Bonds and decay | Let two players care for a loaned tame. Compare their roster and Inspect values. Test one-item food drops, mixed stacks, trough food, shared pet cooldown, hostile combat, friendly hits and player damage to the pet. Advance the configured grace and decay periods while one player is away. Compare reload and juvenile growth. |
| Safe release and transfer | The owner recalls or the borrower returns an active loan before release. Transfer a following loan at the follower cap, then a parked loan. Repeat with a full claim roster, a stale confirmation, a remote simulation owner, and a summon. Confirm names, claims, original summoner limits, and both Bonds. |
| Attack and speed | Inspect a creature with multiple attacks, then compare damage in combat with and without StarLevelSystem. Compare maximum movement speed on foot and attack animation timing at Bond 0 and 100. Check hit pauses, native cooldowns, and Zephyrfit mount controls. |
| Balrond enabled, disabled, and absent | Enabled Balrond supplies the sole Taming skill. Disabling it leaves the fallback off by default. In a separate profile with Jötunn and no Balrond, test standalone food drops, progress, completion, breeding, and save/reload. |
| YAML overrides | Change a prefab's blend and bonuses, set a bonus to explicit zero, disable the entry, and use a juvenile-specific override. Insert an unknown field or NaN. The previous valid settings should remain on host and clients. |
| Older client | Confirm base multiplayer connections are still allowed. Progression pauses until all peers advertise support, then resumes. |
| Busy base | Compare movement, roster, and combat in the same scene with the feature on and off. Monitor frame time and allocations with ValPerfMonitor in a test profile. |

## Staff and monument recall

- Craft the Staff of Recall at a standard Forge. Confirm the listed creation materials, craft an upgrade there, and check the weapon idol at the Forge of Potential. Check the cooldown at qualities 1, 2, 19 and 20. At Blood Magic 0 and 100, compare consumed health and Eitr and verify the regeneration debuff lasts the configured quality's duration.
- Leave one active follower nearby, one farther away while loaded, and one unloaded. Cast on dry open ground. Only the distant active followers should arrive. Reconnect with a cooldown active and check remaining time. Cast with no eligible followers and then without enough health or Eitr.
- Build the monument and charge it from player inventory. Select and recall several staying and following claims and summoned Neck creatures. Check names, health, loyalty, borrower, staff capacity, and follow/stay behavior after arrival and world reload. A staying creature's patrol point should move to its landing spot.
- Check prices at the 3/4, 6/7, 10/11 and 15/16 boundaries. Repeat with insufficient cores, a mounted target, and an area with limited dry landing space. A partially successful recall should settle the price for the companions that arrive.
- Have two clients interact with the same monument, with a third peer acting as simulation owner for one target. Test a concurrent deposit and recall, an eligible active loan recalled by the borrower with the staff, and the loan's exclusion from the original owner's monument. Reload the dedicated world and check the bank balance.

## 0.7.8 specialization gameplay

Use the same 0.7.8 build on the host and both clients of a copied test world. Compare handlers with the relevant skill at 0 and 100. In a locally hosted world, Legendary Skills can set existing records directly with Diagnostics enabled. For example, `kskills set me 939069446 100` sets Summoner. Beastmaster is `783958857` and Warden is `1424368791`.

| Test | Expected |
| --- | --- |
| Throw two kits with one follower slot free and two claim slots free. Repeat from a remote client and with Deploy Golem. | Both constructs are claimed. The first follows. The second roams and the handler sees “Follower slots full. Construct is roaming.” |
| Put resin in a Warden’s Haul, enable Maintain Golem, and injure a controlled construct 15 m away. Repeat with each creature simulated by a different peer. | The idle Warden runs to the golem, spends one resin and starts HP repair. Combat, Hold and other active orders take priority. |
| Enable auto heal on a construct with Pockets, then test a second construct without Pockets. Cross the Repair rank threshold with each and move the handler across the 5 m boundary. | The first spends one stored fuel. The second spends one carried fuel only when enabled and within reach. A repair in progress consumes no extra fuel. |
| Loan a companion to another player and trigger Fading, revival and a second fatal hit. Kill a zero-XP construct on a remote simulation peer. | Only the owner sees the red-orange X. Revival clears it. Final death produces one crimson X and an owner notification. The golem goes straight to crimson. The borrower receives no marker. |
| Keep a companion Fading past 60 seconds, clear death markers, call it, toggle markers, reconnect and let it die. Repeat with Never and switch worlds. | The red-orange X survives expiry and clearing, follows movement, returns when enabled and persists across reconnect. Crimson replaces it for a fresh full death timer. With Never it remains until cleared for that character and world. |
| Enable Maintain Golem, injure a construct and activate Guardian. Watch on the owning and remote client with Follower HUD enabled. | Blue Maintaining appears on the working Warden. Blue Repairing appears during HP repair, disappears during cooldown, and stacks above the name with Guardian. Both displays keep the name and its existing decorations intact. |
| Follow with a named mount, an unnamed summon and a construct. Have a second player bring a follower. Open the map, choose Pink, close it, then restart. | Your active followers have pink icons and rings on both maps. Existing provider icons keep their shapes. Your friend sees their own selection. The picker remembers Pink. |
| Tell a follower to stay, then follow again. Toggle its pin filter and switch map sizes. | Its highlight clears on Stay and returns on Follow. Provider markers keep their normal visibility. The picker does not create a map pin when clicked. |
| Enable Follower HUD, open the roster, switch tabs, inspect a creature, and close both menus | HP and status rows remain visible. The roster toggle still controls them. |
| Loan a beast from the zero-skill owner to the level-100 Beastmaster, then mount and return it | Combat shows the borrower's handling bonuses and, while mounted, their rider bonuses. Max stamina increases 25%, recovery 30% and stamina cost falls 15% on the provider's normal rates. Permanent stats stay stable when lending and returning. Repeat after simulation ownership changes. |
| Portal with Leadership 0 and a level-100 Summoner, with summons at 20 m and 30 m | The summon at 20 m follows and the one at 30 m misses the 25 m radius. The distant summon still reserves its staff capacity. Repeat with a beast at either edge of its 20 m radius under a level-100 Beastmaster. |
| Use a quality-1 Staff of Recall with a level-100 Summoner | A successful summon arrival starts a five-minute cooldown. A beast-only arrival starts the existing ten-minute cooldown. Compare costs and Staff and Monument availability across long distances. |
| Compare a fed beast and a Neck summon outside combat, then draw aggro | Existing passive recovery increases 50% for the beast and 25% for the summon at skill 100. Once combat starts, the specialization recovery bonus stops. An existing zero recovery rate stays zero. |
| Breed eligible beasts and hatch an egg with a level-100 Beastmaster | The verified parent's bonus adds up to 10 starting Trust points. Check a split stack and growth to adult. Native and Zephyrfit Warden breeding both reject new pregnancies by default. |
| Compare tamed Greyling and Troll Combat details and put the Warden's tame on Guard | Default domestication shows +50% HP and +20% damage for the Greyling and +15% HP and +5% damage for the Troll. Level-100 Warden reduces disobedience risk by 40% and extends Guard threat memory by 50%. Saved Reliability stays unchanged. |
| Compare raw level 100 with raw level 500 under the default diminishing curve | Level 500 grants 1.4× the level-100 handling effects, subject to effect limits. |

## 0.7.9 summon sustain

Use 0.7.9 on all peers and enable `[Summon Sustain] Enabled = true` on the host of a copied world. This phase uses normal dismissal at zero lifetime. Use an expendable summon for the expiration test. Set Summoner with `kskills set me 939069446 100` in a locally hosted world with Legendary Skills Diagnostics enabled and an existing skill record. For the expiration test, temporarily set `SummonSustain: { Defaults: { BaseSeconds: 130, SecondsPerLevel: 0 } }` in `CompanionSpecializations.yaml` before casting a new summon.

| Test | Expected |
| --- | --- |
| Cast below and at capacity with the Dead Raiser and Neck Totem | Below cap, a new summon appears. At cap, a valid cast adds time to existing summons with their health, name, stars, traits and attributes unchanged. At raw skill 100 a new summon has 35 minutes and a cast adds up to 2:40. |
| At capacity, cancel a cast, cast without resources, or retry a Neck Totem during its native cooldown | None adds time. An otherwise successful cast pays normal provider costs once, including when no eligible summon can benefit. |
| Place matching summons on both sides of 100 m and give the caster a different staff's summon nearby | Only matching summons within 100 m gain time. A lost or unloaded summon still counts for capacity. Repeat as a remote caster with a full roster whose summons are split across loaded and unloaded zones. |
| Loan a summon, then disconnect the original caster while the borrower stays online | The timer keeps running. Disconnect the borrower without returning the loan and check that the timer pauses, even if the caster returns. Reconnect the borrower, return the loan and check that the timer resumes against the owner without resetting. Repeat parked on Hold and after marking a follower Lost. |
| Save, stop and restart the server, then portal and recall a managed summon | Downtime and the owner's offline time consume no lifetime. Travel and recall preserve the timer and original staff slot. Inspect the value in the roster, Creature Page and Follower HUD. |
| Use the shortened lifetime and let a summon expire with and without a peer near it | The handler receives one warning at each threshold crossed. The summon is removed once, including when unloaded, and frees its staff slot. Rerun using a confirmed **Dismiss summon…** action from the original caster. |
| Cast a temporary root, an unsupported provider summon, and a summon while sustain is disabled | Each retains its original lifecycle. Check `LogOutput.log` for a diagnostic on unsupported persistent summons during the opt-in test. |

## 0.8.0 Fading and revival

Use 0.8.0 with Jötunn on the host and both clients of a copied world. Check host `[Fading] Enabled = true` and enable `[Summon Sustain] Enabled` for the summon cases. Use expendable companions for the permanent loss cases. To test quickly, temporarily set `Fading: { BaseSeconds: 20, SkillSecondsPerLevel: 0, BondSecondsPerLevel: 0 }` in `CompanionSpecializations.yaml`, then create a new Fading event.

| Test | Expected |
| --- | --- |
| Lethal combat damage and lethal fall or environmental damage to claimed tames | The original creature enters Fading with no loot, pack drop or combat reward. It stays in place, allows players to pass through, and retains its follower slot, saddle, cargo and progression. Hostile AI drops it as a target. |
| Let a creature enter Fading while poisoned, burning or mounted | The rider releases control. Active temporary effects clear, and fresh poison or healing fails while Fading. After revival, old effects do not restart. Longer-term provider state remains intact. |
| Compare unrelated player, owner and active borrower within 3 m | Owner and borrower can revive by holding Interact for 3 seconds. An unrelated player cannot. Read the same countdown, expected HP and cost from a remote client. |
| Interrupt attempts by releasing Interact, walking away, taking damage, or reaching the deadline | The creature stays Fading or is permanently lost at its deadline. A failed attempt costs no net HP. With exactly the cost in HP the player cannot revive. |
| Start simultaneous owner and borrower attempts on one creature | Exactly one revival succeeds and exactly one reviver pays. A second companion can be revived independently. Check equipped saddle and cargo after successful revival. |
| Revive just after entry and near the deadline on creatures with the same max HP and owner skill | Later completion restores less HP. At skill 100 and zero Bond the window is 7 minutes and the revival health starts at 70%. Confirm a later fatal hit during cooldown takes the normal death path once. |
| Let a summon run out of lifetime, then revive it. Separately revive after lethal combat damage. | Expiration revival adds one refresh worth of lifetime by default. Combat revival resumes its remaining time. Sustaining, commanding, recalling or portaling a Fading summon fails while its native slot remains reserved. |
| Save and stop the server during Fading, then restart with the host, owner and borrower reconnecting in different orders | Downtime pauses the timer. While the server is up, the default Fading timer runs with the owner offline. The individual cooldown runs even with no claim, no follower assignment or an offline handler. Verify it continues across Follow, Stop, loans, portals and recall. |
| Let an unloaded tame expire, then approach its sector. Repeat using confirmed abandonment and using an expiring summon. | The follower slot frees once. The tame runs native death and cargo cleanup on next load. The expired summon is removed through unsummoning without death drops. |
| Enable optional map pins and compare an owned, loaned and unrelated creature | Only owned and borrowed Fading creatures show pins. Pins clear after revival or permanent loss. The HUD and roster show Fading separately from an ordinary Lost follower. |

## 0.8.1 integration and release checks

Use 0.8.1, protocol 26 and Jötunn on the host and every client. Run the specialization, sustain and Fading cases above with the full modpack before using the build on the main save.

| Test | Expected |
| --- | --- |
| At rank 1 with no Recovery bonuses, use Soul Link on a 100-HP summon at 40 HP, then at 96 HP. | Restore approximately 25.3 and 4 HP respectively in five equal installments at 0, 2, 4, 6 and 8 seconds. The caster pays once. A second cast during the heal cannot stack. |
| Test Soul Link as owner, borrower and unrelated player. Try with full HP, low Eitr, outside range and while Fading. | Only the owner or active borrower can heal eligible summons. Invalid requests have no net Eitr cost. A successful focused cast starts the caster’s shared Soul Link cooldown (40 seconds at rank 1). |
| Send two Soul Link requests at once with different simulation owners. Move or heal the summon during payment. | At most one heal is applied. If the summon gains no HP from Soul Link, the player's Eitr is returned. Repeat after the target changes simulation owner. |
| Dismiss one summon from a full two-slot staff. Try the MagicPlugin unsummon shortcut. | Confirmation applies to one summon. One staff slot remains reserved for two minutes and a cast can still sustain the other living summon. Repeat with a different staff and a second caster. |
| Repeat with summon lifetime disabled, with a Fading summon that the owner abandons, and after a save/restart | Dismissal and abandonment still reserve the appropriate slot. Server downtime pauses the reservation. Check that setting the delay to zero frees the slot immediately after cleanup. |
| Reload a YAML file with an invalid Soul Link fraction or inverted Fading health limits | The host keeps the last valid settings. A valid reload applies to new actions. Existing durations, revival cooldowns, reservations, traits and summons keep their saved state. |
| Two players with mixed followers and high star summons, including animals and tamed enemies | Compare handler XP isolation, travel, custody transfers and recall. Enable and disable each feature independently. Include permanent tames, verified summons, temporary combat summons, and an unsupported provider. |
| Repeat with a large mixed group in the full profile and record frame time while the roster and HUD are open and closed | Countdowns advance between network messages. Only state changes or a new inspected creature require fresh timing data. Check host, remote client and simulation-owner handoff. |

## Golem augmentation

Use a copied world and two characters running the same build.

1. Record both balances. Give two companions equal Training XP, defeat a golem and an ordinary companion, and compare the Dust and Essence payouts. Repeat with a loaned golem. Die, reconnect, and reload the world. Check the balance exactly once for each loss.
2. Deposit a legacy Form and two visually identical Cores. Convert 10 Essence to 9 Dust. Confirm the reverse preview shows 8 Essence for 9 Dust. Try 1, 0, a negative number, and more than the balance.
3. Augment one Core, close the bench, move it to the second player and compare both Core tooltips. Reaugment and cancel, then refine a selected property. Check the other properties and any Attuned binding.
4. With two players at one bench, try to select the same part. Disconnect during a roll, then reopen storage. Verify the item, result and debit after a world restart.
5. Assemble, animate, replace and recover parts. Inspect installed and recovered properties. Verify a maximum-HP increase leaves absolute current HP intact during replacement.
6. On a test host, isolate one augment by setting the other selection weights to zero and forcing one count and tier. Check physical and elemental damage against differently resistant targets, Discharge cooldown and wear, direct-hit dodging, knockback, attack animation timing, and post-mitigation life steal. Repeat from the second client.
7. Set lucky crafting to 100% for one new part, then return it to zero. Compare the new part with a legacy part and verify the free roll cannot be repeated.
