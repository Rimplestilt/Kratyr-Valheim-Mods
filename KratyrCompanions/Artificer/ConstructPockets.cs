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
		internal const int CargoLimit = 60;
		internal static int Slots(int tier) => ModuleRules.Capacity(tier,false);
		internal static int Capacity(ZDO data) => CapacityAfterSwap(data,-1,null);

		internal static int CapacityAfterSwap(ZDO data, int slot, ItemDrop.ItemData replacement)
		{
			if (data == null) return 0;
			int total = replacement != null && ConstructAssembly.PartCondition(replacement) > 0f
				? ModuleRules.Capacity(ItemTier(replacement),ConstructModules.IsGilded(replacement)) : 0;
			for (int i = 0; i < ModuleSlots; i++)
			{
				if (i == slot || ConstructModules.Condition(data,i) <= 0f) continue;
				int slots = Slots(SlotTier(data, i));
				total += ConstructModules.IsGilded(data, i) ? (slots * 3 + 1) / 2 : slots;
			}
			return Mathf.Min(CargoLimit, total);
		}
		internal const int ModuleSlots = 8;
		internal const string FormSlots = "KC.Form.ModuleSlots";
		internal static int Purchased(ItemDrop.ItemData item, ConstructChassis shape)
			=> item != null && item.m_customData.TryGetValue(FormSlots, out var text) && int.TryParse(text, out var slots)
				? Mathf.Clamp(slots, 0, shape.SavedSlotLimit) : 1;
		internal static int InstalledExtent(ZDO data)
		{
			for (int i = ModuleSlots - 1; i >= 0; i--)
				if (ConstructModules.Kind(data, i) != ModuleKind.Empty) return i + 1;
			return 0;
		}
		private static int Extra(string code) => code.IndexOf("extramodule:2",StringComparison.Ordinal)>=0 ? 2 :
			code.IndexOf("extramodule:1",StringComparison.Ordinal)>=0 ? 1 : 0;
		internal static int Total(ItemDrop.ItemData form, ConstructChassis shape,bool kit=false)
			=> Purchased(form,shape)+Extra(GolemAugments.Read(form,kit ? GolemAugments.KeyFor(ConstructPart.Chassis) : GolemAugments.Key));
		internal static int Available(ZDO data) => Mathf.Max(InstalledExtent(data),Mathf.Clamp(data.GetInt(FormSlots,1),0,Construct.ShapeOf(data)?.SavedSlotLimit ?? 1)+Extra(data.GetString(GolemAugments.KeyFor(ConstructPart.Chassis))));
		private static readonly int[] storageKeys = Enumerable.Range(0, ModuleSlots)
            .Select(i => (i == 0 ? TierKey : i == 1 ? SecondTierKey : "KC.Module.Storage" + i).GetStableHashCode()).ToArray();
        private static int StorageKey(int slot) => (uint)slot < storageKeys.Length ? storageKeys[slot] : ("KC.Module.Storage" + slot).GetStableHashCode();
		private const string SecondTierKey = "KratyrCompanions.StorageSlot2";
		internal static int SlotTier(ZDO data, int slot) => Mathf.Clamp(data?.GetInt(StorageKey(slot), 0) ?? 0, 0, MaxTier);
		internal static void Migrate(ZDO data)
		{
			if (data.IsOwner() && data.GetInt(FormSlots,-1)<0) data.Set(FormSlots,Available(data));
		}
		internal static int Tier(ZDO data)
		{
			return Mathf.Clamp(Capacity(data) - 2, 0, MaxTier);
		}
		internal static void SetSlot(ZDO data, int slot, int tier) => data.Set(StorageKey(slot), tier);
		internal static void SetTier(ZDO data, int tier) { if (tier > 0) data.Set(TierKey, tier); }
		internal static int ItemTier(ItemDrop.ItemData item) => (Deployment.IsItem(item, Prefab) || Deployment.IsItem(item, Prefab + "_Gilded")) && item.m_stack == 1 ? StoredTier(item) : 0;
		internal static int KitTier(ItemDrop.ItemData item) => StoredTier(item);
		private static int StoredTier(ItemDrop.ItemData item)
			=> item.m_customData.TryGetValue(ItemKey, out var value) && int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out int tier)
				&& tier is > 0 and <= MaxTier ? tier : 0;

		internal static void SetKitTier(ItemDrop.ItemData item, int tier)
		{
			if (tier > 0) item.m_customData[ItemKey] = tier.ToString(CultureInfo.InvariantCulture);
			else item.m_customData.Remove(ItemKey);
		}
		internal static bool Create(int tier, out ItemDrop.ItemData item)
			=> ConstructAssembly.TryCreate(Prefab, ItemKey, tier.ToString(CultureInfo.InvariantCulture), out item);
	}
}
