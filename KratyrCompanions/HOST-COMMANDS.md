# Kratyr host tools

Install the same versions on host and clients. Mounted commands require Kratyr Taming. Enter commands in F5 with the console enabled. The local host must first enter `devcommands`. On a server, access follows the server admin list and the host's optional `TrustedAccounts` setting under `[Host tools]` in `com.kratyr.companions.cfg`. Use comma-separated network account IDs, never display names. An empty setting grants no additional access. Anyone granted access can change other players' companions and reverse death rewards.

| Command | Use |
| --- | --- |
| `kc_help` | List commands and editable field names. |
| `companiongod` | Toggle the Host tools button in the Creature Book. Select a field, type a value, then Apply. |
| `kc_stats` | Inspect the aimed creature with the editor enabled. |
| `kc_set hp 100` | Set current health within the existing maximum. |
| `kc_set stars 3` | Set an adult tame's stars. Purchased stars set a lower bound. |
| `kc_set trust 90` | Set Trust. Also accepts bond and reliability from 0 to 100. Bond applies to the owner. |
| `kc_set level 10` | Set overall training level and reset current XP. Also accepts xp, tp, kills, assists and bosses. |
| `kc_set Agility 50` | Set natural rank and reset practice progress for that attribute. |
| `kc_set tp.Agility 4` | Set allocated ranks separately from free TP. |
| `kc_set trait.Swift 1` | Add an eligible trait. Use 0 to remove it or 1 to 3 for ranked traits. |
| `kc_set Happiness 75` | Change one emotion. Personality fields include Courage and Curiosity. Simulation continues. |
| `kc_mountgod [player]` | Toggle damage protection for the player and their current mount. Activate while riding. |
| `kc_mounttp X Y Z [player]` | Send the rider and mount through normal mounted travel to a safe destination. Close bags first. Expect to arrive on foot. |
| `kc_losses [page]` | Browse the last 12 eligible permanent deaths per owner, five per page. |
| `kc_restore ID` | Review the actual owner and borrower credits and their currency. |
| `kc_restore ID confirm` | Within 90 seconds, reverse those credits and restore once. Both recipients must have enough. |

Omit [player] to target yourself. Otherwise use a unique online character name. Aim at a living, loaded creature for stat edits. The Creature Book and console share validation. Changes persist immediately.

## Recovery limits

Only deaths recorded after installation can be restored. Fading, summons, juveniles and unclaimed creatures are excluded. For ordinary tames, stand in open ground in an area loaded on the host. For golems, aim at an untrained matching replacement owned by the same player and simulated by the host. Its progression will be replaced. Keep any dropped equipment, materials and inventory separately. Active orders, loans, external mod state and gear are not restored.

## Existing diagnostics

Use `kratyr_inspect_creature` or `kratyr_artificer_inspect` to inspect a target. Local hosts can use `kratyr_train_level 1` and `kratyr_train_attribute Agility 1` to increase training. With Taming, use `kt_riding`, `kt_gear`, `kt_cargo`, `kt_cargo_recover` and `kt_trough`. The optional Mount Lab has `ktf help`.
