# Changelog

## 0.9.28

- Overweight riders move at half speed on land, in water and in flight. Sprinting, fast swimming and boosting cost twice their normal mount stamina. Mounted sprint uses mount stamina even when the rider is exhausted.

## 0.9.27

- Double-tap Space in flight to glide at cruise stamina cost. Drakes also glide at 5% stamina. Ctrl during a glide starts free fall. Tap Space to glide again or double-tap to fly above reserve.
- At zero stamina you cannot catch a fall. Only uncontrolled drops can cause flying mount impact damage.

## 0.9.26

- Other riders' names and health bars now follow their seated position, including on flying Drakes.

## 0.9.25

- Double-tap Space on a flying Drake for a steerable landing. Double-tap again to resume flight before the low-stamina reserve takes over.
- Drakes and Seekers cannot recover stamina while falling. At zero stamina they lose lift and can take fall damage, including mounted Drake summons.

## 0.9.24

- Mount an alert companion while it pursues an enemy. Wait for an attack in progress to finish before boarding.

## 0.9.23

- Other riders now stay aligned with their saddles through larger network position changes. Mounted Drakes, including summons, share their landing and takeoff animations with nearby players.

## 0.9.22

- Summoned Drakes now have consistent proportions and use the regular Drake saddle fit at their actual size, preventing false saddle distortion warnings.

## 0.9.21

- MagicPlugin Drake summons now use the regular Drake's saddle, flight controls and airborne attacks.

## 0.9.20

- Wayfarer and Mistbound saddles and back carriers have distinct models and keep existing colors.
- Inherited gear fits scale with golems. Riders sit farther forward on small carriers.
- With Companions 0.34.4, owners can share rides without sharing equipment or cargo. A shared mount uses the owner's existing command points in weighted parties.
- Stamina recovers at 80% while walking under rider control and 100% at rest or under creature control. Hold Sprint while swimming for 30% more speed at 50% higher stamina cost per second. Inspect Swim range for both estimates.

## 0.9.13

- With Companions weighted slots enabled, mounts must follow you before riding. A mount already following you uses its existing points. Saddle and bag access stay separate.

## 0.9.12

- Mounted attacks now cost stamina per move. The HUD shows estimated damage, cost, available power and rider protection. A partial payment weakens the attack. Hosts can inspect prices with kt_attack_dump.
- Saddlebags travel with the mount. Open them within 10 m, recover older contents or empty them on the ground. Removing loaded bags requires confirmation.
- Sprint in water for 30% more speed at twice the drain. Auto favors dry paths and seeks shore. Exhausted mounts can recover in shallows and dismount more easily.
- Mounts remember ground and air attacks separately. Portal and dungeon travel tries to bring your mount and reseat you.
- Golem modes affect mounted speed. Fortitude and Ingenuity improve protection. Updated flight traits work with Companions.
- Improved multiplayer rider alignment, HUD placement, Bjorn lunges and saddle fits for summoned bears and Greydwarf Brutes.

## 0.9.1

- Fly Drakes and Seekers with double-tap Space. Hold Space to climb, Ctrl to descend and Shift to boost. Aim Drake shots with the crosshair. Seekers glide after a powered burst or land with Flying Slam.
- Active flight trains rider and mount. At 5% stamina, steer down to land. Hard falls can hurt. Board in water and launch for one jump cost. Drakes can rest on the surface.
- In Manual with a Command Staff, hold Q to attack while moving and Alt + Q to cycle attacks. Attacks cost base stamina and weaken when short on energy. Auto now wanders near your last stop.
- Retuned enemy jumps and raised Neck jumps to 0.42 m. Compatible variants inherit family stats.
- Local hosts can toggle Mount Lab with `ktf enable` and `ktf disable` without restarting.

## 0.9.0

- Each star adds 5% of base taming time. New breeding uses supported beast lifecycles, with green Neck eggs enabled by default. Existing deliveries can finish.
- Rebalanced speed, stamina and training across 39 mount profiles. New mounts can roll exceptional strengths and weaknesses. Existing rolls stay intact. Strength and creature Riding each add up to two degrees of climbing ability.
- Large mounts have a smoother stride. **Ctrl + E** now dismounts onto the saddle when there is room. Step or jump off to leave it.
- Added Mount Lab shortcut hints, host biology reports and support for Companions' creature guides and authorized mounted travel.

## 0.8.0

- Ride more creatures, including Abominations and compatible Skeletons. Added 35 custom fits, shared placements for variants, and better rider alignment as mounts grow. Remove a vanilla Lox saddle before fitting Kratyr gear.
- Craft Makeshift, Wayfarer and Mistbound saddles or back carriers in 20 colors. Choose bags with 8, 12 or 20 slots or one of six rider guards. Guards reduce remaining damage without a 60% combined cap. Existing bags retain their size and contents.
- Rebalanced 39 mount families. New hosts start on riding balance v3. Existing hosts can set `balanceVersion: 3` under `riding` in Mounts.yaml. Cargo weight affects movement and jumps. Adult tames can take fall damage, with exemptions for flyers and soft blobs.
- Travel through portals with eligible mounts and cast magic while riding. Alt+E opens bags. Ctrl+E opens bags on foot or dismounts while riding. Remove gear from the Mount page or use `kt_unfit`.
- Improved multiplayer stability, remote rider placement and access to bags on older seats. Updated gear and trough models.
- Enable the optional Mount Lab to preview, save and export custom fits. Update the host and all players together.

## 0.7.11

- Ride eligible summons and golems with Companions 0.31.5. They share the original species profile, roll their own stats and accept normal gear. Dismissal, expiry and golem reclaim drop equipped gear.
- Upright mounts use a new leather Back Carrier model and inventory icon.
- Recheck brief seat obstructions before ending a ride. Sync rider changes promptly in multiplayer.
- Move and jump with the inventory or Companions menu open, just like walking.
- Fit compatible gear at any size. Very small mounts slow down under a rider, and those below their minimum height cannot carry one.
- Large mounts have no upper riding height limit. Dismount above the seat when clear, with a ground exit as fallback. All ground mounts can hop, including a tiny step for trolls.

- Mounts now protect their riders. Each animal has a stable Protection roll within its species range. Inspect it in the Creature Book under Mount > Stamina & load.
- Permanent mount deaths drop fitted saddles or carriers and saddlebags separately, even if riding controls have not loaded. Fading keeps gear equipped.
- Press E while riding to use nearby doors, chests and other objects. With no usable target, E still marks your mount with the Command Staff.
- Auto-pickup now follows the mount. Primary attacks support more melee weapons and crossbows, and blocking turns the rider toward the camera.

- Removing or swapping empty saddlebags no longer leaves a floating model or invisible obstruction. Existing empty storage disappears on reload. Stranded cargo remains available for recovery.

## 0.7.7

- First release. Tame eligible wild beasts and enemies with species-specific diets. Hosts can customize foods, taming times and supported modded creatures.
- Breed compatible animals, hatch eggs and raise offspring. Build a compact eight-slot feeding trough for 12 Wood. No workbench required.
- Fit saddles, carriers and saddlebags. Switch between Manual and Auto riding, swim with your mount and manage stamina as you jump and sprint.
- Pair with Kratyr Companions to train Riding, compare innate strengths and manage gear in the Creature Book.
- Using Zephyrfit Taming or LetMeTameYou? Read the migration section before changing an existing world. Kratyr starts in catalog mode while either provider is loaded.
