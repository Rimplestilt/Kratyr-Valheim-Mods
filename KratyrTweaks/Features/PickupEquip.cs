using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

namespace KratyrTweaks.Features
{
	internal static class PickupEquip
	{
		private delegate void FoodTotals(Player player, out float health, out float stamina, out float eitr);
		private static readonly FoodTotals readTotals = AccessTools.MethodDelegate<FoodTotals>(
			AccessTools.DeclaredMethod(typeof(Player), "GetTotalFoodValue"));
		private static readonly Action<Player, float, bool> setHealth = ResourceSetter("SetMaxHealth");
		private static readonly Action<Player, float, bool> setStamina = ResourceSetter("SetMaxStamina");
		private static readonly Action<Player, float, bool> setEitr = ResourceSetter("SetMaxEitr");
		private static Action<Player, float, bool> ResourceSetter(string name) =>
			AccessTools.MethodDelegate<Action<Player, float, bool>>(
				AccessTools.DeclaredMethod(typeof(Player), name, new[] { typeof(float), typeof(bool) }));

		private static ConfigEntry<bool> enabled, armor, accessories, held;
		private static Inventory inventory;
		private static bool dirty;
		private static Player refresh;
		private static int equipFrame;
		internal static void Equipped(Player player)
		{
			refresh = player;
			equipFrame = UnityEngine.Time.frameCount;
		}
		private static readonly HashSet<ItemDrop.ItemData> known = new HashSet<ItemDrop.ItemData>();
		private static readonly List<ItemDrop.ItemData> acquired = new List<ItemDrop.ItemData>();
		private static readonly HashSet<TombstoneEquip.Slot> occupied = new HashSet<TombstoneEquip.Slot>();

		internal static void Install(ConfigFile config, Harmony harmony, ManualLogSource log)
		{
			const string section = "Gear Auto Equip";
			enabled = config.Bind(section, "Enabled", false, "Local: equip newly acquired gear in empty equipment slots.");
			armor = config.Bind(section, "EquipArmor", true, "Equip helmets, chest armor, leggings and capes.");
			accessories = config.Bind(section, "EquipAccessories", true, "Equip utility items and trinkets.");
			held = config.Bind(section, "EquipHeldGear", false, "Equip weapons, tools and shields when both hands are empty.");
			var changed = AccessTools.DeclaredMethod(typeof(Inventory), "Changed", new[] { typeof(bool), typeof(bool) })
				?? AccessTools.DeclaredMethod(typeof(Inventory), "Changed", Type.EmptyTypes);
			if (changed == null) { log.LogWarning("Gear auto-equip unavailable: inventory notification method not found."); return; }
			harmony.Patch(changed, postfix: new HarmonyMethod(typeof(PickupEquip), nameof(InventoryChanged)));
		}

		private static void InventoryChanged(Inventory __instance)
		{
			if (__instance == inventory) dirty = true;
		}

		internal static void Update()
		{
			var player = Player.m_localPlayer;
			if (refresh && UnityEngine.Time.frameCount != equipFrame)
			{
				var equipped = refresh;
				refresh = null;
				if (equipped == player && !equipped.IsDead()) RefreshBonuses(equipped);
			}
			if (enabled?.Value != true || !player || player.IsDead()) { if (inventory != null) Reset(); return; }
			var items = player.GetInventory();
			if (items != inventory)
			{
				Reset();
				inventory = items;
				known.UnionWith(items.GetAllItems());
				return;
			}
			if (!dirty || player.IsTeleporting()) return;
			dirty = false;
			acquired.Clear();
			occupied.Clear();
			foreach (var item in items.GetAllItems())
			{
				var slot = TombstoneEquip.GetSlot(item);
				if (slot == TombstoneEquip.Slot.None) continue;
				if (player.IsItemEquiped(item))
				{
					occupied.Add(slot);
					if (!known.Contains(item)) Equipped(player);
				}
				else if (!known.Contains(item) && item.m_shared.m_maxStackSize == 1 && (!item.m_shared.m_useDurability || item.m_durability > 0f))
					acquired.Add(item);
			}
			known.Clear();
			known.UnionWith(items.GetAllItems());
			bool handsFree = !occupied.Contains(TombstoneEquip.Slot.Weapon) && !occupied.Contains(TombstoneEquip.Slot.Shield);
			foreach (var item in acquired)
			{
				var slot = TombstoneEquip.GetSlot(item);
				bool hand = slot == TombstoneEquip.Slot.Weapon || slot == TombstoneEquip.Slot.Shield;
				bool accessory = slot == TombstoneEquip.Slot.Utility || slot == TombstoneEquip.Slot.Trinket;
				if (occupied.Contains(slot) || !(hand ? held.Value && handsFree : accessory ? accessories.Value : armor.Value)
					|| !items.ContainsItem(item) || !player.EquipItem(item, true)) continue;
				occupied.Add(slot);
				Equipped(player);
				if (hand) handsFree = false;
			}
		}

		private static void RefreshBonuses(Player player)
		{
			// Stat providers may enumerate inventory flags while vanilla armor uses the equipped slots.
			foreach (var item in player.GetInventory().GetAllItems())
				if (!item.m_equipped && player.IsItemEquiped(item)) item.m_equipped = true;
			Kratyr.EquipmentEffects.Refresh(player);
			// Match the patched native food/stat calculation without advancing food timers or refilling resources.
			readTotals(player, out float health, out float stamina, out float eitr);
			if (health != player.GetMaxHealth()) setHealth(player, health, false);
			if (stamina != player.GetMaxStamina()) setStamina(player, stamina, false);
			if (eitr != player.GetMaxEitr()) setEitr(player, eitr, false);
		}

		internal static void Reset()
		{
			inventory = null;
			dirty = false;
			known.Clear();
			acquired.Clear();
			occupied.Clear();
		}
	}
}
