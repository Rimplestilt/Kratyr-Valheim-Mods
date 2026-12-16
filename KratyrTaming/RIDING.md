# Riding and the Mount page

Use Kratyr Taming 0.7.11 on the host and all peers. Companions 0.31.5 adds the Creature Book, Riding training, Bond and traits. Legendary Skills 0.7.1 supplies signed player Riding. Taming can run independently using ordinary player mastery and neutral creature training.

## Summons and constructs

A deployed golem uses its chassis source. Managed summons with the same prefab as their source use it directly. MagicPlugin Bjorn uses Bjorn. To map a different mod, add a top-level summonSources dictionary in Mounts.yaml, for example {CustomBear: Bjorn}. Use matching host and client versions. Only supported ground profiles with a compatible skeleton and a valid handler can ride. Source profiles are shared, while the permanent aptitude belongs to that individual. Dismissal and reclaim drop real items at the last position. The keeper can use kt_cargo_recover on stranded contents.

## Rider protection

The host can set paired protectionMin and protectionMax fractions in a species handling entry, for example `Lox: {protectionMin: 0.30, protectionMax: 0.60}`. Both must be within 0 to 0.60. The riding ranges key protection caps spread on either side of the midpoint (default 0.15). Neutral seeds and disabled innate rolls use the midpoint. This stat affects incoming damage after blocking and armor in either riding mode, excluding self and world-edge damage.

## Playing

Open a supported creature and choose Mount after History. The tabs show ground handling, jumping and swimming, stamina and load, and bonuses. Hover for details or click to pin. The controller shoulders change pages. Use the directional pad and south button for rows. The north button opens the gear inventory.

Stand near a calm adult you control. Open Player inventory to use the same docked grid as Haul. Shift-click a compatible item to fit or exchange it immediately. Drag it onto the saddle or bag icon, or click for a preview and confirm. Shift-click fitted gear or press Remove to return it. Escape closes the picker first. Open bags uses the existing physical container and native transfers. Close the bags before replacing a saddle. Empty and close the bags before removing or replacing them. An unreachable or ambiguous cargo identity may require returning to its original container. The native saddle provider retains its own equipment controls.

Player Riding and Creature Riding are independent. The player supplies 45% and the creature supplies 55% of the speed curve. Legendary Skills can reduce initial speed and responsiveness below player level zero. Braking remains available immediately. Existing jump, swim, and stamina specializations still apply. Readouts describe controller targets. Terrain, physical fit, temporary effects and autonomous AI movement can change measured speed.

Every 20 metres of controlled horizontal ground travel or surface swimming earns 1 creature Riding XP by default. Rank L needs 20 + 2L XP. The natural rank and TP total caps at 100 or the lower host cap. Natural gains refund overlapping allocations. The Attributes reset keeps natural progress. Wild and young previews never roll aptitude. Existing eligible adults receive a persistent host roll on load or first use. A domesticated juvenile rolls on adult growth.

The first natural Riding rank takes 400 metres at the default rate. Successful paid jumps give 0.2 base Agility XP each. Controlled swimming gives 1 base Endurance XP per 40 metres. Both follow natural training settings.

## Jump height and equipment

The Jump & swim tab shows the cost per jump. The base cost falls from 5% of maximum mount stamina to 3% at 100 effective Agility and 2% at 150. Each adult rolls up to 10% better or worse jump efficiency independently of other stats. Positive efficiency saves stamina. Existing mounts keep their original rolls. Tireless and rider discounts also apply. A jump requires the full cost. Empty mounts can walk and cannot sprint.

MagicPlugin 2.2.2 intercepts jump input even on ordinary mounts. In com.kratyr.taming.cfg under Standalone, DisableMagicPluginRiding defaults to true on each peer. Restart after changing it. Active Kratyr Taming disables MagicPlugin's mounted controls and saddle hints while keeping spells and summons. Catalog mode leaves MagicPlugin alone.

Jump height is the vertical distance the mount's body should rise from takeoff on clear, level ground. A bigger rider seat changes the starting height. A stationary mount jumps in place. A moving mount carries its existing movement into the jump, subject to the forward speed and reach caps. Kratyr uses the final height for the initial upward speed after Valheim accepts the jump. Collisions and forces during flight still apply.

For a live check, jump in an open field on the wolf and then on the bear. Check standing jumps and running jumps. Use kt_mobility to inspect the configured limits. Check normal size and true size at the same spot.

The Makeshift Saddle and Saddlebags use two shared meshes, a hide atlas and separate icons embedded by the same pipeline as the trough. Rebuild the art with Art/export_tack.py in Blender using the supplied Unity folder. The saddle transform controls both worn meshes on horizontal mounts. The Cargo offset controls the physical bag anchor and the upright carrier placement. Inspect the bag straps, seat, dropped gear and icons at rest and while moving.

## Host settings

Fresh configs enable ExpandedTaming and ExpandedGroundMounts. In Mounts.yaml, enabled controls additional ground saddles. Existing files without the riding block keep absolute speeds. Copy the riding block from the supplied [defaults](Mounts.yaml) for the new curve. Keep species placements and handling overrides intact.

- groundTrial activates progression. Set a species reference to absolute true to retain absolute handling for that entry.
- references accepts exact species or family entries with calibrated jog and run in metres per second and an optional Quick, Runner, Standard or Heavy family. Without calibration, the curve uses profile ceilings and labels the result provisional. The example Wolf 5 and 10 are synthetic test values.
- innate toggles aptitude effects. ranges rescales the same stored seed. legacy accepts GenerateOnce or Neutral before migration.
- effects controls new training, trait and saddle modifiers. equipment applies exact prefab response and braking overrides. experience and allocation independently control distance credit and TP. metres, basis and step set the XP curve.
- Run kt_reload for host YAML changes. Inspect the aimed or ridden creature with kt_riding. Run kt_riding_export on the host to write RidingProfiles.csv under the Taming config directory. Raw speed fields are calibration candidates. Use flat steady splits to verify them before setting references.

## Upgrade and rollback

Update the host and clients together. Companions protocol 109 uses 13 allocation entries. Training formats 9 through 11 include a count, preserve formats 1 through 8 on read and write on the next authorized mutation. The host supplies the seed and the mounted simulation owner batches validated travel. Gear changes wait for ownership of both inventory and creature. One synchronous exchange checks identity, revision, world, cargo and fit. Independent character and world save files can still diverge after an abrupt process failure.

Keep a matched pre-upgrade backup of worlds, characters, mod sidecars, configs and binaries. Stop all peers before restoring that whole set. Rolling back DLLs alone cannot restore the previous training format. See [the migration guide](MIGRATION.md) before removing legacy taming providers.

## Verification

Automated checks cover the 25 v2 CSV entries, fixed seed vector, distribution over 100,000 seeds, old training layouts, cap refunds, signed skill policy, compiled bridge signatures and movement windows. The replay of 134 saved profiles checks serialization. The standalone replay uses simulated placements.

Live tests still needed include rendered UI at multiple scales, controller focus, loaded saddle swaps, same-slot swaps with inventory mods, competing peers, disconnects and reloads, revival, actual speed splits, travel accuracy and matched ValPerfMonitor runs. No live performance or unmounted speed measurements are inferred from the curve tests.
