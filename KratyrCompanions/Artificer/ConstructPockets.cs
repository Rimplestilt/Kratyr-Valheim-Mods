using System;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class ConstructPockets
	{
		internal const string Prefab = "KC_ConstructStorageModule";
		internal const int MaxTier = AbilityProgression.MaximumCargoSlots - 2;
		private const string TierKey = "KratyrCompanions.ConstructStorageTier";
		private const string ItemKey = "KC_Construct.StorageTier";
		private static readonly string[] Woods = { "Wood", "FineWood", "RoundLog", "ElderBark", "YggdrasilWood", "Blackwood", "Frostwood" };
		internal static bool IsWood(string prefab) => Array.IndexOf(Woods, prefab) >= 0;
		internal static int WoodCost(int tier) => 10 * tier;
		internal static int Slots(int tier) => tier > 0 ? AbilityProgression.HaulCapacity(tier) : 0;
		internal static int Tier(ZDO data) => Mathf.Clamp(data?.GetInt(TierKey, 0) ?? 0, 0, MaxTier);
		internal static void SetTier(ZDO data, int tier) { if (tier > 0) data.Set(TierKey, tier); }
		internal static int ItemTier(ItemDrop.ItemData item) => Deployment.IsItem(item, Prefab) && item.m_stack == 1 ? StoredTier(item) : 0;
		internal static int KitTier(ItemDrop.ItemData item) => StoredTier(item);
		private static int StoredTier(ItemDrop.ItemData item)
			=> item.m_customData.TryGetValue(ItemKey, out var value) && int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int tier)
				&& tier is > 0 and <= MaxTier ? tier : 0;

		internal static void SetKitTier(ItemDrop.ItemData item, int tier)
		{
			if (tier > 0) item.m_customData[ItemKey] = tier.ToString(CultureInfo.InvariantCulture);
		}
		internal static bool Create(int tier, out ItemDrop.ItemData item)
			=> ConstructAssembly.TryCreate(Prefab, ItemKey, tier.ToString(CultureInfo.InvariantCulture), out item);
		internal static string Craft(Player player, CraftingStation bench, int tier, string wood)
		{
			string blocked = ConstructWorkbench.Block(player, bench);
			if (blocked != null) return blocked;
			if (tier < 1 || tier > CompanionAbilities.LocalRank(CompanionAbility.StorageModule) || !CompanionNetwork.CanUseAbilities)
				return "Unlock this Storage Module tier in the Artificer column.";
			if (wood.Length != WoodCost(tier) || !wood.All(WoodFitting))
				return $"Fit {WoodCost(tier)} pieces of wood.";
			if (!Create(tier, out var module)) return "This Storage Module is unavailable.";
			return ConstructAssembly.Pay(player, ConstructMaterials.MaterialCosts(wood), module) ? null : "You need the selected wood and room for the module.";
		}

		private static bool WoodFitting(char value)
		{
			int index = ConstructMaterial.Index(value);
			return (uint)index < (uint)ConstructMaterial.All.Length && IsWood(ConstructMaterial.All[index].Prefab);
		}
	}
}
