using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Kratyr.Companions
{
    internal enum AugmentOperation { Augment, Reaugment, Refine, Additional }
    internal enum Affinity { Form, Core, Joints, Elemental }

    internal sealed class GolemAugment
    {
        internal readonly string Id, Name, Effect, Defaults;
        internal readonly Affinity Pool;
        internal double Weight = 1;
        internal double[] Values;
        internal GolemAugment(string id, string name, string effect, Affinity pool, string defaults)
        {
            Id = id; Name = name; Effect = effect; Pool = pool; Defaults = defaults;
            Values = AugmentBalance.Numbers(defaults, 7);
        }
        internal bool ChangesSize => Id is "compact" or "massive";
        internal bool Native(ConstructPart part) => Pool == Affinity.Elemental ? part != ConstructPart.Joints
            : Pool == Affinity.Form ? part == ConstructPart.Chassis : Pool == Affinity.Core ? part == ConstructPart.Core : part == ConstructPart.Joints;
    }
    internal readonly struct AugmentRoll
    {
        internal readonly GolemAugment Def;
        internal readonly int Tier;
        internal readonly string Binding;
        internal AugmentRoll(GolemAugment def, int tier, string binding = "") { Def = def; Tier = tier; Binding = binding; }
        internal FormBuild Build => new(Def.Id == "compact", Tier);
        internal string Text => Def.ChangesSize ? $"<color=#{GolemAugments.Colors[Tier - 1]}>{Def.Name} {Tier}</color>  {Build.Description}" : Def.Id=="wellknit" ? Def.Name + "  " + Def.Effect : Def.Id=="extramodule" ? (Tier==2 ? "<color=#FFD700>Gilded Extra Module</color>  +2 module slots" : "Extra Module  +1 module slot") : $"<color=#{GolemAugments.Colors[Tier - 1]}>{Def.Name} {Tier}</color>  +{Def.Values[Tier - 1]:0.##}{(Def.Id == "attuned" ? " " + Binding : "%")} {Def.Effect}";
        internal string Code => Def.Id + ":" + Tier + (Binding.Length > 0 ? ":" + Binding : "");
    }
    internal static class GolemAugments
    {
        internal static readonly string[] Colors = { "959B9F", "72AA78", "6198D7", "A17ACB", "DDA64C", "DC8050", "D95E68" };
        internal static readonly GolemAugment[] All = {
            new GolemAugment("wellknit","Well Knit","Drops a kit retaining training on death. Core explosions scatter parts.",Affinity.Core,"1,1,1,1,1,1,1") { Weight=.2 },
            new GolemAugment("extramodule","Extra Module","module slots",Affinity.Form,"1,2,2,2,2,2,2") { Weight=.2 },
            new("compact", "Compact", "True size", Affinity.Form, "20,25,30,35,40,45,50"),
            new("massive", "Massive", "True size", Affinity.Form, "20,25,30,35,40,45,50"),
            new("reinforced", "Reinforced", "max HP", Affinity.Form, "5,10,20,35,50,75,100"),
            new("hardened", "Hardened", "armor", Affinity.Form, "4,8,16,25,40,60,80"),
            new("resilient", "Resilient", "Form wear reduction", Affinity.Form, "5,10,15,22,30,40,50"),
            new("anchored", "Anchored", "knockback resistance", Affinity.Form, "5,10,20,35,50,65,80"),
            new("tidewalker", "Tidewalker", "swim speed", Affinity.Form, "10,20,30,40,50,65,80"),
            new("powerful", "Powerful", "physical damage", Affinity.Form, "3,6,12,20,30,45,60"),
            new("surefooted", "Surefooted", "climbable grade and uphill speed recovery", Affinity.Joints, "10,20,30,40,50,60,75"),
            new("regroup", "Regroup", "catch-up speed beyond command range", Affinity.Joints, "5,10,15,20,25,30,35"),
            new("swift", "Swift", "movement speed", Affinity.Joints, "3,6,10,15,22,30,40"),
            new("rapid", "Rapid", "attack speed", Affinity.Joints, "3,6,10,15,20,30,40"),
            new("precise", "Precise", "critical chance", Affinity.Joints, "1,2,4,7,10,15,20"),
            new("lethal", "Lethal", "critical damage", Affinity.Joints, "5,10,20,35,50,75,100"),
            new("evasive", "Evasive", "dodge chance", Affinity.Joints, "1,2,4,6,9,12,15"),
            new("fluid", "Fluid", "Joint wear reduction", Affinity.Joints, "5,10,15,22,30,40,50"),
            new("empowered", "Empowered", "general damage", Affinity.Core, "4,8,15,25,40,60,80"),
            new("accelerated", "Accelerated", "Discharge cooldown reduction", Affinity.Core, "3,6,10,15,22,30,40"),
            new("stabilized", "Stabilized", "Core wear reduction", Affinity.Core, "5,10,15,22,30,40,50"),
            new("vampiric", "Vampiric", "life steal", Affinity.Core, "0.5,1,2,3,5,7.5,10"),
            new("attuned", "Attuned", "effective ranks", Affinity.Core, "1,2,3,4,5,6,7"),
            new("burning", "Burning", "fire damage", Affinity.Elemental, "3,6,12,20,35,50,75"),
            new("frozen", "Frozen", "frost damage", Affinity.Elemental, "3,6,12,20,35,50,75"),
            new("venomous", "Venomous", "poison damage", Affinity.Elemental, "3,6,12,20,35,50,75"),
            new("galvanic", "Galvanic", "lightning damage", Affinity.Elemental, "3,6,12,20,35,50,75"),
            new("spiritual", "Spiritual", "spirit damage", Affinity.Elemental, "3,6,12,20,35,50,75"),
            new("fireward", "Fireward", "fire resistance", Affinity.Elemental, "5,10,20,30,45,60,80"),
            new("frostward", "Frostward", "frost resistance", Affinity.Elemental, "5,10,20,30,45,60,80"),
            new("venomward", "Venomward", "poison resistance", Affinity.Elemental, "5,10,20,30,45,60,80"),
            new("stormward", "Stormward", "lightning resistance", Affinity.Elemental, "5,10,20,30,45,60,80"),
            new("spiritward", "Spiritward", "spirit resistance", Affinity.Elemental, "5,10,20,30,45,60,80"),
        };
        internal const string CraftedKey = "KC.Golem.LuckyCraft";
        internal const string Key = "KC.Golem.Augments.v1";
        internal static string KeyFor(ConstructPart part) => Key + "." + (int)part;
        internal static string Read(ItemDrop.ItemData item, string key = Key) =>
            item != null && item.m_customData.TryGetValue(key, out var code) ? code : "";
        internal static void Write(ItemDrop.ItemData item, string code, string key = Key)
        {
            if (string.IsNullOrEmpty(code)) item.m_customData.Remove(key);
            else item.m_customData[key] = code;
        }
        internal static bool Decode(string code, out List<AugmentRoll> rolls)
        {
            rolls = new();
            if (string.IsNullOrEmpty(code)) return true;
            if (code.Length > 240) return false;
            foreach (var entry in code.Split(';'))
            {
                var bits = entry.Split(':');
                var def = All.FirstOrDefault(d => d.Id == bits[0]);
                if (def == null || rolls.Count == 5 || rolls.Any(r => r.Def == def || def.ChangesSize && r.Def.ChangesSize) || bits.Length != (def.Id == "attuned" ? 3 : 2)
                    || !int.TryParse(bits[1], NumberStyles.None, CultureInfo.InvariantCulture, out int tier) || tier < 1 || tier > 7 || def.Id=="wellknit" && tier!=1 || def.Id=="extramodule" && tier>2
                    || bits.Length == 3 && bits[2] != "Discharge" && bits[2] != "DefenseMode") return false;
                rolls.Add(new(def, tier, bits.Length == 3 ? bits[2] : ""));
            }
            return true;
        }
        internal static string KitPreview(ConstructMaterials spec, ItemDrop.ItemData kit = null, ConstructAssembly.PartInput[] inputs = null)
        {
            var damage = new Dictionary<string,float>();
            var active = new bool[3];
            var condition = kit == null ? UnityEngine.Vector3.one : ConstructAssembly.KitCondition(kit);
            int missing = kit == null ? 0 : ConstructAssembly.KitMissing(kit);
            foreach (var part in ConstructAssembly.Parts)
            {
                int i=(int)part;
                var item=kit ?? inputs[i].Item;
                active[i] = kit != null ? condition[i]>0 && (missing & (1<<i))==0
                    : item==null || ConstructAssembly.PartCondition(item)>0;
                if (!active[i] || !Decode(Read(item,kit==null ? Key : KeyFor(part)),out var rolls)) continue;
                foreach (var roll in rolls)
                {
                    string key=roll.Def.Effect;
                    if (roll.Def.Pool==Affinity.Elemental && !key.EndsWith(" resistance",StringComparison.Ordinal)) key="bonus "+key;
                    if (!DamageSections.Typed(key)) continue;
                    damage.TryGetValue(key,out float value);
                    damage[key]=value+(float)roll.Def.Values[roll.Tier-1]/100f;
                }
            }
            return spec.KitPreview(damage,(float)AugmentBalance.ResistCap,active[0],active[1],active[2]);
        }

        internal static string Describe(string code) => Decode(code, out var rolls)
            ? string.Join("\n", rolls.Select(r => r.Def.Pool==Affinity.Elemental || r.Def.Id=="powerful"
                ? (r.Def.Id.EndsWith("ward",StringComparison.Ordinal) ? "Damage Resistances" : "Damage Bonuses")
                    + " · " + r.Def.Name + " " + r.Tier + " · " + GolemStatText.Percent(r.Def.Effect,(float)r.Def.Values[r.Tier-1]/100f)
                : r.Text)) : "Unrecognized augment data";
        internal static string Details(string code)
        {
            string text = Describe(code);
            return text.Length == 0 ? "" : "\n" + text;
        }
        internal static string KitDetails(ItemDrop.ItemData kit) => string.Concat(ConstructAssembly.Parts.Select(part =>
        {
            string value = Details(Read(kit, KeyFor(part)));
            return value.Length == 0 ? "" : "\n" + ConstructAssembly.Label(part) + value;
        }));
        internal static int Pick(double[] weights, Random rng)
        {
            double ticket = rng.NextDouble() * weights.Sum();
            for (int i = 0; i < weights.Length; ++i) if ((ticket -= weights[i]) < 0) return i;
            return Array.FindLastIndex(weights, w => w > 0);
        }
        private static readonly Random fabricationRandom = new Random();
        internal static string Fabricate(ConstructPart part, Player player)
        {
            double rank = PlayerClasses.RuneRank(GameAccess.Data(player));
            return fabricationRandom.NextDouble() < AugmentBalance.LuckyChance(rank)
                && Generate(part,"",AugmentOperation.Augment,-1,fabricationRandom,out var code,rank) ? code : "";
        }
        internal const double GildedChance = .05;
        internal static double[] TierWeights(double runeRank) =>
            AugmentBalance.Tiers.Select((w,i) => i==0 ? w : w*(1+AugmentBalance.Bonus(runeRank,AugmentBalance.TierBonus))).ToArray();
        internal static GolemAugment[] Eligible(ConstructPart part, IReadOnlyList<AugmentRoll> rolls) =>
            All.Where(d => d.Weight > 0
                && (d.Id is not ("regroup" or "surefooted") || part == ConstructPart.Joints)
                && (d.Id != "wellknit" || part == ConstructPart.Core)
                && (d.Id is not ("extramodule" or "tidewalker") && !d.ChangesSize || part == ConstructPart.Chassis)
                && !rolls.Any(r => r.Def == d || d.ChangesSize && r.Def.ChangesSize)).ToArray();

        internal static bool Generate(ConstructPart part, string before, AugmentOperation op, int index, Random rng, out string after, double runeRank = 0)
        {
            after = before;
            if (!Decode(before, out var rolls) || part != ConstructPart.Chassis && rolls.Any(r => r.Def.ChangesSize) || AugmentBalance.Cost(op, rolls.Count) < 0) return false;
            var tiers = TierWeights(runeRank);
            if (op == AugmentOperation.Refine)
            {
                if ((uint)index >= rolls.Count) return false;
                var old = rolls[index];
                if (old.Def.Id=="wellknit") return false;
                rolls[index] = new(old.Def, Quality(old.Def), old.Binding);
            }
            else
            {
                if (op != AugmentOperation.Additional) rolls.Clear();
                int count = op == AugmentOperation.Additional ? 1 : 1 + Pick(AugmentBalance.Counts.Take(AugmentBalance.Max).ToArray(), rng);
                while (count-- > 0)
                {
                    bool native = rng.NextDouble() < AugmentBalance.Native;
                    var eligible = Eligible(part, rolls);
                    var pool = eligible.Where(d => d.Native(part) == native).ToArray();
                    if (pool.Length == 0) pool = eligible;
                    if (pool.Length == 0) return false;
                    var def = pool[Pick(pool.Select(d => d.Weight).ToArray(), rng)];
                    rolls.Add(new(def, Quality(def), def.Id == "attuned" ? (rng.Next(2) == 0 ? "Discharge" : "DefenseMode") : ""));
                }
            }
            int Quality(GolemAugment def) => def.Id=="wellknit" ? 1 : def.Id=="extramodule" ? (rng.NextDouble()<GildedChance ? 2 : 1) : 1+Pick(tiers,rng);
            after = string.Join(";", rolls.Select(r => r.Code));
            return true;
        }
    }
}
