# v0.2.4 additional tests (read before the legacy historical checklist)
- [ ] Host and target client both upgraded to v0.2.4. A mixed v0.2.3/v0.2.4 peer must NOT apply targeted reset as a bulk reset.
- [ ] Host `kskills preview Broofus Sailing` identifies Sailing (ID 15007) and shows potential and actual death loss. Repeat at fractional level 100.7 with Forgiving and grace disabled.
- [ ] Host `kskills reset Broofus Sailing` changes only Sailing to 0; other positive and negative levels unchanged.
- [ ] Host `kskills reset Broofus 15007` works with numeric custom ID.
- [ ] Host `kskills reset Broofus` still resets all negative skills only, not positive ones.
- [ ] Unknown/custom/ambiguous skill name fails closed, and does not reset anything.
- [ ] Non-admin client cannot use targeted reset on themself or others.
- [ ] Save/reload retains targeted changes.

---

# Playtest checklist — all with disposable / backed-up character

## Install / compatibility
- [ ] On startup, `LogOutput.log` says `Kratyr... patches registered` with Balrond Negative Skills 0.1.2 loaded.
- [ ] No Harmony patch errors. An incompatible original version causes the Kratyr addon to refuse registration.
- [ ] With UncappedSkills enabled, the new plugin disables itself rather than competing (do **not** use a real character for this test).
- [ ] Extra Skills 0.4.6 still detects Negative Skills / signed custom-skill effects.

## Commands
- [ ] `kskills status` prints cap and recovery multiplier.
- [ ] (Disposable character only) Enable Host Test Set Command, then `kskills set Swords 150`, inspect and relog to verify +150 persistence. Turn it off again.
- [ ] `kskills inspect` prints custom IDs (e.g. 15001–15008) that your character currently has, plus positive/negative levels.
- [ ] `kskills preview-reset me` lists the recorded negative entries that a reset would clear. `kskills preview me` reports expected death loss for recorded skills.
- [ ] `kskills half`: -10 becomes -5, a +20 skill stays +20.
- [ ] `kskills reset`: -5 becomes 0; a +20 skill stays +20.
- [ ] Save, exit, reload: results persist; repeat with a custom skill ID.

## XP / caps
- [ ] Set a negative skill using Balrond's supported `raiseskill` negative command; verify negative persistence.
- [ ] Recover -10 -> -9 at 1x vs 2x negative XP: 2x needs about half the training actions. Check only positive XP gains are multiplied.
- [ ] Compare death loss at -10 with 1x and 2x recovery speed: identical loss with equal world/Balrond difficulty settings. Check negative/zero XP factors are never scaled.
- [ ] Recover -1 -> 0; no free positive levels gained when crossing 0.
- [ ] Train +99 -> +100 -> +101 -> +150; inspect after each and after reloading.
- [ ] Test +199 -> +200: no level exceeds configured cap.
- [ ] Test +100 to +101 on a custom skill that actually gains XP (some custom mods cap their *own* leveling at 100).
- [ ] Confirm `GetSkillFactor` stays capped at 1 above 100 at safe default, and negative factor remains signed.

## Death rules / world difficulty
- [ ] With Protect Zero Skills On Death enabled, existing raw skill levels 0.0, 0.1, 0.482, and 0.999 retain both raw level and XP after hard death. A level at 1.0 or above remains subject to Balrond death loss.
- [ ] Change original Balrond `Minimum Negative Loss Per Hard Death` 0 vs 0.1 vs 1 and verify changes.
- [ ] Easy / normal / hard: verify losses differ according to world skill-loss multiplier.
- [ ] No-skill-loss world modifier: ensure no skills are lost even if Balrond minimum is >0.
- [ ] Soft-death cooldown: repeated death during cooldown should not lower skills.
- [ ] Crossing-zero off: ensure already-negative values aren't unexpectedly erased.

## Gameplay / safety and multiplayer
- [ ] Negative sword damage is lower than 0-skill damage but damage is not negative.
- [ ] Negative blocking, running stamina, swimming stamina, dodging and bow draw still work like Balrond.
- [ ] Blood Magic shield and summons remain positive; fishing/harvest safety floors still apply.
- [ ] Second player on hosted session uses same mod; test host locking of new Kratyr configs.
- [ ] Each player can clean up *their own* character without editing anyone else's.
- [ ] Confirm no significant errors on save/quit/reload for host and client.
