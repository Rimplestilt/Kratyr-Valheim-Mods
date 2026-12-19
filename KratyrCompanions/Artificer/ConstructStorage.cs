using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class ConstructStorage
	{
		private const string StorageName = "$kc_artificer_storage";
		private const int InventoryWidth = 16;
		private const string ReservationUntilKey = "KC.Bench.RollUntil";
		internal const int Capacity = InventoryWidth * InventoryWidth;
		private static readonly Func<Container, bool> Load = AccessTools.MethodDelegate<Func<Container, bool>>(
			AccessTools.DeclaredMethod(typeof(Container), "Load"));
		internal static readonly Action<Inventory, bool, bool> Changed = AccessTools.MethodDelegate<Action<Inventory, bool, bool>>(
			AccessTools.DeclaredMethod(typeof(Inventory), "Changed"));
		internal static readonly Func<Inventory, bool, Vector2i> FindEmptySlot = AccessTools.MethodDelegate<Func<Inventory, bool, Vector2i>>(
			AccessTools.DeclaredMethod(typeof(Inventory), "FindEmptySlot", new[] { typeof(bool) }));
		private static Container container;
		private static bool granted;
		private static float requestExpires, nextRequest;
		private static Func<Inventory,string> pendingWrite;
		private static Inventory view;
		private static byte[] viewedBytes;
		internal static Inventory Contents => container ? view : null;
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
			harmony.Patch(AccessTools.DeclaredMethod(typeof(Container), "RPC_RequestOpen"),
				prefix: new HarmonyMethod(typeof(ConstructStorage), nameof(AllowOpen)));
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
			view = new Inventory("Bench Storage", null, InventoryWidth, InventoryWidth);
			RefreshView();
			return "";
		}

		private static bool AllowOpen(Container __instance)
		{
			if (__instance.m_name != StorageName) return true;
			var data = __instance.m_rootObjectOverride?.GetZDO();
			return data == null || data.GetLong(SoulEssence.BenchTicket) == 0 ||
				data.GetLong(ReservationUntilKey) <= ZNet.instance.GetTime().Ticks;
		}

		private static bool OpenResponse(Container __instance, bool __1)
		{
			if (__instance.m_name != StorageName) return true;
			if (__instance == container && pendingWrite != null) granted = __1;
			return false;
		}

		private static void RefreshView()
		{
			var data = container.m_rootObjectOverride.GetZDO();
			var bytes = data.GetByteArray(ZDOVars.s_items);
			if (ReferenceEquals(bytes, viewedBytes)) return;
			var fresh = new Inventory("Bench Storage", null, InventoryWidth, InventoryWidth);
			if (bytes?.Length > 0) fresh.Load(new ZPackage(bytes));
			// Keep references for untouched slots so another player's move doesn't cancel a selection or drag.
			var previous = new ItemDrop.ItemData[Capacity];
			foreach (var item in view.GetAllItems()) previous[Slot(view,item)] = item;
			var visible = view.GetAllItems();
			visible.Clear();
			foreach (var item in fresh.GetAllItems())
			{
				var old = previous[Slot(fresh,item)];
				visible.Add(old != null && Fingerprint(old) == Fingerprint(item) ? old : item);
			}
			viewedBytes = bytes;
		}

		private static string Fingerprint(ItemDrop.ItemData item) => GolemComponentSnapshot.Capture(item);

		internal static string QueueWrite(Func<Inventory,string> write)
		{
			if (!container || view == null) return "Open Bench Storage first.";
			if (pendingWrite != null) return "Finishing the previous bench action.";
			pendingWrite = write;
			granted = false;
			requestExpires = Time.unscaledTime + 8f;
			nextRequest = 0f;
			return "";
		}

		private static void BeforeDestroyed(Container __instance)
		{
			if (__instance.m_name == StorageName && __instance.IsOwner()) Load(__instance);
		}

		internal static string Update()
		{
			if (!container) return null;
			RefreshView();
			if (pendingWrite == null) return null;
			var player = Player.m_localPlayer;
			if (!player || Time.unscaledTime >= requestExpires)
			{
				pendingWrite = null;
				return "Bench busy. Try the action again.";
			}
			if (granted && OwnsStorage && AllowOpen(container))
			{
				var action = pendingWrite;
				pendingWrite = null;
				granted = false;
				// Native Load skips containers marked in use. Reload the granted revision first.
				Load(container);
				container.SetInUse(true);
				try
				{
					return action(container.GetInventory());
				}
				finally
				{
					if (OwnsStorage) container.SetInUse(false);
					RefreshView();
				}
			}
			if (Time.unscaledTime >= nextRequest)
			{
				nextRequest = Time.unscaledTime + UnityEngine.Random.Range(.35f,.65f);
				container.m_rootObjectOverride.InvokeRPC("RPC_RequestOpen",player.GetPlayerID());
			}
			return null;
		}

		internal static bool HandOff(ZDO station, long actor, long host, long ticket)
		{
			if (!OwnsStorage || container.m_rootObjectOverride.GetZDO() != station) return false;
			container.SetInUse(false);
			station.Set(ReservationUntilKey,ZNet.instance.GetTime().AddSeconds(10).Ticks);
			station.Set(SoulEssence.BenchActor,actor);
			station.Set(SoulEssence.BenchTicket,ticket);
			if (host != ZNet.GetUID()) ZDOMan.instance.ForceSendZDO(host,station.m_uid);
			station.SetOwner(host);
			return true;
		}

		internal static bool Opening => pendingWrite != null;
		internal static void Refresh(Container storage) => Load(storage);

		internal static void Close()
		{
			container = null;
			view = null;
			viewedBytes = null;
			pendingWrite = null;
			granted = false;
			requestExpires = 0f;
		}

		internal static bool CanDeposit(ItemDrop.ItemData item)
			=> item != null && item.m_stack == 1 && !item.m_equipped && Rank(item) < 5;

		internal static int Rank(ItemDrop.ItemData item) => ConstructAssembly.PartType(item) switch
		{
			ConstructPart.Chassis => 1,
			ConstructPart.Joints => 2,
			ConstructPart.Core => 3,
			_ => ConstructAssembly.TryKit(item, out _) ? 0 : ConstructModules.ItemKind(item) != ModuleKind.Empty ? 4 : 5
		};

		internal static bool HasComponents(Inventory pack) => pack.GetAllItems().Exists(CanDeposit);
		internal static int Slot(Inventory inventory, ItemDrop.ItemData item) => item.m_gridPos.y * inventory.GetWidth() + item.m_gridPos.x;
		internal static ItemDrop.ItemData At(Inventory inventory, int slot)
			=> inventory != null && slot >= 0 && slot < inventory.GetWidth() * inventory.GetHeight()
				? inventory.GetItemAt(slot % inventory.GetWidth(), slot / inventory.GetWidth()) : null;
		private static Vector2i Position(Inventory inventory, int slot) => new Vector2i(slot % inventory.GetWidth(), slot / inventory.GetWidth());

		internal static string Sort() => QueueWrite(storage => { Arrange(storage); return ""; });

		private static void Arrange(Inventory storage)
		{
			var all = storage.GetAllItems();
			if (all.Count == 0) return;
			var arranged = all.OrderBy(Rank).ThenBy(item => Slot(storage, item)).ToArray();
			for (int index = 0; index < arranged.Length; index++)
			{
				if (Slot(storage,arranged[index]) != index) MarkPlacement(arranged[index]);
				arranged[index].m_gridPos = Position(storage,index);
			}
			Changed(storage, true, false);
		}

		internal static string Deposit(Inventory pack, ItemDrop.ItemData part)
		{
			return QueueWrite(storage => Deposit(pack,part,storage));
		}

		private static string Deposit(Inventory pack, ItemDrop.ItemData part, Inventory storage)
		{
			if (!CanDeposit(part) || !pack.ContainsItem(part)) return "Store golem components and kits here.";
			int slot = FirstEmpty(storage);
			if (slot < 0) return "Golem storage is full.";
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
			return QueueWrite(storage => DepositAll(pack, storage));
		}

		private static string DepositAll(Inventory pack, Inventory storage)
		{
			var parts = pack.GetAllItems().FindAll(CanDeposit);
			int moved = 0;
			int slot = 0;
			foreach (var part in parts)
			{
				while (slot < Capacity && At(storage, slot) != null) slot++;
				if (slot >= Capacity) break;
				if (Transfer(pack, Slot(pack, part), storage, slot, part) == "") moved++;
			}
			if (moved == 0) return parts.Count == 0 ? "You have no golem components to deposit." : "Component storage is full.";
			return moved == parts.Count ? $"Deposited {moved}." : $"Deposited {moved}. {parts.Count - moved} still in your inventory.";
		}

		internal static string Withdraw(Inventory pack, ItemDrop.ItemData part, Action<ItemDrop.ItemData> received = null)
		{
			if (view == null || !view.ContainsItem(part) || GemHold(part)) return ChangedSelection;
			int slot = Slot(view,part);
			string expected = Fingerprint(part);
			return QueueWrite(storage =>
			{
				var live = At(storage,slot);
				if (live == null || Fingerprint(live) != expected) return ChangedSelection;
				if (!pack.CanAddItem(live,1)) return "Make room in your inventory to take this item.";
				var previous = received == null ? null : new HashSet<ItemDrop.ItemData>(pack.GetAllItems());
				pack.MoveItemToThis(storage,live);
				if (storage.ContainsItem(live)) return "Make room in your inventory to take this item.";
				if (received != null)
					foreach (var carried in pack.GetAllItems())
						if (!previous.Contains(carried)) { received(carried); break; }
				return "";
			});
		}

		// A fresh stamp also distinguishes two otherwise identical parts swapped into the same cell.
		private static void MarkPlacement(ItemDrop.ItemData item) => item.m_customData["KC.Bench.Placement"] = Guid.NewGuid().ToString("N");

		private const string ChangedSelection = "That bench slot changed. Select the component again.";

		internal static string Transfer(Inventory pack, bool fromStorage, int from, bool toStorage, int to, ItemDrop.ItemData item,int filterPosition=-1)
		{
			if (!fromStorage && !toStorage)
			{
				WardenCargo.MovePlayerItem(item,from,to);
				return "";
			}
			if (view == null || At(fromStorage ? view : pack,from) != item) return ChangedSelection;
			string expected = Fingerprint(item), destination = Fingerprint(At(toStorage ? view : pack,to));
			return QueueWrite(storage =>
			{
				var source = fromStorage ? storage : pack;
				var target = toStorage ? storage : pack;
				var live = At(source,from);
				if(target==PersonalGolemStorage.Bag && to>=PersonalGolemStorage.Capacity) return "That component storage slot is locked.";
				if (live == null || (!fromStorage && live != item) || Fingerprint(live) != expected ||
					Fingerprint(At(target,to)) != destination) return ChangedSelection;
				string result=Transfer(source,from,target,to,live);
				if(result.Length==0 && filterPosition>=0 && target==PersonalGolemStorage.Bag) PersonalGolemStorage.SetFilterPosition(live,filterPosition);
				return result;
			});
		}

		internal static string QuickWithdraw(Inventory pack, ItemDrop.ItemData selected)
		{
			if (GemHold(selected)) return "Recover unspent gems on the Augment page.";
			if(view==null || !view.ContainsItem(selected)) return ChangedSelection;
			int from=Slot(view,selected);
			string expected=Fingerprint(selected);
			return QueueWrite(storage=>
			{
				var live=At(storage,from);
				if(live==null || Fingerprint(live)!=expected) return ChangedSelection;
				var bag=PersonalGolemStorage.Open(Player.m_localPlayer) ? PersonalGolemStorage.Bag : null;
				for(int i=0;bag!=null && i<PersonalGolemStorage.Capacity;i++)
					if(At(bag,i)==null) return Transfer(storage,from,bag,i,live);
				if(!pack.CanAddItem(live,1)) return "Your component storage and inventory are full.";
				pack.MoveItemToThis(storage,live);
				return storage.ContainsItem(live) ? "Your inventory is full." : "";
			});
		}

		internal static string Assemble(Player player,CraftingStation station,ConstructAssembly.PartInput[] parts,
			ItemDrop.ItemData[] modules,Inventory[] sources,Action completed,HashSet<Inventory> chests=null)
		{
			var shared=view;
			var selections=new List<(int Index,int Slot,string Fingerprint)>();
			for(int i=0;i<parts.Length;i++)
				if(shared!=null && parts[i].Source==shared)
					selections.Add((i,Slot(shared,parts[i].Item),Fingerprint(parts[i].Item)));
			for(int i=0;i<modules.Length;i++)
				if(modules[i]!=null && shared!=null && sources[i]==shared) selections.Add((~i,Slot(shared,modules[i]),Fingerprint(modules[i])));
			string Commit(Inventory live)
			{
				foreach(var selection in selections)
				{
					var item=At(live,selection.Slot);
					if(item==null || Fingerprint(item)!=selection.Fingerprint) return ChangedSelection;
					if(selection.Index<0) { modules[~selection.Index]=item; sources[~selection.Index]=live; }
					else parts[selection.Index]=new ConstructAssembly.PartInput(item,"",source:live);
				}
				if(chests?.Count>0 && (ConstructWorkbench.MaterialBench!=station ||
					!chests.IsSubsetOf(NearbyBenchCraft.Supplies(player.GetInventory(),station,true))))
					return "Nearby chest access changed. Check the parts again.";
				var error=ConstructAssembly.Assemble(player,station,parts,modules,sources);
				if(error!=null) return error;
				completed();
				return "Golem kit assembled.";
			}
			return selections.Count==0 ? Commit(null) : QueueWrite(Commit);
		}

		internal static string Augment(CraftingStation bench,Inventory pack,ItemDrop.ItemData item,int op,int index,int price,Dictionary<string,int> payment)
		{
			bool carried = pack.ContainsItem(item);
			if (!carried && (view == null || !view.ContainsItem(item))) return ChangedSelection;
			string expected = Fingerprint(item);
			int slot = carried ? -1 : Slot(view,item);
			return QueueWrite(storage =>
			{
				if (ConstructWorkbench.Block(Player.m_localPlayer,bench) is string blocked) return blocked;
				if (carried)
				{
					if (!pack.ContainsItem(item) || Fingerprint(item) != expected) return ChangedSelection;
					string result = Deposit(pack,item,storage);
					if (result.Length != 0) return result;
					slot = Slot(storage,item);
				}
				var live = At(storage,slot);
				if (live == null || (carried ? live != item : Fingerprint(live) != expected)) return ChangedSelection;
				if (!SoulEssence.RequestBench(bench,op,slot,index,price,payment))
					return "Payment or bench access changed. Check your materials and try again.";
				return "Waiting for the host to confirm the roll.";
			});
		}

		private static string Transfer(Inventory source, int from, Inventory destination, int to, ItemDrop.ItemData item)
		{
			if (At(source, from) != item || item == null) return "This slot changed. Select the item again.";
			if (to < 0 || to >= destination.GetWidth() * destination.GetHeight()) return "";
			var other = At(destination, to);
			if (item == other) return "";
			bool sameInventory = source == destination;
			if (!sameInventory && (!CanDeposit(item) || other != null && !CanDeposit(other)))
				return "Use an empty slot or swap with another golem component or kit.";

			// These parts are single items. Keep the original item and its recipe and condition data in both directions.
			if (destination == container.GetInventory()) MarkPlacement(item);
			if (other != null && source == container.GetInventory()) MarkPlacement(other);
			MoveParts(source, destination, item, other, from, to);
			return "";
		}

		internal static void MoveParts(Inventory source, Inventory destination, ItemDrop.ItemData item, ItemDrop.ItemData other, int from, int to)
		{
			item.m_gridPos = Position(destination, to);
			if (other != null) other.m_gridPos = Position(source, from);
			if (source != destination)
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
		}
	}
}
