# Kratyr Companions playtest changelog

## 0.11.20

- Added Rations, an upgradeable Warden ability that heals a targeted tamed enemy during combat by consuming one food from Haul.
- Food tiers, healing, duration, and cooldown can be configured by the host. Vanilla foods work independently, and Sea Animals turtle meats are supported when installed.
- Rations saves recovery and cooldown on the companion. Update the host and all clients together.

## 0.11.19

- Put Hold position beside Loan on Overview when Hold is unlocked. Held followers show Resume following in the same slot.
- Save permanent companion death when a revived creature takes a fatal hit during its revival cooldown. Finish pending death on reload, including after a saved creature ID changes.
- Prefer the current Fading marker over older revival links when recovering saved records. Update the host and all clients together.

## 0.11.18

- Give Warden Haul a square eight-column cargo grid with up to 32 slots across four rows.
- Keep cargo available for authorized unloading while a companion is Fading. Drop remaining cargo at its feet when final death runs.
- Use matching Companions versions on the host and all clients.

## 0.11.17

- Mark fallen logs and their split halves with the Command Staff for Work Detail.
- Clear expired or invalid companion moods on the creature's network owner. Recover from world-clock rollback without changing ownership or follower assignments. Hover over an active mood on Overview to see the time remaining.
- Repair future-dated Trust and Bond timestamps, limit stale ordinary cooldowns, and clear invalid temporary combat and ability effects. Fading, revival cooldown, and summon lifetime retain their saved remaining-time behavior.

## 0.11.16

- Support the StarLevelSystem 1.36.1 health implementation with the existing signature and IL checks.
- Retain saved health progression when a provider is unsupported or a multiplayer settings handshake is pending. Recalculate bonuses from the provider baseline once health progression is available again.
- Require a settings acknowledgement from each ready peer and log when progression resumes. Update the host and clients together.

## 0.11.15

- Show Leadership and the selected companions' specialization abilities in the Command Staff menu, with disabled tiles explaining unmet requirements. Uncheck All beside Abilities to show only usable orders.
- Widen the category buttons evenly. Let Work Detail use a resource under the crosshair when opening the staff menu without a resource mark.
- Show a Clear marks prompt when aiming the Command Staff straight down, and add a colored mark beside selected followers on the HUD.
- Expand staff targeting for small saplings, destructible bushes, rocks, and dropped items for Haul.
- Keep followers on Hold behind during portal and dungeon travel. Accept seated Resting in chairs for Sustain and wait for the Resting state to reach the host.

## 0.11.14

- Make the Command Staff menu taller and add All, Leadership, and applicable specialization filters. Marked companions of different types share one list of ready abilities. Changing the selection returns to All.
- Cast Soul Ward and Subsume on multiple marked summons. Each summon adds one full share of the cost. Both spells refund the share of any summon that could not be reached. Subsume recovers HP from every consumed summon.
- Cast Bind Circle on eligible nearby summons from the staff menu with any number of summons marked. Soul Link heals the marked group and Dismiss can release several summons after confirmation.
- Apply group follower abilities, including Intimidate, to the marked companions that meet each ability's requirements. Use the same release on the host and all clients.

## 0.11.13

- Shrink the Command Staff's ground marker and let Valheim's movement AI find the route to the marked surface.
- Keep followers moving along the native route between detour attempts. Refresh their route when you move again after waiting or change direction during a detour.
- Let Work Detail aim strikes at the trunk and move to a spot beside the tree. Start chopping as soon as the companion gets into reach.
- Rename Stay and Stay all to Unfollow and Unfollow all.

## 0.11.12

- Middle-click a spot on the ground with the Command Staff to show a red X and send marked companions there. Holding companions move their hold point on arrival. Other companions resume their previous behavior. Disobeying companions ignore the order.
- Restrict staff marks to command range, with three shared slots for objects and a separate companion selection. Look straight down and left-click to clear marks. Brighten purple, green, and orange companion markers.
- Let Work Detail target damageable wild and planted tree saplings and small or medium boulders, with regular tool tiers and ward permissions.
- Use the same Companions version on the host and all clients.

## 0.11.11

- Show Call Followers, Hold, Resume, Enrage, Guardian, and both Resize commands for Command Staff groups when available. Group abilities show how many selected companions are ready and skip companions that cannot take the order.
- Group Call chooses separate landing spots and keeps each follower's cooldown. Group Enrage and Guardian charge the existing player cooldown once when a companion receives the order.

## 0.11.10

- Keep the mouse cursor available while the Command Staff menu is open.
- Middle-click with the Command Staff equipped to clear all marks and close the staff menu if it is open.

## 0.11.9

- Preserve summon lifetime across world loads by linking the saved timer to its creature across Valheim object ID changes. Pause timers when the authorized handler disconnects.
- Give Heavy-Footed three ranks with 15%, 25%, and 40% lower jump height and 5%, 10%, and 20% less stagger buildup and knockback taken. Show ranked traits with (2) and (3) suffixes.

## 0.11.8

- Craft a lightweight Command Staff at a Workbench. Mark companions, harvest targets, items, chests, and enemies with left click. Right-click an aimed or marked companion to open the command menu for your selection.
- Set group combat mode, target priority, and follow distance, or issue Hold and companion ability orders from the staff menu.
- Work Detail can send eligible followers to marked trees, logs, and ore. Higher ranks extend working time and let you mark more jobs.
- Move combat controls to the bottom of Overview and rename the combat stats tab to Details. This version requires matching Companions clients and host.

## 0.11.7

- Add Follow player combat mode. Companions only attack eligible enemies their handler has hit, even when several enemies qualify. Incoming hits alone never make an enemy eligible.
- Arrange combat controls in two rows of three columns and show F for Follow player on the Follower HUD. Update Companions on the host and all clients for multiplayer.

## 0.11.6

- Ground followers try reachable approach points, widen their detours on both sides of an obstacle, and retry from nearby points along their handler's route.
- Eligible followers can hop up low terrain ledges. Non-passive followers can clear small wild saplings that are directly in the way.
- Add host controls for detours, hops, and wild sapling clearing. Recovery queries have a shared budget on each machine simulating followers.

## 0.11.5

- Tint Follower HUD cards by companion type and shade health bars from green through amber to red as health drops.
- Move Creature Page timers to the footer so tabs stay aligned. Show summon lifetime in red at two minutes or less.

## 0.11.4

- Use thicker dividers under the menu tabs and between the roster and Creature Page. Align the follower command grid and move Close to the top-right header.
- Put available TP in the Creature Page header and widen and center the follow-distance slider.
- Share class colors across menus and abilities, with full tile outlines and muted colors for unavailable actions.

## 0.11.3

- Match tab and Overview button spacing, align the food and mood panels, and widen the follow-distance slider.
- Use larger bold tab labels and match selected roster rows to the active creature tab palette with a white outline.
- Give the Reliability upgrade a fixed `+10 / 1TP` label. Its gain is still capped at 100 Reliability.

## 0.11.2

- Label creature training balances and costs in TP, including attributes, stars, traits, and Reliability.
- Theme the Creature Page by companion type and streamline Overview with aligned stats, fixed claim and loan controls, and a compact Trust, Bond, and Reliability row.

## 0.11.1

- Add a creature Ability tab with a fixed-size action grid. The Companions shortcut opens it when aimed at your companion. Feeding, mood, and Reliability are now in Overview.
- Keep ability cards and buttons fixed when unlocking, upgrading, or going on cooldown. Retain specialization tints on locked cards.
- Keep companions at normal size without competing scale writes. Restore StarLevelSystem's actual stored size on supported creatures.
- Show active ability labels and countdowns in the Follower HUD. Color Enraged names red and Guardian names crystal blue.
- Play the native summon disappearance effect when casting Subsume.
- Update the host and clients together for protocol 39.

## 0.11.0

- Refresh health, combat stats, and star visuals after training buys a star. Preserve current health percentage and follow state.
- Spend five training points to reroll a trait, three to add a trait up to three total, and one to raise Reliability by up to ten.
- Add Stockpile for Wardens, and Hold, Enrage, and Guardian for Leadership.
- Update the host and clients together for protocol 38.

## 0.10.1

- Add Subsume, a ranked Summoner ability that permanently consumes an owned summon to restore some of its remaining HP. Cast it from the ability controls or confirm it on the Creature Page.
- Earn a Leadership point for each new whole skill level. Spend one point to unlock Resize and switch eligible companions between their standard zero-star scale and true size from the Care tab.
- Update the host and clients together for protocol 37.

## 0.10.0

- Show current and maximum summon lifetime together on the Creature Page.
- Soul Link now heals nearby summons in one cast and offers a lower-cost single-target cast from the Creature Page. Both share a cooldown.
- Rebalance Soul Link, Bind Circle, and Soul Ward with Eitr and HP costs, skill-based cost reductions, and new rank scaling.
- Outline Follower HUD rows by companion type and give nearby lenders 10% of the Leadership XP their loaned companion helps a borrower earn.
- Make Work Detail run to the resource and strike within physical reach.
- Aim Haul at a drop to collect that item type. Give claimed Warden tames owner-based cargo capacity, with a slot view and individual stack drops on the Creature Page.
- Update the host and clients together for protocol 36.

## 0.9.9

- Show a green Resting status in the Follower HUD while a beast is using Rest.

## 0.9.8

- Remember the last Companions tab for each player character and display a purple shell around Soul Ward targets.
- Let nearby Warden followers use Work Detail regardless of species or equipped tool. Support fallen logs and check native resource tier and ward access.
- Pause summon lifetime with the solo game's pause state.
- Add Sustain, a one-time Summoner unlock that pauses nearby summon lifetimes while the caster remains seated and Resting. Damage ends the pause, and sustained summons show a purple status.
- Update the host and clients together for protocol 35.

## 0.9.7

- Remove the rank-three limit for all companion abilities. Preserve purchased ranks and let specialization XP earn repeatable extra ability points at increasing XP thresholds.
- Show current effects and next-rank changes on each ability card, including rank-specific cooldowns and healing rates.
- Set rank-one Rest to 12 seconds and a two-minute cooldown. Each upgrade adds three seconds and 0.1 percentage points of max HP healed per second, and subtracts five seconds from the cooldown down to a five-second floor.
- Update the host and clients together for protocol 34.

## 0.9.6

- Fit the alternate ability hotbar beneath the item hotbar with compact square slots. Each filled slot shows its number and ability name on two lines.

## 0.9.5

- Let players remove permanently lost companions from their roster and Follower HUD. The choice is saved per character and world.
- Keep the Player tab inside the normal Companions window and give it the full width below the tabs.
- Fit the ability wheel's cost and availability text, dim unavailable abilities, and let players arrange up to eight fixed positions from the Player tab.
- Show resting beasts with green overhead names and a countdown on the Creature Page. Rest now lasts 30, 35, or 40 seconds by rank and gains up to 10% healing from Bond.
- Update the host and clients together for protocol 33.

## 0.9.4

- Activate the Recovery attribute's healing bonus for native healing, Rest, and Soul Link.
- Train Discipline when companions eat, are successfully calmed, or carry out tactical orders. Increase Work Detail damage and the Pack Hunt follow-up bonus with Discipline.
- Show feeding status and accepted foods on the Creature Page's Care tab. Place each attribute's current and previewed effects beside its name.
- Update the host and clients together for protocol 32.

## 0.9.3

- Replace the Abilities tab with a fullscreen Player page. Choose or change your class and use and upgrade abilities in three color-coded columns.
- Gain 10% more XP in your selected class skill. Matching followers gain 10% more training level XP toward spendable points.
- Make each starter ability available immediately and price each paid unlock and rank upgrade at three points. Existing ranks carry over and previous spending is recalculated at the new prices.
- Make the alternate ability bar toggle with Left Alt by default. An ability use returns control to the tool hotbar unless `KeepToolbarOpen` is enabled.
- Update the host and clients together for protocol 31.

## 0.9.2

- Grant Recovery and Resilience training on successful revival. Increase Recovery XP from healing verified injuries and give Resilience XP for surviving hostile hits.
- Let aggressive tames identify hostile wild counterparts of the same prefab, including Necks and Greylings.
- Let compatible staff refill casts bypass the summon creation cooldown while keeping the staff's normal resource costs. Refill casts stop at the summon’s maximum lifetime.
- Add up to 10% maximum summon lifetime from Bond. Restoring a summon that faded from expiration replenishes 20–100% of its lifetime based on its original caster’s Summoner level and Bond.
- Award specialization XP for successful abilities and a smaller amount for staff casts that add time to an active summon.
- Update the host and clients together for protocol 30.

## 0.9.1

- Unlock Bind Circle and Soul Ward for Summoner, Trailblaze and Pack Hunt for Beastmaster, and Haul and Intimidate for Warden.
- Give each branch a shared point budget across its three abilities. Expand the wheel and make the alternate toolbar slots configurable.
- Make Rest stop and recover missing HP on eligible beasts even without a recent combat injury record. Recovery XP still requires a verified injury.
- Update the host and clients together for protocol 29.

## 0.9.0

- Add the Abilities tab, a configurable mouse-driven ability wheel, and an optional alternate hotbar. The interfaces share the roster's Summoner, Beastmaster, and Warden colors.
- Unlock Soul Link, Rest, and Work Detail at level 1 in the appropriate skill. Save ability ranks and award a point for each new highest whole skill level reached in that branch.
- Let Beastmasters rest nearby beasts to recover recent combat injuries. Let Wardens send one idle, capable follower to work a marked tree or ore deposit.
- Update the host and clients together for protocol 28.
