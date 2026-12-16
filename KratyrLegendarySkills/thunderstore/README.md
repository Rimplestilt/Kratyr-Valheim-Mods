# Kratyr Legendary Skills

Kratyr Legendary Skills takes existing Valheim skills past level 100 into a Legendary tier, with optional negative levels and support for Kratyr Companions and its Leadership skill.

## Installation

This release targets **Valheim 1.0.32**.

Use BepInExPack for Valheim. Legendary Skills replaces **Kratyr Expanded Skills** and its predecessors, **Kratyr Unified Skills** and **Balrond Negative Skills**. Disable those plugins before launching. The first launch imports compatible settings from their previous config files. Character levels, accrued XP, and skill grace timers carry over.

The config is `BepInEx/config/com.kratyr.legendaryskills.cfg`. On multiplayer, install the same version on the host and clients. `[6 - Multiplayer] Lock Host Configuration` shares gameplay settings with clients running Legendary Skills. Window colors and sorting are local.

With Kratyr Taming installed, negative player Riding levels reduce ground speed, acceleration and responsiveness. You keep full braking and steering authority.

## Progression

- **Caps** default to −100 and 500 in a new config. Set them globally or enter built-in names and numeric custom skill IDs in `Skill Cap Overrides`, for example `Run=-50,180;15003=-25,150`. Caps apply when the character enters a world with the active configuration.
- **Negative skills** are enabled by default. Set `Enable Negative Skills = false` under `[1 - Skill Caps]` to disable negative levels and penalties. When the setting applies, existing negative levels reset to 0 and per-skill overrides also use a zero floor.
- **Experience** has separate gain, cost, and curve settings for below zero, 0 to 100, and Legendary training. Recovery defaults to 2× XP and each positive band defaults to 1×. Fractional levels carry their progress toward the next whole level.
- **Display** uses red progress bars for negative levels. Above 100, stars identify the tier, the number shows the rank within that tier, and the bar fills toward the tier's cap. Saved values and numeric console commands use the raw levels.
- **Skill effects** extend supported gameplay formulas below zero. Enable `Extend Positive Skill Factor` and set `Extended Skill Factor Ceiling` to 5 to scale supported effects through raw level 500. Weapon and magic damage, running speed, and jump force grow above level 100. Running, jumping, and skill-based stamina and eitr costs decrease toward a positive floor.

## Star tiers

The standard 0–100 range has no star. To play with a single Legendary tier, set `Maximum Positive Skill Level` to 200 under `[1 - Skill Caps]`. Multi-tier setups use these names.

| Raw levels | Tier | Example | Default color |
| --- | --- | --- | --- |
| 101–200 | Ascendant | `150 → 50★` | Purple |
| 201–300 | Legendary | `250 → 50★★` | Green |
| 301–400 | Transcendent | `350 → 50★★★` | Red |
| 401–499 | Godlike | `450 → 50★★★★` | White |
| 500 | God | `500 → 500★★★★★` | Gold with a white outline |

“Legendary benefits” refers to the progression above 100 across all star tiers. Customize the bar colors with `Extended Skill Color`, `Two Star Skill Color`, `Three Star Skill Color`, and `Four Star Skill Color` under `[7 - Skills Window]`. Rank numbers use lighter tints. Godlike numbers and stars use pale gold.

**God rank** is the final milestone. By default, level 500 displays as `500★★★★★` with gold lettering and a white outline. The skill stops gaining levels and is protected from death, skill-cap rebalancing, and skill reset commands. Set `God Rank Level` under `[1 - Skill Caps]` to change the raw milestone or enter 0 to disable it. For example, a milestone of 200 displays as `200★★★★★` and has level-200 effects. A skill with a lower configured cap cannot reach the milestone. Changing the host's milestone or cap recalculates the applicable limit for existing characters.

## Legendary bonuses

Every completed Crafting level above 100 adds a 0.1 percentage-point chance to produce one extra item on a successful new recipe action. This gives 10% at level 200 and 40% at 500. The bonus works for gear and stackable items when the result fits in the inventory. Set `Extra Craft Chance Per Level` under `[8 - Legendary Bonuses]` to change the rate or enter 0 to disable it.

Weapon skills use the same default curve for a 1.5× critical attack. All hits and projectiles from one attack share the roll. Elemental and Blood Magic use the curve to waive a cast's attack eitr cost. The spell still requires enough eitr to begin. Tune each chance or turn it off under `[8 - Legendary Bonuses]`.

## Death loss

With custom loss, a positive skill starts each 100-level tier at its difficulty's minimum penalty and reaches the maximum at tier level 99. The curve uses fractional raw levels, including XP. For example, at default world and band multipliers, a Forgiving skill at raw 99.9 loses 2 points before protections. Raw 100.7 loses about 0.361667 points and falls to about 100.338333. The Standard difficulty applies at exactly 100. The Legendary difficulty applies above 100.

| Positive difficulty | Minimum loss | Maximum loss |
| --- | ---: | ---: |
| `VeryForgiving` | 0.20 | 1.00 |
| `Forgiving` | 0.35 | 2.00 |
| `Normal` | 0.50 | 2.50 |
| `Harsh` | 0.75 | 3.00 |
| `VeryHarsh` | 1.00 | 5.00 |

These amounts are raw points at a world death penalty of 0.05 and a band multiplier of 1. The actual world penalty and the existing Standard or Extended multiplier scale the whole curve. A zero world penalty or zero positive band multiplier means zero loss.

| Setting in `[3 - Death]` | Default | Behavior |
| --- | --- | --- |
| `Tiered Skill Loss` | `true` | Use raw level modulo 100. Set to `false` for an absolute curve that caps at raw level 99. |
| `Skill Loss Curve Exponent` | `1.0` | Linear by default. `0.5` increases loss sooner within the tier and `2.5` concentrates more of the increase near the top. |
| `Minimum Skill Loss` | `-1` | Use the difficulty minimum, or override it with any nonnegative value. |
| `Maximum Skill Loss` | `-1` | Use the difficulty maximum, or override it with any nonnegative value at least as large as the resolved minimum in both positive bands. |
| `Protect Legendary Tiers` | `false` | With tiered loss, floor each positive skill at its current multiple of 100 before applying grace. |
| `Use Vanilla Skill Loss` | `false` | Use Valheim's regular loss instead of the custom curve and skill grace. The separate world option that clears all skills on death still follows Valheim's rules. |

New configurations start at `Forgiving` for both positive bands. Saved difficulty selections and multipliers carry over to the rebalanced presets. Old zero-valued positive minimums now use the automatic presets. An existing nonzero minimum becomes the shared override when the old settings agree or only one band had a nonzero minimum, provided it fits both bands. Conflicting or out-of-range legacy minimums fall back to the presets and are identified in the log. Explicit new settings take precedence. Invalid curve edits keep the last valid policy for the session. Update the host and clients together to sync the new settings.

Negative skills still use their original loss formula and separate minimum. Exactly zero uses the existing zero-crossing rules. **Protect Zero Skills On Death**, per-skill caps, and the God rank lock still apply to custom loss. Tier resets alone can still drop a skill below a milestone.

Each skill has its own **60-minute grace cooldown**, saved with the character. A qualifying death stops the loss at the current whole level. For example, a loss from 30.2 that would end at 29.7 stops at 30 while that skill's grace is available. Loss within a level and deaths covered by No Skill Drain leave the timer alone. Set `Skill Level Grace Cooldown Minutes` to change the duration or use 0 to turn it off.

## Console commands

- `kskills status` shows the active caps. `kskills sort default`, `kskills sort name`, and `kskills sort type` set local sorting.
- The host and server-authorized admins can use `kskills players` and `kskills inspect <player>`. Use `kskills preview <player> [skill]` to see the death calculation, potential loss, applicable protection, and expected level after death. The command reads the current world settings and the target's grace and No Skill Drain state. Use `kskills preview-reset <player> [skill]` to preview the separate admin reset.
- `kskills reset <player> <skill>` resets one recorded skill. With the skill omitted, it resets all negative skills. `kskills half <player>` halves the magnitude of negative levels.
- `kskills set me Swords 150` sets an existing Swords record to raw 150, displayed as `50★`. Direct setting is available in a locally hosted world when enabled in Diagnostics. Valheim's `raiseskill` adds to the existing raw level.

Maintained by LiminalModding. Development and documentation used AI assistance. Thanks to Balrond for the original Negative Skills design.

Join the [Kratyr Discord](https://discord.gg/EtU3YtV97t) for releases and discussion.
