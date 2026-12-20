using System;
using System.Collections.Generic;

namespace Kratyr.Companions
{
	// Only metrics with a committed source appear here. Unknown keys have no value.
	[Flags]
	internal enum ChronicleSources { Recording = 1, Claims = 2, Summons = 4, Classes = 8, Constructs = 16, Abilities = 32, Care = 64, Revival = 128, Recovery = 256, Elites = 512, Host = 1024, Training = 2048, Natural = 4096, Multiplayer = 8192, Episodes = 16384, Cap100 = 32768 }

	internal static class ChronicleMetrics
	{
		private static readonly string[] factKeys = new string[(int)ChronicleFact.BondedStudent + 1];
		internal static readonly string[] XpKeys = new string[ChronicleRecord.Classes];
		internal static readonly string[] BestKeys = new string[ChronicleRecord.Classes];
		internal static string FactKey(int index) => factKeys[index];
		internal static bool Supports(string key) => key != null && readers.ContainsKey(key);
		private static readonly Dictionary<string, Func<ChronicleSnapshot, double>> readers = Build();
		private static Dictionary<string, Func<ChronicleSnapshot, double>> Build()
		{
			var result = new Dictionary<string, Func<ChronicleSnapshot, double>>(StringComparer.Ordinal);
			void Fact(string key, ChronicleFact fact) { factKeys[(int)fact] = key; result.Add(key, s => s.Count(fact)); }
			Fact("general.summon_species",ChronicleFact.SummonForms);
			Fact("general.tamed_species",ChronicleFact.TameForms);
			Fact("care.kinship",ChronicleFact.BondForms);
			Fact("journey.portal_species",ChronicleFact.PortalForms);
			Fact("general.mixed_rosters",ChronicleFact.ServiceForms);
			Fact("general.warden_species",ChronicleFact.WardenForms);
			Fact("general.construct_species",ChronicleFact.Designs);
			Fact("art.inventor",ChronicleFact.Modules);
			Fact("training.trained_unique5",ChronicleFact.Level5);
			Fact("training.trained_unique15",ChronicleFact.Level15);
			Fact("mythic.veteran_trainer",ChronicleFact.Level30);
			Fact("training.trained_constructs",ChronicleFact.Golem10);
			Fact("training.attribute_specialists",ChronicleFact.Natural25);
			Fact("training.balanced",ChronicleFact.Balanced);
			Fact("training.bonded_students",ChronicleFact.BondedStudent);
			Fact("creatures.owned_unique", ChronicleFact.Owned);
			Fact("creatures.claimed_unique", ChronicleFact.Claimed);
			Fact("creatures.borrowed_unique", ChronicleFact.Borrowed);
			Fact("creatures.tamed", ChronicleFact.Tamed);
			Fact("creatures.summoned", ChronicleFact.Summoned);
			Fact("creatures.animated", ChronicleFact.Animated);
			Fact("relationship.max_trust_unique", ChronicleFact.MaxTrust);
			Fact("relationship.max_bonds_unique", ChronicleFact.MaxBond);
			Fact("lifecycle.loss_notices", ChronicleFact.Loss);
			Fact("lifecycle.permanent_deaths", ChronicleFact.Death);
			Fact("lifecycle.expired", ChronicleFact.Expired);
			Fact("lifecycle.recalled", ChronicleFact.Recalled);
			Fact("lifecycle.subsumed", ChronicleFact.Subsumed);
			Fact("lifecycle.reclaimed_unique", ChronicleFact.Reclaimed);
			result.Add("records.master_paths",s=>Math.Min(s.Best(4),Math.Min(Math.Min(s.Best(0),s.Best(1)),Math.Min(s.Best(2),s.Best(3)))));
			result.Add("records.boss_each",s=>BossClasses(s.Activity));
			result.Add("combat.fourfold",s=>Math.Min(Math.Min(s.Activity(0),s.Activity(1)),Math.Min(s.Activity(2),s.Activity(3))));
			result.Add("records.four_paths",s=>Math.Min(Math.Min(s.Best(0),s.Best(1)),Math.Min(s.Best(2),s.Best(3))));
			result.Add("records.practice_points",s=>(long)s.PracticePoints(0)+s.PracticePoints(1)+s.PracticePoints(2)+s.PracticePoints(3)+s.PracticePoints(4));
			result.Add("relationship.devotion",s=>s.Devoted);
			result.Add("creatures.species_unique", s => s.Species);
			var classes = new[] { "summoner", "beastmaster", "warden", "artificer", "leadership" };
			for (int i = 0; i < classes.Length; i++)
			{
				int branch = i;
				string prefix = "class." + classes[i] + ".";
				XpKeys[i]=prefix+"xp_lifetime";
				result.Add(XpKeys[i], s => s.Experience(branch));
				BestKeys[branch] = prefix + "highest_level";
				result.Add(BestKeys[branch], s => s.Best(branch));
				result.Add(prefix + "extra_points_lifetime", s => s.PracticePoints(branch));
				result.Add(prefix + "purchased_points_lifetime", s => s.PurchasedPoints(branch));
				result.Add(prefix + "points_lifetime", s => (long)s.Best(branch) + s.PracticePoints(branch));
			}
			for (int i = 0; i < ChronicleActivity.Keys.Length; i++)
			{
				int id = i;
				string key = ChronicleActivity.Keys[id];
				result.Add(key, s => ChronicleActivity.Value(id,s.Activity(id)));
			}
			result.Add("combat.kills", s => (double)s.Activity(0) + s.Activity(1) + s.Activity(2) + s.Activity(3) + s.Activity(4));
			return result;
		}
		internal static readonly string[] BossKeys={"summoner.veilbreakers","beast.wild_vanguard","warden.iron_vanguard","art.titans_end"};
		internal static int BossClasses(Func<int,long> count)
		{
			foreach(var key in BossKeys) if(count(ChronicleActivity.Id(key))==0) return 0;
			return 1;
		}
		internal static bool Available(string key, ChronicleSources available)
		{
			return Supports(key) && (Required(key) & ~available) == 0;
		}
		internal static ChronicleSources Required(string key)
		{
			var required = ChronicleSources.Recording;
			if(key is "records.four_paths" or "records.master_paths" or "combat.fourfold" or "deed.all_classes") required |= ChronicleSources.Classes | ChronicleSources.Constructs;
			if(key is "peak.augment" or "mythic.perfection_stone" or "deed.first_dust_training") required |= ChronicleSources.Constructs;
			if(key is "peak.training" or "deed.first_point" or "deed.first_upgrade" or "deed.first_dust_training") required |= ChronicleSources.Training;
			if(key=="deed.summon_transfer") required |= ChronicleSources.Claims | ChronicleSources.Summons | ChronicleSources.Host | ChronicleSources.Multiplayer;
			if(key.StartsWith("loan.",StringComparison.Ordinal) || key is "peak.loan" or "general.borrowed_service" or "deed.first_loan" or "deed.first_lend" or "deed.return_loan" or "deed.transfer_ownership" or "mythic.loan_fellowship" or "mythic.lender_legacy" or "deed.lent_boss") required|=ChronicleSources.Claims | ChronicleSources.Host | ChronicleSources.Multiplayer;
			if(key is "deed.all_classes" or "mythic.fellowship_victory" or "records.boss_each") required|=ChronicleSources.Constructs | ChronicleSources.Summons;
			if(key is "art.titans_end") required|=ChronicleSources.Constructs;
			if(key is "summoner.veilbreakers") required|=ChronicleSources.Summons;
			if(Array.IndexOf(BossKeys,key)>=0 || key is "lead.united_front" or "records.boss_each" or "mythic.fellowship_victory") required|=ChronicleSources.Classes | ChronicleSources.Host;
			if(key=="peak.natural") required |= ChronicleSources.Natural;
			if(key=="deed.first_dust_training") required |= ChronicleSources.Recovery;
			if(key is "loan.borrowed_bonded" or "loan.lender_bonded" or "mythic.loan_fellowship" or "mythic.lender_legacy") required|=ChronicleSources.Care;
			if(key is "peak.hours" or "peak.travel" or "service.veteran_company" or "journey.shared_distance" or "journey.boat_distance" or "deed.first_portal") required|=ChronicleSources.Host;
			if(key=="relationship.devotion") required |= ChronicleSources.Host;
			if(key is "peak.kills" or "peak.elites" or "peak.bosses" or "peak.expedition" or "art.stone_army" or "summoner.spectral_veterans" or "care.bonded_veterans" or "mythic.companion_gods" || key.StartsWith("mask.",StringComparison.Ordinal)) required|=ChronicleSources.Host;
			if(key is "peak.expedition" or "care.bonded_veterans") required|=ChronicleSources.Care;
			if(key is "training.trained_unique5" or "training.trained_unique15" or "training.trained_constructs" or "training.bonded_students" or "mythic.veteran_trainer") required|=ChronicleSources.Training;
			if(key is "training.attribute_specialists" or "training.balanced") required|=ChronicleSources.Natural;
			if(key is "general.construct_species" or "art.inventor" or "training.trained_constructs") required|=ChronicleSources.Constructs;
			if(key is "care.kinship" or "training.bonded_students") required|=ChronicleSources.Care;
			if(key=="general.summon_species") required|=ChronicleSources.Summons;
			if(key=="general.warden_species") required|=ChronicleSources.Claims | ChronicleSources.Classes;
			if(key is "journey.portal_species" or "general.summon_species" or "general.tamed_species" or "general.mixed_rosters" or "general.warden_species") required|=ChronicleSources.Host;
			if(key=="peak.beast") required|=ChronicleSources.Training | ChronicleSources.Classes;
			if(key is "mythic.natural_paragon" or "peak.natural") required|=ChronicleSources.Natural | ChronicleSources.Cap100;
			if(key is "care.good_company" or "care.console_effect") required|=ChronicleSources.Care | ChronicleSources.Episodes;
			if(key=="care.console_effect") required|=ChronicleSources.Abilities;
			if(key is "lead.enraged_victories" or "art.overdrive_victories" or "warden.rally_victories") required|=ChronicleSources.Host | ChronicleSources.Abilities;
			if(key=="art.overdrive_victories") required|=ChronicleSources.Constructs;
			if(key=="beast.blood_pack") required|=ChronicleSources.Host | ChronicleSources.Classes;
			if(key is "art.stone_army" or "mask.four") required|=ChronicleSources.Constructs;
			if(key is "summoner.spectral_veterans" or "mask.four") required|=ChronicleSources.Summons;
			if (key is "combat.kills_elite" or "peak.elites") required |= ChronicleSources.Elites;
			if (key.StartsWith("combat.", StringComparison.Ordinal) || key.EndsWith(".kills", StringComparison.Ordinal)
				|| key.StartsWith("essence.", StringComparison.Ordinal) || key.StartsWith("dust.", StringComparison.Ordinal)
				|| key.StartsWith("creatures.", StringComparison.Ordinal) || key == "relationship.max_bonds_unique" || key == "relationship.max_trust_unique"
				|| key.StartsWith("lifecycle.", StringComparison.Ordinal) && key != "lifecycle.reclaimed_unique"
				|| key == "warden.revivals" || key.StartsWith("ability.", StringComparison.Ordinal) && !key.StartsWith("ability.conditioning.", StringComparison.Ordinal))
				required |= ChronicleSources.Host;
			if (key == "creatures.claimed_unique" || key == "creatures.borrowed_unique") required |= ChronicleSources.Claims;
			if (key == "creatures.summoned" || key == "class.summoner.kills") required |= ChronicleSources.Summons;
			if (key.StartsWith("class.", StringComparison.Ordinal) && !key.StartsWith("class.leadership.", StringComparison.Ordinal)
				|| key.StartsWith("combat.kills", StringComparison.Ordinal)) required |= ChronicleSources.Classes;
			if (key.StartsWith("artificer.", StringComparison.Ordinal) || key == "creatures.animated" || key == "class.artificer.kills") required |= ChronicleSources.Constructs;
			if (key.StartsWith("ability.", StringComparison.Ordinal) || key.StartsWith("warden.", StringComparison.Ordinal)
				|| key.StartsWith("beastmaster.", StringComparison.Ordinal) || key == "combat.player_revivals") required |= ChronicleSources.Abilities;
			if (key.StartsWith("relationship.", StringComparison.Ordinal)) required |= ChronicleSources.Care;
			if (key == "lifecycle.revivals") required |= ChronicleSources.Revival;
			if (key.EndsWith(".recovered", StringComparison.Ordinal)) required |= ChronicleSources.Recovery;
			return required;
		}

		internal static bool Describe(ChronicleSnapshot snapshot, string key, ChronicleSources sources,
			out (double Value, string Unit, string Measure, bool Available, long Since, bool HistoricalBaseline) metric)
		{
			metric = default;
			if (!TryRead(snapshot, key, out double value)) return false;
			bool baseline = key.StartsWith("class.", StringComparison.Ordinal) && !key.EndsWith(".kills", StringComparison.Ordinal)
				&& !key.EndsWith(".xp_lifetime", StringComparison.Ordinal);
			bool added = Array.IndexOf(ChronicleActivity.Keys, key) >= 0 || key == "combat.kills" || key == "relationship.max_trust_unique";
			string unit = key.EndsWith("_hp_restored", StringComparison.Ordinal) ? "HP"
				: key.StartsWith("essence.", StringComparison.Ordinal) ? "Soul Essence" : key.StartsWith("dust.", StringComparison.Ordinal) ? "Anima Dust"
				: key.EndsWith(".xp_lifetime", StringComparison.Ordinal) ? "XP" : key.Contains("points_lifetime") ? "points"
				: key.EndsWith(".highest_level", StringComparison.Ordinal) ? "levels" : "count";
			string measure = key.EndsWith("_unique", StringComparison.Ordinal) ? "distinct" : key.EndsWith(".highest_level", StringComparison.Ordinal) ? "maximum" : "total";
			metric = (value, unit, measure, Available(key, sources), added ? snapshot.ActivitySince : snapshot.Since.Ticks, baseline);
			return true;
		}
		internal static bool TryRead(ChronicleSnapshot snapshot, string key, out double value)
		{
			value = 0;
			if (snapshot == null || key == null || !readers.TryGetValue(key, out var read)) return false;
			value = read(snapshot);
			return true;
		}
	}
}
