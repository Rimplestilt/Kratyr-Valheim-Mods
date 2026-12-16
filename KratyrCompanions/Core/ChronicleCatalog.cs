using System;
using System.Linq;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace Kratyr.Companions
{
	internal enum MedalRank { Bronze=1, Silver, Gold, Platinum, Legendary, Mythic }
	internal readonly struct MedalStage
	{
		internal readonly MedalRank Rank;
		internal readonly long Goal;
		internal readonly int? RewardOverride;
		internal int Points => RewardOverride ?? Standard(Rank);
		internal static int Standard(MedalRank rank) => rank switch
		{
			MedalRank.Bronze=>20, MedalRank.Silver=>50, MedalRank.Gold=>100,
			MedalRank.Platinum=>200, MedalRank.Legendary=>500, MedalRank.Mythic=>1000,
			_=>throw new ArgumentOutOfRangeException(nameof(rank))
		};
		internal MedalStage(MedalRank rank,long goal,int? reward=null) { Rank=rank; Goal=goal; RewardOverride=reward; }
	}

	internal sealed class ChronicleTrack
	{
		internal const int Version = 2;
		internal readonly string Id, Category, Metric, Title, Objective, TitleKey, ObjectiveKey, DescriptionKey, IconKey;
		internal readonly ReadOnlyCollection<long> Thresholds;
		internal readonly ReadOnlyCollection<MedalStage> Stages;
		internal readonly string Topic, Affiliation;
		internal bool Deed => Stages.Count==1;
		internal bool Mythic => Stages[Stages.Count-1].Rank==MedalRank.Mythic;
		internal int CoreCount => Stages.Count==6 ? 5 : Stages.Count;
		internal int Rank(int ordinal) => ordinal==0 ? 0 : (int)Stages[ordinal-1].Rank;
		internal string StageId(int ordinal) => Id+"."+Stages[ordinal-1].Rank.ToString().ToLowerInvariant();
		internal ChronicleTrack(string id,string topic,string affiliation,string metric,string title,string objective,params MedalStage[] stages)
			: this(id,affiliation.Length==0 ? topic : affiliation,metric,title,objective,stages.Select(s=>s.Goal).ToArray())
		{
			Topic=topic; Affiliation=affiliation; Stages=Array.AsReadOnly(stages);
		}
		internal ChronicleTrack(string id, string category, string metric, string title, string objective, params long[] thresholds)
		{
			Id = id; Category = category; Metric = metric; Title = title; Objective = objective;
			string key = id.Replace('.', '_');
			TitleKey = "$kc_chronicle_" + key; ObjectiveKey = TitleKey + "_objective"; DescriptionKey = TitleKey + "_description"; IconKey = "chronicle_" + key;
			Topic = id switch
			{
				"care.time"=>"Journeys", "beast.rest" or "art.repair" or "warden.rations" or "warden.revive"=>"Care & Bonds",
				"art.dust" or "art.infusion" or "summoner.essence" or "summoner.recovery" or "beast.forage" or "warden.wood" or "warden.ore"=>"Resources",
				_ when category=="Combat" || id.EndsWith(".kills")=>"Combat",
				_ when category=="Relationships"=>"Care & Bonds",
				_ when category=="Taming"=>"Breeding & Riding",
				_ when category=="General" || id.EndsWith(".mastery") || id.EndsWith(".experience") || id is "summoner.summons" or "art.animate" or "beast.taming"=>"Fellowship",
				_=>"Service"
			};
			Affiliation=category is "Leadership" or "Summoner" or "Beastmaster" or "Warden" or "Artificer" ? category : "";
			if(id=="care.bond") thresholds=thresholds.Concat(new long[]{50}).ToArray();
			Thresholds = Array.AsReadOnly(thresholds);
			Stages=Array.AsReadOnly(thresholds.Select((goal,i)=>new MedalStage((MedalRank)(i+1),goal,i==5?750:OriginalReward(i+1))).ToArray());
		}
		internal string Criteria => Id switch
		{
			"deed.loan_max_bond"=>"Reach 100 personal Bond for the first time as the borrower after one hour of active travel and at least 10 new Bond above your previous best.",
			"loan.borrowed_bonded" or "loan.lender_bonded" or "mythic.loan_fellowship" or "mythic.lender_legacy" => Objective+". The borrower must reach 100 personal Bond for the first time after at least one hour of travel and 10 new Bond above their previous best.",
			"combat.boss_assists" or "deed.boss_assist"=>Objective+". Each qualifying contributor counts once, excluding the follower that landed the final blow.",
			"mythic.companion_gods" or "combat.boss_species" or "combat.boss_champion" or "mythic.four_bosses"=>Objective+". Eikthyr, the Elder, Bonemass, Moder, Yagluth, the Queen and Fader count.",
			"mythic.perfection_stone"=>Objective+". Finish assembly or install the final Tier 7 part. Receiving a completed kit does not qualify.",
			_=>Objective
		};
		internal string Extension => Id switch
		{
			"combat.single_veteran"=>"The Living Legend",
			"service.longest"=>"A Lifetime Together",
			"service.longest_travel"=>"The Grand Expedition",
			"combat.fourfold"=>"Master of the Four Hosts",
			"care.bond"=>"The Eternal Fellowship",
			_=>Title
		};
		internal string Quantity(double value, IFormatProvider culture)
		{
			if(ChronicleActivity.Scale(Metric)==3600) return value.ToString("N1",culture)+" h";
			if(Metric is "peak.travel" or "journey.shared_distance" or "journey.boat_distance" or "loan.borrowed_travel") return value.ToString("N2",culture)+" km";
			if (Metric == "relationship.active_companion_seconds") return (value / 3600d).ToString("N1", culture) + " h";
			if (Metric == "taming.mount_distance") return (value / 1000d).ToString("N1", culture) + " km";
			if (Metric.EndsWith("_hp_restored", StringComparison.Ordinal)) return value.ToString("N1", culture) + " HP";
			return value.ToString("N0", culture);
		}
		internal int ProposedEssence(int tier) => Stages[tier-1].Points;
		private int OriginalReward(int tier)
		{
			int[] band=Id switch
			{
				"combat.boss" or "care.bond" or "care.time" or "general.menagerie" or "combat.elite" or "general.four_paths" => exceptional,
				"general.fellowship" or "care.trust" or "care.revive" or "combat.starred" or "combat.rescue" or "combat.damage" or "combat.company" or "lead.mastery" or "summoner.mastery" or "beast.mastery" or "warden.mastery" or "art.mastery" or "art.animate" or "summoner.kills" or "beast.kills" or "warden.kills" or "art.kills" or "beast.treasure" or "warden.revive" or "general.extrapoints" or "care.devotion" => advanced,
				"care.nourish" or "care.heal" or "lead.call" or "lead.guard" or "summoner.ward" or "summoner.recovery" or "warden.rations" => everyday,
				_ => standard
			};
			return tier>=1 && tier<=5 && !Id.StartsWith("taming.",StringComparison.Ordinal)?band[tier-1]:0;
		}
		private static readonly int[] everyday={20,35,60,100,200},standard={30,50,100,150,300},advanced={40,70,125,225,400},exceptional={50,100,150,300,500};
		internal int Reached(double value)
		{
			int tier = 0;
			while (tier < Thresholds.Count && value >= Thresholds[tier]) tier++;
			return tier;
		}
		internal bool Valid()
		{
			if (string.IsNullOrWhiteSpace(Id) || string.IsNullOrWhiteSpace(Metric) || Thresholds.Count is < 1 or > 6 || Stages.Any(s=> (int)s.Rank<1 || (int)s.Rank>6 || s.Points<0) || !Stages.Select(s=>s.Rank).SequenceEqual(Stages.Select(s=>s.Rank).Distinct().OrderBy(x=>x))) return false;
			long previous = 0;
			foreach (long next in Thresholds) { if (next <= previous) return false; previous = next; }
			return true;
		}
	}

	internal static class ChronicleCatalog
	{
		internal static readonly ReadOnlyCollection<string> Tiers = Array.AsReadOnly(new[] { "Bronze", "Silver", "Gold", "Platinum", "Legendary", "Mythic" });
		internal static readonly ReadOnlyCollection<ChronicleTrack> Tracks;
		internal static readonly ReadOnlyCollection<string> Errors;
		private static readonly Dictionary<string, List<ChronicleTrack>> metrics = new(StringComparer.Ordinal);
		static ChronicleCatalog()
		{
			var candidates = new ChronicleTrack[] {
				new("general.four_paths", "General", "records.four_paths", "The Four Paths", "Highest level reached in all four specializations", 5, 10, 20, 40, 75),
				new("general.extrapoints", "General", "records.practice_points", "Beyond Mastery", "Earn extra ability points through practice", 1, 3, 8, 20, 50),
				new("care.devotion", "Relationships", "relationship.devotion", "True Devotion", "Reach maximum personal bond and owned trust with the same companions", 1, 3, 7, 15, 30),
				new("lead.experience", "Leadership", "class.leadership.xp_lifetime", "The Long Command", "Earn lifetime Leadership XP", 1000, 5000, 15000, 50000, 150000),
				new("summoner.experience", "Summoner", "class.summoner.xp_lifetime", "Scholar of Souls", "Earn lifetime Summoner XP", 1000, 5000, 15000, 50000, 150000),
				new("beast.experience", "Beastmaster", "class.beastmaster.xp_lifetime", "Student of the Wild", "Earn lifetime Beastmaster XP", 1000, 5000, 15000, 50000, 150000),
				new("warden.experience", "Warden", "class.warden.xp_lifetime", "Steward of the Realm", "Earn lifetime Warden XP", 1000, 5000, 15000, 50000, 150000),
				new("art.experience", "Artificer", "class.artificer.xp_lifetime", "The Endless Forge", "Earn lifetime Artificer XP", 1000, 5000, 15000, 50000, 150000),
				new("general.fellowship", "General", "creatures.owned_unique", "A Growing Fellowship", "Own unique companions over time", 10, 25, 75, 200, 500),
				new("general.menagerie", "General", "creatures.species_unique", "The Grand Menagerie", "Own distinct species", 3, 5, 8, 12, 20),
				new("general.claim", "General", "creatures.claimed_unique", "Sworn to Your Banner", "Claim unique creatures", 10, 25, 75, 200, 500),
				new("general.company", "General", "records.max_following", "The Long Company", "Highest simultaneous valid followers", 2, 4, 6, 8, 10),
				new("general.collection", "General", "records.max_claimed", "A Place for All", "Highest simultaneous claimed companions", 5, 10, 20, 40, 75),
				new("care.bond", "Relationships", "relationship.max_bonds_unique", "Beyond Loyalty", "Reach maximum personal bond with unique companions", 1, 3, 7, 15, 30),
				new("care.trust", "Relationships", "relationship.max_trust_unique", "Trusted by All", "Own unique companions observed reaching max trust", 2, 5, 10, 25, 50),
				new("care.nourish", "Relationships", "relationship.feeds", "The Well-Fed Pack", "Successfully provide feeding interactions", 25, 100, 250, 1000, 2500),
				new("care.heal", "Relationships", "relationship.hp_restored", "Hands of Mercy", "Restore effective companion HP by valid player actions", 500, 2500, 10000, 50000, 200000),
				new("care.revive", "Relationships", "lifecycle.revivals", "Against the Odds", "Revive companions through successful revival transitions", 2, 5, 15, 40, 100),
				new("care.time", "Relationships", "relationship.active_companion_seconds", "Side by Side", "Accumulate active companion-hours", 36000, 180000, 540000, 1800000, 5400000),
				new("combat.company", "Combat", "combat.kills", "A Force to Reckon With", "Credited follower kills", 100, 500, 2000, 10000, 25000),
				new("combat.starred", "Combat", "combat.kills_starred", "Starbreakers", "Credited starred-enemy kills", 20, 100, 300, 1000, 3000),
				new("combat.elite", "Combat", "combat.kills_elite", "Hunt the Mighty", "Defeat enemies with a confirmed Elite Creatures Reborn tier", 10, 50, 150, 500, 1500),
				new("combat.boss", "Combat", "combat.kills_boss", "Giants Fall", "Valid credited boss kills", 1, 3, 5, 10, 20),
				new("combat.damage", "Combat", "combat.effective_damage_dealt", "The Endless Onslaught", "Effective damage dealt by followers", 25000, 100000, 500000, 2500000, 10000000),
				new("combat.rescue", "Combat", "combat.player_revivals", "No One Left Behind", "Valid teammate revivals by followers", 1, 5, 15, 40, 100),
				new("lead.mastery", "Leadership", "class.leadership.highest_level", "Voice of Command", "Highest recorded Leadership level", 10, 25, 50, 75, 100),
				new("lead.call", "Leadership", "ability.call_follower.activations", "The Rallying Horn", "Successful Call Follower activations", 25, 100, 300, 1000, 2500),
				new("lead.guard", "Leadership", "ability.guardian.activations", "Beneath My Shield", "Successful Guardian activations", 10, 50, 150, 500, 1500),
				new("summoner.mastery", "Summoner", "class.summoner.highest_level", "Keeper of the Veil", "Highest recorded Summoner level", 10, 25, 50, 75, 100),
				new("summoner.summons", "Summoner", "creatures.summoned", "Through the Veil", "Successfully summon companions", 20, 50, 100, 500, 1000),
				new("summoner.kills", "Summoner", "class.summoner.kills", "Legion of Echoes", "Follower kills attributed to Summoner", 100, 500, 1500, 5000, 15000),
				new("summoner.essence", "Summoner", "essence.generated", "Soulkeeper", "Newly generated Soul Essence", 100, 500, 2000, 10000, 50000),
				new("summoner.recovery", "Summoner", "essence.recovered", "From Ash and Echo", "Valid Soul Essence recovered", 100, 500, 2000, 10000, 50000),
				new("summoner.ward", "Summoner", "ability.soul_ward.activations", "Veilward", "Successful Soul Ward activations or validated ward saves (choose explicit metric)", 10, 50, 150, 500, 1500),
				new("beast.mastery", "Beastmaster", "class.beastmaster.highest_level", "Heart of the Wild", "Highest recorded Beastmaster level", 10, 25, 50, 75, 100),
				new("beast.taming", "Beastmaster", "creatures.tamed", "Whisperer of the Wild", "Successfully personally tame creatures", 5, 20, 50, 150, 500),
				new("beast.kills", "Beastmaster", "class.beastmaster.kills", "The Unbroken Pack", "Follower kills attributed to Beastmaster", 100, 500, 1500, 5000, 15000),
				new("beast.rest", "Beastmaster", "beastmaster.rest_hp_restored", "A Moment of Peace", "Effective HP restored through Rest", 250, 1000, 5000, 25000, 100000),
				new("beast.treasure", "Beastmaster", "beastmaster.treasures_found", "Nose for Fortune", "Valid distinct treasure finds through Treasure Hunter", 3, 10, 25, 75, 200),
				new("beast.forage", "Beastmaster", "beastmaster.forage_items", "Gifts of the Forest", "Food item units actually gathered through Forage", 50, 200, 750, 2500, 10000),
				new("warden.mastery", "Warden", "class.warden.highest_level", "The Iron Standard", "Highest recorded Warden level", 10, 25, 50, 75, 100),
				new("warden.kills", "Warden", "class.warden.kills", "The Iron Company", "Follower kills attributed to Warden", 100, 500, 1500, 5000, 15000),
				new("warden.work", "Warden", "warden.work_jobs_completed", "Hands That Build", "Completed Work Detail jobs", 25, 100, 300, 1000, 3000),
				new("warden.wood", "Warden", "warden.harvest_wood_units", "Lords of Timber", "Units of genuine wood harvested through work", 100, 500, 2000, 10000, 50000),
				new("warden.ore", "Warden", "warden.harvest_ore_units", "Below the Mountain", "Units of ore harvested through work", 50, 250, 1000, 5000, 20000),
				new("warden.haul", "Warden", "warden.haul_items", "Bearers of Burden", "Item units accepted into Haul cargo", 100, 500, 2000, 10000, 50000),
				new("warden.stockpile", "Warden", "warden.stockpile_items", "Halls of Plenty", "Item units accepted into a chest through Stockpile", 100, 500, 2000, 10000, 50000),
				new("warden.rations", "Warden", "warden.rations_consumed", "The Quartermaster", "Rations actually consumed through Rations", 25, 100, 300, 1000, 3000),
				new("warden.revive", "Warden", "warden.revivals", "Duty Beyond the Grave", "Successful revivals through Revival Duty", 1, 5, 15, 40, 100),
				new("art.mastery", "Artificer", "class.artificer.highest_level", "Master of Constructs", "Highest recorded Artificer level", 10, 25, 50, 75, 100),
				new("art.animate", "Artificer", "creatures.animated", "Stonewright's Legacy", "Successful qualifying golem animations", 20, 50, 100, 500, 1000),
				new("art.kills", "Artificer", "class.artificer.kills", "The Stone Legion", "Follower kills attributed to Artificer", 100, 500, 1500, 5000, 15000),
				new("art.dust", "Artificer", "dust.generated", "The Anima Alchemist", "Newly generated Anima Dust", 100, 500, 2000, 10000, 50000),
				new("art.infusion", "Artificer", "artificer.core_infusions", "Heart of Stone", "Successful core infusion events", 10, 50, 150, 500, 1000),
				new("art.modules", "Artificer", "artificer.modules_crafted", "The Runeforge", "Actual modules crafted", 5, 20, 50, 150, 500),
				new("art.repair", "Artificer", "artificer.repair_hp_restored", "Made Whole Again", "Effective golem HP restored by repairs", 500, 2500, 10000, 50000, 200000),
				new("taming.breeder", "Taming", "taming.births", "Generations of the Wild", "Verified successful owned births", 5, 20, 50, 150, 500),
				new("taming.hatch", "Taming", "taming.eggs_hatched", "Shells of Promise", "Verified hatched eggs", 5, 20, 50, 150, 500),
				new("taming.rider", "Taming", "taming.mount_distance", "Across the Realms", "Valid distance traveled while mounted, km", 5000, 25000, 100000, 500000, 1500000),
			};
			var ids = new HashSet<string>(StringComparer.Ordinal);
			var tracks = new List<ChronicleTrack>();
			var errors = new List<string>();
			foreach (var track in candidates.Concat(GrandMilestones.Definitions()))
			{
				if (!track.Valid() || !ids.Add(track.Id)) { errors.Add(track.Id); continue; }
				tracks.Add(track);
				if (!ChronicleMetrics.Supports(track.Metric)) continue;
				if (!metrics.TryGetValue(track.Metric, out var group)) metrics.Add(track.Metric, group = new());
				group.Add(track);
			}
			Tracks = tracks.AsReadOnly(); Errors = errors.AsReadOnly();
		}
		internal static IReadOnlyList<ChronicleTrack> Subscribers(string key) =>
			metrics.TryGetValue(key, out var tracks) ? tracks : Array.Empty<ChronicleTrack>();
	}
}
