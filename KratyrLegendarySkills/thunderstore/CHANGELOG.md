# Changelog

## 0.7.3

- Updated the Discord invite on the mod page and package website. Gameplay is unchanged.

## 0.7.2

- Kratyr Taming can now use your signed Riding skill. Negative levels reduce speed, acceleration and response while preserving steering and braking.
- Removed timing checks when opening and sorting the skills list.

## 0.7.0

- Maintenance release for the Gale build and skill reset checks. Skill progression, death penalties and saved settings are unchanged from 0.6.5.

## 0.6.5

- Reuse the displayed skill order when coloring the skills dialog to avoid a second sort.

## 0.6.4

- Rebalance positive skill loss with tier-relative curves, independent minimum and maximum overrides, and a configurable exponent. New configs default to Forgiving. Saved difficulties and multipliers carry over.
- Add optional milestone protection and preserve per-skill grace, zero crossing, and the negative loss curve. Migrate compatible positive minimums to the shared setting.
- Show potential and actual death loss in `kskills preview`. Use `kskills preview-reset` to preview an admin reset.
- Update the host and clients together for the new synchronized death settings.

## 0.6.3

- Add a configurable God rank at raw level 500 by default. Five gold stars and a white outline mark the locked skill. Both death-loss modes protect it.
- Extend weapon and magic damage and reduce running, jumping, and casting costs above level 100 when extended effects are enabled. Cost floors keep these discounts positive.
- Add a configurable chance for successful recipes to produce one extra item. Default odds increase by 0.1 percentage point per Crafting level above 100.
- Add one critical damage roll per weapon attack and one free-eitr roll per Elemental or Blood Magic cast. Both use the same default chance curve as crafting.
- Update the host and clients together for synchronized God rank and crafting settings.

## 0.6.2

- Default new configurations to raw level 500. Keep skill effect scaling independently configurable.
- Give Godlike ranks 401–500 four stars, a white bar, and pale gold lettering. Tint rank numbers and stars separately for each tier.

## 0.6.1

- Lighten the rank numbers and stars so they stand out against the colored skill bars.

## 0.6.0

- Display levels above 100 as ranks from 1 to 100 with one star per tier. Use purple for one star, green for two, and red for three, with separate color settings.
- Fill skill bars within the current tier. Keep raw levels in saves and developer commands.
- Allow a higher optional ceiling for positive effects to support configurations that train through raw level 400 and above.

## 0.5.0

- Rename the mod to Kratyr Legendary Skills. Import Expanded Skills settings into `com.kratyr.legendaryskills.cfg` and preserve saved levels and skill grace timers.
- Add a host-synced toggle for negative skills. Turning it off applies a zero floor to all skills and disables negative penalties.
- Keep raw levels for dev commands and saved data. Raw level 150 displays as `50★`.

## 0.4.1

- Display Legendary ranks with a star after the number. Use purple for Legendary levels and bars, and migrate the previous default green while preserving custom colors.

## 0.4.0

- Show red negative progress bars with the fraction between whole levels, including fractional skill left after a death.
- Show raw levels 101–200 as Legendary 1–100 without changing saved skill levels.
- Add a vanilla death-loss toggle and five custom loss curves for each progression band. Custom curves start from the world's death penalty.
- Add persistent, independent level grace for each skill. A qualifying loss stops at the current whole level once per hour by default. No Skill Drain leaves each cooldown alone.

## 0.3.0

- Rename the mod to Kratyr Expanded Skills and use the BepInEx config `com.kratyr.expandedskills.cfg`.
- Add standalone negative and extended skill progression with global and per-skill caps. Recover settings from Unified Skills and the former negative-skills config on first launch.
- Configure XP gain, level costs, and death loss independently for negative, standard, and extended skill levels.
- Add configurable red negative levels and green levels above 100 in the Skills window. Retain sorting and authorized skill administration.
- Synchronize gameplay settings from the host through Expanded Skills. Support Companions Leadership and the installed Balrond Extra Skills provider.

## 0.2.4

- Support previewing and resetting one recorded skill by name or numeric ID while retaining the all-negative reset when no skill is specified.
- Use versioned admin RPC channels so peers on older builds cannot interpret a targeted reset as a reset of all negative skills.
- Fix the local variable collision in the targeted reset response.
- Prepare the first Thunderstore package for the compatibility extension.
