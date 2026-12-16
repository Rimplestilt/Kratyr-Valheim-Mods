using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
    internal sealed partial class Construct
    {
        private readonly Dictionary<string, float> augmentValues = new(StringComparer.Ordinal);
        private readonly string[] augmentCodes = new string[3];
        private FormBuild formBuild;
        internal float FormHealthBonus => formBuild.Health;
        private int augmentGeneration = -1;
        private static readonly string[] augmentKeys = { GolemAugments.KeyFor(ConstructPart.Chassis), GolemAugments.KeyFor(ConstructPart.Core), GolemAugments.KeyFor(ConstructPart.Joints) };
        private void RefreshAugments()
        {
            bool changed = augmentGeneration != AugmentBalance.Generation;
            foreach (var part in ConstructAssembly.Parts)
            {
                int i = (int)part;
                string value = !Working(part) ? "" : Data.GetString(augmentKeys[i], "");
                if (augmentCodes[i] != value) { changed = true; augmentCodes[i] = value; }
            }
            if (!changed) return;
            augmentGeneration = AugmentBalance.Generation;
            augmentValues.Clear();
            formBuild = default;
            for (int i = 0; i < augmentCodes.Length; i++)
            {
                string code = augmentCodes[i];
                if (!GolemAugments.Decode(code, out var rolls)) continue;
                foreach (var roll in rolls)
                {
                    if (roll.Def.ChangesSize)
                    {
                        if (i == (int)ConstructPart.Chassis) formBuild = roll.Build;
                        continue;
                    }
                    string id = roll.Def.Id + roll.Binding;
                    augmentValues.TryGetValue(id, out float total);
                    augmentValues[id] = total + (float)roll.Def.Values[roll.Tier - 1];
                }
            }
        }
        internal float Bonus(string id) => augmentValues.TryGetValue(id, out float value) ? value * .01f : 0f;
        private int EffectiveRank(CompanionAbility ability, int learned)
            => learned <= 0 ? 0 : Mathf.Min(64, learned + Mathf.RoundToInt(Bonus("attuned" + ability) * 100));
        private float WearReduction(ConstructPart part, bool ability = false)
        {
            float reduction = ConstructModules.Stat(Data, ModuleKind.Preservation) + ModuleAuras.Value(Body, ModuleKind.Tempering)
                + Bonus(part switch { ConstructPart.Chassis => "resilient", ConstructPart.Core => "stabilized", _ => "fluid" });
            if (part == ConstructPart.Core) reduction -= CoreEffect(CoreStat.Wear) + (ability ? CoreEffect(CoreStat.AbilityWear) : 0f);
            if (part == ConstructPart.Joints) reduction -= appliedMaterials.Joint(JointStat.Wear);
            return 1f - Mathf.Min((float)AugmentBalance.WearCap, reduction);
        }
        internal float ExtraPhysical => (Bonus("powerful") + JointEffect(JointStat.Physical));
        internal float ExtraFire => (Bonus("burning") + CoreEffect(CoreStat.Fire));
        internal float ExtraFrost => (Bonus("frozen") + CoreEffect(CoreStat.Frost));
        internal float ExtraPoison => (Bonus("venomous") + CoreEffect(CoreStat.Poison));
        internal float ExtraLightning => (Bonus("galvanic") + CoreEffect(CoreStat.Lightning));
        internal float ExtraSpirit => ((Bonus("spiritual") + CoreEffect(CoreStat.Spirit)) + JointEffect(JointStat.Spirit));
        internal float OutgoingStagger => JointEffect(JointStat.Stagger) + ConstructModules.Stat(Data,ModuleKind.Impact);
        internal float CriticalChance => Mathf.Min(.95f, Bonus("precise") + CoreEffect(CoreStat.CritChance) + ConstructModules.Stat(Data,ModuleKind.Precision) + .05f);
        internal float CriticalFactor => Mathf.Min(10, (float)AugmentBalance.CritMultiplier + ((Bonus("lethal") + CoreEffect(CoreStat.CritDamage)) + JointEffect(JointStat.Crit)));
        internal float DodgeChance => Mathf.Min((float)AugmentBalance.DodgeCap, ((Bonus("evasive") + CoreEffect(CoreStat.Dodge)) + JointEffect(JointStat.Dodge)));
        internal float KnockbackResistance => Mathf.Min(.95f, ((Bonus("anchored") + CoreEffect(CoreStat.KnockRes)) + JointEffect(JointStat.Knockback)));
        internal float StaggerResistance => Mathf.Min(.95f, JointEffect(JointStat.StaggerResist) + CoreEffect(CoreStat.StaggerRes));
        private FrameProfile ActiveFrame => Working(ConstructPart.Chassis) ? appliedMaterials.Frame : default;
        internal float SlashResistance => Mathf.Min((float)AugmentBalance.ResistCap, ActiveFrame.Slash);
        internal float FireResistance => Mathf.Min((float)AugmentBalance.ResistCap, ActiveFrame.Fire + Bonus("fireward") + JointEffect(JointStat.Fire) + CoreEffect(CoreStat.FireRes));
        internal float BluntResistance => Mathf.Min((float)AugmentBalance.ResistCap, ActiveFrame.Blunt + CoreEffect(CoreStat.BluntRes));
        internal float PierceResistance => Mathf.Min((float)AugmentBalance.ResistCap, ActiveFrame.Pierce + JointEffect(JointStat.Pierce) + CoreEffect(CoreStat.PierceRes));
        internal float LightningResistance => Mathf.Min((float)AugmentBalance.ResistCap, ActiveFrame.Lightning + Bonus("stormward"));
        internal float FrostResistance => Mathf.Min((float)AugmentBalance.ResistCap, ActiveFrame.Frost + Bonus("frostward") + CoreEffect(CoreStat.FrostRes));
        internal float PoisonResistance => Mathf.Min((float)AugmentBalance.ResistCap, Bonus("venomward") + CoreEffect(CoreStat.PoisonRes));
        internal float SpiritResistance => Mathf.Min((float)AugmentBalance.ResistCap, ActiveFrame.Spirit + Bonus("spiritward") + CoreEffect(CoreStat.SpiritRes));

        internal static bool DirectHit(HitData hit) => hit != null && hit.GetAttacker() && hit.m_hitType != HitData.HitType.Fall
            && hit.m_hitType != HitData.HitType.Burning && hit.m_hitType != HitData.HitType.Poisoned
            && hit.m_hitType != HitData.HitType.Freezing && hit.m_hitType != HitData.HitType.Smoke;
        internal void ModifyAttack(HitData hit)
        {
            if (!ApplyBaseAttack(hit)) return;
            if (UnityEngine.Random.value < CriticalChance)
                hit.m_damage.Modify(CriticalFactor);
        }

        // Shared deterministic portion for live damage and the book's private preview hit.
        internal bool ApplyBaseAttack(HitData hit)
        {
            float reference = hit.GetTotalDamage();
            if (!(reference > 0)) return false;
            float physical = ExtraPhysical;
            float general = DamageFactor;
            if (hit.m_ranged)
                general = Mathf.Max(0, general - CreatureTraining.StatBonuses(Data).Attributes.Damage + CreatureTraining.Precision(Data));
            float physicalFactor = Mathf.Max(0, general + physical);
            hit.m_damage.m_blunt *= physicalFactor; hit.m_damage.m_slash *= physicalFactor; hit.m_damage.m_pierce *= physicalFactor;
            hit.m_damage.m_damage *= general;
            hit.m_damage.m_fire = hit.m_damage.m_fire * general + reference * ExtraFire;
            hit.m_damage.m_frost = hit.m_damage.m_frost * general + reference * ExtraFrost;
            hit.m_damage.m_poison = hit.m_damage.m_poison * general + reference * ExtraPoison;
            hit.m_damage.m_lightning = hit.m_damage.m_lightning * general + reference * ExtraLightning;
            hit.m_damage.m_spirit = hit.m_damage.m_spirit * general + reference * ExtraSpirit;
            hit.m_damage.m_chop *= general; hit.m_damage.m_pickaxe *= general;
            hit.m_staggerMultiplier *= 1f + OutgoingStagger;
            return true;
        }
        internal bool Defend(HitData hit)
        {
            if (DirectHit(hit))
            {
                if (UnityEngine.Random.value < DodgeChance) return false;
                hit.m_pushForce *= 1f - KnockbackResistance;
            }
            hit.m_staggerMultiplier *= 1f - StaggerResistance;
            hit.m_damage.m_blunt *= 1f - BluntResistance;
            hit.m_damage.m_slash *= 1f - SlashResistance;
            hit.m_damage.m_pierce *= 1f - PierceResistance;
            hit.m_damage.m_fire *= 1f - FireResistance; hit.m_damage.m_frost *= 1f - FrostResistance;
            hit.m_damage.m_poison *= 1f - PoisonResistance; hit.m_damage.m_lightning *= (1f - LightningResistance); hit.m_damage.m_spirit *= 1f - SpiritResistance;
            return true;
        }
    }
}
