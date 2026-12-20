using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class WardenCargo
	{
		private const string CargoKey = "KratyrCompanions.WardenCargo", RequestRpc = "KC_UnloadCargo_v3", UnloadRpc = "KC_UnloadCargoOwner_v3";
		private static readonly int CountKey = "KratyrCompanions.WardenCargoCount".GetStableHashCode();
		private const string CapacityOwnerKey = "KratyrCompanions.CargoCapacityOwner", CapacityKey = "KratyrCompanions.CargoCapacity";
		private const string PickupPrefabKey = "KratyrCompanions.HaulPrefab";
		private static readonly string[] ExtraPickupTargets = { "KratyrCompanions.HaulTarget2", "KratyrCompanions.HaulTarget3" };
		private static readonly string[] ExtraPickupPrefabs = { "KratyrCompanions.HaulPrefab2", "KratyrCompanions.HaulPrefab3" };
		private const string ChestOwnershipRpc = "KC_StockpileChestOwner_v1";
		private static readonly Func<Container, long, bool> ChestAccess = AccessTools.MethodDelegate<Func<Container, long, bool>>(
			AccessTools.DeclaredMethod(typeof(Container), "CheckAccess", new[] { typeof(long) }));
		private static readonly Collider[] Nearby = new Collider[96];
		private sealed class Trip
		{
			internal ItemDrop Target;
			internal float NextSearch;
			internal int CargoSnapshot;
			internal Inventory Cargo;
		}
		private sealed class CapacityPreview { internal string Encoded; internal bool StackSpace; }
		private static readonly ConditionalWeakTable<ZDO, CapacityPreview> capacityPreviews = new ConditionalWeakTable<ZDO, CapacityPreview>();
		private static readonly ConditionalWeakTable<MonsterAI, Trip> trips = new ConditionalWeakTable<MonsterAI, Trip>();
		private static string cachedFilter;
		private static readonly HashSet<string> filters = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
		private static readonly int PickupMask = LayerMask.GetMask("item", "Default");
		private static readonly int AimMask = LayerMask.GetMask("item", "Default", "static_solid", "terrain", "piece");
		private const float PickupRange = 7f, UnloadRange = 5f;

		internal static void Install(Harmony harmony)
		{
			InstallHarvest(harmony);
			var death = AccessTools.DeclaredMethod(typeof(Character), "OnDeath", Type.EmptyTypes);
			if (death != null) harmony.Patch(death, prefix: new HarmonyMethod(typeof(WardenCargo), nameof(OnDeath)) { priority = Priority.Last });
		}

		internal static void Register(ZRoutedRpc rpc)
		{
			rpc.Register<ZDOID, int, int, int>(RequestRpc, ReceiveRequest);
			rpc.Register<ZDOID, long, int, int, int>(UnloadRpc, ReceiveUnload);
			rpc.Register<ZDOID, ZDOID, long>(ChestOwnershipRpc, ShareChest);
			rpc.Register<ZDOID,ZDOID,long>(HarvestRpc,Harvest);
			RegisterPickup(rpc);
			RegisterCargoEdits(rpc);
		}

		internal static int Count(ZDO data) => data?.GetInt(CountKey, 0) ?? 0;
		internal static int Capacity(int rank) => AbilityProgression.HaulCapacity(rank);
		internal static int OwnerCapacity(ZDO data)
		{
			long owner = data?.GetLong(CompanionState.OwnerKey, 0L) ?? 0L;
			if (owner != 0L && Construct.Valid(data)) return ConstructPockets.Capacity(data);
			if (owner!=0 && GameAccess.Tamed(data) && Specializations.Classify(data)==CompanionKind.Beast)
			{
				var keeper=Specializations.PlayerRecord(owner);
				int rank = keeper != null ? CompanionAbilities.Rank(keeper, CompanionAbility.Forage)
					: data.GetLong(CapacityOwnerKey) == owner ? data.GetInt("KC.Forage.PackRank") : 0;
				return AbilityProgression.ForageSlots(rank);
			}
			if (owner == 0L || !GameAccess.Tamed(data) || Specializations.Classify(data) != CompanionKind.Enemy) return 0;
			var profile = Specializations.PlayerRecord(owner);
			if (profile == null && data.GetLong(CapacityOwnerKey, 0L) == owner)
				return Mathf.Clamp(data.GetInt(CapacityKey, Capacity(1)), Capacity(1), AbilityProgression.MaximumCargoSlots);
			return Capacity(Math.Max(1, CompanionAbilities.Rank(profile, CompanionAbility.Haul)));
		}
		internal static void RememberCapacity(ZDO data)
		{
			if (Construct.Valid(data)) return;
			long owner = data.GetLong(CompanionState.OwnerKey, 0L);
			if (owner == 0L || Specializations.PlayerRecord(owner) == null) return;
			if (Specializations.Classify(data) == CompanionKind.Beast)
			{
				int rank = CompanionAbilities.Rank(Specializations.PlayerRecord(owner), CompanionAbility.Forage);
				if (data.GetInt("KC.Forage.PackRank") != rank) data.Set("KC.Forage.PackRank", rank);
				if (data.GetLong(CapacityOwnerKey) != owner) data.Set(CapacityOwnerKey, owner);
				return;
			}
			int capacity = OwnerCapacity(data);
			if (capacity == 0) return;
			data.Set(CapacityKey, CompanionAbilities.Rank(Specializations.PlayerRecord(owner), CompanionAbility.Haul) > 0 ? capacity : 0);
			data.Set(SavedWeightLimit, WeightLimit(data));
			data.Set(CapacityOwnerKey, owner);
		}
		private const string SavedWeightLimit = "KratyrCompanions.HaulWeightLimit";
		private sealed class CargoWeight { internal string Contents; internal float Pounds; }
		private static readonly ConditionalWeakTable<ZDO, CargoWeight> weights = new();
		internal static float WeightLimit(ZDO data)
		{
			if (!Warden.IsWarden(data)) return float.PositiveInfinity;
			long owner = data.GetLong(CompanionState.OwnerKey);
			var player = Specializations.PlayerRecord(owner);
			if (player == null && data.GetLong(CapacityOwnerKey) == owner) return data.GetFloat(SavedWeightLimit, 300f);
			return AbilityProgression.HaulWeight(CompanionAbilities.Rank(player, CompanionAbility.Haul), SubclassProgress.Strength(player, Subclass.Industrialist));
		}
		internal static float Weight(ZDO data)
		{
			if (Count(data) == 0) return 0f;
			var cached = weights.GetOrCreateValue(data);
			string contents = Contents(data);
			if (cached.Contents != contents)
			{
				var cargo = Read(data);
				if (cargo == null) return float.PositiveInfinity;
				cached.Pounds = cargo.GetTotalWeight();
				cached.Contents = contents;
			}
			return cached.Pounds;
		}
		internal static bool Overweight(ZDO data) => Count(data) > 0 && Warden.IsWarden(data) && Weight(data) > WeightLimit(data);
		internal static bool CanCollect(ZDO data)
		{
			int capacity = OwnerCapacity(data);
			if (capacity <= 0 || Overweight(data)) return false;
			if (Count(data) < capacity) return true;
			var preview = capacityPreviews.GetOrCreateValue(data);
			string encoded = data.GetString(CargoKey, "");
			if (preview.Encoded == encoded) return preview.StackSpace;
			preview.Encoded = encoded;
			preview.StackSpace = Read(data)?.GetAllItems().Exists(item => item.m_stack < item.m_shared.m_maxStackSize) == true;
			return preview.StackSpace;
		}
		internal static bool CanInspect(ZDO data) => (OwnerCapacity(data) > 0 || Count(data) > 0) && (GameAccess.Tamed(data) || Construct.Valid(data))
			&& !data.GetBool(ZDOVars.s_dead, false)
			&& (!CompanionFading.Blocking(data) || CompanionFading.Inspect(data.m_uid).Stage == FadingStage.Fading);
		internal static bool CanView(ZDO data, long actor) => CanInspect(data)
			&& FadingRules.CanRevive(actor, data.GetLong(CompanionState.OwnerKey, 0L),
				data.GetLong(CompanionState.BorrowerKey, 0L));
		internal static bool CanManage(ZDO data, long actor) => CanView(data, actor) || actor != 0L && CanInspect(data) && SharedManagement(data);

		internal static string Contents(ZDO data) => data.GetString(CargoKey, "");
		internal static void Store(ZDO data, string before, int count)
		{
			data.Set(CargoKey, before);
			data.Set(CountKey, count);
		}
		internal static Inventory Read(ZDO data)
		{
			var inventory = new Inventory("Companion cargo", null, Construct.IsPrefab(data) ? ConstructPockets.CargoLimit : AbilityProgression.MaximumCargoSlots, 1);
			string encoded = data.GetString(CargoKey, "");
			if (string.IsNullOrEmpty(encoded)) return inventory;
			if (encoded.Length > 24000) return null;
			try
			{
				inventory.Load(new ZPackage(Convert.FromBase64String(encoded)));
				return inventory.GetAllItems().Count == Count(data) ? inventory : null;
			}
			catch (Exception ex) { Plugin.Log.LogDebug("Cargo could not be read. " + ex.Message); return null; }
		}

		internal static bool Write(ZDO data, Inventory inventory)
		{
			if (!Encode(inventory, out string encoded, out int count)) return false;
			Store(data, encoded, count);
			return true;
		}
		internal static bool Encode(Inventory inventory, out string encoded, out int count)
		{
			count = inventory.GetAllItems().Count;
			encoded = "";
			if (count == 0) return true;
			var packet = new ZPackage();
			inventory.Save(packet);
			if (packet.Size() > 18000) return false;
			encoded = Convert.ToBase64String(packet.GetArray());
			return true;
		}

		private static bool Allowed(ItemDrop drop)
		{
			string filter = CompanionNetwork.HaulPrefabs;
			if (!string.Equals(cachedFilter, filter, StringComparison.Ordinal))
			{
				cachedFilter = filter;
				filters.Clear();
				foreach (var name in filter.Split(','))
					if (!string.IsNullOrWhiteSpace(name)) filters.Add(name.Trim());
			}
			if (drop.m_itemData?.m_shared == null || drop.m_itemData.m_stack <= 0) return false;
			if (Deployment.IsItem(drop.m_itemData, WoodGreydwarf.Kit) && Deployment.InFlight(GameAccess.Data(drop))) return false;
			return filters.Count == 0 || filters.Contains(Utils.GetPrefabName(drop.gameObject));
		}

		internal static ZDOID Aim(Player player)
		{
			var drop = player.GetHoverObject()?.GetComponentInParent<ItemDrop>();
			if (!drop && GameCamera.instance)
			{
				var camera = GameCamera.instance.transform;
				if (Physics.Raycast(camera.position, camera.forward, out var hit, CompanionNetwork.WorkRange, AimMask, QueryTriggerInteraction.Ignore))
					drop = hit.collider.GetComponentInParent<ItemDrop>();
			}
			var data = GameAccess.Data(drop);
			return data != null && !FeedingTroughCompatibility.IsBait(data, drop) ? data.m_uid : ZDOID.None;
		}
		internal static bool CanMark(ZDO target, Vector3 origin, long actor)
		{
			if (target == null || (target.GetPosition() - origin).sqrMagnitude > CompanionNetwork.WorkRange * CompanionNetwork.WorkRange) return false;
			var instance = GameAccess.Instance(target.m_uid);
			var prefab = instance ? instance : GameAccess.Prefab(target);
			return prefab && prefab.GetComponent<ItemDrop>() is ItemDrop drop
				&& !FeedingTroughCompatibility.IsBait(target, instance ? drop : null) && Allowed(drop) && AbilityWork.HasAccess(target.GetPosition(), actor);
		}
		internal static void Start(ZDO data, ZDOID marked, ZDOID[] queue)
		{
			RememberCapacity(data);
			data.Set(PickupPrefabKey, ZDOMan.instance.GetZDO(marked)?.GetPrefab() ?? 0);
			for (int i = 0; i < ExtraPickupTargets.Length; i++)
			{
				var id = queue != null && queue.Length > i + 1 ? queue[i + 1] : ZDOID.None;
				data.Set(ExtraPickupTargets[i], id);
				data.Set(ExtraPickupPrefabs[i], ZDOMan.instance.GetZDO(id)?.GetPrefab() ?? 0);
			}
		}
		internal static bool Update(MonsterAI ai, Character creature, ZDO data, long actor, float dt, ZDOID marked, bool pulse)
		{
			int capacity = OwnerCapacity(data);
			if (capacity == 0 || Count(data) >= capacity && !CanCollect(data)) return false;
			var origin = creature.transform.position;
			var trip = trips.GetOrCreateValue(ai);
			int prefab = marked == ZDOID.None ? 0 : data.GetInt(PickupPrefabKey, 0);
			var policy = PickupSettings(data);
			float weightLimit = WeightLimit(data);
			if (pulse)
			{
				using var timing = PerformanceTrace.Measure("Warden Haul item search");
				trip.Target = null;
				if (policy.Mode == PickupMode.Marked && prefab == 0) return false;
				bool full = Count(data) >= capacity;
				if (policy.Mode == PickupMode.Carrying || full)
				{
					int snapshot = Snapshot(data);
					if (trip.Cargo == null || trip.CargoSnapshot != snapshot)
					{
						trip.CargoSnapshot = snapshot;
						trip.Cargo = Read(data);
					}
				}
				float best = PickupRange * PickupRange;
				var first = GameAccess.Instance(marked);
				if (prefab != 0)
				{
					TryMarked(first);
					for (int i = 0; i < ExtraPickupTargets.Length; i++)
						TryMarked(GameAccess.Instance(data.GetZDOID(ExtraPickupTargets[i])));
				}
				bool hasMarked = trip.Target;
				int found = Physics.OverlapSphereNonAlloc(origin, PickupRange, Nearby, PickupMask, QueryTriggerInteraction.Ignore);
				for (int i = 0; i < found; i++)
				{
					var collider = Nearby[i];
					Nearby[i] = null;
					var drop = collider ? collider.GetComponentInParent<ItemDrop>() : null;
					if (!drop || !Allowed(drop) || !AvailableDrop(drop) || Excluded(drop, policy.Exclusions) || !Fits(drop)) continue;
					int hash = prefab != 0 ? GameAccess.Data(drop)?.GetPrefab() ?? 0 : 0;
					bool isMarked = hash != 0 && (hash == prefab || hash == data.GetInt(ExtraPickupPrefabs[0], 0)
						|| hash == data.GetInt(ExtraPickupPrefabs[1], 0));
					if (hasMarked && (!isMarked || first && trip.Target.gameObject == first)) continue;
					if (!isMarked && (policy.Mode == PickupMode.Marked
						|| policy.Mode == PickupMode.Carrying && !Carries(trip.Cargo, drop))) continue;
					float distance = (drop.transform.position - origin).sqrMagnitude;
					if (hasMarked == isMarked && distance >= best || !AbilityWork.HasAccess(drop.transform.position, actor)) continue;
					trip.Target = drop;
					best = distance;
					hasMarked = isMarked;
				}

				void TryMarked(GameObject instance)
				{
					if (!instance || instance.GetComponent<ItemDrop>() is not ItemDrop item || !AvailableDrop(item)
						|| !CanMark(GameAccess.Data(item), origin, actor) || Excluded(item, policy.Exclusions) || !Fits(item)) return;
					float distance = (item.transform.position - origin).sqrMagnitude;
					if (trip.Target && distance >= best) return;
					trip.Target = item;
					best = distance;
				}

				bool Fits(ItemDrop drop) => (Weight(data) + drop.m_itemData.GetWeight() <= weightLimit) && (!full || trip.Cargo?.GetAllItems().Exists(item =>
					item.m_dropPrefab == drop.m_itemData.m_dropPrefab && item.m_quality == drop.m_itemData.m_quality
					&& item.m_shared.m_maxStackSize - item.m_stack >= drop.m_itemData.m_stack) == true);
			}
			var nearest = trip.Target;
			if (!nearest || Excluded(nearest, policy.Exclusions)) return false;
			if ((nearest.transform.position - origin).sqrMagnitude > 4f)
			{
				BehaviorPatches.MoveForMood(ai, dt, nearest.transform.position, 1.4f);
				return true;
			}
			ai.StopMoving();
			if (!pulse) return true;
			var view = nearest.GetComponent<ZNetView>();
			if (!view || !view.IsValid()) return true;
			if (!AvailableDrop(nearest)) { trip.Target = null; return false; }
			if (!view.IsOwner()) { nearest.RequestOwn(); return true; }
			var cargo = Read(data);
			if (cargo == null || cargo.GetTotalWeight() + nearest.m_itemData.GetWeight() > weightLimit) return false;
			var copy = nearest.m_itemData.Clone();
			int previousSlots = cargo.GetAllItems().Count;
			if (!cargo.AddItem(copy) || cargo.GetAllItems().Count > Math.Max(previousSlots, capacity) || !Write(data, cargo)) return false;
			int collected = nearest.m_itemData.m_stack;
			view.Destroy();
			Chronicle.WorkerActivity(actor, "warden.haul_items", collected);
			trip.Target = null;
			CompanionNetwork.TrainTacticalDiscipline(data);
			return true;
		}

		internal static bool AvailableDrop(ItemDrop drop)
		{
			var view = drop.GetComponent<ZNetView>();
			return view && view.IsValid() && !FeedingTroughCompatibility.IsBait(view.GetZDO(), drop)
				&& (!view.IsOwner() || drop.CanPickup(true));
		}

		internal static ZDOID AimChest(Player player)
		{
			var chest = player.GetHoverObject()?.GetComponentInParent<Container>();
			if (!chest && GameCamera.instance)
			{
				var camera = GameCamera.instance.transform;
				if (Physics.Raycast(camera.position, camera.forward, out var hit, CompanionNetwork.WorkRange, AimMask, QueryTriggerInteraction.Ignore))
					chest = hit.collider.GetComponentInParent<Container>();
			}
			return chest ? GameAccess.Data(chest)?.m_uid ?? ZDOID.None : ZDOID.None;
		}

		private static Container Chest(ZDO data) => data == null ? null : GameAccess.Instance(data.m_uid)?.GetComponent<Container>();
		internal static bool CanAccessChest(Container chest, ZDO data, long actor) => chest && data != null
			&& data.GetLong(ZDOVars.s_creator, 0L) != 0L && chest.GetComponent<Piece>() && !chest.IsInUse()
			&& ChestAccess(chest, actor) && AbilityWork.HasAccess(data.GetPosition(), actor);

		internal static bool CanStockpile(ZDO data, Vector3 player, long actor)
		{
			var chest = Chest(data);
			return CanAccessChest(chest, data, actor) && (data.GetPosition() - player).sqrMagnitude <= CompanionNetwork.WorkRange * CompanionNetwork.WorkRange;
		}

		private static void ShareChest(long sender, ZDOID workerId, ZDOID chestId, long actor)
		{
			var worker = ZDOMan.instance.GetZDO(workerId);
			var chest = ZDOMan.instance.GetZDO(chestId);
			if (worker?.GetOwner() != sender || chest?.IsOwner() != true || !CompanionNetwork.StockpileOrder(worker, chestId, actor)
				|| (chest.GetPosition() - worker.GetPosition()).sqrMagnitude > 6.25f || !CanView(worker, actor)
				|| !CanStockpile(chest, worker.GetPosition(), actor)) return;
			chest.SetOwner(sender);
			ZDOMan.instance.ForceSendZDO(chestId);
		}

		internal static bool Stockpile(MonsterAI ai, Character worker, ZDO data, ZDOID id, Player player, float dt, bool pulse)
		{
			long actor = player.GetPlayerID();
			var destination = ZDOMan.instance.GetZDO(id);
			if (Count(data) == 0 || !CanStockpile(destination, player.transform.position, actor)) return false;
			var position = destination.GetPosition();
			if ((worker.transform.position - position).sqrMagnitude > 6.25f)
			{
				BehaviorPatches.MoveForMood(ai, dt, position, 2f, run: true);
				return true;
			}
			ai.StopMoving();
			if (!pulse) return true;
			if (!destination.IsOwner())
			{
				if (destination.GetOwner() != 0L)
					ZRoutedRpc.instance.InvokeRoutedRPC(destination.GetOwner(), ChestOwnershipRpc, data.m_uid, id, actor);
				return true;
			}
			var cargo = Read(data);
			var storage = Chest(destination)?.GetInventory();
			if (cargo == null || storage == null) return false;
			int deposited = 0, stacks = 0;
			foreach (var item in new List<ItemDrop.ItemData>(cargo.GetAllItems()))
			{
				int count = item.m_stack;
				if (!storage.CanAddItem(item, count))
				{
					int low = 0, high = count - 1;
					while (low < high)
					{
						int middle = low + (high - low + 1) / 2;
						if (storage.CanAddItem(item, middle)) low = middle;
						else high = middle - 1;
					}
					count = low;
				}
				if (count == 0) continue;
				var copy = item.Clone();
				copy.m_stack = count;
				if (!storage.AddItem(copy)) continue;
				if (count == item.m_stack) { cargo.RemoveItem(item); stacks++; }
				else item.m_stack -= count;
				deposited += count;
			}
			if (deposited > 0 && Write(data, cargo))
			{
				CreatureHistory.Add(data,CreatureHistory.Cargo,stacks);
				Chronicle.WorkerActivity(actor, "warden.stockpile_items", deposited);
				ZDOMan.instance.ForceSendZDO(data.m_uid);
				ZDOMan.instance.ForceSendZDO(id);
				CompanionNetwork.TrainTacticalDiscipline(data);
			}
			return false;
		}

		private sealed class CargoHash { internal ZDOID Id; internal string Text; internal int Hash; }
		private static readonly ConditionalWeakTable<ZDO, CargoHash> hashes = new ConditionalWeakTable<ZDO, CargoHash>();
		internal static int Snapshot(ZDO data)
		{
			var cache = hashes.GetOrCreateValue(data);
			string text = Contents(data);
			if (cache.Id != data.m_uid || !ReferenceEquals(cache.Text, text))
			{
				cache.Hash = text.GetStableHashCode();
				cache.Id = data.m_uid;
				cache.Text = text;
			}
			return cache.Hash;
		}

		internal static void RequestUnload(ZDOID id, int slot = -1, int snapshot = 0, int amount = 0)
		{
			if (!Player.m_localPlayer || ZRoutedRpc.instance == null || ZNet.instance == null) return;
			if (CompanionNetwork.IsHost) DispatchUnload(GameAccess.Data(Player.m_localPlayer), id, slot, snapshot, amount);
			else if (ZNet.instance.GetServerPeer() is ZNetPeer host) ZRoutedRpc.instance.InvokeRoutedRPC(host.m_uid, RequestRpc, id, slot, snapshot, amount);
		}

		private static void ReceiveRequest(long sender, ZDOID id, int slot, int snapshot, int amount)
		{
			if (!CompanionNetwork.IsHost || ZNet.instance.GetPeer(sender) is not ZNetPeer peer || !peer.IsReady()) return;
			var player = ZDOMan.instance.GetZDO(peer.m_characterID);
			if (player?.GetOwner() == sender) DispatchUnload(player, id, slot, snapshot, amount);
		}

		private static void DispatchUnload(ZDO player, ZDOID id, int slot, int snapshot, int amount)
		{
			var data = ZDOMan.instance.GetZDO(id);
			long actor = GameAccess.PlayerId(player);
			if (actor == 0L || player.GetBool(ZDOVars.s_dead, false) || !CanManage(data, actor) || Count(data) == 0
				|| slot < -1 || slot >= ConstructPockets.CargoLimit || amount < 0 || slot == -1 && amount != 0
				|| !WithinCargoRange(player.GetPosition(), data.GetPosition())) return;
			long owner = data.GetOwner();
			if (owner != 0L) ZRoutedRpc.instance.InvokeRoutedRPC(owner, UnloadRpc, id, actor, slot, snapshot, amount);
		}

		private static void ReceiveUnload(long sender, ZDOID id, long actor, int slot, int snapshot, int amount)
		{
			bool host = CompanionNetwork.IsHost ? sender == ZNet.GetUID() : ZNet.instance?.GetServerPeer()?.m_uid == sender;
			if (!host) return;
			var data = ZDOMan.instance.GetZDO(id);
			var player = GameAccess.FindPlayer(actor);
			if (data?.IsOwner() != true || !player || player.IsDead() || player.IsTeleporting() || !CanManage(data, actor)
				|| slot >= 0 && snapshot != Snapshot(data)
				|| !NearCargo(data, player)) return;
			CompanionNetwork.StopHauling(data);
			PausePickup(data);
			Spill(data, data.GetPosition() + Vector3.up * 0.6f, slot, amount);
		}

		internal static void OwnerChanged(ZDO data)
		{
			ResetManagement(data);
			data.Set(PickupKey, AutomaticBit);
			WardenRations.ResetAutoEat(data);
			WardenRevivalDuty.ResetSettings(data);
			if (Count(data) > 0) Spill(data, data.GetPosition() + Vector3.up * 0.6f);
			RememberCapacity(data);
		}

		private static void OnDeath(Character __instance, bool __runOriginal)
		{
			if (!__runOriginal || !Plugin.Active || __instance.IsPlayer()) return;
			var data = GameAccess.Data(__instance);
			if (data?.IsOwner() != true || Count(data) == 0) return;
			var fading = CompanionFading.Inspect(data.m_uid);
			if (!CompanionFading.NativeDeathAllowed(data) && (fading.Stage != FadingStage.Lost || fading.Unsummon)) return;
			Spill(data, __instance.transform.position + Vector3.up * 0.6f);
		}

		internal static void Spill(ZDO data, Vector3 position, int slot = -1, int amount = 0)
		{
			var cargo = Read(data);
			if (cargo == null) return;
			var items = new List<ItemDrop.ItemData>(cargo.GetAllItems());
			foreach (var item in items)
			{
				if (slot >= 0 && item.m_gridPos.x != slot) continue;
				int count = amount == 0 ? item.m_stack : amount;
				if (count <= 0 || count > item.m_stack || !ItemDrop.DropItem(item, count, position, Quaternion.identity)) continue;
				cargo.RemoveItem(item, count);
				Write(data, cargo);
			}
		}
	}
}
