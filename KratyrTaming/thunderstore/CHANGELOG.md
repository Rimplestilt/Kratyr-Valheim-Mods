# Changelog

## 0.10.0

- Wraiths and Wraith golems can attack on the ground. Flying uses half as much stamina and hovering uses a quarter as much.
- Slime mounts, including Blob golems, hop on their own in Auto. In Manual or while steering, press Space to jump. Rider control lasts through landing, including on shared mounts.

## 0.9.37

- Adult Monstrum Prowlers and Grizzly Bears can wear Kratyr saddles and use wolf and Bjorn riding stats respectively. Remove any existing native saddle first.
- Keep riding when using Companions size abilities. The saddle, rider and camera adjust with the mount and very small mounts travel at reduced speed.

## 0.9.36

- Press X to cycle attacks in Manual with a Command Staff equipped. Hold Q to attack. The previous Alt + Q default moves to X once, and custom shortcuts are preserved.
- The mount HUD now follows Kratyr Companions' HUD compatibility mode. If your riding controls or mount bars are invisible, enable it under Settings > Follower HUD. The panel hides while menus are open.

## 0.9.35

- Mounted portals check a wider area for safe landings and rider headroom, then retry remounting as the exit loads. You no longer need a clear dismount spot at the entrance. Refused trips keep you mounted and explain why.
- Saddlebags follow the world's metal travel rules and The Greatest Portal's allowance.
- With Kratyr Companions 0.34.61, choose how each Manual mount responds to attacks. Defensive Assist lets an idle mount defend in place without switching to Auto.
- Wraith golems hover and fly with stamina costs between a Drake and a Seeker. Gjall golems sustain slow flight with five cargo rows and triple saddlebag weight ratings. Seal golems recover stamina while swimming normally and spend it only to boost.

## 0.9.31

- Rejoining after saving in the saddle tries to put you back on the same mount. It must be within three metres of its saved position, available and still yours to ride. Dismount before logging out to cancel the return ride.
- With Kratyr Companions, Ranger now increases mounted swimming and flight speed. Landing protection scales up to 10% at Ranger rank 100.

## 0.9.29

- Mounted sprint checks use the mount’s stamina even when other mods change the run input labels.

## 0.9.28

- **Saddles and carriers.** Wayfarer and Mistbound gear has distinct models and keeps its colors. Seats fit small golems better. MagicPlugin Drake summons use the regular Drake saddle, flight controls and airborne attacks.
- **Multiplayer.** Other riders and their nameplates stay aligned with the saddle. Drake takeoffs and landings sync with nearby players. With Companions, share rides without giving access to equipment or bags. You can board a pursuing mount between swings.
- **Stamina.** Walking under rider control restores stamina at 80% speed. Rest and Auto restore it at full speed. Hold Sprint to swim 30% faster at 50% extra stamina cost. Sprint uses the mount's stamina. Overweight riders move at half speed and spend double stamina on sprints and boosts.
- **Flight.** Double-tap Space to glide on a Drake at cruise stamina cost. Hold Ctrl to free fall. With stamina left, tap Space to glide again or double-tap to fly above reserve. Drakes glide automatically at 5%. Flying mounts cannot regain stamina while falling. Running out of stamina forces a fall that can cause impact damage.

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
