# Artificer 0.22.17 test notes

## Balance and persistence

- Stone Golem uses 80% native scale with 1,200 base HP and 96 base armor. Verify the hitbox, attack reach, gate clearance and pathing on an existing and newly deployed Golem.
- Frame contributions are weighted by material count divided by frame units. Add each damage type to the other active sources before capping. Apply each signed resistance once to its incoming channel. Plating contributes no extra frame profile.
- Half Wood and half Iron gives +10% blunt, +2.5% slash, +12.5% pierce, −32.5% fire, −7.5% frost and +7.5% lightning resistance. Flint, Crystal and Obsidian all give −20% blunt, neutral slash and +25% pierce.
- Chitin gives 1.40× HP, 1.20× attack, 0.95× speed, 1.05× mass, 1.00× durability and 0.85× wear. Its frame gives +25% slash and −20% pierce resistance. Full plating gives +10% HP.
- Obsidian, Flint and Crystal have separate durability and wear factors of 0.80/0.75, 0.60/0.80 and 0.75/0.70 respectively. Core Wood, Copper, Bronze, Iron, Silver and Bloodgold also use revised Form stats.
- Existing compositions use the revised definitions on load. The expected result is the same condition percentage, current HP clamped to maximum without healing, and unchanged Training, Augments, Integrity, installed Modules and original salvage records. Verify with a damaged legacy kit and deployed Golem, then repair, reclaim, redeploy and salvage on a test save.

## Gemstones

| Item | Prefab | Crafting use | Dust |
|---|---|---|---|
| Bloodstone | GemstoneRed | Heart or Infusion | 25 |
| Iolite | GemstoneBlue | Heart or Infusion | 25 |
| Jade | GemstoneGreen | Heart or Infusion | 25 |
| Grimvarn | AncientGemstoneGreen | Infusion | 10 |
| Solryth | AncientGemstoneOrange | Infusion | 10 |
| Veydris | AncientGemstonePurple | Infusion | 10 |
| Draumyx | AncientGemstoneBlack | Infusion | 10 |
| Diamond | Diamond_TW | Optional Warfare currency | 5 |
| Ruby | Ruby | Currency | 1 |

One Ashlands gemstone total per Heart. Deep North Infusions mix and stack subject to rank. Verify discovery, the shared limit and out-of-combat regeneration. Test the menu without Warfare as well.

## Modules

34 tiered definitions use specialized ingredients. Common quantities are 2/4/6/8/10, uncommon 1/2/3/4/5 and rare 1/1/2/2/3. Combine duplicates before discounting, including Tier 3 Spirit with 16 Silver total. Tier 5 now requires 30 Timberwood (Frostwood), 16 Flametal and 8 Charred Bone before the specialized cost. This shifts access to Deep North. Static review found no specialized ingredient clearly later than its earliest enabled tier under ordinary progression. Check custom world drops and discovery in game. The three fixed recipes stay unchanged. Riding Harness remains absent.

## Multiplayer playtest

1. Use matching builds. Compare previews, tooltips and Creature Page values with single-channel damage from a controlled source, including broken parts and repaired parts.
2. Try all four paid operations with Use nearby on and off. At 100 Dust, two Iolite, three Grimvarn and a Diamond leave 15 Dust. Check a discounted roll and ensure overlarge gems remain untouched.
3. Test denied chest access, insufficient Dust, a full bench, two players competing for the same gems, stale component selection, closing the menu and reconnecting during submission. Verify one successful charge at most and compare inventory, bench, chest, wallet and component state after reload.
4. Submitted gem stacks temporarily occupy bench slots. Rejected payments can return to the player pack even if sourced from a chest. If interrupted, free inventory slots and use Recover unspent gems at the same bench. Confirm other players cannot withdraw these stacks. Verify salvage never refunds gem value as Dust.

## Changed files

Under KratyrCompanions/Artificer, all source names below have the .cs extension.

- Materials, scaling and damage — FrameProfile, ConstructChassis, ConstructContent, ConstructConditionRules, ConstructIntegrity, ConstructMaterials, ConstructPatches, CoreFabrication, JointMaterials, GolemAugmentStats, GolemAugments.
- Crafting and displays — ConstructAssembly, ConstructWorkbench, ConstructPage, KitStats, ModuleCatalog, AugmentCatalog.
- Payment — GemPayment, WorkbenchGems, GemEscrow, ConstructStorage and ../Networking/GolemAugmentWallet.cs.
- Version and checks — KratyrCompanions/Core/Plugin.cs, thunderstore/CHANGELOG.md, Tests/RulesTests.cs, Tests/RulesTests.csproj, this report and repository-level Tests/CompatibilityContracts.cs.
