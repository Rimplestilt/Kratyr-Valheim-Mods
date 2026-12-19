using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;
using BepInEx;
using HarmonyLib;
using UnityEngine;
using Item = ItemDrop.ItemData;

namespace Kratyr.Companions
{
	internal static class PersonalGolemStorage
	{
		private const string SaveKey = "Kratyr.PersonalGolemStorage.v1", FilterSlot = "KC.PersonalFilterSlot";
		internal const int Columns = 15, Limit = 150;
		internal static Inventory Bag { get; private set; }
		private static Player owner;
		internal static int Revision { get; private set; }
		internal static int Capacity => CompanionNetwork.CanUseAbilities ? Mathf.Clamp(CompanionAbilities.LocalRank(CompanionAbility.PersonalGolemStorage)*3,0,Limit) : 0;
		internal static int Visible
		{
			get
			{
				int count = Capacity;
				if (Bag != null && count < Limit)
					foreach (var item in Bag.GetAllItems())
						count = Math.Max(count, ConstructStorage.Slot(Bag, item) + 1);
				return count;
			}
		}
		internal static bool Control => UnityInput.Current.GetKey(KeyCode.LeftControl) || UnityInput.Current.GetKey(KeyCode.RightControl);
		internal static readonly AccessTools.FieldRef<InventoryGui,Item> Drag = AccessTools.FieldRefAccess<InventoryGui,Item>("m_dragItem");
		internal static readonly AccessTools.FieldRef<InventoryGui,Inventory> Source = AccessTools.FieldRefAccess<InventoryGui,Inventory>("m_dragInventory");
		internal static readonly Action<InventoryGui,Item,Inventory,int> Hand = AccessTools.MethodDelegate<Action<InventoryGui,Item,Inventory,int>>(AccessTools.Method(typeof(InventoryGui),"SetupDragItem"));

		internal static void Install(Harmony harmony)
		{
			var type = typeof(PersonalGolemStorage);
            harmony.Patch(AccessTools.Method(typeof(Humanoid),"Pickup",new[]{typeof(GameObject),typeof(bool),typeof(bool)}),
                transpiler:new HarmonyMethod(type,nameof(RoutePickup)));
            harmony.Patch(AccessTools.Method(typeof(Player),"AutoPickup"),
                transpiler:new HarmonyMethod(type,nameof(RouteCapacity)));
			harmony.Patch(AccessTools.Method(typeof(InventoryGui),"OnSelectedItem"),prefix:new HarmonyMethod(type,nameof(SelectNative)));
		}

		private static IEnumerable<CodeInstruction> RoutePickup(IEnumerable<CodeInstruction> codes) =>
            Redirect(codes,"AddItem",new[]{typeof(Item)},nameof(AddGround));
        private static IEnumerable<CodeInstruction> RouteCapacity(IEnumerable<CodeInstruction> codes) =>
            Redirect(codes,"CanAddItem",new[]{typeof(Item),typeof(int)},nameof(CanPickUp));
        private static IEnumerable<CodeInstruction> Redirect(IEnumerable<CodeInstruction> codes,string method,Type[] args,string replacement)
        {
            var original=AccessTools.Method(typeof(Inventory),method,args);
            var target=AccessTools.Method(typeof(PersonalGolemStorage),replacement);
            foreach(var code in codes)
            {
                if(code.Calls(original)){code.opcode=OpCodes.Call;code.operand=target;}
                yield return code;
            }
        }

		internal static void Reset() { owner = null; Bag = null; Revision++; ComponentStoragePanel.Reset(); }
		internal static bool Open(Player p)
		{
			if (!p || p != Player.m_localPlayer || !ConstructContent.Ready || !ObjectDB.instance) return false;
			if (ReferenceEquals(owner,p)) return Bag != null;
			ComponentStoragePanel.Reset();
			owner = p;
			var inventory = new Inventory("Component storage",null,Columns,10);
			try
			{
				if (p.m_customData.TryGetValue(SaveKey,out string saved))
					{
					int separator = saved.IndexOf(':');
					if(separator<1 || !int.TryParse(saved.Substring(0,separator),out int expected) || expected<0 || expected>Limit)
						throw new FormatException("Invalid component storage header.");
					inventory.Load(new ZPackage(Convert.FromBase64String(saved.Substring(separator+1))));
					if(inventory.NrOfItems()!=expected) throw new FormatException("Some stored items could not be loaded.");
				}
			}
			catch(Exception e) { Bag=null; Plugin.ReportFault("Load component storage",e); return false; }
			Bag = inventory;
			inventory.m_onChanged += () =>
			{
				if (!ReferenceEquals(Bag,inventory) || !p) return;
				var packet = new ZPackage();
				inventory.Save(packet);
				p.m_customData[SaveKey] = inventory.NrOfItems() + ":" + packet.GetBase64();
				Revision++;
			};
			Revision++;
			return true;
		}

		private static int Free(Inventory pack, Item item)
		{
			var p = Player.m_localPlayer;
			if (!p || p.GetInventory()!=pack || !ConstructContent.Ready || Capacity==0 || !ConstructStorage.CanDeposit(item) || !Open(p)) return -1;
			for(int i=0;i<Capacity;i++) if (ConstructStorage.At(Bag,i)==null) return i;
			return -1;
		}
		internal static bool CanPickUp(Inventory pack,Item item,int count) => Free(pack,item)>=0 || pack.CanAddItem(item,count);
		internal static bool AddGround(Inventory pack,Item item)
		{
			int slot=Free(pack,item);
			return slot>=0 && Bag.AddItem(item,new Vector2i(slot%Columns,slot/Columns)) || pack.AddItem(item);
		}

		// Filter positions are per item. Its native inventory coordinates always describe the All view.
		internal static Item[] View(int filter)
		{
			if (filter==0)
			{
				var all = new Item[Visible];
				foreach (var item in Bag.GetAllItems()) all[ConstructStorage.Slot(Bag,item)]=item;
				return all;
			}
			return FilteredCells(Visible,Bag.GetAllItems().Where(item=>ConstructStorage.Rank(item)==filter));
		}

		internal static Item[] FilteredCells(int size,IEnumerable<Item> matching)
		{
			var cells = new Item[size];
			var remaining = new List<Item>();
			foreach(var item in matching)
			{
				if(item.m_customData.TryGetValue(FilterSlot,out var text) && int.TryParse(text,out int i) && (uint)i<cells.Length && cells[i]==null) cells[i]=item;
				else remaining.Add(item);
			}
			int next=0;
			foreach(var item in remaining) { while(cells[next]!=null) next++; cells[next++]=item; }
			return cells;
		}
		internal static void SetFilterPosition(Item item,int slot)
		{
			var cells=View(ConstructStorage.Rank(item));
			if((uint)slot>=cells.Length || !Bag.ContainsItem(item)) return;
			int old=Array.IndexOf(cells,item);
			if(old<0) return;
			cells[old]=cells[slot];
			cells[slot]=item;
			for(int i=0;i<cells.Length;i++) if(cells[i]!=null) cells[i].m_customData[FilterSlot]=i.ToString();
			ConstructStorage.Changed(Bag,true,false);
		}

		internal static void Sort()
		{
			int index=0;
			foreach(var item in Bag.GetAllItems().OrderBy(ConstructStorage.Rank).ThenBy(i=>Localization.instance.Localize(i.m_shared.m_name),StringComparer.CurrentCultureIgnoreCase).ThenBy(i=>ConstructStorage.Slot(Bag,i)).ToArray())
			{
				item.m_gridPos=new Vector2i(index%Columns,index/Columns); index++;
			}
			ConstructStorage.Changed(Bag,true,false);
		}
		internal static bool KeepDrag(InventoryGui gui) =>
			Bag != null && Source(gui) == Bag && owner && owner == Player.m_localPlayer && !owner.IsDead()
			&& ComponentStoragePanel.AttachedTo(gui) && Drag(gui) is Item held && Bag.ContainsItem(held);

		internal static void Click(int filter,int index)
		{
			var gui=InventoryGui.instance;
			var pack=Player.m_localPlayer.GetInventory();
			
			bool standalone=ComponentStoragePanel.Standalone;
			var held=standalone ? ComponentStoragePanel.Selected : Drag(gui);
			var source=standalone ? (held!=null && Bag.ContainsItem(held) ? Bag : pack) : Source(gui);
			var next=ClickStorageSlot(pack,filter,index,held,source,Control);
			if(held==next) return;
			if(standalone) ComponentStoragePanel.Select(next);
			else Hand(gui,next,next==null ? null : Bag,next==null ? 0 : 1);
		}

		internal static Item ClickStorageSlot(Inventory pack,int filter,int index,Item held,Inventory source,bool control)
		{
			var cells=View(filter);
			if((uint)index>=cells.Length) return held;
			var target=cells[index];
			if(held==null)
			{
				if(target==null || !control) return target;
				if(pack.CanAddItem(target,1)) pack.MoveItemToThis(Bag,target);
				else Player.m_localPlayer.Message(MessageHud.MessageType.TopLeft,"Your inventory is full.");
				return null;
			}
			if(source!=pack && source!=Bag || !source.ContainsItem(held)) return null;
			if(!ConstructStorage.CanDeposit(held) || filter!=0 && ConstructStorage.Rank(held)!=filter || index>=Capacity) return held;
			if(filter!=0 && source==Bag)
			{
				int old=Array.IndexOf(cells,held);
				if(old<0) return held;
				cells[old]=target;
				cells[index]=held;
			}
			else
			{
				int to=filter==0 ? index : target!=null ? ConstructStorage.Slot(Bag,target) : Free(pack,held);
				if(to<0 || to>=Capacity) return held;
				if(held!=target) ConstructStorage.MoveParts(source,Bag,held,target,ConstructStorage.Slot(source,held),to);
				cells[index]=held;
			}
			if(filter!=0)
			{
				for(int i=0;i<cells.Length;i++) if(cells[i]!=null) cells[i].m_customData[FilterSlot]=i.ToString();
				ConstructStorage.Changed(Bag,true,false);
			}
			return null;
		}
		internal static void DepositCarried(Inventory pack, Item item)
		{
			if (!pack.ContainsItem(item) || !ConstructStorage.CanDeposit(item)) return;
			int slot=Free(pack,item);
			if(slot>=0) ConstructStorage.MoveParts(pack,Bag,item,null,ConstructStorage.Slot(pack,item),slot);
			else Player.m_localPlayer.Message(MessageHud.MessageType.TopLeft,"Component storage is full.");
		}

		internal static void ClickAbilityPack(int slot)
		{
			var pack=Player.m_localPlayer.GetInventory();
			ComponentStoragePanel.Select(ClickPackSlot(pack,slot,ComponentStoragePanel.Selected,Control));
		}

		internal static Item ClickPackSlot(Inventory pack,int slot,Item held,bool control)
		{
			if(slot<0 || slot>=pack.GetWidth()*pack.GetHeight()) return held;
			var target=ConstructStorage.At(pack,slot);
			if(held==null)
			{
				if(control && ConstructStorage.CanDeposit(target)) { DepositCarried(pack,target); return null; }
				return target;
			}
			if(held==target) return null;
			if(pack.ContainsItem(held))
				return WardenCargo.MovePlayerItem(held,ConstructStorage.Slot(pack,held),slot) ? null : held;
			if(Bag==null || !Bag.ContainsItem(held)) return null;
			if(target!=null && (!ConstructStorage.CanDeposit(target) || ConstructStorage.Slot(Bag,held)>=Capacity)) return held;
			ConstructStorage.MoveParts(Bag,pack,held,target,ConstructStorage.Slot(Bag,held),slot);
			return null;
		}

		private static bool SelectNative(InventoryGui __instance,InventoryGrid __0,Item __1,Vector2i __2,InventoryGrid.Modifier __3)
		{
			if(!Player.m_localPlayer || !Open(Player.m_localPlayer)) return true;
			var pack=Player.m_localPlayer.GetInventory();
			var held=Drag(__instance);
			if(held!=null && Source(__instance)==Bag)
			{
				if(__0.GetInventory()!=pack || !Bag.ContainsItem(held) || __1!=null && (!ConstructStorage.CanDeposit(__1) || ConstructStorage.Slot(Bag,held)>=Capacity)) return false;
				if(__2.x<0 || __2.y<0 || __2.x>=pack.GetWidth() || __2.y>=pack.GetHeight()) return false;
				ConstructStorage.MoveParts(Bag,pack,held,__1,ConstructStorage.Slot(Bag,held),__2.y*pack.GetWidth()+__2.x);
				Hand(__instance,null,null,0); return false;
			}
			if(__0.GetInventory()!=pack || held!=null || __instance.IsContainerOpen() || !Control || !ConstructStorage.CanDeposit(__1)) return true;
			int to=Free(pack,__1);
			if(to>=0) ConstructStorage.MoveParts(pack,Bag,__1,null,ConstructStorage.Slot(pack,__1),to);
			else if(Capacity>0) Player.m_localPlayer.Message(MessageHud.MessageType.TopLeft,"Component storage is full.");
			return Capacity==0;
		}
	}
}
