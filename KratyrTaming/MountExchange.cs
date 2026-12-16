using System;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Taming
{
	internal static partial class MountRuntime
	{
		// A request transfers control only. The peer which owns both records commits on
		// the game thread. Neither items nor mutation instructions are sent to a peer.
		private sealed class Selection
		{
			internal Player Player;
			internal GroundMount Mount;
			internal long World,Revision;
			internal string Slot,Bytes,Id,Ticket,Token,Gear,Bags;
			internal ItemDrop.ItemData Item;
			internal Vector2i Position;
		}
		private static Selection selection;
		private static string receipt,outcome;
		private static void FinishBook(string result)
		{
			receipt=selection?.Ticket;
			outcome=result;
			selection=null;
		}
		internal static string BookAction(Character c,string action,ItemDrop.ItemData item,long revision,string ticket)
		{
			if (action=="cancel")
			{
				if (selection!=null && selection.Ticket==ticket)
				{
					if (operation=="book") Cancel();
					else selection=null;
				}
				if (operation=="cargo" && pending?.Body==c) Cancel();
				if (c) MountCargo.CancelOpen(Known(c));
				return "";
			}
			if (receipt!=null && ticket==receipt) return outcome;
			if (action=="poll") return selection?.Ticket==ticket ? "Pending" : "Review current equipment.";
			if (pending!=null) return "A mount request is pending.";
			var m=Known(c);
			var p=Player.m_localPlayer;
			if (!ReadyForBook(m,p,revision)) return "Move closer, restore normal size and dismount. Check permissions and gear.";
			if (action=="open") { MountCargo.Open(m); return ""; }
			if (!Guid.TryParseExact(ticket,"N",out _)) return "Invalid equipment session.";
			var d=m.Data;
			if (action=="select" || action=="removeGear" || action=="removeBags")
			{
				bool incoming=action=="select";
				string id=incoming && item?.m_dropPrefab ? item.m_dropPrefab.name : "";
				if (incoming && (!MountEquipment.Item(id) || !MountEquipment.Fits(id,Policy.Species[m.Species].Posture)))
					return "Choose gear compatible with this posture.";
				string slot=(incoming ? id==MountEquipment.Bags : action=="removeBags") ? GroundMount.Bags : GroundMount.Gear;
				if (slot==GroundMount.Bags && d.GetString(GroundMount.Gear).Length==0) return "Fit a saddle or carrier first.";
				if (incoming && slot==GroundMount.Bags && Policy.Species[m.Species].CargoRows==0) return "Saddlebags disabled for this species.";
				selection=new Selection { Player=p,Mount=m,World=ZNet.instance.GetWorldUID(),Revision=revision,
					Slot=slot,Item=item,Id=id,Ticket=ticket,Token=d.GetString(MountCargo.Token),
					Gear=d.GetString(GroundMount.Gear),Bags=d.GetString(GroundMount.Bags),
					Position=item?.m_gridPos ?? default, Bytes=incoming?GroundMount.EncodeEquipment(item):null };
				if (incoming) return "";
			}
			else if (action!="confirm" || selection?.Ticket!=ticket || selection.Mount!=m || selection.Item!=item)
				return "Select the item again.";
			Begin(m,"book",item);
			if (ticket==receipt) return outcome;
			return operation=="book" ? "Pending" : "Mount unavailable.";
		}
		internal static bool ReadyForBook(GroundMount m,Player p,long revision) => m!=null && p && !p.IsDead() &&
			!p.IsTeleporting() && !p.IsAttached() && m.Body && m.Allowed(p) && !m.Occupied && !GroundMount.HalfSize(m.Data) &&
			m.Profile(out _) && m.Data.GetLong(GroundMount.EquipmentRevision)==revision;

		private static readonly Action<Inventory,bool,bool> notifyInventory=AccessTools.MethodDelegate<Action<Inventory,bool,bool>>(
			AccessTools.DeclaredMethod(typeof(Inventory),"Changed",new[]{typeof(bool),typeof(bool)}));
		private static string CommitBook(GroundMount m,Player player)
		{
			var s=selection;
			var d=m.Data;
			if (s==null || s.Mount!=m || s.Player!=player || s.World!=ZNet.instance.GetWorldUID() ||
				!ReadyForBook(m,player,s.Revision) || !d.IsOwner() || s.Revision==long.MaxValue ||
				s.Token!=d.GetString(MountCargo.Token) || s.Gear!=d.GetString(GroundMount.Gear) || s.Bags!=d.GetString(GroundMount.Bags))
				return "Equipment changed. Select again.";
			bool bags=s.Slot==GroundMount.Bags;
			if (s.Item==null && !bags && s.Bags.Length!=0) return "Remove saddlebags first.";
			if (s.Token.Length!=0)
			{
				var vault=MountCargo.Find(s.Token);
				if (!vault || MountCargo.Animal(s.Token)!=m || !vault.Allows(player) || vault.Chest.IsInUse())
					return "Close the bags and check cargo access.";
				if (bags && (!vault.GetComponent<ZNetView>().IsOwner() || vault.Chest.GetInventory().NrOfItems()!=0))
					return "Open, empty and close the bags first.";
			}
			string prior=d.GetString(s.Slot);
			var inventory=player.GetInventory();
			var input=s.Item;
			var outgoing=RideBridge.ReadItem(d,s.Slot);
			if (prior.Length==0 && d.GetString(s.Slot+".item").Length>0) return "Stored gear needs recovery.";
			if (prior.Length>0 && outgoing==null) return "Stored gear needs recovery.";
			if (outgoing!=null && inventory.GetTotalWeight()+outgoing.GetWeight()-(input?.GetWeight() ?? 0)>player.GetMaxCarryWeight())
				return "Make room for the returned gear.";
			if (input==null)
			{
				m.Remove(player,false,s.Slot,out string result);
				return result;
			}
			var pos=s.Position;
			var profile=Policy.Species[m.Species];
			if (s.Bytes.Length==0 || !MountEquipment.Item(s.Id)) return "Invalid item.";
			if (input.m_stack!=1 || input.m_equipped || input.m_dropPrefab!=MountEquipment.Item(s.Id)?.gameObject ||
				!MountEquipment.Fits(s.Id,profile.Posture) || inventory.GetItemAt(pos.x,pos.y)!=input ||
				s.Bytes.Length>16384 || GroundMount.EncodeEquipment(input)!=s.Bytes)
				return "Selected item changed. Select it again.";
			string token="";
			if (bags)
			{
				if (profile.CargoRows==0 || s.Gear.Length==0 || !MountEquipment.Fits(s.Gear,profile.Posture)) return "Compatible saddle required.";
				if (input.m_customData.TryGetValue(MountCargo.Token,out string incoming))
				{
					if (!MountCargo.Valid(incoming) || !input.m_customData.TryGetValue("KT.CargoWorld.v1",out string world) ||
						world!=s.World.ToString() || MountCargo.Attached(incoming)) return "Invalid, foreign or already attached bags.";
					var vault=MountCargo.Find(incoming);
					if (!vault || vault.Chest.IsInUse() || vault.Chest.GetInventory().NrOfItems()!=0)
						return "Move near the original closed, empty bags.";
					token=incoming;
				}
			}
			MountFit probe=null;
			try
			{
				probe=new MountFit(m.Body,m.Effective(profile),true);
				if (!probe.Safe(m.Body) || !probe.ClearSeat(player) || !probe.Exit(player,out _))
					return "Unsafe fit. Move to clear ground.";
			}
			finally { probe?.Dispose(); }
			if (outgoing==null)
			{
				m.Equip(player,input,s.Id,out string message);
				return message;
			}
			if (bags && s.Token.Length!=0)
			{
				outgoing.m_customData[MountCargo.Token]=s.Token;
				outgoing.m_customData["KT.CargoWorld.v1"]=s.World.ToString();
			}
			var list=inventory.GetAllItems();
			int index=list.IndexOf(input);
			if (index<0 || pos.x<0 || pos.y<0 || pos.x>=inventory.GetWidth() || pos.y>=inventory.GetHeight()) return "No legal return slot.";
			string oldBytes=d.GetString(s.Slot+".item");
			outgoing.m_gridPos=pos;
			try
			{
				list[index]=outgoing;
				if (bags) d.Set(MountCargo.Token,token);
				d.Set(s.Slot+".item",s.Bytes);
				d.Set(s.Slot,s.Id);
				d.Set(GroundMount.EquipmentRevision,s.Revision+1);
				m.Refresh();
				notifyInventory(inventory,true,false);
			}
			catch
			{
				list[index]=input;
				if (bags) d.Set(MountCargo.Token,s.Token);
				d.Set(s.Slot+".item",oldBytes);
				d.Set(s.Slot,prior);
				d.Set(GroundMount.EquipmentRevision,s.Revision);
				m.Refresh();
				notifyInventory(inventory,true,false);
				throw;
			}
			return "Equipment exchanged.";
		}
	}
}
