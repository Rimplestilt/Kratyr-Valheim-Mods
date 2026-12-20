using System;
using System.Collections.Generic;

namespace Kratyr.Companions
{
	internal enum StarPricing { Off, PerStar, FullFive }

	internal sealed class CommandCosts
	{
		internal readonly Dictionary<int, int> Prices = new Dictionary<int, int>();
		internal int Version { get; private set; }
		private readonly HashSet<int> variants = new HashSet<int>();
		private readonly HashSet<int> unknown = new HashSet<int>();

		internal CommandCosts(IEnumerable<string> overrides)
		{
			void Add(int cost, string names)
			{
				foreach (string name in names.Split(' ')) Prices[name.GetStableHashCode()] = cost;
			}
			Add(1, "KC_Construct_Blob KC_Construct_Seal BMP_ArmoredSkellies KC_Construct_Skeleton KC_Construct_SkeletonArcher Skeleton SkeletonMage_TW Skeleton_Poison Skeleton_Friendly BMP_FierySlime_Friendly BMP_IcycleSlime_Friendly BMP_LightningSlime_Friendly BMP_ToxicSlime_Friendly Bat Bat_Swamp Blob BlobMorkMini Boar Deer Fox_TW Greydwarf Greyling Hare Hen KC_Construct_Boar KC_Construct_Greydwarf_Wood KC_Construct_Greyling KC_Construct_Neck Leech Neck Seal Sheep_TW Tick");
			Add(2, "KC_Construct_Wraith KC_Construct_BlobLava KC_Construct_Hatchling BlobElite BlobFrost BlobLava BlobTar Crawler_TW Deathsquito Draugr Draugr_Ranged ECP_GreydwarfSlinger EL_HelThrall Ghost GreydwarfMage_TW Greydwarf_Elite Greydwarf_Frozen Greydwarf_Shaman Greydwarf_Shaman_Frozen Hatchling KC_Construct_Draugr KC_Construct_Greydwarf_Elite KC_Construct_Greydwarf_Shaman KC_Construct_DraugrArcher KC_Construct_Surtling KC_Construct_Wolf Razorback_TW SA_BlueTurtle SA_Dolphin SA_GreenTurtle SA_LeatherbackSeaTurtle SA_RedTurtle SA_YellowTurtle Surtling Ulv Volture Wolf Wraith");
			Add(3, "KC_Construct_Bjorn KC_Construct_Asksvin KC_Construct_Moose KC_Construct_Troll KC_Construct_TrollRock KC_Construct_TrollLog KC_Construct_GoblinClub KC_Construct_GoblinTorch KC_Construct_GoblinSpear Asksvin BMP_BjornFriendly BMP_VileFriendly Bjorn BlobMork Charred_Archer Charred_Melee Charred_Twitcher Draugr_Elite Dverger DvergerMageFire DvergerMageIce DvergerMageSupport Elaking Fenring FenringMage_TW Fenring_Cultist Goblin GoblinArcher GoblinDeepNorth GoblinMage_TW KC_Construct_Charred_Archer KC_Construct_Charred_Melee KC_Construct_Draugr_Elite KC_Construct_Dverger KC_Construct_DvergerMageFire KC_Construct_DvergerMageIce KC_Construct_DvergerMageSupport KC_Construct_Elaking KC_Construct_Fenring KC_Construct_Goblin KC_Construct_Seeker Moose Prowler_TW RottingElk_TW SA_BlueShark SA_Crocodile SA_HammerHeadShark SA_HumboldtSquid SA_TigerShark SA_WhiteShark Seeker Unbjorn");
			Add(4, "Abomination Charred_Mage GoblinBrute GoblinShaman JotunWitch KC_Construct_Abomination KC_Construct_Charred_Mage KC_Construct_GoblinBrute KC_Construct_GoblinShaman KC_Construct_JotunWitch KC_Construct_Lox KC_Construct_StoneGolem KC_Construct_TrollFull KC_Construct_TrollFullRock KC_Construct_TrollFullLog Lox ObsidianGolem_TW SA_Orca Serpent Shark_TW StoneGolem SummonedGolem_TW Troll TrollFrost");
			Add(5, "KC_Construct_Gjall Barka BonemawSerpent ElakingMole FallenValkyrie Gjall JotunWarrior JotunWarriorDualWield KC_Construct_ElakingMole KC_Construct_JotunWarrior KC_Construct_Morgen KC_Construct_SeekerBrute Morgen Morgen_NonSleeping SeekerBrute");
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
			RefreshVersion();
		}

		// Resolve exactly one registered family edge. Exact overrides, including 2, always win.
		internal void RegisterVariants(IEnumerable<string> prefabs)
		{
			foreach (int id in variants) Prices.Remove(id);
			variants.Clear();
			unknown.Clear();
			foreach (string name in prefabs)
			{
				int split = name.IndexOf("_Variant_", StringComparison.Ordinal);
				if (split <= 0 || split + 9 >= name.Length || Prices.Count >= 4096) continue;
				int id = name.GetStableHashCode(), family = name.Substring(0, split).GetStableHashCode();
				if (Prices.ContainsKey(id) || variants.Contains(family) || !Prices.TryGetValue(family, out int price)) continue;
				Prices.Add(id, price);
				variants.Add(id);
			}
			RefreshVersion();
		}

		private void RefreshVersion()
		{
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

		internal static long Units(int price, int stars, StarPricing mode)
		{
			long rank = Math.Max(0, stars);
			return (long)Point * price + (mode == StarPricing.PerStar ? rank : mode == StarPricing.FullFive ? rank / 5 * Point : 0);
		}

		internal const int Point = 10;
		// Only the completed whole points count against the budget. Never round individual creatures.
		internal static bool Over(long spent, long budget) => budget >= 0 && spent - budget >= Point;

		internal static string Format(long units) => units % Point == 0 ? (units / Point).ToString()
			: (units / (decimal)Point).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);

		internal static bool Fits(int bodies, int cap, long spent, long budget, long cost)
			=> (cap < 0 || bodies < cap) && cost >= 0 && !Over(spent + cost, budget);
	}
}
