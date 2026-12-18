using System;
using System.Collections.Generic;

namespace Kratyr.Companions
{
	internal sealed class CommandCosts
	{
		internal readonly Dictionary<int, int> Prices = new Dictionary<int, int>();
		internal readonly int Version;
		private readonly HashSet<int> unknown = new HashSet<int>();

		internal CommandCosts(IEnumerable<string> overrides)
		{
			void Add(int cost, string names)
			{
				foreach (string name in names.Split(' ')) Prices[name.GetStableHashCode()] = cost;
			}
			Add(1, "BMP_FierySlime_Friendly BMP_IcycleSlime_Friendly BMP_LightningSlime_Friendly BMP_ToxicSlime_Friendly Bat Bat_Swamp Blob BlobMorkMini Boar Deer Fox_TW Greydwarf Greyling Hare Hen KC_Construct_Boar KC_Construct_Greydwarf_Wood KC_Construct_Greyling KC_Construct_Neck Leech Neck Seal Sheep_TW Tick");
			Add(2, "BMP_ArmoredSkellies BlobElite BlobFrost BlobLava BlobTar Crawler_TW Deathsquito Draugr Draugr_Ranged ECP_GreydwarfSlinger EL_HelThrall Ghost GreydwarfMage_TW Greydwarf_Elite Greydwarf_Frozen Greydwarf_Shaman Greydwarf_Shaman_Frozen Hatchling KC_Construct_Draugr KC_Construct_Greydwarf_Elite KC_Construct_Greydwarf_Shaman KC_Construct_Skeleton KC_Construct_Surtling KC_Construct_Wolf Razorback_TW SA_BlueTurtle SA_Dolphin SA_GreenTurtle SA_LeatherbackSeaTurtle SA_RedTurtle SA_YellowTurtle Skeleton SkeletonMage_TW Skeleton_Poison Surtling Ulv Volture Wolf Wraith");
			Add(3, "Asksvin BMP_VileFriendly Bjorn BlobMork Charred_Archer Charred_Mage Charred_Melee Charred_Twitcher Draugr_Elite Dverger DvergerMageFire DvergerMageIce DvergerMageSupport Elaking Fenring FenringMage_TW Fenring_Cultist Goblin GoblinArcher GoblinDeepNorth GoblinMage_TW GoblinShaman JotunWitch KC_Construct_Charred_Archer KC_Construct_Charred_Mage KC_Construct_Charred_Melee KC_Construct_Draugr_Elite KC_Construct_Dverger KC_Construct_DvergerMageFire KC_Construct_DvergerMageIce KC_Construct_DvergerMageSupport KC_Construct_Elaking KC_Construct_Fenring KC_Construct_Goblin KC_Construct_GoblinShaman KC_Construct_JotunWitch KC_Construct_Seeker Moose Prowler_TW RottingElk_TW SA_BlueShark SA_Crocodile SA_HammerHeadShark SA_HumboldtSquid SA_TigerShark SA_WhiteShark Seeker Unbjorn");
			Add(4, "Abomination Barka BonemawSerpent ElakingMole FallenValkyrie Gjall GoblinBrute JotunWarrior JotunWarriorDualWield KC_Construct_Abomination KC_Construct_ElakingMole KC_Construct_GoblinBrute KC_Construct_JotunWarrior KC_Construct_Lox KC_Construct_Morgen KC_Construct_SeekerBrute KC_Construct_StoneGolem KC_Construct_Troll Lox Morgen Morgen_NonSleeping ObsidianGolem_TW SA_Orca SeekerBrute Serpent Shark_TW StoneGolem SummonedGolem_TW Troll TrollFrost");
			foreach (var raw in overrides)
			{
				var line = raw.Trim();
				if (line.Length == 0 || line.StartsWith("#")) continue;
				var parts = line.Split('=');
				if (parts.Length != 2 || string.IsNullOrWhiteSpace(parts[0])
					|| !int.TryParse(parts[1], out int cost) || cost < 1 || cost > 100)
					throw new FormatException("Expected Prefab=points (1 to 100).");
				Prices[parts[0].Trim().GetStableHashCode()] = cost;
			}
			if (Prices.Count > 4096) throw new FormatException("Too many command prices.");
			int hash = 1;
			foreach (var pair in Prices) hash = unchecked((hash * 31 + pair.Key) * 31 + pair.Value);
			Version = hash == 0 ? 1 : hash;
		}

		internal CommandCosts(int version) { Version = version; }

		internal int Get(int prefab, Action<int> missing = null)
		{
			if (Prices.TryGetValue(prefab, out var cost)) return cost;
			if (missing != null && unknown.Add(prefab)) missing(prefab);
			return 2;
		}

		internal static bool Fits(int bodies, int cap, int spent, int budget, int cost)
			=> (cap < 0 || bodies < cap) && (budget < 0 || cost <= budget - spent);
	}
}
