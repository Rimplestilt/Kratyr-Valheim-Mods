# Changelog

## 0.9.19

- Hold Sprint (Shift by default) while steering a swimming mount to move 30% faster. Fast swimming now uses 50% more stamina per second. The Swim range tooltip shows the estimated safe distance at both speeds.

## 0.9.18

- Mounts recover stamina at 80% of their usual rate while you steer them at a walk. Standing still or letting the creature drive in Auto keeps the full recovery rate.

## 0.9.17

- Riders on smaller back carriers now sit farther forward to keep their hips inside the backrest. Full-size mounts and horizontal saddles keep their existing fit.

## 0.9.16

- With Companions 0.33.11, golems using their creature's saddle or back carrier placement now account for their smaller bodies. Custom golem profiles retain their own offsets.

## 0.9.15

- With Kratyr Companions 0.33.10, owners can share a mount for riding without sharing its equipment or bags. Use the Mount page beside the unoccupied creature.

## 0.9.14

- Wayfarer and Mistbound saddles and back carriers now have distinct models with painted colors. Existing items update automatically. Inventory icons and saved color choices are unchanged.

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
