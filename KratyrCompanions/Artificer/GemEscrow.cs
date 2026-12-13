using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Item = ItemDrop.ItemData;

namespace Kratyr.Companions
{
	// The player and chest inventories are local to their owner. Hand off actual
	// stacks in the locked bench, never a client assertion of a Dust discount.
	internal static partial class ConstructAssembly
	{
		internal static bool StageGems(Player player,Inventory shelf,Dictionary<string,int> payment,long ticket)
		{
			if (payment.Count==0) return true;
			if (!GatherCosts(player.GetInventory(),payment,out var inputs,ConstructWorkbench.MaterialBench)) return false;
			var staged=new List<Item>();
			foreach (var input in inputs)
			{
				var copy=input.Stack.Clone();
				copy.m_stack=input.Count;
				copy.m_customData=new Dictionary<string,string>(input.Stack.m_customData) {
					[ConstructStorage.GemOwner]=player.GetPlayerID().ToString(),
					[ConstructStorage.GemTicket]=ticket.ToString()
				};
				staged.Add(copy);
			}
			if (staged.Count+shelf.GetAllItems().Count>ConstructStorage.Capacity) return false;
			return Exchange(player,inputs,null,()=>ConstructStorage.PlaceGems(shelf,staged));
		}
	}

	internal static partial class ConstructStorage
	{
		internal const string GemOwner="KC.Bench.GemOwner", GemTicket="KC.Bench.GemTicket";
		internal static bool GemHold(Item item) => item!=null && item.m_customData.ContainsKey(GemTicket);
		internal static bool HeldFor(Item item,long actor) => GemHold(item) && item.m_customData.TryGetValue(GemOwner,out var id) && id==actor.ToString();

		internal static void PlaceGems(Inventory shelf,List<Item> items)
		{
			try
			{
				foreach (var item in items)
				{
					int slot=FirstEmpty(shelf);
					if (slot<0) throw new InvalidOperationException("No space for payment.");
					item.m_gridPos=Position(shelf,slot);
					shelf.GetAllItems().Add(item);
				}
				Changed(shelf,true,false);
			}
			catch
			{
				foreach (var item in items) shelf.GetAllItems().Remove(item);
				Changed(shelf,true,false);
				throw;
			}
		}

		// Only mutate the host's private inventory copy. Failure discards the copy.
		internal static bool ConsumeGems(Inventory copy,long actor,long ticket,int[] expected)
		{
			var remaining=(int[])expected.Clone();
			foreach (var stack in copy.GetAllItems().ToArray())
			{
				if (!HeldFor(stack,actor) || stack.m_customData[GemTicket]!=ticket.ToString()) continue;
				int i=Array.FindIndex(GemPayment.Gems,g=>Deployment.IsItem(stack,g.Id));
				if (i<0 || stack.m_equipped || stack.m_stack<1 || stack.m_stack>stack.m_shared.m_maxStackSize || stack.m_stack>remaining[i]) return false;
				remaining[i]-=stack.m_stack;
				copy.GetAllItems().Remove(stack);
			}
			return remaining.All(n=>n==0);
		}

		// Host rejects, lost replies and disconnects all leave the original gems
		// recoverable. Take them only under a fresh exclusive bench grant.
		internal static string ReturnGems(Inventory pack,long actor) => QueueWrite(shelf=>
		{
			if (Player.m_localPlayer.GetPlayerID()!=actor || pack!=Player.m_localPlayer.GetInventory()) return ChangedSelection;
			foreach (var stack in shelf.GetAllItems().Where(s=>HeldFor(s,actor)).ToArray())
			{
				var free=FindEmptySlot(pack,false);
				if (free.x<0) return "Make space in your inventory and recover the remaining gems.";
				stack.m_customData.Remove(GemOwner);
				stack.m_customData.Remove(GemTicket);
				MoveParts(shelf,pack,stack,null,Slot(shelf,stack),free.y*pack.GetWidth()+free.x);
			}
			return "Unspent gems returned.";
		});
	}

	internal static partial class ConstructWorkbench
	{
		private static void DrawGemReturns(Inventory pack,Inventory shelf)
		{
			long actor=Player.m_localPlayer.GetPlayerID();
			if (shelf.GetAllItems().Any(s=>ConstructStorage.HeldFor(s,actor))
				&& Button("Recover unspent gems",!ConstructStorage.Opening))
				pending=()=>status=ConstructStorage.ReturnGems(pack,actor);
		}
	}
}
