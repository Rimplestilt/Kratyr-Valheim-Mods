using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using BepInEx.Configuration;

namespace Kratyr.Companions
{
    internal static class AugmentBalance
    {
        private const string Section = "Golem Augmentation";
        private static readonly List<ConfigEntry<string>> entries = new();
        internal static double[] DvergrWeights = {1,1,1,1};
        internal static int Max = 5, Initial = 100, Replace = 200, Refine = 200;
        internal static int[] IntegrityCosts = { 1, 1, 2, 2 };
        internal static double Growth = 2, Native = .95, ToDust = .9, ToEssence = .9, Lucky, ResistCap = .90, CritMultiplier = 1.5, FormArmor = .05, DodgeCap = .60, WearCap = .90, CooldownCap = .80;
        internal static double[] Counts = { 82, 14, 3.5, .45, .05 }, Tiers = { 77, 15, 5, 2.4, .4, .15, .05 };
        // Size augments, Regroup and Surefooted have fixed tiers. Keep the positional multiplayer settings for existing augments stable.
        private static GolemAugment[] Tiered => GolemAugments.All.Where(d=>!d.ChangesSize && d.Id!="extramodule" && d.Id!="wellknit" && d.Id!="regroup" && d.Id!="surefooted").ToArray();
        internal static string Wire { get; private set; }
        internal static long Fingerprint { get; private set; }
        internal static int Generation { get; private set; }
        internal static double[] Numbers(string value, int count)
        {
            var bits = value.Split(',');
            if (bits.Length != count) return null;
            var values = new double[count];
            for (int i = 0; i < count; i++)
                if (!double.TryParse(bits[i], NumberStyles.Float, CultureInfo.InvariantCulture, out values[i])
                    || !(values[i] >= 0 && values[i] <= 1000000)) return null;
            return values;
        }
        internal static void Bind(ConfigFile config)
        {
            void Add(string key, string defaults, string description)
            {
                var e = config.Bind(Section, key, defaults, description);
                entries.Add(e);
                e.SettingChanged += (_, __) => { if (CompanionNetwork.IsHost) { Reload(); SoulEssence.SyncAugmentSettings(); } };
            }
            Add("Costs", "100,200,200,2", "Initial, full reroll, refinement, additional cost growth multiplier.");
            Add("CountWeights", "82,14,3.5,0.45,0.05", "Relative weights for one through five augments.");
            Add("TierWeights", "77,15,5,2.4,0.4,0.15,0.05", "Relative weights for tiers one through seven.");
            Add("AffinityAndLimits", "95,5,5,0", "Native weight, foreign weight, maximum slots (1-5), lucky craft percent.");
            Add("Conversion", "0.9,0.9", "Soul Essence to Dust and Dust to Soul Essence efficiencies.");
            Add("Caps", "90,60,90,80,1.5,5", "Elemental resistance, dodge, wear reduction and cooldown reduction caps in percent, then critical multiplier and base armor points per 100 Form HP.");
            Add("IntegrityCosts","1,1,2,2","Integrity spent on Augment, Reaugment, Refine and Additional.");
            foreach (var d in Tiered) Add(d.Name, "1," + d.Defaults, "Selection weight followed by seven tier values.");
            Add("RunesmithTierWeight","20,1","Higher-tier weight bonus percent at rank one and per extra rank.");
            Add("RunesmithDiscount","10,0.2","Dust discount percent at rank one and per extra rank.");
            Add("RunesmithLucky","1,0.2","Additional lucky craft chance percent at rank one and per extra rank.");
            Add("CoreFailureLossWeights","20,30,50","Relative destruction weights for Form, Joints and Core.");
            Add("SubclassEditing","100,0.1,0","Base Soul Essence fee, reduction per Leadership level, minimum fee.");
            Add("DvergrWeights","1,1,1,1","Relative Form weights for Rogue, Fire Mage, Frost Mage and Support Mage.");
            Reload();
        }
        internal static void Reload() => Apply(string.Join("|", entries.Select(e => e.Value)));
        internal static void Apply(string wire)
        {
            if (string.IsNullOrEmpty(wire) || wire.Length > 8192 || wire == Wire) return;
            var fields = wire.Split('|');
            var tiered=Tiered;
            int offset = 7 + tiered.Length;
            if (fields.Length != offset && fields.Length != offset+5 && fields.Length != offset+6) return;
            double[] Get(int i, int n, string fallback) => (i < fields.Length ? Numbers(fields[i], n) : null) ?? Numbers(fallback, n);
            IntegrityCosts = Get(6,4,"1,1,2,2").Select(v=>(int)Math.Min(100,v)).ToArray();
            var costs = Get(0, 4, "100,200,200,2");
            Initial = (int)Math.Max(1, costs[0]); Replace = (int)Math.Max(1, costs[1]); Refine = (int)Math.Max(1, costs[2]); Growth = Math.Max(1, costs[3]);
            var options = Get(3, 4, "95,5,5,0");
            Max = (int)Math.Min(5, Math.Max(1, options[2])); Lucky = Math.Min(100, options[3]) / 100;
            Native = options[0] + options[1] > 0 ? options[0] / (options[0] + options[1]) : .95;
            Counts = Get(1, 5, "82,14,3.5,.45,.05"); Tiers = Get(2, 7, "77,15,5,2.4,.4,.15,.05");
            if (Counts.Take(Max).Sum() == 0) Counts = Numbers("82,14,3.5,.45,.05", 5);
            if (Tiers.Sum() == 0) Tiers = Numbers("77,15,5,2.4,.4,.15,.05", 7);
            var rate = Get(4, 2, ".9,.9"); ToDust = Math.Min(1, rate[0]); ToEssence = Math.Min(1, rate[1]);
            var caps = Get(5, 6, "90,60,90,80,1.5,5");
            ResistCap = Math.Min(99, caps[0]) / 100; DodgeCap = Math.Min(95, caps[1]) / 100; WearCap = Math.Min(99, caps[2]) / 100;
            CooldownCap = Math.Min(95, caps[3]) / 100; FormArmor = Math.Min(1, caps[5] / 100); CritMultiplier = Math.Min(10, Math.Max(1, caps[4]));
            for (int i = 0; i < tiered.Length; i++)
            {
                var def = tiered[i]; var values = Get(i + 7, 8, "1," + def.Defaults);
                def.Weight = values[0]; def.Values = values.Skip(1).ToArray();
            }
            TierBonus = Get(offset,2,"20,1"); Discount = Get(offset+1,2,"10,.2"); CraftBonus = Get(offset+2,2,"1,.2");
            LossWeights = Get(offset+3,3,"20,30,50");
            if (LossWeights.Sum() == 0) LossWeights = new double[]{20,30,50};
            EditFee = Get(offset+4,3,"100,.1,0");
            using (var hash = System.Security.Cryptography.SHA256.Create())
                Fingerprint = BitConverter.ToInt64(hash.ComputeHash(System.Text.Encoding.UTF8.GetBytes(wire)), 0);
            DvergrWeights = Get(offset+5,4,"1,1,1,1");
            if (DvergrWeights.Sum() <= 0) DvergrWeights = new double[]{1,1,1,1};
            Wire = wire; Generation++;
        }
        internal static double[] TierBonus = {20,1}, Discount = {10,.2}, CraftBonus = {1,.2}, LossWeights = {20,30,50}, EditFee = {100,.1,0};
        internal static double Bonus(double rank, double[] values) => rank >= 1 ? (values[0] + (Math.Min(100,rank)-1)*values[1])/100 : 0;
        internal static double LuckyChance(double rank) => Math.Min(1,Lucky+Bonus(rank,CraftBonus));
        internal static int EditCost(int level) => (int)Math.Ceiling(Math.Max((decimal)EditFee[2], (decimal)EditFee[0]-Math.Max(0,level)*(decimal)EditFee[1]));
        internal static int Price(AugmentOperation op,int count,double rank)
        {
            int cost = Cost(op,count);
            return cost < 0 ? cost : (int)Math.Round(cost*(1-Math.Min(1,Bonus(rank,Discount))),MidpointRounding.AwayFromZero);
        }
        internal static int Convert(int amount, bool toDust) => amount <= 0 ? 0 : (int)Math.Floor(amount * (decimal)(toDust ? ToDust : ToEssence));
        internal static int Cost(AugmentOperation op, int count) => op switch
        {
            AugmentOperation.Augment when count == 0 => Initial,
            AugmentOperation.Reaugment when count > 0 => Replace,
            AugmentOperation.Refine when count > 0 => Refine,
            AugmentOperation.Additional when count > 0 && count < Max => (int)Math.Min(int.MaxValue, Math.Ceiling(Initial * Math.Pow(Growth, count))),
            _ => -1
        };
    }
}
