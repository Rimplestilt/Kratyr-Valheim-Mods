using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;
using HarmonyLib;

namespace Kratyr.Companions
{
	internal static partial class WardenCargo
	{
		private sealed class Gathering
		{
			internal Pickable Plant;
			internal string Output;
			internal float NextSearch, CollectUntil, CapacityCheck;
			internal int Limit;
			internal Vector3 Origin;
			internal long Actor, Session;
			internal Player Handler;
			internal int Radius;
			internal bool Credited;
			internal readonly List<ZNetView> Pickups = new();
			internal float Range, RetryAt;
			internal Pickable Blocked;
			internal ForageProgress Progress;
		}
		private static readonly ConditionalWeakTable<MonsterAI,Gathering> gathering=new();
		private const string HarvestRpc = "KC.Forage.Harvest", GatheredFor = "KC.Forage.Worker";
		private static readonly System.Reflection.FieldInfo liveDrops = AccessTools.Field(typeof(ItemDrop),"s_instances");
		private static Collider[] forageHits = new Collider[128];
		private static int Scan(Vector3 point, float radius, int mask, QueryTriggerInteraction triggers)
		{
			int count = Physics.OverlapSphereNonAlloc(point, radius, forageHits, mask, triggers);
			if (count < forageHits.Length || count >= 1024) return count;
			forageHits = new Collider[1024];
			return Physics.OverlapSphereNonAlloc(point, radius, forageHits, mask, triggers);
		}

		// RPC_Pick reads the local player ID for its effect. A dedicated server has no local player.
		[ThreadStatic] private static ZDOID harvesting;
		private static bool serverHarvest;
		private static void InstallHarvest(Harmony harmony)
		{
			try
			{
				var pick = AccessTools.DeclaredMethod(typeof(Pickable), "RPC_Pick", new[] { typeof(long), typeof(int) });
				if (pick != null) harmony.Patch(pick, transpiler: new HarmonyMethod(typeof(WardenCargo), nameof(PickEffect)));
				if (!serverHarvest) Plugin.Log.LogWarning("Server Forage disabled because the native pick effect changed.");
			}
			catch (Exception ex) { serverHarvest = false; Plugin.Log.LogWarning("Server Forage effect unavailable. " + ex.Message); }
		}
		private static IEnumerable<CodeInstruction> PickEffect(IEnumerable<CodeInstruction> instructions)
		{
			var code = new List<CodeInstruction>(instructions);
			var local = AccessTools.Field(typeof(Player), nameof(Player.m_localPlayer));
			var getId = AccessTools.Method(typeof(Character), nameof(Character.GetZDOID));
			int index = -1;
			for (int i = 1; i < code.Count; ++i)
			{
				if (!code[i-1].LoadsField(local) || !code[i].Calls(getId)) continue;
				if (index >= 0) { index = -1; break; }
				index = i;
			}
			serverHarvest = index >= 0;
			if (serverHarvest)
			{
				code[index].opcode = System.Reflection.Emit.OpCodes.Call;
				code[index].operand = AccessTools.Method(typeof(WardenCargo), nameof(PickerId));
			}
			return code;
		}
		private static ZDOID PickerId(Player player)
			=> harvesting != ZDOID.None && !player ? harvesting : player.GetZDOID();
		private static readonly HashSet<string> plants=new(StringComparer.OrdinalIgnoreCase), foods=new(StringComparer.OrdinalIgnoreCase);
		private static string forageConfig;
		private static ZNetScene forageScene;
		private static void RefreshFoods()
		{
			var scene=ZNetScene.instance;
			var config=CompanionNetwork.ForagePrefabs;
			if(forageConfig==config && ReferenceEquals(scene,forageScene)) return;
			forageConfig=config; forageScene=scene; plants.Clear(); foods.Clear();
			if(!scene) return;
			foreach(string entry in config.Split(','))
			{
				string name=entry.Trim();
				if(name.Length==0) continue;
				var prefab=scene.GetPrefab(name);
				var plant=prefab ? prefab.GetComponent<Pickable>() : null;
				var drop=plant && plant.m_itemPrefab ? plant.m_itemPrefab.GetComponent<ItemDrop>() : null;
				if(!drop || !Edible(drop.m_itemData)) continue;
				plants.Add(name); foods.Add(plant.m_itemPrefab.name);
			}
		}
		private static bool Edible(ItemDrop.ItemData item) => item?.m_shared!=null && item.m_shared.m_itemType==ItemDrop.ItemData.ItemType.Consumable
			&& (item.m_shared.m_food>0 || item.m_shared.m_foodStamina>0 || item.m_shared.m_foodEitr>0);
		private static bool AllowedInPack(ZDO data, ItemDrop.ItemData item)
			=> Construct.Valid(data) || Specializations.Classify(data) != CompanionKind.Beast || Edible(item);

		private static bool ForageFood(ItemDrop.ItemData item)
		{
			RefreshFoods();
			return Edible(item) && item.m_dropPrefab && foods.Contains(item.m_dropPrefab.name);
		}
		internal static bool Gather(MonsterAI ai, ZDO data, long actor, float dt, long session)
		{
			var trip = gathering.GetOrCreateValue(ai);
			var pos = ai.transform.position;
			float now = Time.time;
			if (trip.Actor != actor || trip.Session != session)
			{
				trip.Plant = trip.Blocked = null;
				trip.Output = null;
				trip.NextSearch = trip.CapacityCheck = 0;
				trip.Actor = actor;
				trip.Session = session;
			}
			if (!trip.Plant && now < trip.NextSearch) return false;
			// Avoid another full AI evaluation between searches. Recheck combat before every move or pickup.
			if (ai.IsAlerted() || ai.IsSleeping() || BehaviorPatches.HasCombatTarget(ai)
				|| !CompanionNetwork.CanGather(data,actor) || GameAccess.Tame(ai)?.HaveRider() != false
				|| !ai.TryGetComponent<Character>(out var body) || body.InAttack() || body.IsDead() || body.IsTeleporting())
			{
				trip.Plant = null;
				trip.NextSearch = now + .5f;
				return false;
			}
			if (now >= trip.CapacityCheck)
			{
				trip.CapacityCheck = now + 2f;
				trip.Handler = GameAccess.FindPlayer(actor);
				int rank = CompanionAbilities.Rank(GameAccess.Data(trip.Handler), CompanionAbility.Forage);
				trip.Radius = SpeciesPerks.Radius(data,rank);
				trip.Limit = Math.Min(AbilityProgression.ForageSlots(rank), OwnerCapacity(data));
				trip.Range = CompanionNetwork.ForageReach(actor, trip.Radius);
				if (trip.Limit <= 0 || !trip.Handler || !CompanionNetwork.AbilityFollower(data, actor,
					trip.Handler.GetPlayerName(), CompanionAbility.Forage, trip.Handler.transform.position, continuing: true, customRange: trip.Radius + 4f))
					trip.Limit = 0;
			}
			int limit = trip.Limit;
			var handler = trip.Handler;
			if (limit <= 0 || !handler || handler.IsDead() || handler.IsTeleporting() || Count(data) > limit
				|| (handler.transform.position-pos).sqrMagnitude > trip.Range*trip.Range)
			{
				trip.Plant = null;
				trip.NextSearch = now + 1f;
				return false;
			}
			if(trip.Output!=null)
			{
				if(now>trip.CollectUntil) trip.Output=null;
				else if(now>=trip.NextSearch)
				{
					trip.NextSearch=now+.35f;
					Collect(trip,data,actor,limit);
				}
				if(trip.Output!=null) return true;
			}
			if(!trip.Plant || !trip.Plant.CanBePicked() || trip.Plant.GetPicked())
			{
				trip.Plant=null;
				if(now<trip.NextSearch) return false;
				trip.NextSearch=now+2f;
				RefreshFoods();
				bool slotsOccupied=Count(data)>=limit;
				var pack=slotsOccupied ? Read(data) : null;
				if(slotsOccupied && (pack==null || !pack.GetAllItems().Exists(item=>item.m_stack<item.m_shared.m_maxStackSize))) return false;
				int hits=Scan(pos,trip.Radius,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Collide);
				trip.Progress=default;
				float nearest=float.PositiveInfinity;
				for(int i=0;i<hits;i++)
				{
					var plant=forageHits[i].GetComponentInParent<Pickable>();
					forageHits[i]=null;
					if(now<trip.RetryAt && trip.Blocked==plant) continue;
					if(!plant || !plant.CanBePicked() || plant.GetPicked() || !plants.Contains(Utils.GetPrefabName(plant.gameObject))) continue;
					if(slotsOccupied && (!plant.m_itemPrefab.TryGetComponent<ItemDrop>(out var food) || SpaceFor(pack,food.m_itemData,-1,limit)<=0)) continue;
					var at=plant.transform.position;
					float distance=(at-pos).sqrMagnitude;
					if(distance>=nearest || distance>trip.Radius*trip.Radius || (at-handler.transform.position).sqrMagnitude>trip.Range*trip.Range || !AbilityWork.HasAccess(at,actor)) continue;
					trip.Plant=plant; nearest=distance;
				}
			}
			var target=trip.Plant;
			if(!target) return false;
			var location=target.transform.position;
			if ((location-handler.transform.position).sqrMagnitude > trip.Range*trip.Range)
			{
				trip.Plant=null;
				return true;
			}
			float distanceLeft=(location-pos).magnitude;
			if (distanceLeft>2f && trip.Progress.Stalled(distanceLeft,now))
			{
				trip.Blocked=target;
				trip.RetryAt=now+12f;
				trip.Plant=null;
				ai.StopMoving();
				return true;
			}
			if(distanceLeft>2f) { BehaviorPatches.MoveForMood(ai,dt,location,1.4f); return true; }
			ai.StopMoving();
			trip.Plant=null;
			if(!AbilityWork.HasAccess(location,actor) || !target.CanBePicked() || target.GetPicked()
				|| target.m_tarPreventsPicking && target.TryGetComponent<Floating>(out var floating) && floating.IsInTar()) return true;
			var view=target.GetComponent<ZNetView>();
			if(!view || !view.IsValid() || view.GetZDO().GetOwner()==0) return true;
			trip.Output=target.m_itemPrefab.name; trip.Origin=location; trip.Credited=false;
			trip.CollectUntil=now+5f; trip.NextSearch=now+.35f;
			// The plant owner performs the native harvest, including regrowth, yield scaling and competing requests.
			if(view.IsOwner()) Harvest(ZNet.GetUID(),data.m_uid,view.GetZDO().m_uid,session);
			else ZRoutedRpc.instance.InvokeRoutedRPC(view.GetZDO().GetOwner(),HarvestRpc,data.m_uid,view.GetZDO().m_uid,session);
			return true;
		}
		private static void Harvest(long sender,ZDOID workerId,ZDOID plantId,long session)
		{
			var worker=ZDOMan.instance.GetZDO(workerId);
			var plantObject=GameAccess.Instance(plantId);
			var plant=plantObject ? plantObject.GetComponent<Pickable>() : null;
			if(worker==null || worker.GetOwner()!=sender
				|| !plant || !plant.CanBePicked() || plant.GetPicked() || (!Player.m_localPlayer && !serverHarvest)
				|| (worker.GetPosition()-plant.transform.position).sqrMagnitude>9f) return;
			var view=plant.GetComponent<ZNetView>();
			long actor=worker.GetLong(CompanionState.ControllerKey);
			RefreshFoods();
			if(!view || !view.IsValid() || !view.IsOwner() || !CompanionNetwork.ValidHarvest(worker,actor,session,plant.transform.position)
				|| !plants.Contains(Utils.GetPrefabName(plantObject))
				|| !AbilityWork.HasAccess(plant.transform.position,actor)
				|| plant.m_tarPreventsPicking && plant.TryGetComponent<Floating>(out var floating) && floating.IsInTar()) return;
			if(liveDrops?.GetValue(null) is not List<ItemDrop> drops) return;
			// A local native pick spawns its drops synchronously. Only newly appended matching drops belong to this harvest.
			int before=drops.Count;
			string output=plant.m_itemPrefab.name;
			var previous = harvesting;
			try
			{
				harvesting = workerId;
				view.InvokeRPC("RPC_Pick",0);
			}
			finally { harvesting = previous; }
			for(int i=before;i<drops.Count;i++)
			{
				var item=drops[i];
				if(item && Utils.GetPrefabName(item.gameObject)==output && GameAccess.Data(item) is ZDO spawned && spawned.IsOwner())
					spawned.Set(GatheredFor,workerId);
			}
		}
		private static void Collect(Gathering trip,ZDO data,long actor,int limit)
		{
			// An inventory edit or a rank change can happen between picking and collecting.
			limit = Math.Min(limit, OwnerCapacity(data));
			if (limit <= 0) return;
			Inventory cargo = null;
			long accepted = 0;
			var pickups = trip.Pickups;
			pickups.Clear();
			bool waiting = false;
			int hits=Scan(trip.Origin,4f,PickupMask,QueryTriggerInteraction.UseGlobal);
			for(int i=0;i<hits;i++)
			{
				var drop=forageHits[i].GetComponentInParent<ItemDrop>();
				forageHits[i]=null;
				if (!drop || !drop.TryGetComponent<ZNetView>(out var view) || !view.IsValid()
					|| view.GetZDO().GetZDOID(GatheredFor) != data.m_uid || pickups.Contains(view)
					|| Utils.GetPrefabName(drop.gameObject) != trip.Output || !AbilityWork.HasAccess(drop.transform.position, actor)
					|| (data.GetPosition()-drop.transform.position).sqrMagnitude > 36f) continue;
				if (!AvailableDrop(drop)) { waiting = true; continue; }
				if (!view.IsOwner()) { drop.RequestOwn(); waiting = true; continue; }
				cargo ??= Read(data);
				if (cargo == null || !ForageFood(drop.m_itemData) || SpaceFor(cargo,drop.m_itemData,-1,limit) < drop.m_itemData.m_stack) continue;
				InsertStack(cargo,drop.m_itemData.Clone(),-1,limit);
				accepted += drop.m_itemData.m_stack;
				pickups.Add(view);
			}
			// Commit once per batch, then remove only the distinct drops included in that write.
			if (pickups.Count == 0 || !Write(data,cargo)) return;
			foreach (var view in pickups) view.Destroy();
			Chronicle.WorkerActivity(actor, "beastmaster.forage_items", accepted);
			pickups.Clear();
			if (!waiting) { trip.Output = null; trip.NextSearch = Time.time + 1f; }
			if (!trip.Credited)
			{
				trip.Credited = true;
				CompanionNetwork.ReportForage(data, trip.Session);
			}
		}
	}
}
