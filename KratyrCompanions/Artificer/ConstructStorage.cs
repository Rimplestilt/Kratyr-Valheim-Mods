using System;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class ConstructStorage
	{
		private const string StorageName = "$kc_artificer_storage";
		private const int InventoryWidth = 16;
		private const string PositionsKey = "KratyrCompanions.StoragePositions";
		internal const int Capacity = InventoryWidth * InventoryWidth;
		private static readonly Func<Container, bool> Load = AccessTools.MethodDelegate<Func<Container, bool>>(
			AccessTools.DeclaredMethod(typeof(Container), "Load"));
		internal static readonly Action<Inventory, bool, bool> Changed = AccessTools.MethodDelegate<Action<Inventory, bool, bool>>(
			AccessTools.DeclaredMethod(typeof(Inventory), "Changed"));
		internal static readonly Func<Inventory, bool, Vector2i> FindEmptySlot = AccessTools.MethodDelegate<Func<Inventory, bool, Vector2i>>(
			AccessTools.DeclaredMethod(typeof(Inventory), "FindEmptySlot", new[] { typeof(bool) }));
		private static Container container;
		private static bool granted, opened;
		private static float requestExpires;
		internal static Inventory Contents => opened && OwnsStorage ? container.GetInventory() : null;
		private static bool OwnsStorage => container && container.m_rootObjectOverride && container.m_rootObjectOverride.IsValid() && container.IsOwner();

		internal static void AddTo(GameObject workbench)
		{
			// A collider-free child keeps the normal workbench interaction on the parent.
			var shelf = new GameObject("KratyrComponentStorage");
			shelf.SetActive(false);
			shelf.transform.SetParent(workbench.transform, false);
			var storage = shelf.AddComponent<Container>();
			storage.m_rootObjectOverride = workbench.GetComponent<ZNetView>();
			storage.m_name = StorageName;
			storage.m_width = InventoryWidth;
			storage.m_height = InventoryWidth;
			storage.m_privacy = Container.PrivacySetting.Public;
			shelf.SetActive(true);
		}

		internal static void Install(Harmony harmony)
		{
			harmony.Patch(AccessTools.DeclaredMethod(typeof(Container), "RPC_OpenResponse"),
				prefix: new HarmonyMethod(typeof(ConstructStorage), nameof(OpenResponse)));
			harmony.Patch(AccessTools.DeclaredMethod(typeof(Container), "OnDestroyed"),
				prefix: new HarmonyMethod(typeof(ConstructStorage), nameof(BeforeDestroyed)));
		}

		internal static string Open(Player player, CraftingStation bench)
		{
			Close();
			string blocked = ConstructWorkbench.AccessBlock(player, bench);
			if (blocked != null) return blocked;
			container = bench.GetComponentInChildren<Container>();
			if (!container || container.m_name != StorageName || !container.m_rootObjectOverride || !container.m_rootObjectOverride.IsValid() || container.GetInventory() == null)
			{
				container = null;
				return "Component storage is unavailable.";
			}
			requestExpires = Time.unscaledTime + 5f;
			container.m_rootObjectOverride.InvokeRPC("RPC_RequestOpen", player.GetPlayerID());
			return "Opening component storage…";
		}

		private static bool OpenResponse(Container __instance, bool __1)
		{
			if (__instance.m_name != StorageName) return true;
			if (__instance != container || requestExpires <= 0f) return false;
			granted = __1;
			if (!granted) requestExpires = -1f;
			return false;
		}

		private static void BeforeDestroyed(Container __instance)
		{
			if (__instance.m_name == StorageName && __instance.IsOwner()) Load(__instance);
		}

		internal static string Update()
		{
			if (!container) return null;
			if (opened)
			{
				if (OwnsStorage) return null;
				Close();
				return "Storage access changed. Open it again.";
			}
			if (granted && OwnsStorage)
			{
				Load(container);
				container.SetInUse(true);
				opened = true;
				requestExpires = 0f;
				var data = container.m_rootObjectOverride.GetZDO();
				if (!data.GetBool(PositionsKey, false))
				{
					// Older benches saved the native slots but displayed the parts as a packed list.
					Arrange(Contents, sort: false);
					data.Set(PositionsKey, true);
				}
				return "";
			}
			if (Time.unscaledTime < requestExpires) return null;
			string message = requestExpires < 0f ? "Another player is using this storage." : "Storage did not respond. Try opening it again.";
			Close();
			return message;
		}

		internal static bool Opening => container && !opened;
		internal static void Refresh(Container storage) => Load(storage);

		internal static void Close()
		{
			if (opened && OwnsStorage) container.SetInUse(false);
			container = null;
			granted = opened = false;
			requestExpires = 0f;
		}

		internal static bool CanDeposit(ItemDrop.ItemData item)
			=> item != null && item.m_stack == 1 && !item.m_equipped && Rank(item) < 5;

		private static int Rank(ItemDrop.ItemData item) => ConstructAssembly.PartType(item) switch
		{
			ConstructPart.Chassis => 1,
			ConstructPart.Joints => 2,
			ConstructPart.Core => 3,
			_ => ConstructAssembly.TryKit(item, out _) ? 0 : ConstructPockets.ItemTier(item) > 0 ? 4 : 5
		};

		internal static bool HasComponents(Inventory pack) => pack.GetAllItems().Exists(CanDeposit);
		internal static int Slot(Inventory inventory, ItemDrop.ItemData item) => item.m_gridPos.y * inventory.GetWidth() + item.m_gridPos.x;
		internal static ItemDrop.ItemData At(Inventory inventory, int slot)
			=> inventory != null && slot >= 0 && slot < inventory.GetWidth() * inventory.GetHeight()
				? inventory.GetItemAt(slot % inventory.GetWidth(), slot / inventory.GetWidth()) : null;
		private static Vector2i Position(Inventory inventory, int slot) => new Vector2i(slot % inventory.GetWidth(), slot / inventory.GetWidth());

		internal static void Sort()
		{
			var storage = Contents;
			if (storage != null) Arrange(storage, sort: true);
		}

		private static void Arrange(Inventory storage, bool sort)
		{
			var all = storage.GetAllItems();
			if (all.Count == 0) return;
			var arranged = sort ? all.OrderBy(Rank).ThenBy(item => Slot(storage, item)).ToArray() : all.ToArray();
			for (int index = 0; index < arranged.Length; index++) arranged[index].m_gridPos = Position(storage, index);
			Changed(storage, true, false);
		}

		internal static string Deposit(Inventory pack, ItemDrop.ItemData part)
		{
			var storage = Contents;
			if (storage == null) return "Open component storage first.";
			if (!CanDeposit(part) || !pack.ContainsItem(part)) return "Store construct components and kits here.";
			int slot = FirstEmpty(storage);
			if (slot < 0) return "Construct storage is full.";
			return Transfer(pack, Slot(pack, part), storage, slot, part);
		}

		private static int FirstEmpty(Inventory storage)
		{
			for (int i = 0; i < Capacity; i++)
				if (At(storage, i) == null) return i;
			return -1;
		}

		internal static string DepositAll(Inventory pack)
		{
			var storage = Contents;
			if (storage == null) return "Open component storage first.";
			var parts = pack.GetAllItems().FindAll(CanDeposit);
			int moved = 0;
			int slot = 0;
			foreach (var part in parts)
			{
				while (slot < Capacity && At(storage, slot) != null) slot++;
				if (slot >= Capacity) break;
				if (Transfer(pack, Slot(pack, part), storage, slot, part) == "") moved++;
			}
			if (moved == 0) return parts.Count == 0 ? "You have no construct components to deposit." : "Component storage is full.";
			return moved == parts.Count ? $"Deposited {moved}." : $"Deposited {moved}. {parts.Count - moved} still in your inventory.";
		}

		internal static string Withdraw(Inventory pack, ItemDrop.ItemData part)
		{
			var storage = Contents;
			if (storage == null) return "Open component storage first.";
			if (!storage.ContainsItem(part)) return "This slot changed. Select the item again.";
			if (!pack.CanAddItem(part, part.m_stack)) return "Make room in your inventory to take this item.";
			pack.MoveItemToThis(storage, part);
			return !storage.ContainsItem(part) ? "" : "Make room in your inventory to take this item.";
		}

		internal static string Transfer(Inventory pack, bool fromStorage, int from, bool toStorage, int to, ItemDrop.ItemData item)
		{
			var storage = Contents;
			if ((fromStorage || toStorage) && storage == null) return "Open component storage first.";
			if (!fromStorage && !toStorage)
			{
				WardenCargo.MovePlayerItem(item, from, to);
				return "";
			}
			return Transfer(fromStorage ? storage : pack, from, toStorage ? storage : pack, to, item);
		}

		private static string Transfer(Inventory source, int from, Inventory destination, int to, ItemDrop.ItemData item)
		{
			if (At(source, from) != item || item == null) return "This slot changed. Select the item again.";
			if (to < 0 || to >= destination.GetWidth() * destination.GetHeight()) return "";
			var other = At(destination, to);
			if (item == other) return "";
			bool sameInventory = source == destination;
			if (!sameInventory && (!CanDeposit(item) || other != null && !CanDeposit(other)))
				return "Use an empty slot or swap with another construct component or kit.";

			// These parts are single items. Keep the original item and its recipe and condition data in both directions.
			item.m_gridPos = Position(destination, to);
			if (other != null) other.m_gridPos = Position(source, from);
			if (!sameInventory)
			{
				source.GetAllItems().Remove(item);
				destination.GetAllItems().Add(item);
				if (other != null)
				{
					destination.GetAllItems().Remove(other);
					source.GetAllItems().Add(other);
				}
				Changed(source, true, false);
			}
			Changed(destination, true, false);
			return "";
		}
	}
}
