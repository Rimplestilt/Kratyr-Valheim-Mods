# Legacy migration and compatibility

## Cartur feeding troughs

Back up each world with its current profile and keep Cartur installed. Run kt_troughs in the host console in each world. It lists saved piece_cartur_trough records including unloaded areas, their coordinates and stored stacks. Check nearby loose bait separately. Empty and dismantle each old trough and collect the drops. Save and reload with Cartur still installed. Verify zero remaining old troughs in every affected world before disabling the old mod. There is no automatic conversion or deletion. Keep the backup until the replacement has been checked after a save and reload.

## World migration

Kratyr Taming 0.6.15 provides private world and character reports, offline backup and restore verification, report comparison and a reversible importer for explicitly selected taming timers. World conversion remains a playtest milestone. Keep Zephyrfit Taming and LetMeTameYou available on established saves until every legacy source has a verified recovery or conversion.

## Safe first switch

1. Leave Zephyrfit Taming and LetMeTameYou enabled. Load the source world with the new KT build. Run kt_migration_preview on the host at a quiet time and once on every joining character. The host reads the in-memory world table across all zones, plus the host character if present. A joining client writes only its own character report on its own machine. Save the matching private TSVs. A dedicated server needs its own host preview. Do not substitute a client report for a world report.
2. Stop the host and every participating game. Back up the matched world pair, character files, BepInEx trees and additional sidecars. For cloud saves use consistent local copies and keep cloud synchronization away from the rehearsal. Store the bundle privately outside the game and source trees. It includes plugin binaries, personal identifiers and potentially sensitive configuration.
3. Verify the backup, restore into a new folder and rehearse opening the restored copy with the original providers in an isolated save directory and profile. Compare reports taken with the same character and world. A hash check verifies bytes. It cannot establish that picked files came from one save generation, or that the restore loads successfully.
4. On that copy, dismount and recover legacy gear and bag contents through the original provider. Resolve eggs, pregnancy, active taming, unknown records and escrow before removal. Emptying a bag does not convert the bag item. Moving an item to another inventory does not remove the dependency. If recovery is unsupported, keep the providers. Save, stop, back up again to a different destination and repeat the comparison.
5. Only after recovery is accounted for, test standalone mode on another disposable copy. Compare again before and after a save and reconnect. Check companion identity, names, claims, loans, skills, equipment, stars and health in game. Stop on missing companions, changed ownership, lost metadata, unexplained quantities or unread inventories. Roll back by restoring the entire matched bundle into a fresh location with the original providers. Never combine different generations of the world, characters, providers or receipt files.

### Offline commands

Use Python 3.11 or later from KratyrTaming. Replace the example paths with explicit local files. The output parent must already exist. Repeated --character and --extra options include additional saves and external sidecars. For a dedicated host with no local character use --world-only and back up every remote character separately. The Windows process check is local only.

~~~powershell
python migration.py backup --world "D:\Copy\worlds_local\Vale.db" --character "D:\Copy\characters_local\Hero.fch" --bepinex "D:\Copy\Profile\BepInEx" --extra "D:\Copy\WorldSidecars" --out "D:\Private\Baseline"
python migration.py verify "D:\Private\Baseline"
python migration.py restore "D:\Private\Baseline" --out "D:\Private\Rehearsal"
python migration.py inspect "D:\Private\before.tsv"
python migration.py compare "D:\Private\before.tsv" "D:\Private\after.tsv" --out "D:\Private\comparison.json"
~~~

The backup includes the selected .db and matching basename .fwl, selected .fch files, BepInEx config, plugins, core and patchers when present, and requested extras under sidecars. Additional save directories, mod manager state, external databases and other players' cloud saves are outside that set. Keep the original profile. The tool refuses existing output locations, link entries and changed or incomplete sources. It checks every payload file against SHA-256, including after restoration. Never use a directory containing RESTORE_INCOMPLETE. Start over at a fresh path if interrupted. Manifest checks detect accidental damage. Only restore your own trusted backups.

### Reading the results

Tamed juveniles such as Wolf_cub and Lox_Calf follow native growth. The preview checks that they inherit tame status and that their adult prefab has a native or enabled taming rule. They do not need their own diet or riding profile.

If you accept losing old Neck eggs, append --accept-neck-egg-loss to inspect or compare. This only acknowledges identified NeckEgg_LMTY risks in the baseline. It never edits a save or converts an egg. Eggs can disappear when the original provider is removed. Other items, container changes and differences between snapshots still need review. Keep a verified backup.

Partly tamed wild animals can be the result of calm animals finding nearby food. A progress flag alone does not require an import. Leave the optional timer importer off if you accept losing that progress.

Version 2 reports include an integrity footer. Inspect and compare reject older reports, damaged reports and mismatched scope, world or local character. Compare matches each object by persistent ID and compares other rows as multisets, including duplicate stacks. It records field differences and both sets of review flags. Exit code 2 means differences or flags require review, 1 means an error, and 0 means the chosen checks found no differences or flags. An empty comparison cannot certify safe removal. Normal gameplay, changes of provider, inventory reordering or a different game version can cause a difference. Compare in quiet sessions. Keep reports private.

The active runtime defers KT mount binding for legacy saddle or bag payloads. A legacy pregnancy timestamp or signed marker holds breeding and new KT births. A legacy sex assignment stays unknown unless explicitly mapped or a KT assignment already exists. Holds never erase or convert data. These protections cannot intercept all game or third-party changes after a provider is removed. The audit runs on demand, never as a periodic world scan.

## What the current pack contains

The December 14 profile preview found 90 distinct species identifiers, 25 rule groups, 11 registered LetMeTameYou egg IDs and 18 legacy configuration or sidecar files. LetMeTameYou supplies food rules and Zephyrfit supplies saddles in the last startup log. The current escrow JSON contains zero entries. The profile also contains historical escrow backups and four server preset files. These counts describe profile evidence. Only a world and character inventory establishes how many eggs, equipped saddles or cargo stacks a particular save contains.

| Observed provider | KT handling and evidence |
|---|---|
| Zephyrfit Taming 0.1.71, LetMeTameYou 0.1.1 | Both trigger catalog-only KT mode. The host preview reads native tame data, Zephyrfit sex, equipment, pregnancy and fit keys, the two equipped cargo payloads, and the versioned header of portable bag records. |
| Kratyr Companions 0.25.4 | Installed assembly checks cover claim and loan checks, wake/fading, mounted movement arbitration, committed size changes, book header and UI input blocking. The mounted HUD reads the current mood through KC. Book occupancy is a local permission-checked read. |
| StarLevelSystem 1.37.1, Legendary Skills 0.7.0, BalrondExtraSkills 0.4.6 | Existing adapters own levels, skills and inheritance. Mount fit reads physical dimensions. The new attack path calls native stamina and damage methods. Live level, bonus and provider-switch comparisons are pending. |
| Kratyr Tweaks 0.3.0, NetworkPerformanceSystem 1.19.0 | KT adds no global movement synchronizer. Loaded bags update their physical location while moving. Inspect the combined pack under active riding and large idle farms before release. |
| Cartur's Feeding Trough 1.2.1 | The feeding and diet paths are from earlier phases. Verify actual consumption and XP attribution with a trough in a copied active pack. |
| BalrondFurRandomizer 1.0.7, BalrondHumanoidRandomizer 1.6.2 | Fit uses the live animated bone and collider. Test variant size and mounted appearance on representative creatures. |
| Monstrum 1.6.1, Elite Creatures Reborn 3.37.0, Elite Creatures Pack 0.12.11, SeaAnimals 0.3.9 | The existing Fox_TW profile has a minimum physical size. Other creatures need a reviewed ground profile and usable native weapon. Aquatic riding stays deferred. |
| Expand World Factions 1.6, The Greatest Portal 1.8.2 | Native enemy and visibility checks govern attacks. KC owns companion travel. Bags preserve a separate physical inventory if the creature moves discontinuously. Live faction and portal checks are pending. |

## Read-only discovery

From the Git root, run the offline profile preview. A new report file is optional.

```powershell
.\KratyrTaming\Tests\test.ps1 -PreviewMigration -ReportPath .\profile-preview.tsv
```

The report lists logged plugin versions, registered eggs, source hashes, grouped and comma-separated species, group references, candidate fields and fields requiring manual review. It never enables species or imports settings. The 18 source file hashes matched before and after the reference run.

On a copied world with the legacy providers present, run `kt_migration_preview` on the host. It reads the host's ZDO table, including unloaded zones, on demand. For large saves, run during a quiet maintenance session. Each invocation creates a private TSV in `BepInEx/KratyrTaming-reports`. Rows include object identity and prefab, tame state, progress, level, health, native pregnancy/growth, known legacy sex, KC owner/borrower, saddle and placement evidence. The inventory reader reports legacy and unresolved items, supported cargo contents, metadata counts and unreadable payload fingerprints. It also inspects the local host character's inventory and Taming skill records when present. Run the same command on each remote client. Offline characters require separate inspection. Treat unresolved identifiers and unread payloads as outstanding work. Keep private reports and escrow files out of packages.

## Preserving a known creature sex

ExpandedTaming enables top-level `readKnownLegacySex: true` in the effective species policy for Bjorn, Wolf, Wolf_cub, Lox, Lox_Calf, Boar and Deer. Set it to `false` in Species.yaml to opt out or to `true` to use it without the preset. Explicit sex rules still take priority. Verify assignments on a copy before breeding.

For other reviewed species, before the first active load of a copied world, add `readZephyrfitSex: true` to the selected species' `sex` block alongside `mode: MaleFemale`. For example, use `sex: {mode: MaleFemale, readZephyrfitSex: true}` for Wolf. The installed Zephyrfit assembly stores male as 1 and female as 2 in `zf_sex_v1`. With this option KT reads those values in place for inspection, breeding and host birth authorization. An existing KT assignment takes precedence, and an unknown or unmapped legacy value holds assignment for review. The original record stays intact. Set this before KT first initializes the animal.

## Reversible policy import

Use a stopped copy of a KT `Species.yaml` and the actual legacy tame list. Select species already explicitly present in the target. Preparation creates a new review directory containing exact before and after policy files, SHA-256 fingerprints, and a tab-separated field diff. Review the bundle before applying it. The YAML emitter can reformat the candidate and remove comments. Rollback restores the original bytes, including comments.

```powershell
.\KratyrTaming\migrate-policy.ps1 -LegacyRules .\copy\LetMeTameYou_DefaultTameList.yml -Policy .\copy\Species.yaml -Bundle .\neck-review -Species Neck
.\KratyrTaming\migrate-policy.ps1 -Policy .\copy\Species.yaml -Bundle .\neck-review -Apply
.\KratyrTaming\migrate-policy.ps1 -Policy .\copy\Species.yaml -Bundle .\neck-review -Rollback
```

| Explicit legacy field | Supported KT target |
|---|---|
| `tamingTime` | `durationSeconds` |
| `fedDuration` | `fedSeconds` |
| `consumeSearchInterval` | `searchIntervalSeconds` |

The importer validates the resulting KT policy and requires a matching file revision before atomic replacement. Repeating apply or rollback is a no-op at the requested revision. An interrupted run can use the same bundle. A different file revision or edited bundle needs a fresh review. In the end-to-end fixture, the installed Neck rule changed a copied duration from 1,234 to 900 seconds. A repeated apply left it at 900, and rollback restored the original SHA-256.

## Save preservation and acceptance

1. Stop the copied host and save all participating characters. Keep a consistent copy of the world's `.db` and `.fwl` pair, every relevant `.fch`, the profile configs, KT receipt directories, legacy escrow and presets, and other world-specific mod sidecars. Include player inventories that may live outside the server. Record the mod versions.
2. Restore those copies into a separate save directory and profile with the original providers. Confirm the world identity and compare tame, gear, cargo, egg and character counts. Keep that restore point intact for rollback.
3. Apply approved policy changes to the copy. Review group-derived timers, wild versus maintenance diets, custom egg semantics, juveniles, pregnancies, visual placement, SLS modifiers and skill-provider collisions individually. Legacy bags can hold items on the creature, in world containers or on a character. Recover and verify all copies with the original provider. The tool does not apply world, skill, equipment or inventory conversions.
4. Before switching providers, repeat the inventory and reconcile the same individual tames, owners, borrowers, native levels and health, item quantities and metadata. Run multiplayer transfer, disconnect, portal, death/recovery and save/reload tests on disposable ground mounts. Restore the entire matched save and sidecar set if any accounting differs.

The reference run covered the active profile files and a disposable policy migration. Copied-world restore, real character coverage, legacy world cutover and multiplayer acceptance have yet to be demonstrated.
