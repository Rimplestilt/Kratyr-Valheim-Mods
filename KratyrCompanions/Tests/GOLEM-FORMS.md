# Golem Form expansion · 0.22.8

## Vanilla mappings

The workbench groups discovered recipes by biome. IDs 1–8 retain their previous prefab names, loadouts and root scales. Stone Golem stays at its previous native root scale of 100% instead of the proposed 80%. Its new 1,200 base HP gives 96 armor before modifiers. All other Forms retain the configured armor rule.

| ID | Form | Source | Catalyst | Attack items | Scale |
|---|---|---|---|---|---|
| 9 | Greyling | Greyling | 5 × Resin | Greyling_attack | 100% |
| 10 | Boar | Boar | TrophyBoar | boar_base_attack | 100% |
| 11 | Troll | Troll | TrophyForestTroll | troll_punch, troll_groundslam, troll_throw | 50% |
| 12 | Surtling | Surtling | TrophySurtling | imp_fireball_attack | 100% |
| 13 | Abomination | Abomination | TrophyAbomination | Abomination_attack1, Abomination_attack2, Abomination_attack3 | 50% |
| 14 | Wolf | Wolf | TrophyWolf | Wolf_Attack1, Wolf_Attack2, Wolf_Attack3 | 100% |
| 15 | Fenring | Fenring | TrophyFenring | Fenring_attack_claw, Fenring_attack_jump | 100% |
| 16 | Fuling | Goblin | TrophyGoblin | GoblinSword | 100% |
| 17 | Fuling Shaman | GoblinShaman | TrophyGoblinShaman | GoblinShaman_attack_fireball, GoblinShaman_attack_poke | 100% |
| 18 | Fuling Berserker | GoblinBrute | TrophyGoblinBrute | GoblinBrute_Attack, GoblinBrute_RageAttack | 100% |
| 19 | Lox | Lox | TrophyLox | lox_bite, lox_stomp | 80% |
| 20 | Dvergr Rogue | Dverger | TrophyDvergr | DvergerArbalest_shoot, Dverger_melee | 100% |
| 21 | Dvergr Fire Mage | DvergerMageFire | TrophyDvergr | DvergerStaffFire_fireball, Dverger_melee | 100% |
| 22 | Dvergr Frost Mage | DvergerMageIce | TrophyDvergr | DvergerStaffIce_icebolt, Dverger_melee | 100% |
| 23 | Dvergr Support Mage | DvergerMageSupport | TrophyDvergr | DvergerStaffIce_icebolt | 100% |
| 24 | Seeker | Seeker | TrophySeeker | seeker_pincers, seeker_claw_left, seeker_claw_right, seeker_groundslam | 100% |
| 25 | Seeker Soldier | SeekerBrute | TrophySeekerBrute | SeekerBrute_bite, SeekerBrute_ram, SeekerBrute_groundslam | 80% |
| 26 | Charred Warrior | Charred_Melee | TrophyCharredMelee | charred_greatsword_swing, charred_greatsword_thrust | 100% |
| 27 | Charred Marksman | Charred_Archer | TrophyCharredArcher | charred_bow, charred_bow_volley | 100% |
| 28 | Charred Warlock | Charred_Mage | TrophyCharredMage | charred_magestaff_fire | 100% |
| 29 | Morgen | Morgen | TrophyMorgen | Morgen_bite, Morgen_swipe_1, Morgen_swipe_2, Morgen_bodyslam, Morgen_roll_left, Morgen_roll_right | 75% |
| 30 | Elaking | Elaking | TrophyElaking | Elaking_AttackClaw, Elaking_AttackJump | 100% |
| 31 | Hexen | JotunWitch | TrophyJotunWitch | JotunWitch_attack_lightningbolt, JotunWitch_attack_magicblast | 100% |
| 32 | Krigen | JotunWarrior | TrophyJotunWarrior | JotunWarrior2HSword_attack_slash, JotunWarrior2HSword_attack_cleave, JotunWarrior2HSword_attack_charge | 100% |
| 33 | Eyeless One | ElakingMole | TrophyMole | ElakingMole_AttackClaw, ElakingMole_AttackClaw2 | 80% |

The four Dvergr outcomes share a recipe. The host's DvergrWeights setting lists Rogue, Fire, Frost and Support in order. The player who owns the crafting inventory rolls at commit. The selected ID travels with the individual Form and the kit. Slot six uses tier five's alternatives at 125% rounded up. The one-slot minimum includes the first slot's existing material costs. Old zero-slot Forms remain valid.

The Support Mage uses the native ice attack instead of summoning Mistiles and applies Dvergr healing separately. Fuling Shamans use a 90-second minimum interval for the native 40-second shield. The Warlock cannot summon. Fire projectiles use direct impacts without independent ground damage. Seeker and Hexen use ground navigation. Eyeless One starts awake with only claw attacks. No Riding Harness is registered in this release.

## In-game checks

- Check the BepInEx registration report for 33/33 on both host and client. Compare a new character with a character who has discovered every catalyst. Check the scroll area and recipe icons.
- Craft Greyling with five Resin and a mixed-material frame. Test missing Resin, full inventory and a nearby chest. Verify the actual bill and salvage after a Tinkerer saving.
- Force each Dvergr weight individually on a test host. Check both component and kit fabrication, assembly, refit, unbinding, save/load, recall and ownership transfer. Reset to 1,1,1,1 afterwards.
- Check each attack against a hostile, a friendly and a building. Test projectile attribution, obstructed shots, healing, shield expiry, no extra spawns and module-only harvesting.
- Walk large Forms through a portal and dungeon, then reload. Check collision, ground alignment and reach. Verify a six-slot Form with two bonus slots, stacked storage, breakage, repairs and Core failure.
