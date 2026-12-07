# Skill Sort test matrix (Valheim 1.0.21)

Always use a copied r2modman profile. The sorting is UI-only.

1. Launch with Sort Order = Default. Open Skills; record first 10 entries and ensure this matches v0.2.1. The button should say Sort: Default.
2. Click button once. It should say Sort: Name and all visible names should be A-Z; check Balrond custom skills such as Vitality, Sailing, Arcana, Runeforging.
3. Click again. It should say Sort: Type. Run/Swim/Sailing/Exploration should group near each other; Swords/Bows/Throwing together; Arcana/Blood Magic/Runeforging together. Unknown third-party names may be in Other.
4. Click again to Default. Initial order must return.
5. Try `kskills sort type` from F5, close and reopen Skills. The mode should persist after relaunch.
6. Adjust Sort Button Offset X/Y via F1 if its position overlaps another control (important on ultrawide or custom UI scaling).
7. Set `Skill Category Overrides = Hauling:Survival;16050:Magic`, switch to Type, and confirm the new grouping.
8. Confirm skill values, XP and progress bars remain attached to their correct labels, and change of sorting does not change `kskills inspect` results.
9. Ask a second client to connect and use a different sort mode; verify that neither client's preference changes the other's UI or character skills.
10. If another skill UI mod changes `SkillsDialog.Setup` or `Skills.GetSkillList`, disable our sort (Default and Show Sort Button false) while isolating the problem.

Report compilation errors or screenshots of incorrect UI placement and the latest LogOutput.log.
