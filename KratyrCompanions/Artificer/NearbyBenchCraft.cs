using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class NearbyBenchCraft
	{
		internal const float Range=10f;
		private const string ShareRpc="KC_BenchCraftChest";
		private static readonly List<Container> chests=new();
		private static readonly Dictionary<string,int> stock=new();
		private static CraftingStation station;
		private static float refreshAt, deadline, retryAt;
		private static Action waiting;
		private static HashSet<Inventory> requiredChests;
		private static Dictionary<string,int> pendingCosts;
		internal static bool Busy => waiting!=null;

		internal static void Register(ZRoutedRpc rpc) => rpc.Register<ZDOID,ZDOID,ZDOID>(ShareRpc,Share);
		internal static void Reset()
		{
			station=null; chests.Clear(); stock.Clear(); waiting=null; pendingCosts=null; requiredChests=null; refreshAt=0;
		}

		private static bool Accessible(CraftingStation bench,Container chest,long actor)
		{
			var data=chest ? GameAccess.Data(chest) : null;
			return bench && chest && data!=null && (data.GetPosition()-bench.transform.position).sqrMagnitude<=Range*Range &&
				data.GetInt(ZDOVars.s_inUse)==0 && WardenCargo.CanAccessChest(chest,data,actor);
		}

		private static void Share(long sender,ZDOID benchId,ZDOID chestId,ZDOID playerId)
		{
			var player=ZDOMan.instance.GetZDO(playerId);
			var chestObject=GameAccess.Instance(chestId);
			var benchObject=GameAccess.Instance(benchId);
			if(player==null || player.GetOwner()!=sender || player.GetBool(ZDOVars.s_dead) || !benchObject || !chestObject ||
				!benchObject.TryGetComponent<CraftingStation>(out var bench) || bench.m_name!=ConstructWorkbench.StationName ||
				(player.GetPosition()-bench.transform.position).sqrMagnitude>16f || !chestObject.TryGetComponent<Container>(out var chest)) return;
			var data=GameAccess.Data(chest);
			long actor=GameAccess.PlayerId(player);
			if(data?.IsOwner()!=true || !AbilityWork.HasAccess(bench.transform.position,actor) || !Accessible(bench,chest,actor)) return;
			ZDOMan.instance.ForceSendZDO(sender,chestId);
			data.SetOwner(sender);
		}

		private static void Scan(CraftingStation bench)
		{
			if(station!=bench) Reset();
			if(!bench || Time.unscaledTime<refreshAt) return;
			station=bench; refreshAt=Time.unscaledTime+.5f;
			chests.Clear(); stock.Clear();
			var seen=new HashSet<Container>();
			foreach(var hit in Physics.OverlapSphere(bench.transform.position,Range,LayerMask.GetMask("piece","piece_nonsolid","Default"),QueryTriggerInteraction.Ignore))
			{
				var chest=hit.GetComponentInParent<Container>();
				if(!chest || !seen.Add(chest) || !Accessible(bench,chest,Player.m_localPlayer.GetPlayerID())) continue;
				ConstructStorage.Refresh(chest);
				if(chest.GetInventory()==null) continue;
				chests.Add(chest);
				foreach(var item in chest.GetInventory().GetAllItems())
				{
					if(!item.m_dropPrefab || item.m_equipped) continue;
					string id=Utils.GetPrefabName(item.m_dropPrefab);
					stock.TryGetValue(id,out int count); stock[id]=count+item.m_stack;
				}
			}
			chests.Sort((a,b)=>(a.transform.position-bench.transform.position).sqrMagnitude.CompareTo((b.transform.position-bench.transform.position).sqrMagnitude));
		}

		internal static int Count(CraftingStation bench,string id)
		{
			if(!bench) return 0;
			Scan(bench);
			return stock.TryGetValue(id,out int count) ? count : 0;
		}

		internal static IEnumerable<Inventory> Supplies(Inventory pack,CraftingStation bench,bool owned)
		{
			yield return pack;
			if(!bench) yield break;
			Scan(bench);
			foreach(var chest in chests)
			{
				if(!Accessible(bench,chest,Player.m_localPlayer.GetPlayerID()) || owned && !GameAccess.Data(chest).IsOwner()) continue;
				if(owned) ConstructStorage.Refresh(chest);
				yield return chest.GetInventory();
			}
		}

		internal static string Start(CraftingStation bench,Dictionary<string,int> costs,Action action,HashSet<Inventory> exact=null)
		{
			if(Busy) return "Waiting for chest access.";
			if(exact?.Count>0 && !bench) return "Enable Use nearby to assemble from chests.";
			if(!(exact?.Count>0) && (!bench || ConstructAssembly.CanAfford(Player.m_localPlayer.GetInventory(),costs))) { action(); return null; }
			Scan(bench);
			requiredChests=exact; waiting=action; pendingCosts=new Dictionary<string,int>(costs);
			deadline=Time.unscaledTime+5f; retryAt=0;
			return Tick(bench);
		}

		internal static string Tick(CraftingStation bench)
		{
			if(!Busy) return null;
			if(!bench || station!=bench || ConstructWorkbench.Block(Player.m_localPlayer,bench)!=null || Time.unscaledTime>deadline)
			{ Reset(); return "Chest access changed or timed out. Try crafting again."; }
			if(Time.unscaledTime<retryAt) return null;
			retryAt=Time.unscaledTime+.4f;
			Scan(bench);
			var pack=Player.m_localPlayer.GetInventory();
			var missing=pendingCosts.ToDictionary(c=>c.Key,c=>Math.Max(0,c.Value-ConstructAssembly.CountMaterial(pack,c.Key)));
			bool requested=false;
			foreach(var chest in chests)
			{
				if(!Accessible(bench,chest,Player.m_localPlayer.GetPlayerID())) continue;
				var data=GameAccess.Data(chest);
				bool needed=requiredChests?.Contains(chest.GetInventory())==true;
				foreach(var id in pendingCosts.Keys)
				{
					int take=Math.Min(missing[id],ConstructAssembly.CountMaterial(chest.GetInventory(),id));
					if(take>0) { missing[id]-=take; needed=true; }
				}
				if(needed && !data.IsOwner())
				{
					requested=true;
					if(data.GetOwner()!=0) ZRoutedRpc.instance.InvokeRoutedRPC(data.GetOwner(),ShareRpc,GameAccess.Data(bench).m_uid,data.m_uid,GameAccess.Data(Player.m_localPlayer).m_uid);
				}
			}
			if(missing.Values.Any(n=>n>0)) { Reset(); return "Missing crafting materials."; }
			if(requested) return "Waiting for nearby chest access.";
			var commit=waiting; waiting=null; pendingCosts=null; requiredChests=null;
			commit(); refreshAt=0;
			return null;
		}
	}
}
