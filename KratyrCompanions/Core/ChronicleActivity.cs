using System;
using System.Collections.Generic;
using System.IO;

namespace Kratyr.Companions
{
	// Append new IDs. These indices are persisted in player records and world wallets.
	internal static class ChronicleActivity
	{
		internal static readonly string[] Keys = {
			"class.summoner.kills",
			"class.beastmaster.kills",
			"class.warden.kills",
			"class.artificer.kills",
			"class.unclassified.kills",
			"combat.kills_starred",
			"combat.kills_boss",
			"essence.recovered",
			"dust.recovered",
			"essence.spent",
			"dust.spent",
			"essence.converted_in",
			"dust.converted_in",
			"warden.revivals",
			"combat.player_revivals",
			"artificer.modules_crafted",
			"lifecycle.revivals",
			"warden.stockpile_items",
			"warden.haul_items",
			"ability.rest.activations",
			"ability.rest.targets",
			"ability.work_detail.activations",
			"ability.work_detail.targets",
			"ability.trailblaze.activations",
			"ability.trailblaze.targets",
			"ability.pack_hunt.activations",
			"ability.pack_hunt.targets",
			"ability.haul.activations",
			"ability.haul.targets",
			"ability.stockpile.activations",
			"ability.stockpile.targets",
			"ability.treasure_hunter.activations",
			"ability.treasure_hunter.targets",
			"ability.iron_climb.activations",
			"ability.iron_climb.targets",
			"ability.intimidate.activations",
			"ability.intimidate.targets",
			"ability.rally.activations",
			"ability.rally.targets",
			"ability.blood_scent.activations",
			"ability.blood_scent.targets",
			"ability.cripple.activations",
			"ability.cripple.targets",
			"ability.forage.activations",
			"ability.forage.targets",
			"ability.prevent_breeding.activations",
			"ability.prevent_breeding.targets",
			"ability.soul_link.activations",
			"ability.soul_link.targets",
			"ability.soul_ward.activations",
			"ability.soul_ward.targets",
			"ability.bind_circle.activations",
			"ability.bind_circle.targets",
			"ability.subsume.activations",
			"ability.subsume.targets",
			"ability.spirit_recall.activations",
			"ability.spirit_recall.targets",
			"ability.soulbond.activations",
			"ability.soulbond.targets",
			"ability.conduit.activations",
			"ability.conduit.targets",
			"ability.call_follower.activations",
			"ability.call_follower.targets",
			"ability.guardian.activations",
			"ability.guardian.targets",
			"beastmaster.forage_items",
			"beastmaster.rest_hp_restored",
			"artificer.repair_hp_restored",
			"relationship.feeds",
			"warden.rations_consumed",
			"combat.kills_elite",
			"artificer.core_infusions",
			"ability.hold.activations",
			"ability.hold.targets",
			"ability.sleep.activations",
			"ability.sleep.targets",
			"ability.clear_orders.activations",
			"ability.clear_orders.targets",
			"ability.enrage.activations",
			"ability.enrage.targets",
			"ability.regroup.activations",
			"ability.regroup.targets",
			"ability.focus_fire.activations",
			"ability.focus_fire.targets",
			"ability.console.activations",
			"ability.console.targets",
			"ability.conditioning.activations",
			"ability.conditioning.targets",
			"peak.training",
			"peak.natural",
			"peak.augment",
			"deed.rename",
			"deed.first_point",
			"deed.first_upgrade",
			"deed.first_dust_training",
			"mythic.perfection_stone",
			"deed.all_classes",
			"combat.boss_assists",
			"combat.shared_victory",
			"lead.united_front",
			"summoner.veilbreakers",
			"beast.wild_vanguard",
			"warden.iron_vanguard",
			"art.titans_end",
			"mythic.fellowship_victory",
			"loan.borrowed_boss",
			"deed.lent_boss",
			"journey.shared_distance",
			"journey.boat_distance",
			"deed.first_portal",
			"loan.borrowed_travel",
			"loan.borrowed_hours",
			"loan.lent_hours",
			"peak.loan",
			"peak.hours",
			"peak.travel",
			"service.veteran_company",
			"general.borrowed_service",
			"loan.lent_unique",
			"loan.returned_veterans",
			"loan.borrowed_bonded",
			"loan.lender_bonded",
			"deed.first_loan",
			"deed.first_lend",
			"deed.return_loan",
			"deed.transfer_ownership",
			"mythic.loan_fellowship",
			"mythic.lender_legacy",
			"peak.beast",
			"peak.kills",
			"peak.elites",
			"peak.bosses",
			"peak.expedition",
			"combat.old_guard",
			"art.stone_army",
			"summoner.spectral_veterans",
			"combat.warband",
			"care.bonded_veterans",
			"mask.boss",
			"mask.four",
			"mask.journey",
			"mask.combat",
			"mythic.companion_gods",
			"mythic.natural_paragon",
			"care.good_company",
			"care.console_effect",
			"beast.blood_pack",
			"lead.enraged_victories",
			"art.overdrive_victories",
			"warden.rally_victories",
			"deed.summon_transfer",
			"combat.squad"
		};
		private static readonly Dictionary<string, int> ids = Index();
		private static Dictionary<string, int> Index()
		{
			var result = new Dictionary<string, int>(StringComparer.Ordinal);
			for (int i = 0; i < Keys.Length; i++) result.Add(Keys[i], i);
			return result;
		}
		internal static double Scale(string key) => key switch
		{
			"peak.hours" or "peak.loan" or "loan.borrowed_hours" or "loan.lent_hours"=>3600d,
			"peak.travel" or "journey.shared_distance" or "journey.boat_distance" or "loan.borrowed_travel"=>1000d,
			_=>key.EndsWith("_hp_restored",StringComparison.Ordinal)?1000d:1d
		};
		internal static bool Mask(int id) => Keys[id].StartsWith("mask.",StringComparison.Ordinal);
		internal static int Bits(long mask)
		{
			int n=0;
			while(mask>0){mask&=mask-1;n++;}
			return n;
		}
		internal static double Value(int id,long total) => Mask(id)?Bits(total):total/Scale(Keys[id]);
		internal static bool Peak(int id) => Keys[id].StartsWith("peak.",StringComparison.Ordinal);
		internal static int Id(string key) => ids[key];
		internal static bool Valid(int id) => (uint)id < Keys.Length;
	}

	internal sealed class ChronicleActivityTotals
	{
		private readonly Dictionary<long, long[]> worlds = new();
		internal readonly long[] Totals = new long[ChronicleActivity.Keys.Length];
		internal static long Add(long previous, long amount) => amount > long.MaxValue - previous ? long.MaxValue : previous + amount;
		internal bool Accept(long world, int id, long total)
		{
			if (!ChronicleActivity.Valid(id) || total <= 0) return false;
			if (!worlds.TryGetValue(world, out var last)) worlds.Add(world, last = new long[Totals.Length]);
			if (total <= last[id]) return false;
			Totals[id] = ChronicleActivity.Mask(id) ? Totals[id]|total : ChronicleActivity.Peak(id) ? Math.Max(total,Totals[id]) : Add(Totals[id], total - last[id]);
			last[id] = total;
			return true;
		}
		internal bool Local(int id, long amount)
		{
			if (!ChronicleActivity.Valid(id) || amount <= 0) return false;
			if(ChronicleActivity.Peak(id)) return Accept(0,id,amount);
			return Accept(0, id, Add(worlds.TryGetValue(0, out var last) ? last[id] : 0, amount));
		}
		internal void Write(BinaryWriter writer)
		{
			writer.Write(worlds.Count);
			foreach (var pair in worlds)
			{
				writer.Write(pair.Key);
				int count = 0;
				foreach (long value in pair.Value) if (value != 0) count++;
				writer.Write(count);
				for (int i = 0; i < pair.Value.Length; i++)
					if (pair.Value[i] != 0) { writer.Write(i); writer.Write(pair.Value[i]); }
			}
		}
		internal bool Read(BinaryReader reader)
		{
			int n = reader.ReadInt32();
			if (n < 0 || n > (reader.BaseStream.Length - reader.BaseStream.Position) / 24) return false;
			for (int i = 0; i < n; i++)
			{
				long world = reader.ReadInt64();
				int count = reader.ReadInt32();
				if (worlds.ContainsKey(world) || count <= 0 || count > Totals.Length) return false;
				for (int j = 0; j < count; j++)
				{
					int id = reader.ReadInt32();
					long total = reader.ReadInt64();
					if (!ChronicleActivity.Valid(id) || total <= 0 || worlds.TryGetValue(world, out var row) && row[id] != 0 || !Accept(world, id, total)) return false;
				}
			}
			return true;
		}
	}
}
