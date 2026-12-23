# Changelog

## 0.35.0

- Fixed a health recalculation that could leave companions injured after portal travel or when loading an area, including tames left at home.
- Blob golems now show their materials and paint in their animated bodies, mist and lighting. Lava Blob foam also matches the finish. Crystal gives golems an icy blue sheen and a soft glow.

## 0.34.63

- Hover over each status on a creature’s Overview to see its effect. Conditioned shows the active attribute XP bonus.
- Conditioning boosts natural attribute XP only. It starts at +5% for 10 minutes, gains one percentage point at each even rank up to +10% at rank 10, and lasts 30 seconds longer per rank. Training XP and death payouts are unaffected.
- Riders with size permissions can use Resize and Shrink without dismounting. Other players cannot resize an occupied mount. Use Taming 0.9.37 or newer for seated resizing and Monstrum Prowler and Grizzly Bear support.
- Use Follow and Unfollow in the compact Command Staff header to manage selected companions. Each button shows how many can take that order.
- Revival cooldowns now count down while the world runs, even for unclaimed, idle and held companions and those with offline handlers. Previously stuck timers resume automatically.
- Mounted attacks now prioritize syncing the mount. Enemies briefly wait for a missing mounted attacker to load before discarding its hit.
- Manual mount attacks can hit wild enemies even when the owner's AI stance or Hold order would prevent targeting them.
- Added damage diagnostics for companions holding position.

## 0.34.62

- Fixed a blank Player Abilities page when displaying Feed in Leadership.

Sorry we missed the broken Player page in the last release. Thanks for reporting it so quickly!

## 0.34.61

### Chronicle and rewards

- Earn Medal Points from recorded companion honors, including past ranks. Redeem them for Soul Essence or Anima Dust. Open History beside Claim Rewards to review honors and milestones together or separately.
- Nine new honors recognize feats such as surviving a boss fight without going down, riding through different biomes and reviving companions. Beloved pays both bonded players 25 MP each. Legend awards 100 MP at 10 distinct categories and another 250 MP at 14.
- Family ranks now require 1, 5, 10, 20 and 50 offspring. The Honors page shows badges and earlier ranks. Its book icon opens the full reward guide.

### Golems

- Build Bjorn, Moose, Asksvin, Wraith, Gjall, Seal, Blob and Lava Blob golems. Seals are noncombat swimmers. Gjalls fire without spawning ticks. Lava Blobs can blast repeatedly.
- Choose Skeleton and Draugr archers, Fuling weapon variants, Mistlands Dvergr roles and Rock or Log Trolls of either size. Switch compatible variants for free on the Modify page while keeping materials, paint and upgrades.
- Both Troll trophies work. Old random Troll presets load as Rock. Browse plating while it is off and add material to enable it.
- Paint Forms and Kits with berries, dandelions or building materials. Restore the natural finish for free. Material colors survive visual resets, map pins show the correct name and modules stand out in pale blue.
- Recharge reports the time restored and spends one coal or three resin only when a summon gains time. Enable Auto Charge or middle-click a companion with the staff to mark an escort target. Set Recharge priority and use Clear Orders to stop.

### Commands and riding

- The Command Staff remembers your filter. Edit the default Custom view to hide or reorder unlocked abilities. Feed gives each hungry companion suitable food from your inventory, starting with the hotbar.
- Ground companions handle raised floors, steps and short drops better when following, pursuing enemies or traveling to a mark.
- With Kratyr Taming 0.9.35, choose each mount's response to hostile hits. Defensive Assist protects manual control for five seconds after movement and ten seconds after attacking or entering Manual.
- Skeletons cost 1 base command point. Trait bonuses and penalties are color coded. Rerolling costs 2 TP and adding a trait costs 3 TP.

## 0.34.47

**Multiplayer** — Update the host and all players together. Use Kratyr Taming 0.9.31 for the full set of Ranger mount bonuses.

### Summons and loans

- You can permanently give a loaned summon to the borrower once they reach **100 Bond** with it. Choose **Transfer ownership** in the Creature Book and confirm. The borrower must be online, have a free claim and have room for that summon type. Their best matching staff in inventory sets the quality limit. Without one, quality 1 applies.
- The summon frees up your staff slot and uses one of theirs. It keeps its training and the percentage of time remaining. The new owner's Summoner skill, Soulweaver bonuses and bond determine its new maximum lifetime.
- Earn **A Spirit Entrusted**, a one-time Gold medal, for giving a fully bonded summon a new home.
- During a loan, lifetime and revival use the higher of the two players’ bonds. The original summoner’s skill and Soulweaver bonuses still apply, including their last recorded bonuses while offline.

### Focus and Ranger

- Focus shortens individual creature ability cooldowns by up to 15%. Using an ability with a cooldown trains Focus. Shared player cooldowns are unchanged.
- Timed summons gain 0.2% maximum lifetime per effective Focus rank. Both natural and allocated ranks count, including overflow past 100. Summons gain Focus slowly as they use and restore time. Staff, Bind Circle and golem refills respect the same maximum.
- Ranger movement, stamina savings, fall protection and riding practice follow the rider on any mount, including golems and borrowed summons.

### Golems

- Choose between a **Mini Troll** and a **full-size Troll**. The Mini costs one trophy and 150 frame materials, with 20 optional plates. The full-size form costs two trophies and 300 materials, with 40 optional plates. Each has a 50% chance to carry a log.
- Mini Trolls have 450 base HP, four module slots and a base command cost of 3. Existing Trolls become Minis and keep previously purchased fifth slots. Full-size Trolls have 600 base HP, five slots and a base command cost of 4.
- Build a flying **Drake golem** with one Drake trophy and 50 Wood, plus five optional plates. It has three module slots and lower health and frost damage than a living Drake.
- Mounted Drake and Seeker golems fly at 80% of their living counterparts’ speed under matching conditions. Seeker Soldiers remain grounded.

### Travel and survival

- Ground companions can hop onto low floors and steps while following, traveling to staff markers or chasing enemies. They look for shorter crossings at diagonal edges and check for a clear landing. Hosts can toggle this with `EnableFollowerHops`.
- Staff travel now uses the same detours as Follow. Blocked orders clear after 20 seconds without meaningful progress.
- Fading clears Hold. Fading Drakes descend toward land or water, including after a world reload.
- Rest can heal nearby idle beasts you personally claim without adding them to the party.
- Shrunken tamed Lox no longer damage buildings by walking. Bite and stomp attacks are unchanged.
- Falling trees can hurt mounted and unmounted companions even after striking a rider or another surface. New diagnostic logs help trace injuries during portal travel.

### Soul Essence and Anima Dust

- Click either currency on the Party or Player page to review up to 64 recent entries in this world. See your share of known payouts, alongside conversions, medals, refunds, repayments, broken bonds, Spirit Recall and Subsume. Some older records can be recovered.
- Loaned companions split death rewards in proportion to owner and borrower bond. A borrower with all the bond gets the entire reward. With no bond on either side, the owner gets it.
- Local hosts can use `kc_resplit` to preview and correct a shared Soul Essence payout when both players have receipts for the same loss.

## 0.34.34

- **Community claims.** Share an unclaimed or personally owned permanent tame or golem. Anyone can lead it while idle. Only the handler pays command points and can make it personal with a free claim slot. Community companions use no personal claim slots.
- **Death rewards.** Community companions split the full Soul Essence or Anima Dust reward by bond. Without bonds, the handler receives it, or the contributor if idle. Unclaimed companions pay 80% to their handler or split that pool by bond while idle.
- **Summons.** Use secondary attack with a summoning staff to refresh nearby matching summons at the usual cast cost, even below the summon limit. Held summons remember their fire and keep Sustain through reconnects while the fire loads.
- **Followers and loans.** Ground followers track flying riders from below. Held flyers correct drift after reconnecting. Borrowers can use Hold, Sleep, Resize, Shrink and regular Leadership orders on loaned companions.
- **Revival and healing.** Fading Drakes descend to land or water. Fixed revival of expired summons by owners and borrowers during Fading. Rest, rations, Soul Link and golem repairs show actual healing.
- **Component storage.** Click to pick up and place golem parts and kits. Ctrl-click still transfers them immediately.

Update the host and all players together for multiplayer.

## 0.34.23

- **Party and Creature Book.** See each follower's command cost in the party strip and beside its name. Search the roster, manage loans, set stance and follow distance, and adjust audio from Overview. Steps now includes Drake wingbeats. Fixed item withdrawals from Haul, forage packs and golem pockets.
- **Leadership.** Weighted parties have up to 22 command points and a separate default limit of eight followers. Optional per-star pricing adds 0.1 per star. At one full point over budget, red warnings mark the lock. Loans, Hold, Resize, Shrink and Call Follower remain available. Summons and golems need a claim and stay put if the party is full.
- **Riding.** Mounting clears Hold. Share rides without sharing gear or cargo. Mounted attacks can damage buildings and resources. Fixed mounted golem strikes and repairs.
- **Golems.** Save component and kit presets at the workbench and use matching parts from nearby storage. Either Troll Trophy works. Troll golems keep their rolled weapon set and can break trees and rocks.
- **Summons.** Names show time remaining. Sustain covers nearby summons within 20 m, including loaned ones. Held summons by a lit fire keep Sustain across reloads. Handler offline pauses the timer independently. Fixed missing Soul Essence on expiry and added kc_repay for hosts.
- **Combat.** Existing and new creatures use configured star health while retaining their injury percentage. Companions no longer get the enemy difficulty damage bonus. MagicPlugin summons lose the copied skill multiplier. Drakes and MagicPlugin summons can sneak attack for up to 1.5x damage.

## 0.33.9

- Expanded Traits adds Windrider and Skyhunter for rideable Drakes and Seekers. Hollow-Boned improves flight but increases combat damage and knockback taken.
- Mount damage previews include companion bonuses. Strength keeps its ordinary benefits without a second mounted damage bonus. Fortitude and Ingenuity improve protection, and golem modes affect riding speed.
- Open saddlebags beside your inventory in the Creature Book. Rearrange items, transfer stacks or empty bags on the ground. The staff slot hides while using storage.
- Use Hold on claimed companions even when they aren't following. Summons resume after login unless deliberately sustained. Restored natural proportions for older summoned Bjorns.

## 0.33.1

- Leadership 10 unlocks Target for marked followers and enemies. Focus Fire boosts speed and damage and prevents disobedience during the order.
- Direct ridden companions with staff orders and abilities. Beasts can rest while stationary. Stance and temperament affect retaliation and disobedience.
- Endurance adds 50% mount stamina at rank 100 and scales beyond it. Focus and Discipline reduce attack costs.
- Keep Creature Book subpages when switching companions. With Kratyr Taming, check Mount > Flight for costs and range, and the Compendium for flight training, water takeoffs and Mount Lab commands.

## 0.33.0

- Open the searchable **Kratyr Compendium** from the pause menu or the gold book icons. Bookmark guides, compare traits and discover creature families by killing or taming them.
- Existing command staffs become Shepherd's staffs. Craft an Oathmark for a different look, customize colors and Shift-click a staff into the dedicated slot to keep it on death. Press **Z** to draw or stow it.
- The Creature Book shows breeding status, clearer health bars and color-coded mount bonuses and penalties. Fleet-footed helps mounted jogging and sprinting with updated Taming.
- Hosts and authorized players can inspect and edit companions, travel with mounts and restore eligible losses. Restoration reverses the original payouts. Dropped gear stays in the world. See **Host tools** for permissions and commands.
- Solo pause now stops fading, revival and summon dismissal timers. Reduced repeated checks during fading and shrank the golem workbench by 20%.

## 0.32.0

- Press Shift+N to claim an eligible companion without changing its orders. Rebind the shortcut in Settings.
- With Kratyr Taming 0.8.0, compare saddles, carriers, bags and guards in Creature Book > Mount. Ctrl-click to equip or swap, or click an item and then its slot. Colors apply immediately.
- Preview swimming costs, drowning damage, landing risks and cargo limits. Endurance and Riding reduce swim costs, Fortitude reduces drowning damage, and flying golems avoid landing wear.
- Golems now have a dedicated Mount tab and a combined Repair/Modify page. Right-click the Command Staff while riding with no selection to access your mount.
- Hosts can try eight new tame traits and three construct Aspects. Optional species perks give most adult Boars a longer Forage range and Necks extra Happiness and movement speed in water and for five minutes afterward. Existing rolls stay intact.
- Fixed per-companion audio and footstep settings after reloading. Older preferences may need to be set once more. Use matching versions in multiplayer.

## 0.31.5

- With Kratyr Taming 0.7.11, supported summons and golems have a Mount tab with individual riding stats, saddles or back carriers, and saddlebags. A permanent death, dismissal or reclaim drops the equipment.

## 0.31.4

- **Back up your world and characters before updating.** Install the same release on every client and the server. Earlier builds cannot read the new Chronicle and training records.
- Open **Player → Chronicle** for combat, class and companion records. Earn medals for milestones and Mythic challenges. Redeem Medal Points for Soul Essence or Anima Dust while keeping your medals. Multiplayer hosts can opt into trusting portable medal saves.
- Browse personal records in the **Hall of Companions**. Choose earned titles, treasure companions and read their histories. Memorial shows portraits and the cause of death when known.
- Preview training gains, allocate or refund TP and train golems with Anima Dust. Fortitude keeps previous physical resistance progress. Resilience now covers elemental hits. Juveniles develop their traits, personality and attributes at adulthood.
- With **Kratyr Taming**, manage riding gear in the Creature Book and train Riding through travel. Paid jumps train Agility, swimming trains Endurance and standing jumps stay in place.
- Use Prevent Breeding from the start. Mark allies for friendly abilities, resize groups with matching staff and book controls, and oil golems with Shift + Right Click.
- Search the Compendium with highlighted matches. Improved tooltips, menu contrast and follower updates. Golems can swim faster with Tidewalker and benefit from further Endurance and Discipline training.

## 0.25.8

- Work Detail keeps your staff selection when aiming directly. Workers spread across nearby sections of the same deposit and move on as chunks break, using the remaining order time.
- Unclaimed tames actively following you now grant Soul Essence and show Fading and death alerts. Loans still split one payout by Bond.
- A red-orange X follows your Fading companion until revival or death. Permanent deaths, including golems, leave a crimson X. Expiry and clearing now affect only death markers.
- Creature Book audio settings now follow multiplayer companion sounds, including Fuling laughter. Each player controls their own mix for each creature. Update everyone in the session.
- If your live follower cards only appear while positioning the HUD, turn on **Settings > Follower HUD > HUD compatibility mode**. It uses the same drawing method as the placement editor and hides cards while native menus are open. The standard renderer remains the default.

## 0.25.4

- Trust, Bond and Reliability stay visible below HP and training on the Creature Book Overview while scrolling or expanding settings. Their meters turn greener as they fill, and HP changes from red through amber to green.
- Golem Overview shows integrity for the Form, Core, Joints and each installed module.
- Inspect the temperament of nearby tamed creatures, including other players' companions. Wild creatures have no Temperament page.
- Ability wheel names, costs and availability text are easier to read.

## 0.25.0

- Companions now have lasting personalities and remember their experiences. See how care, surroundings and familiar company affect their mood in the Creature Book. Summons show magical needs and golems show wear.
- Use Sleep to settle or wake a companion, including dormant summons and golems on standby. Set automatic sleep per companion. Danger interrupts rest, and companions explain refusals.
- Clear Orders stops assignments. Regroup brings followers back on foot, Console eases distress, and Focus Fire directs them to a marked hostile.
- Toggle Forage to gather wild food between fights. Beast packs hold 3 to 12 food stacks and stay accessible while Forage is off. Each rank adds a slot and a metre of search range.
- Spirit Recall previews the Soul Essence you can recover by permanently dismissing a summon. It unlocks at Leadership 30 by default, with Subsume at 40. Hosts can tune ability milestones, Rest and Subsume.
- Leadership now earns bonus ability points from XP. Ability cards show requirements and upgrade costs, and class tabs stay visible while you scroll.
- Use Q/E to turn Creature Book pages or switch staff filters. Shift+Q/E switches roster tabs. Customize the follower HUD with draggable layouts, saved presets, mood indicators and range warnings.
- Spot assembled golem kits by their gold icons and dropped models. Forms stay pale. Creature Books show trophy portraits, individual footstep volume and a top-aligned inventory for Forage and Haul.
- Improved StarLevelSystem mount sizing and Zephyrfit portal behavior. Reduced repeated work in AI, movement auras and HUD updates, and made experience saves and multiplayer rewards more reliable.
- Update the server and all players together. Existing settings carry forward.

## 0.23.0

- The Creature Book now shows health and training bars, per-hit damage estimates, eight resistances and expandable stat breakdowns. Overview groups commands, relationships, diet, combat and audio under a compact header.
- Resize or shrink an unclaimed tame while it follows you. The usual skill, range and rider requirements still apply.
- Golem Forms gain resistances and weaknesses from their material mix. Rebalanced materials, separated durability from wear and added Chitin frames and plating. Flint, Crystal and Obsidian share a physical resistance profile.
- Stone Golems are 80% of native size and keep their 1,200 base HP.
- Fit one Ashlands gem in a Core Heart, mix Deep North gems into Infusions or select gems to cover part or all of an Augment’s discounted Anima Dust cost.
- Updated tiered Module recipes with specialized ingredients and Timberwood at Tier 5. Existing items retain their original salvage costs.
- The compact workbench lets you clear one ingredient with C or fill remaining space with Max, including supplies from eligible nearby chests.

## 0.22.16

- Trainer reduces a tamed beast's chance to disobey by 10% at rank 1, rising to 20% at rank 100. This also applies when an angry beast might refuse Hold.
- Craft any Golem Form with zero module slots. Add optional slots during crafting or later in Repair / Mod.
- Adjust each companion's volume from 0% to 100% at the bottom of Overview. Your settings are personal and saved per world.
- Followers retry routes when gates open and check more paths through double gates, both while following and during staff move orders.

## 0.22.11

- Discover 30 Golem Forms across eight biomes. Dvergr fabrication rolls one of four permanent variants. Greyling costs five Resin, and Morgen, Krigen and Eyeless One support six purchased module slots.
- Stone Golems have 1,200 base HP and 96 base armor. Normal size respects each Form's scale, Shrink halves it, and True size includes growth from trained stars.
- Choose between two new Form augments. Compact trades max HP for speed and a smaller body. Massive trades speed for more HP and a larger body. Size changes appear in True size only.
- Open **See augments** on the Golem Workbench's Augment page to compare effects, trade-offs, first-slot chances and tier odds with your Runesmith bonus.

## 0.22.7

- **Golem Workbench** — Preview kit swaps and repairs in Repair / Mod, compare yellow stat changes, then Confirm or Cancel. Drag or Ctrl-click from your inventory, component storage or Bench Storage. Use nearby draws repair materials from accessible chests within 10 m. Finished Forms can gain module slots.
- **Golem Modifications** — Compare parts in a compact, color-coded grid with personal component storage alongside. Installing or swapping parts and removing modules takes five seconds. Damage to you or the golem interrupts the change. Assembly highlights usable parts, module recipes are clearer and Details breaks down bonuses by component.
- **Artificer** — Reclaim your golem as a kit every five minutes after emptying Pockets. Training carries over and reclaiming grants no Anima Dust. Repair heals 8% of max HP at rank 1, rising to 30% at rank 23, with a 20 HP minimum. Fixed wear colors and addressed duplicate golem spawns with StarLevelSystem.
- **Command Staff** — Call fading companions without reviving them or resetting their timers. Normal cooldowns and command range apply. Marks persist until the lost-distance boundary. Out-of-range followers show their distance and skip orders.
- **Companions** — Idle beasts can Rest while holding position. Followers can target wild Lox and spot large enemies whose heads are obscured. Fixed the feeding status separator.
- **Broken bonds** — Former companions stop accepting orders and become wild targets across clients. Bond loss returns Soul Essence under the usual training and loan rules. Retaming only allows newly earned XP to pay out again. Temporary anger and disobedience give no reward.

## 0.22.0

- Hold Position keeps followers at their post across reloads, portals and dungeon travel. Angry, Rebellious and Vicious followers can refuse the order. Followers now have at least 150 m or twice command range, whichever is greater, to catch up.
- Turn on Follow player work for a Warden follower with Work Detail or a golem with Logging or Excavation to help harvest what you strike. Improved ore and small rock targeting.
- Nearby players earn half taming XP during taming and on completion. The closest player earns full XP, and active Trainers gain practice. Beasts that return to the wild can attack again. Feed them within 15 minutes for a 50% taming head start, fading to zero by one hour. Bond halves and fades over that hour. Finish retaming before it ends to keep remaining bond and training XP.
- Colored diamonds mark followers on both maps. Match your name outlines or choose a separate map color. Toggle your followers, other players' followers and their colors independently. Fixed marker conflicts with Cartur and Zephyrfit and reduced map refreshes.
- Two new Joint augments help golems keep up. Regroup adds 5-35% return speed beyond command range. Surefooted improves climbing and recovers 10-75% of uphill speed loss.
- Workbench component storage now fits ten larger slots per row and scrolls. Turn off Small in your inventory to double slot size per character. Improved the workbench header and added a gray hammer menu icon.
- Press E to reclaim a thrown Golem Kit before it animates. Failed deployments release the kit immediately. Fixed a companion resize error during portal travel.

## 0.21.17

- The Repair tile shows how much HP this golem can recover over the repair duration and updates the estimate as it heals. When several marked golems are ready, the Command Staff shows their lowest and highest expected recovery.
- Reduced repeated work around golems with aura modules and when loading companion records in large worlds. Multiplayer wallet updates now skip augmentation settings the player already has.
- Greydwarf Shaman golems now heal themselves and allies at 90% HP or lower within 8 meters and line of sight, even outside combat. The cooldown is at least 45 seconds or twice the enemy shaman's interval, whichever is longer.
- Haul is now at the top of a Warden follower's Ability page, so you can open storage without scrolling past the other abilities.

Sorry for so many updates today! I'll try to group changes together and keep it to one or two updates a day at most.

## 0.21.14

- Tinker uses the Golem Workbench assembly slots. Ctrl-click or drag finished parts and modules from your inventory or personal Component storage. Clearing a slot returns the item to its original place.
- The rare Well Knit Core augment lets a fallen golem drop a kit that retains its training. After redeployment, only newly earned training XP yields Anima Dust. Core explosions still scatter the surviving parts.
- Golem Details shows live stats, color-coded bonuses, and broken parts. Broken Forms, Joints, and modules stop granting bonuses until repaired. The golem's death notice and earned Anima Dust appear separately.
- Other players can see your active followers' name outlines. The Follower colors menu now includes "Show other players’ follower colors", enabled by default.

## 0.21.11

- Restored Kratyr companion HP bonuses with StarLevelSystem 1.37.1. Existing companions recalculate their bonuses from saved progression.

## 0.21.10

- Golem component crafting received a broad balance pass across all 73 Core material options for Hearts, Structures, Protection, and Infusions. Bonuses stack per ingredient. Crystal and Obsidian Structures now trade maximum durability for slower wear. Existing four-category Cores keep their condition as their stats update.
- The Golem Workbench opens at 120% size by default and fits the available screen. Adjust it locally with GolemWorkbenchScalePercent. Discovered crafting materials now appear in progression order.
- Core Infusion starts free at rank 1. Each rank unlocks one optional ingredient per Core, up to ten.
- Right-click a material button to remove one selected unit and keep the workbench open. Hover over workbench ingredients to see their role and effects. Component and kit previews color benefits green and penalties red, including elemental bonuses, resistances and changes to wear.

## 0.21.8

- Fabricate Cores with one to five Heart materials, three Structure materials, three Protection materials and up to three Infusions. Each Heart contributes its full bonus. The workbench previews the combined effects, and existing Cores keep their original properties and condition.
- Golem Joints now mix five bindings and four hides, with up to three optional reinforcements. The workbench previews each discovered material’s contribution to movement, combat and maintenance. Existing hide Joints retain their condition and use the updated hide properties.

## 0.21.6

- Unlock Personal golem storage on the Artificer page for three slots per rank, up to 150. Picked-up parts and kits go into component storage. Use the inventory’s Parts button to show or hide the panel, or open storage directly from the ability, wheel or hotbar. Storage defaults to the right of your inventory or below the backpack at the workbench. The standalone ability opens centered with an optional movable backpack. Hover a part for workbench stats. Drag the panel header to move it, arrange items by type, or Ctrl-click to transfer. Click an item and then an empty slot to place it in the backpack or component storage. Item details appear centered below the pointer, flipping above near the bottom edge.

- Golem Assembly accepts parts from your backpack, personal component storage, and Bench Storage. Click to place or Ctrl-click to fit a part. Clear a slot or leave the bench to release it. Bench Storage supports manual placement and Ctrl-click transfers, preferring personal component storage on withdrawal. Both workbench and ability backpacks remember their visibility and show carry weight.

- New Forms start with zero module slots. Buy slots with separate material recipes during fabrication or upgrade a finished Form under Repair. Assembly shows a row per available slot and kits retain every fitted module. The rare Form-only Extra Module augment adds one slot, or two when Gilded. Existing Forms keep their purchased capacity. Use nearby is enabled by default and draws crafting materials from accessible chests within 10 m of the workbench after using your backpack.

## 0.21.0

- Golem Forms now own their module slots. Buy extra slots during fabrication or expand an existing Form at the workbench. Module Crafting unlocks five tiers, material discounts and Gilded variants over 30 ranks. Fitted Storage Modules contribute up to 60 shared Pockets slots.
- Fit combat, elemental, utility and support modules. The new Purification Rune can cleanse an afflicted golem and nearby players, rolling on application and every five seconds while the golem is afflicted. Tiers 1–5 give a 2–25% chance and 3–16 m radius. Efficiency Rune is under Utility.
- Preview each module’s effects and ordinary and Gilded stats by tier. Workbench controls have clearer selections and color-coded categories. Module icons are white with a gold slot border for Gilded items. Open the Bench Storage grid beside Augment or Repair.
- Choose from 24 follower colors in the menu header for name outlines and map markers. Activity labels are larger and closer to names. Long Creature Page names shrink to fit, and the Resting timer has its own space.
- Look straight up with the Command Staff to mark active followers in command range. Leaving range clears the mark. Fixed guest ability settings sync, restored Shaman golem healing, and added inspection and host removal of confirmed empty golem shells.

## 0.20.29

- Augment golem Forms, Joints and Cores with up to five properties from 26 augments across seven tiers. Spend Anima Dust and Integrity to add, replace or refine properties. One Surtling Core restores up to 5 Integrity. Fallen golems award Dust, and the Player tab and Golem Workbench let you convert Dust and Soul Essence.
- Players can share Bench Storage and the Augment page. Select a component from your inventory or storage. The bench checks it again before spending Dust. Runesmith improves roll odds, discounts Dust costs and gives newly crafted parts a chance to start augmented. Each completed paid roll earns an equipped Runesmith 5 XP.
- Golem components take 20% less wear from normal use. The workbench previews material wear as you build. Pure Stone and Iron Forms take 50% less wear, Bronze 30% less, Copper 20% less and Tin 10% less. Flint takes 20% more. Mixed Forms average these effects, including on existing golems.
- Catastrophic Core failure destroys one primary component and drops the surviving parts, Modules and cargo. A surviving Core needs repair. Tinker can spare an unaugmented part at full Integrity.
- All equipped subclasses train fastest through specialty practice, then matching companion use, other companion use and general active play. Active followers count within command range. Two give +5% XP, three +8%, and four or more +10%. Regular commands now default to 40 m plus 0.5 m per Leadership level. Followers can keep following beyond that range.
- Empty subclass slots are free to fill. Preview replacements and confirm them together for one Leadership-adjusted Soul Essence fee. Ability-point purchase buttons use class colors, and golem menus show color-coded augment tiers.
- Fixed resized companions, especially male bears, flickering between sizes with Zephyrfit Taming.

## 0.20.18

- Newly tamed and raised beasts keep their breeder's Beastmaster bonus even when gifted. Each Beastmaster level adds 0.5% HP and 0.2% attack to the domestication calculation. The default domestication HP bonuses are now +300% for Necks, +200% for deer, +100% for boars and foxes, and +30% for Bjorn. Existing hosts can adjust these presets in TamedCreatureStats.yaml.
- Added Soul Anchor, a free Summoner toggle. Anchored summons spend lifetime twice as fast and each halves the Fading rate of fallen companions within 7 m, plus 1.5 m per additional rank. Toggle switches show on, off and mixed-group states.
- Craft Armor, Attack, Speed and Storage Modules at the construct workbench. Modules wear down in combat and can be repaired. Shattered Storage Modules drop their contents. The Module ability shows how ranks affect cargo capacity.
- Construct repairs guard against unexpected health resets and report lost service control before spending materials. Starred MagicPlugin summons recover their configured HP scaling while keeping their current health percentage.
- Hold works consistently from the Command Staff and companion menus, including during portal and dungeon travel. Ground followers can descend short dungeon ledges and drop unreachable enemies behind walls.
- The Follower HUD hides while menus are open, including crafting stations. Overhead status text uses the creature name's font when it appears.

## 0.20.5

- Manual Rations can feed a wounded tamed enemy directly from the player’s inventory, with Haul as a fallback. The preview shows the food source. Auto eat still uses the companion’s own supplies.

## 0.20.4

- The Command Staff can mark up to three enemies alongside companion and resource marks. A red target identifies supported abilities on the ability wheel, hotbar, ability page and companion menus.
- Cripple, Blood Scent and Intimidate choose the closest eligible mark to each companion. Pack Hunt selects a shared enemy that at least two ready beasts can reach. Enrage prioritizes marked enemies in succession during its existing duration.

## 0.20.3

- Rally lasts 60 seconds and recharges in five minutes. Each additional rank adds five seconds of duration and shortens the cooldown by five seconds, down to one minute. Golems receive 1.5× its stagger resistance.
- Cripple reduces movement speed by 40% at rank one and gains 1% per additional rank.
- Construct component durability is color-coded from green at full condition through amber to red when broken, in tooltips and component stat panels.

## 0.20.2

- Construct plating now increases max HP according to the fitted metals. Copper adds 10% and iron adds 18%. Existing plated constructs receive the bonus and keep their current health percentage.
- Construct Details shows the HP added by plating and current Defense from plating and joints. Workbench previews show the full-condition bonuses before crafting.

## 0.20.1

- Bench Storage shows item types and stats when hovering over the player inventory, including items the bench cannot store.
- Wardens abandon stalled maintenance trips, skip recently unreachable constructs, and resume following when their handler leaves. Maintaining appears when the Warden actually services a construct.
- Followers use Valheim's native follow navigation in dungeon interiors, with a path-corner fallback for overlapping floors.
- Player-bound Summoner and Leadership cooldowns persist through death and respawn. Follower HUD and overhead ability statuses respect each creature's eligibility in mixed groups.

## 0.20.0

- **Classes and progression.** Choose subclasses from any class. Leadership unlocks subclass slots at 10, 30 and 60, and a second main class at 100. The subclass swap cooldown falls from 15 minutes to zero at Leadership 500. Active subclasses earn XP during play and extra XP from matching activities. Rank 100 doubles their starting bonuses. Spend 750 Soul Essence for one rank while keeping fractional progress.
- **Summoner.** Conjurer improves casting and summon combat stats, Soulweaver improves healing and sustain, and Channeler strengthens augmentations. Soulbond links summons to tames for spirit damage and protection. Conduit boosts nearby Eitr regeneration. Both support marked group casts. The strongest Conduit gives its full bonus and additional Conduits give half.
- **Beastmaster.** Trainer improves taming, growth, bond and traits. Huntmaster improves combat and Hunting abilities. Ranger improves travel, riding and Explorer abilities. Conditioning uses two accepted foods to boost Training and Attribute XP on a nearby tame, including another player's beast. Cripple slows enemy movement and attacks. Blood Scent improves pursuit and damage against one target.
- **Warden.** Industrialist improves harvesting, work and hauling. Commander improves combat and discipline. Quartermaster improves healing, repair and support. Haul starts at 300 lb and adds 50 lb per rank. Overweight Wardens move at 20% speed and skip automatic pickups that would exceed capacity. Rally gives nearby allied companions stagger resistance, faster mood recovery and fewer command refusals. Constructs gain stagger resistance.
- **Artificer.** Tinkerer crafts more durable, effective components and can spare raw materials, with a separate cap per ingredient. Mechanist improves construct movement, attacks, HP, component wear, repairs, oil duration and operating modes. Runesmith is visible as an upcoming subclass. Oil grants +2% base movement speed.
- **Constructs.** Install and stack two Storage Modules from Modifications for up to 32 cargo spaces. Construct Pockets have no weight limit. Field repairs and Tinker take time, improve with rank and stop on damage without consuming parts. Skeleton constructs start at 160 HP. Bench Storage moved to the top right. Damage warnings track the weakest required part, with a separate alarm below 5% core integrity.
- **Followers.** Guard Followers defends other companions of the same handler. Guard Player and Assist Player replace Guard and Follow Player. Construct friendly fire follows player PvP settings. Activities, including Idle, appear above creature names and below health in the Follower HUD.
- **Player menu.** Four class columns show ability points and subclass ranks. Preview subclass swaps and Soul Essence purchases, then confirm or cancel. Five themed ability pages use equal-sized tiles and show next-rank stat changes in parentheses, even before unlock. Creature settings can be collapsed, and closing cargo or its settings closes the player inventory.

## 0.14.0

- Permanent companion death returns 50% of total Training XP by default, including XP given through Soul Essence. The History tab shows that total. Earlier transfers are reconstructed from saved progress using the host’s training curve.
- One class or Leadership ability point costs 400 Soul Essence by default.
- Soul Link rank 1 heals up to 80 HP over 8 seconds on a summon with 1,000 max HP before Recovery bonuses. Smaller summons recover a larger fraction of their health, while larger summons receive more HP per cast.

## 0.13.38

- One class or Leadership point costs 450 Soul Essence by default. The death reward uses lifetime naturally earned Training XP across all levels.
- Owners see orange X markers for Fading companions and red X markers with a death notification on final loss, including constructs. Markers expire after one minute by default. Change the timer, keep markers indefinitely, or clear them in the expanded map’s Follower color menu.

## 0.13.37

- Companion activity and ability statuses stack above the creature name in the world and follower HUD. Repairing and Maintaining appear in blue while a construct heals or a Warden works on one.
- Soul Link restores 8% of maximum HP at rank 1, delivered in five portions over 8 seconds with a 40-second shared cooldown. Higher ranks improve healing and cooldown with diminishing returns.

## 0.13.36

- Thrown kits deploy a claimed construct that follows its handler if a follower slot is available. A full follower roster leaves the construct roaming and shows a message.
- An idle Warden on Maintain Golem can run to a construct within 24 m and spend resin or coal to restore HP. It can still oil constructs and repair worn parts.
- The construct Ability tab shows Repair’s rank-based auto-heal toggle. With Pockets it uses stored fuel. Enabling it without Pockets lets it use the handler’s resin or coal within 5 m.

## 0.13.35

- Choose **Follower color** in the upper-right corner of the expanded map to highlight your active followers on both maps. The ten-color palette works with Cartur’s Map Pins and Zephyrfit Taming. Loaded followers without a provider pin get a temporary marker.

## 0.13.34

- Click a stack in Haul, Pockets or the adjacent player inventory to carry it on the cursor. Click a destination to move or stack it. Shift-click still takes half, Ctrl-click transfers immediately, and dragging still works.
- Construct kits prefer an empty player hotbar slot on pickup and fall back to ordinary inventory when the hotbar is full.
- Tinker fits its height to the assembly controls and kit preview. Click a finished component or Storage Module in your inventory to select it. Each slot has a Clear button.

## 0.13.33

- Companion combat uses tame, summon and construct identity in both directions. Wild bears, boars and other creatures can fight companions across shared species, groups and custom factions. Ignore Deer is the only species exclusion. Combat orders, sensing and target priorities still apply.
- Constructs use the common companion idle and pursuit behavior. Player summons and constructs follow the same tame movement checks around fire and monster-repelling areas.
- Remote companions refresh their displayed stars from the replicated level, including summons leveled by another mod after spawning.
- Tinker has a taller assembly window. Followers that travel through a portal or dungeon entrance forget their previous staff movement destination.

## 0.13.32

- Shift-click a stack in Haul, construct Pockets, or the adjacent player inventory to pick up half. Drag it or click a destination slot. Odd stacks leave the extra item in the original slot. Dropping split cargo outside the windows unloads only the held amount.
- Update the host and clients together for cargo protocol 70.

## 0.13.31

- The Construct Workbench has two rows of tabs. Use Disassemble to recover a kit's chassis, Animation Core, joints, and any fitted Storage Module in your inventory. Parts retain their materials and condition.
- Fixed inventory drops while dead or downed. Entering the downed state also closes an open inventory and cancels its drag.

## 0.13.30

- All eight construct chassis drop the wild creature's idle and alert calls and player-hunting behavior. Constructs treat players, tames, summons, and other constructs as allies.
- Player hits only hurt another player's construct when both players have PvP enabled. Allied creatures cannot damage constructs. Wild enemies still can.
- Basic joints lose about 80% condition in an hour of active ground running in Normal mode. Hits now wear joints at one eighth of the chassis rate in Normal mode.

## 0.13.29

- Cargo transfers now keep the host's result across creature removal and reconnects. Command and portal searches use the companion index, and the follower HUD sends changed rows and removals. Update host and clients together for protocol 69.
- Reduced repeated work in the roster, command staff, construct material lists, revival recovery, and training settings.
- Optional LogSlowFrames diagnostics report frame-time percentiles, target searches, roster candidates and per-peer settings/HUD bytes.
- Calm companions stand still during nearby inspection, including Haul and Pockets. Nearby part repair can now draw materials from 7 m away (previously 5 m).
- Eligible construct replacements have white inventory outlines. Click or Ctrl-click an eligible component to deposit it in workbench storage, or drag it to a specific slot.

## 0.13.28

- Artificers can switch constructs between Normal, Defense, Speed, Attack and fuel-powered Overdrive. Set the Overdrive item limit per construct.
- Unlock Discharge to expend core durability for a fire blast and lingering burn. Recharge consumes pocket fuel to extend nearby summon lifetimes.
- Repair now has ranks and optional automatic healing from Pockets. Update host and clients together for protocol 68.

## 0.13.27

- Unlock Deploy Golem for 3 Warden points to throw one assembled kit from a following tamed enemy's Haul inventory. The construct uses the handler's claim slot and creation bonus.
- Unlock Maintain Golem for 3 Warden points to toggle automatic maintenance per follower. Outside combat, it services constructs you control within 5 m, using Haul supplies first and construct Pockets second. It repairs installed parts at 90% condition or lower and spends one resin to renew expired oil.
- Update the host and clients together for companion protocol 67.

## 0.13.26

- Aggressive companions select and retain sensed wild targets under their combat orders, including same-faction enemies. Registered summons use the same combat and Zephyrfit handoff checks when their native tame flag differs. Follow Player uses native sight and hearing for marked enemies.

## 0.13.25

- See your Soul Essence balance on the Player tab. Buy an ability point in Leadership or any class for 442 Essence by default, or give a chosen amount as Training XP from a companion's Attributes tab. Large gifts grant TP for every level crossed.
- Following, Traveling and Holding now appear overhead and on the HUD. Leadership gains a single-unlock Shrink command, and normal size also resets level-scaled visuals. Enrage and Guardian recognize constructs.
- Construct deployment uses component condition for starting HP. Kits use chassis trophy icons, Fox Pelt can be used in joints, and Ctrl-click selects components for assembly. The workbench draws above the follower HUD.
- Restore equipped item effects after a player is revived. Update the host and clients together for protocol 66.

## 0.13.24

- Fixed a multiplayer Soul Essence notification failure during permanent death that could take companion menus, AI and Fading offline. Reward recipients are credited individually before notification.
- Updated construct command confirmation and allied target handling. Added revival and portal diagnostics and refreshed owned positions at travel and revival boundaries.
- Added breeding diagnostics for incomplete egg and breeder instances, and separated workbench storage access from Storage Module crafting.

## 0.13.23

- **Repair from nearby.** Each worn construct part can be repaired with materials from your pack or from ground drops and accessible closed chests within 5 m of the construct. Nearby repair checks the full bill before spending materials.
- **Storage Modules.** Unlock and upgrade the Artificer ability to craft optional modules with 10 wood per tier. Add one when assembling a kit or using Tinker. Constructs with a module gain Pockets with the same inventory transfers, pickup settings, permissions, and unloading as Haul.
- Workbench Storage accepts construct kits and modules alongside chassis, joints, and cores. Ordinary inventory items can be rearranged in your pack.

## 0.13.22

- Tinker uses Valheim's equipment-action slowdown during field assembly. Walking and closing the panel let it continue. A damaging attack interrupts it.
- A held summon can stay Sustained by a lit fire even when the host is elsewhere. The summon owner reports the fire and the host tracks its remaining fuel from world data.
- Companions ignore birds and have an individual **Ignore Deer** checkbox. Closest and Prioritize strong favor threats over small prey and keep an existing target through minor changes. Prioritize weak can still choose small prey.
- Widen the Construct Workbench and show up to 12 Storage slots per row. Drag items to rearrange them or move components and kits between inventories. Ctrl-click deposits a carried part or kit, and Sort orders kits, chassis, joints, and cores.

## 0.13.21

- **Eight construct chassis.** Discover each creature trophy to unlock its chassis. Craft Neck, Greydwarf, Greydwarf Brute, Skeleton, Greydwarf Shaman, Draugr, Draugr Elite, and Stone Golem chassis with distinct base stats, material counts, and optional plating. New chassis consume one matching trophy. Existing Greydwarf parts and kits keep their original recipes.
- **Workbench Storage.** Store up to 256 components per Construct Workbench. Deposit all carried components, click a slot to withdraw its part, and hover to check stats and condition.
- Dropped chassis, Animation Cores, and joints have pale models for visibility. Chassis and joints use matching pale inventory icons.

## 0.13.20

- **Artificer (WIP).** Build and command Greydwarf constructs with the new fourth specialization. Construct kits are thrown and deploy on landing, using a regular claim slot. Constructs support shared orders, training, loans, and transfers. The creator's Artificer skill sets a permanent health and damage bonus.
- **Construct Workbench.** Mix materials for chassis, plating, and joints, then build an Animation Core with a power source and three metal protectors. Craft individual components or assemble directly from material plans. The new core icon distinguishes the component in inventory.
- **Maintenance and part failure.** Repair parts, compare and replace them from the Creature Page, and use resin or coal to restore HP. Broken joints cripple movement. A broken chassis slows the construct and exposes it and its core to extra damage. Core collapse destroys the parts; other deaths drop the installed parts with their remaining durability.
- **Soul Essence.** Recover part of a companion's earned Training XP on permanent death and spend it to train another companion. An active borrower's Bond determines their share of the same payout.
- **Creature Page.** Press **C** for Ability or **Shift+C** for Overview and claiming. Rename in place, with Enter to save and Escape to cancel. **Show modifiers** controls which name prefixes are displayed.
- **Companion balance and fixes.** Permanent tames recover HP slowly outside combat, and a lit fire helps. Automatic Rations starts below 50% HP and scales with rank. Updated species-specific domestication bonuses, aggressive targeting, stationary summon Sustain, and multiplayer ability settings. Downed players can no longer move by jumping or dodging.
- The Discord invite is now near the top of the Overview and linked from the package header.
- Class buttons show skill levels. Crafting uses consistent material controls with accelerating hold-to-repeat. Salvaged parts can be used in a new kit with their current durability.
- Hold blocks automatic follow restoration on summons. Companions share one hostility policy and display Attacking or Pursuing in their nameplates.
- Construct colors reflect their material mix. Constructs stay at zero stars and skip StarLevelSystem modifiers and Elite Creatures Reborn effects. Their own trainable traits appear under Aspects.
- **Tinker.** Artificers can unlock a field assembly menu. Assemble three finished parts into a kit over ten uninterrupted seconds with no cooldown. Artificers earn extra ability points through practice alongside the other classes.
- Material controls are consistent across part recipes and each material group has a Clear button. Assembly previews component stats. Wood chassis have lower mass and swim more easily.
- Constructs support all Leadership abilities and can gain size through purchased TP stars. The Leadership section collapses and the Follower HUD toggle has more room.

## 0.13.19

- Throw construct kits to deploy on clear ground with a construction effect. Deployment uses the shared claim limit, and blocked landings leave a recoverable kit.
- Inspect construct wear with E, oil a handled construct with Shift+E, and claim an unclaimed construct with C. Oiling consumes one resin, adds a small amount of Bond, and buffs movement speed by 1% for five minutes.
- Rename companions and constructs without leaving the Creature Page. Toggle Show modifiers to control whether creature modifiers or construct materials appear in names.
- The Animation Core has a custom inventory icon.

## 0.13.18

- Fix Artificer registration in profiles where an optional fitting material is absent. Construct Workbenches, kits, parts, and deployed constructs register independently of the optional material list. Hare drops are already covered by Scale Hide.

## 0.13.17

- Recover Soul Essence when a trained companion dies permanently. By default the payout is half its earned Training XP. Spend Essence on the Attributes tab of another claimed companion. A borrower's Bond determines their share of the same payout.
- Constructs use the color of their fitted chassis materials and bypass supported StarLevelSystem and Balrond fur recoloring hooks. The Construct Workbench uses a grayscale 3D model.

## 0.13.16

- The companion shortcut claims an eligible unclaimed tame, opens a follower's Ability page, or opens the roster. Hover shows the action when aiming at a creature.
- Automatic Rations starts below 50% HP at rank one by default and adds 5 percentage points per rank up to a 90% threshold.
- Constructs show their worst component's damage and the same inspect, ability, and follow shortcuts as other companions. The follower HUD shows Injured, Hurt, Critical, and BROKEN badges. Failed joints reduce movement speed to 10%.
- The right-side Construct Workbench has Craft, Assemble, Repair, and Augment tabs. Choose from discovered materials, add optional metal plating, and fit joints with five resin and four hides. Drag inventory components into Assemble or Repair. Broken parts can be removed, replaced, restored, or scrapped for material returns based on condition.

## 0.13.15

- Construct HP Repair and resin or coal feeding request service control automatically in multiplayer. Fuel is spent after control arrives and the construct is still eligible. The Command Staff shows one Repair action and can request repairs for several marked constructs.
- Following constructs can use Call Follower with the regular landing checks and cooldown. Constructs also respond to roster-wide combat orders, Auto Fill, and Unfollow All.

## 0.13.14

- Constructs use the host's regular command radius and Leadership scaling for the Nearby list, Command Staff, follower HUD, training, and combat. Artificer and Discipline still extend their range.

## 0.13.13

- Choose materials or an inventory part for each slot at the Construct Workbench. Craft finished parts separately or assemble the kit directly from any mix of plans and inventory parts. Existing blanks can be fitted from the inventory and finished.
- The Construct Workbench uses grayscale panels and controls.
- Constructs use the shared silver-blue Creature Page with the six standard tabs plus Repair and Modifications. The Command Staff can mark constructs, set their combat mode and follow distance, issue ground orders, and invoke Repair.
- Aggressive followers check for eligible threats within command range when picking and keeping a target.
- Held summons in the warmth of a lit fire keep Sustaining when their caster stops Resting or leaves. Overlapping heat sources and brief gaps in multiplayer updates no longer cancel that handoff.

## 0.13.12

- Show when companion abilities are waiting for host settings or blocked by a Companions version mismatch. Clients enable abilities after the host settings finish loading.
- Show both Artificer class bonuses on the Player tab. Choosing Artificer boosts Artificer skill XP and training level XP for constructs following you by 10% each.

## 0.13.11

- **Construct progression.** Constructs use the seven companion attributes, natural XP, and training points. Endurance protects joints, Discipline extends command range, and Recovery boosts fuel healing. Passive regeneration is off by default and has its own host setting.
- **Artificer creation.** Deploying a construct claims it for the creator and saves the creator's current Artificer level. Creation bonuses reach +30% HP and +10% damage at 100, then +100% HP and +30% damage at 500.
- **Artificer handling.** The handler's skill improves Bond gain, training XP, command and portal reach, and repair healing. Constructs can be loaned or transferred through the host's roster commands. Creation bonuses, parts, and training persist through transfers.

## 0.13.10

- **Player revival.** Downed players cannot run, roll, or jump. Status effects clear on entering Downed and can apply again after revival.
- **Artificer.** Build a Greydwarf chassis from 20 structural materials. Its blend sets the name, health, damage, mass, and movement. Animation Cores cost 1 Surtling Core, 1 Ancient Seed, 5 Resin, and 3 Tin. Fit resin or leather joints for movement and attack speed.
- **Construct maintenance.** Chassis, core, and joints track wear from impacts, harmful effects, and running. Repair worn parts with their original materials, replace parts on the Modifications tab, or feed resin or coal to restore HP over time. Constructs appear in silver-blue on the roster and Follower HUD.

## 0.13.9

- **Tame recovery.** Permanent tames slowly regenerate outside combat, including when hungry. Lit fires increase the rate, and feeding keeps the creature's faster native recovery rate. Recovery and handler bonuses still apply.
- **Artificer.** Fabricate a chassis, Animation Core, and joints at the custom Construct Workbench. Fit each with Wood, Core Wood, Stone, Obsidian, Copper, Bronze, Iron, or Silver to tune health, damage, or movement respectively. Preview the finished construct's name, composition, and stats before assembly.

## 0.13.8

- Add **Artificer** as a fourth specialization in the Player page. This work-in-progress release brings the Construct Workbench, Wood Greydwarf and Repair into Companions for solo testing. The integrated build retains the standalone prototype's saved Artificer skill, construct identity and prefab IDs.
- Widen the roster and Player page for four ability columns. Increase text size and give the Creature Page and Command Staff more room.

## 0.13.7

- Generate species-specific domestication HP and damage bonuses for 74 Valheim prefabs and eight verified Monstrum and SeaAnimals prefabs. The host's existing YAML remains in use when present.

## 0.13.6

- **Sustain.** Summons whose lifetime pauses while their owner is offline now show **Sustaining**. Held or stationed followers stay behind when you use a portal or enter or leave a dungeon.
- **Player and companion revival.** Hold Interact for three seconds by default to revive a downed player with a health mead. Releasing Interact, moving out of reach, taking damage, teleporting, or opening a menu interrupts the attempt. A centered Downed notice and a timed Resurrection Sickness icon show when you can be revived. Companion revival uses the creature's body for range checks and accounts for multiplayer position delays.
- **Haul.** Ctrl-click to transfer between inventories, filling matching stacks first. Drag onto a matching stack to merge it. Owners and borrowers can manage cargo within reach. Other players can inspect it, and the current keeper can grant nearby players access with **Let others manage**. The player inventory panel opens separately for each player.
- **Revival Duty.** Choose independently whether the companion can revive its handler, other players, the handler's companions, and other companions.
- **Follower combat and tracking.** Follow player pursues targets it can see or hear. Aggressive followers stop pursuing outside command range. The HUD shows retreat, fire avoidance, lava escape, and Independent disobedience. The Claimed tab keeps distant creatures visible, and multiplayer boss encounters and combat training count when another client owns the enemy.
- **Performance.** Reduce duplicate idle movement for held summons, skip rest-fire checks for offline summons, and trim automatic Haul and HUD work. Optional slow-frame logs now cover these checks.

## 0.13.3

- **Resurrection.** A lethal hit can leave a player Downed. Self-revive or help another player with a health mead, preferring Minor, then Medium, then Major. Hosts can configure the window, cost, range, revived health, and cooldown. Player resurrection and companion Fading have separate switches. Kratyr defers to Balrond SecondChance and recognized resurrection providers.
- **Revival Duty.** Unlock the Warden ability to send a following tamed enemy to revive Downed players or Fading companions with a health mead from Haul. Enable automatic revival and choose eligible targets on the creature's Ability tab. Cooldown starts at five minutes per follower and drops by five seconds per rank to a minimum of 15 seconds.
- **Hold and Sustain.** Summons on Hold near a lit fire can stay Sustained after you leave. Taking damage, ending Hold, or losing the fire ends this protection. Enable **Resume upon taking damage** to have a held companion return to following after it loses HP.
- **Ability controls.** Drag abilities between slots and the class-colored library. The optional hotbar follows the wheel by default or can use a separate layout. **Show all** includes locked abilities for planning. Call Follower starts unlocked under Leadership and can be upgraded from a five-minute cooldown to 30 seconds.
- **Haul and Rations.** Rearrange cargo or drag stacks between Haul and the player inventory popout. Auto-pickup respects pickup settings and skips food offered by Cartur's Feeding Trough. Rations can automatically use food at the host's configured HP threshold, 50% by default.
- **Command Staff.** Item marks sit closer to drops. Hold right mouse and press Jump to dodge with the staff equipped.

## 0.12.7

- **Multiplayer Sustain.** Cast while stationary and Resting to pause nearby summon timers. Moving, taking damage, or losing Resting ends the cast. Damage to an individual summon resumes its timer. Sustained summons display cyan names and status.
- **Combat.** Companions can attack eligible wild creatures from their own faction. Follow player tracks multiple enemies their owner has attacked. Companion backstabs default to a configurable 2× cap, and unusually large summon hits are logged.
- **Travel.** Portal and dungeon transfers wait for pending commands, send the latest landing position, and report arrivals after followers appear on the destination client.
- **Training.** Raw damage and healing contribute alongside percentage-based gains. Hostile status effects grant Resilience XP, and Rations that heal combat injuries grant Recovery XP.

## 0.12.0

- Unlock **Treasure Hunter** to search for buried treasure with a beast. It gives Wishbone pings and shows **Searching** on the Follower HUD.
- Unlock **Iron Climb** for better uphill travel on foot and while mounted. **Mountain Climber** adds a three-rank climbing trait.
- Use **Haul** to collect for five seconds or let claimed tamed enemies pick up items continuously. Choose All, Carrying, or Marked, exclude item categories, and mark multiple drops with the Command Staff.
- Fix tamed bears and other companions ignoring eligible wild creatures of the same type when Zephyrfit Taming or a faction mod changes hostility.

## 0.11.20

- **Player classes.** Switch between Summoner, Beastmaster, and Warden. Gain 10% more XP in your class skill and 10% more training XP for matching followers. Spend skill points on abilities and assign them to the wheel or hotbar.
- **Command Staff.** Craft it at a Workbench to mark companions, enemies, resources, drops, and chests. Right-click to issue group orders or use abilities. Middle-click the ground to send marked companions to a location.
- **Summoner.** Heal or shield summons with Soul Link and Soul Ward, extend their timers with Bind Circle, pause them with Sustain, or sacrifice a summon with Subsume to recover your own HP.
- **Beastmaster and Warden.** Rest, Trailblaze, and Pack Hunt give beasts new orders. Work Detail, Haul, Stockpile, and Intimidate let tamed enemies harvest, gather, deliver, or stagger foes. Rations heals a companion using food from Haul.
- **Leadership and training.** Unlock Hold, Guardian, Enrage, and Resize. Spend creature Training Points on attributes, stars, traits, or Reliability.
- **Followers and saves.** Followers try detours and can use Follow player combat. The Creature Page and HUD show health, timers, and ability effects. Summon timers and final deaths survive reloads, invalid moods are repaired, and StarLevelSystem 1.36.1 HP bonuses are restored.

## 0.8.9

- Add combat-mode letters to the Follower HUD and an option to hide them. The Creature Page shows traits, StarLevelSystem modifiers, Elite Creatures Reborn mutations, and summon timers.
- Add **Call Follower** to retrieve an active follower in command range. Show Fading names in red, freeze their animations, and improve their grip while keeping gravity and collisions. Fading and revival cooldowns survive a reload even when creatures receive new network IDs.
- Show revival interruptions and trust-based pet reactions in multiplayer. Let dev-command tames train when direct-tame training is enabled.
- Add three ranks of Amphibious, trait rerolls, and training-point star upgrades. Update health compatibility for Zephyrfit 0.1.71 and StarLevelSystem 1.36.0, and reduce roster and combat search work.

## 0.8.3

- Keep revival locked onto the companion while you look around. Opening a gameplay menu cancels the hold. Food-related max HP drops no longer interrupt revival.

## 0.8.2

- Let claimed or unclaimed beasts and tamed enemies enter Fading on their first lethal hit. Revival preserves the original creature and its ownership.
- Keep StarLevelSystem modifiers on nicknamed companions. Aggressive tamed Necks can target wild Necks.

## 0.8.1

- Add the Follower HUD and improve same-faction combat. Passive, Defensive, and Guard use distinct rules, and Aggressive gains weak and strong target priorities.
- Add Summoner, Beastmaster, and Warden skills, with XP from qualifying combat, travel, care, and breeding. Handling bonuses cover Bond, training, command and travel range, and obedience. Tamed enemies cannot breed by default.
- Domestic offspring can inherit stars from both parents, including supported Neck eggs. Rename owned companions from the Creature Page and see nicknames in the crosshair hover.
- Add persistent summon timers and Fading for eligible creatures. Hold Interact to revive, with configurable costs and a cooldown. Add Soul Link healing, individual dismissal, and optional Fading map pins. Staff slots still count living summons, including those away from the caster.

## 0.7.4

- Add Lost followers, worldwide summon listings, and color-coded roster entries. Lost followers can rejoin in range or be removed from the follower list to free a slot.
- Rename Effectiveness to Reliability, tune starting Trust, and outline the selected companion.
- Fix Epic Loot and Zephyrfit max HP stacking. Apply movement and attack-speed bonuses and show separate HP, trait, and attribute contributions in Combat.

## 0.7.1

- Bring nearby followers through portals and dungeons. Travel starts at 15 m and grows by 0.25 m per Leadership level by default. Travel and command range are separately configurable and scale past level 100.
- Add mounted jumping, swimming, and auto-sprint. Species, Agility, Endurance, Bond, and mobility traits affect riding.
- Recover domestic origin for older offspring and roll uninitialized traits at adulthood. Eligible offspring can inherit a parental trait. Newly tamed Trolls and Vile start with low Trust and Reliability.
- Remember the active Creature Page tab when switching companions or reopening the menu.

## 0.5.6

- Color summon rows Spanish violet and keep the roster divider the same width when selecting a creature.

## 0.5.5

- Show natural, allocated, and total attribute levels separately from the XP needed for the next level.

## 0.5.4

- Add the tabbed Creature Page and individual creature training. Earn Training Points through combat, following, and recovery. Preview attribute bonuses and confirm or cancel allocations.
- Add Follow, Hold, Attack, Retreat, and Rally to the tactical Command menu. Keep E for petting and use N for Follow or Stay.
- Support the Valheim 1.0.32 baseline, repair starred tame HP with Zephyrfit, and show health sources in Combat. Add devcommands for test tames and training.
- Improve recall bank ownership compatibility with Expand World Prefabs and preserve domestic birth, growth, and egg information through supported mod integrations.

## 0.4.2

- Add natural tame and offspring progression, creature-wide Trust, and personal Bond, with configurable stat bonuses and an inspection breakdown.
- Support ownership transfers to active borrowers. Keep summon attribution with the original caster.
- Improve Zephyrfit health calculation and resolve an inspect-key conflict with Adventure Backpacks. Inspect and follow shortcuts work while moving.

## 0.2.20

- Suppress primary attacks while the companions menu captures the mouse. Walking, sprinting, and menu clicks still work.

## 0.2.19

- Add Auto Fill, Stay all, and group combat orders. The roster captures the mouse while allowing movement, and tab widths stay fixed when selection changes.
