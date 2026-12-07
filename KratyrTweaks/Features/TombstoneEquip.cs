using System;
using System.Collections.Generic;
using BepInEx.Logging;
using HarmonyLib;

namespace KratyrTweaks.Features
{
	internal static class TombstoneEquip
	{
		private const string Marker = "KratyrTweaks.TombstoneEquipment";
		private static readonly int MarkerKey = Marker.GetStableHashCode();
		private static Action<Container> saveContainer;
		[ThreadStatic] private static DeathEquipment dying;

		internal enum Slot { None, Head, Chest, Legs, Cape, Utility, Trinket, Weapon, Shield }

		private sealed class DeathEquipment
		{
			internal long Owner;
			internal HashSet<ItemDrop.ItemData> Items;
		}

		private sealed class Recovery
		{
			internal Player Player;
			internal Inventory Inventory;
			internal HashSet<ItemDrop.ItemData> AlreadyHeld;
			internal string GraveMarker;
		}

		internal static bool Install(Harmony harmony, ManualLogSource log)
		{
			var death = AccessTools.DeclaredMethod(typeof(Player), "OnDeath", Type.EmptyTypes);
			var setup = AccessTools.DeclaredMethod(typeof(TombStone), "Setup", new[] { typeof(string), typeof(long) });
			var quickPickup = AccessTools.DeclaredMethod(typeof(Container), "RPC_TakeAllResponse", new[] { typeof(long), typeof(bool) });
			var manualPickup = AccessTools.DeclaredMethod(typeof(InventoryGui), "OnTakeAll", Type.EmptyTypes);
			var save = AccessTools.DeclaredMethod(typeof(Container), "Save", Type.EmptyTypes);
			if (death == null || setup == null || quickPickup == null || manualPickup == null || save == null)
			{
				log.LogWarning("Tombstone auto-equip disabled: a required Valheim method is unavailable.");
				return false;
			}
			try
			{
				saveContainer = AccessTools.MethodDelegate<Action<Container>>(save);
				var capture = Hook(nameof(CaptureEquipment));
				capture.priority = Priority.First;
				harmony.Patch(death, prefix: capture, finalizer: Hook(nameof(EndDeath)), ilmanipulator: null);
				harmony.Patch(setup, postfix: Hook(nameof(MarkGrave)));
				harmony.Patch(quickPickup, prefix: Hook(nameof(BeginQuickPickup)), postfix: Hook(nameof(FinishPickup)));
				harmony.Patch(manualPickup, prefix: Hook(nameof(BeginManualPickup)), postfix: Hook(nameof(FinishPickup)));
				return true;
			}
			catch (Exception ex)
			{
				log.LogWarning("Tombstone auto-equip unavailable: " + ex.Message);
				return false;
			}
		}

		private static HarmonyMethod Hook(string name) => new HarmonyMethod(typeof(TombstoneEquip), name);

		private static void CaptureEquipment(Player __instance, out DeathEquipment __state)
		{
			__state = dying;
			dying = null;
			if (__instance != Player.m_localPlayer || (TombstonePolicy.Effective & EquipPolicy.Enabled) == 0) return;
			var equipped = new HashSet<ItemDrop.ItemData>();
			foreach (var item in __instance.GetInventory().GetAllItems())
				if (GetSlot(item) != Slot.None && item.m_shared.m_maxStackSize == 1 && __instance.IsItemEquiped(item))
					equipped.Add(item);
			if (equipped.Count != 0) dying = new DeathEquipment { Owner = __instance.GetPlayerID(), Items = equipped };
		}

		private static void EndDeath(DeathEquipment __state) => dying = __state;

		private static void MarkGrave(long __1, Container ___m_container, ZNetView ___m_nview)
		{
			if (dying == null || __1 != dying.Owner || !___m_container || !___m_nview || !___m_nview.IsValid() || !___m_nview.IsOwner()) return;
			string marker = null;
			foreach (var item in ___m_container.GetInventory().GetAllItems())
			{
				if (!dying.Items.Contains(item)) continue;
				if (marker == null) marker = Guid.NewGuid().ToString("N");
				item.m_customData[Marker] = marker;
			}
			if (marker == null) return;
			___m_nview.GetZDO().Set(MarkerKey, marker);
			saveContainer(___m_container);
		}

		private static void BeginQuickPickup(Container __instance, bool __1, out Recovery __state)
			=> __state = __1 ? BeginPickup(__instance, manual: false) : null;

		private static void BeginManualPickup(Container ___m_currentContainer, out Recovery __state)
			=> __state = BeginPickup(___m_currentContainer, manual: true);

		private static Recovery BeginPickup(Container container, bool manual)
		{
			var policy = TombstonePolicy.Effective;
			var player = Player.m_localPlayer;
			if ((policy & EquipPolicy.Enabled) == 0 || manual && (policy & EquipPolicy.ManualTakeAll) == 0 ||
				!player || player.IsDead() || player.IsTeleporting() || !container || !container.GetComponent<TombStone>()) return null;
			var view = container.GetComponent<ZNetView>();
			if (!view || !view.IsValid()) return null;
			var data = view.GetZDO();
			if (data.GetLong(ZDOVars.s_owner, 0L) != player.GetPlayerID()) return null;
			string marker = data.GetString(MarkerKey, "");
			if (!container.GetInventory().GetAllItems().Exists(item =>
				Marked(item, marker) || (policy & EquipPolicy.CarryWeightGear) != 0 && AddsCarryWeight(item))) return null;
			var inventory = player.GetInventory();
			return new Recovery
			{
				Player = player, Inventory = inventory, GraveMarker = marker,
				AlreadyHeld = new HashSet<ItemDrop.ItemData>(inventory.GetAllItems())
			};
		}

		private static bool Marked(ItemDrop.ItemData item, string marker)
			=> !string.IsNullOrEmpty(marker) && item.m_customData.TryGetValue(Marker, out string saved) && saved == marker;

		private static bool AddsCarryWeight(ItemDrop.ItemData item)
			=> item.m_shared.m_maxStackSize == 1 && item.m_shared.m_equipStatusEffect is SE_Stats stats && stats.m_addMaxCarryWeight > 0f;

		private static void FinishPickup(Recovery __state)
		{
			if (__state == null || __state.Player != Player.m_localPlayer) return;
			var player = __state.Player;
			var inventory = __state.Inventory;
			var policy = TombstonePolicy.Effective;
			var recovered = new List<(ItemDrop.ItemData Item, Slot Slot, bool Worn)>();
			var occupied = new HashSet<Slot>();
			foreach (var item in inventory.GetAllItems())
			{
				var slot = GetSlot(item);
				if (!__state.AlreadyHeld.Contains(item))
				{
					bool worn = Marked(item, __state.GraveMarker);
					if (worn) item.m_customData.Remove(Marker);
					if (slot != Slot.None && ShouldEquip(item, slot, worn, policy)) recovered.Add((item, slot, worn));
				}
				if (player.IsItemEquiped(item)) occupied.Add(slot);
			}
			if ((policy & EquipPolicy.Enabled) == 0 || player.IsDead()) return;
			bool handsFree = !occupied.Contains(Slot.Weapon) && !occupied.Contains(Slot.Shield);
			recovered.Sort((a, b) => a.Worn == b.Worn ? a.Slot.CompareTo(b.Slot) : a.Worn ? -1 : 1);
			foreach (var (item, slot, _) in recovered)
			{
				if (player.IsItemEquiped(item)) { PickupEquip.Equipped(player); continue; }
				if (occupied.Contains(slot) || !inventory.ContainsItem(item) || (slot == Slot.Weapon || slot == Slot.Shield) && !handsFree) continue;
				if (player.EquipItem(item, true)) { occupied.Add(slot); PickupEquip.Equipped(player); }
			}
		}

		private static bool ShouldEquip(ItemDrop.ItemData item, Slot slot, bool worn, EquipPolicy policy)
		{
			if (slot == Slot.Weapon || slot == Slot.Shield) return worn && (policy & EquipPolicy.HeldGear) != 0;
			return worn && (policy & EquipPolicy.WornGear) != 0 || (policy & EquipPolicy.CarryWeightGear) != 0 && AddsCarryWeight(item);
		}

		internal static Slot GetSlot(ItemDrop.ItemData item)
		{
			switch (item.m_shared.m_itemType)
			{
				case ItemDrop.ItemData.ItemType.Helmet: return Slot.Head;
				case ItemDrop.ItemData.ItemType.Chest: return Slot.Chest;
				case ItemDrop.ItemData.ItemType.Legs: return Slot.Legs;
				case ItemDrop.ItemData.ItemType.Shoulder: return Slot.Cape;
				case ItemDrop.ItemData.ItemType.Utility: return Slot.Utility;
				case ItemDrop.ItemData.ItemType.Trinket: return Slot.Trinket;
				case ItemDrop.ItemData.ItemType.Shield: return Slot.Shield;
				case ItemDrop.ItemData.ItemType.OneHandedWeapon:
				case ItemDrop.ItemData.ItemType.TwoHandedWeapon:
				case ItemDrop.ItemData.ItemType.TwoHandedWeaponLeft:
				case ItemDrop.ItemData.ItemType.Bow:
				case ItemDrop.ItemData.ItemType.Tool:
				case ItemDrop.ItemData.ItemType.Torch:
					return Slot.Weapon;
				default: return Slot.None;
			}
		}
	}
}
