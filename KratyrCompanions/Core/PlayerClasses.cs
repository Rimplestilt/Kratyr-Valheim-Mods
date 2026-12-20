using System;
using System.Globalization;

namespace Kratyr.Companions
{
	internal enum Subclass { None, Conjurer, Soulweaver, Channeler, Trainer, Huntmaster, Ranger, Industrialist, Commander, Quartermaster, Tinkerer, Mechanist, Runesmith }

	internal static class PlayerClasses
	{
		internal static string Description(Subclass choice) => choice switch
		{
			Subclass.Conjurer => "−5% summon casting cost and cooldown. +5% summon damage and HP.",
			Subclass.Soulweaver => "+10% healing and sustain power and maximum summon time.",
			Subclass.Channeler => "+10% augmentation power and duration. +5% range.",
			Subclass.Trainer => "−25% taming time. +10% breeding and growth speed, bond and trust gains, and chance of positive and higher-ranked traits. −10% beast disobedience chance.",
			Subclass.Huntmaster => "+5% beast damage and attack speed. +10% Hunting and combat power. −5% combat ability cooldown.",
			Subclass.Ranger => "+5% movement and −5% fall damage for beasts and all mounts you ride. +10% mounted stamina efficiency and Explorer power and range.",
			Subclass.Industrialist => "+10% harvesting damage, work speed and work duration. +20% Haul weight capacity. −5% Labor cooldowns.",
			Subclass.Commander => "+5% Warden companion strength and HP. +10% stagger damage and Combat ability power. −10% chance to disobey.",
			Subclass.Quartermaster => "+10% healing, repair, Support range and Support power. −5% Support cooldowns.",
			Subclass.Tinkerer => "+10% crafted component durability and +5% component effectiveness. Each raw material unit has a 5% chance to be spared, up to 5% of each ingredient rounded up.",
			Subclass.Mechanist => "+5% golem movement, attack speed and HP. −10% component wear. +10% repair effectiveness, +25% oil duration and +10% operating mode bonuses.",
			Subclass.Runesmith => RuneDescription(1),
			_ => null
		};
		private static string RuneDescription(double rank) =>
			$"+{100*AugmentBalance.Bonus(rank,AugmentBalance.TierBonus):0.##}% higher-tier augment weights. -{100*Math.Min(1,AugmentBalance.Bonus(rank,AugmentBalance.Discount)):0.##}% Dust cost. +{100*Math.Min(1,AugmentBalance.Bonus(rank,AugmentBalance.CraftBonus)):0.##}% lucky fabrication chance.";
		internal static double RuneRank(ZDO data) => Has(data,Subclass.Runesmith) ? Math.Min(100,Math.Max(1,data.GetFloat("KC.Runesmith.Effective",1))) : 0;
		private static readonly string[,] descriptions = new string[(int)Subclass.Runesmith, SubclassRules.MaxRank + 1];
		internal static string RankedDescription(Subclass s, int rank)
		{
			if (s == Subclass.Runesmith) return RuneDescription(SubclassProgress.Read(Player.m_localPlayer,s));
			if (rank <= 1 || Description(s) == null) return Description(s);
			return descriptions[(int)s, rank] ??= System.Text.RegularExpressions.Regex.Replace(Description(s), @"\d+%", m =>
				(int.Parse(m.Value.TrimEnd('%')) * SubclassRules.Strength(rank)).ToString("0.##", CultureInfo.InvariantCulture) + "%");
		}
		internal const string SecondKey = "KratyrCompanions.SecondClass";
		internal const string SlotsKey = "KratyrCompanions.Subclasses";
		internal static int Slots(int level) => level >= 60 ? 3 : level >= 30 ? 2 : level >= 10 ? 1 : 0;
		private static int Saved(Player player, string key) => player && player.m_customData.TryGetValue(key, out var text)
			&& int.TryParse(text, out int value) ? value : 0;
		private static CompanionKind? Decode(int value) => value >= 1 && value <= 4 ? (CompanionKind?)(value - 1) : null;
		internal static CompanionKind? Second(Player p) => p && Leadership.Level(p) >= 100 ? Decode(Saved(p, SecondKey)) : null;
		internal static CompanionKind? Second(ZDO p) => p != null && !p.GetBool(ZDOVars.s_dead) && Leadership.Level(p) >= 100 ? Decode(p.GetInt(SecondKey)) : null;
		internal static Subclass At(Player p, int slot) => (Subclass)((Saved(p, SlotsKey) >> (4 * slot)) & 15);
		internal static bool Has(ZDO p, Subclass choice)
		{
			if (p == null || !CompanionNetwork.SpecializationEnabled) return false;
			int packed = SoulEssence.ConfirmedSlots(p);
			for (int i = 0; i < Slots(Leadership.Level(p)); i++)
				if (((packed >> (4 * i)) & 15) == (int)choice) return true;
			return false;
		}
		internal static int Packed(Player p) => Saved(p,SlotsKey);
		internal static void Accept(Player p,int packed)
		{
			if (!p || packed < 0) return;
			if (Packed(p)==packed) return;
			p.m_customData[SlotsKey] = packed.ToString(CultureInfo.InvariantCulture);
			Sync(p);
		}
		internal static int Pack(Subclass[] draft)
		{
			int value = 0;
			for (int i=0;i<draft.Length;i++) value |= (int)draft[i] << (4*i);
			return value;
		}
		internal static int Fee(int before,int after,int level)
		{
			for (int shift=0;shift<12;shift+=4)
				if (((before>>shift)&15)!=0 && (((before^after)>>shift)&15)!=0) return AugmentBalance.EditCost(level);
			return 0;
		}
		internal static bool ValidEdit(int before,int after,int level)
		{
			if ((uint)after>0xfff || after==before) return false;
			int seen=0;
			for(int i=0;i<3;i++)
			{
				int slot=(after>>(4*i))&15;
				if(i>=Slots(level))
				{
					if (slot!=((before>>(4*i))&15)) return false;
					continue;
				}
				if(slot==0) continue;
				if(slot>(int)Subclass.Runesmith || (seen&(1<<slot))!=0) return false;
				seen|=1<<slot;
			}
			return true;
		}
		internal static void Sync(Player p)
		{
			var data = GameAccess.Data(p);
			if (data?.IsOwner() != true) return;
			SubclassProgress.Sync(p, data);
			int second = Saved(p, SecondKey), packed = Saved(p, SlotsKey);
			if (data.GetBool("KC.SubclassEdit.Ready") && data.GetInt(SecondKey) == second && data.GetInt(SlotsKey) == packed) return;
			data.Set("KC.SubclassEdit.Ready",true);
			data.Set(SecondKey, second); data.Set(SlotsKey, packed);
			ZDOMan.instance?.ForceSendZDO(data.m_uid);
		}
	}
}
