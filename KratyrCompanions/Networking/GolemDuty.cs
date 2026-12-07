using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class GolemDuty
	{
		private const string Duty = "KC.GolemMaintenance.Actor", Last = "KC.GolemDuty.Last";
		private const string Apply = "KC.GolemDuty.Apply", Transfer = "KC.GolemDuty.ServiceControl";
		internal const float SearchRange = 24f;
		private const float Reach = 4f;
		private static readonly int WorkingUntil = "KC.GolemMaintenance.WorkingUntil".GetStableHashCode();
		internal static bool Maintaining(ZDO worker, long now)
		{
			long left = worker.GetLong(WorkingUntil, 0L) - now;
			return left > 0 && left <= 3 && worker.GetLong(Duty, 0L) != 0;
		}
		private sealed class Scan
		{
			internal float Next, Deadline, RetryControl, Recheck;
			internal Construct Target, LastUnreachable;
		}
		private sealed class KitPreview { internal string Contents; internal bool HasKit; }
		private static readonly ConditionalWeakTable<MonsterAI, Scan> scans = new ConditionalWeakTable<MonsterAI, Scan>();
		private static readonly ConditionalWeakTable<ZDO, KitPreview> kits = new ConditionalWeakTable<ZDO, KitPreview>();
		private static long sequence;

		internal static void Register(ZRoutedRpc rpc)
		{
			rpc.Register<ZDOID, long, int, long>(Apply, Receive);
			rpc.Register<ZDOID, ZDOID>(Transfer, ShareControl);
		}

		internal static string Description(ZDO worker, CompanionAbility ability) => ability == CompanionAbility.DeployGolem
			? "Deploy one assembled kit from Haul" : worker?.GetLong(Duty, 0L) > 0 ? "Stop automatic maintenance" : "Start automatic maintenance";

		internal static bool Handler(ZDO worker, long actor)
		{
			if (actor == 0 || !GameAccess.Tamed(worker) || Specializations.Classify(worker) != CompanionKind.Enemy) return false;
			var state = CompanionState.Read(worker);
			return state.Controller == actor && (state.Borrower != 0 ? state.Borrower : state.Owner) == actor && !state.Lost
				&& !worker.GetBool(ZDOVars.s_dead, false) && !CompanionFading.Blocking(worker);
		}

		internal static string Block(Player player, ZDO worker, CompanionAbility ability) => !player ? "Player unavailable" :
			Check(GameAccess.Data(player), worker, ability, CompanionNetwork.LocalCommandRange(worker));

		private static string Check(ZDO player, ZDO worker, CompanionAbility ability, float range)
		{
			if (!ConstructFeature.Enabled || player == null || PlayerResurrection.IsDownedRecord(player) || player.GetBool(ZDOVars.s_dead, false)) return "Construction unavailable";
			if (!Handler(worker, GameAccess.PlayerId(player))) return "Select a following tamed enemy you control";
			if ((player.GetPosition() - worker.GetPosition()).sqrMagnitude > range * range) return "Outside command range";
			if (ability == CompanionAbility.DeployGolem)
			{
				var preview = kits.GetOrCreateValue(worker);
				string contents = WardenCargo.Contents(worker);
				if (preview.Contents != contents)
				{
					preview.HasKit = WardenCargo.Read(worker)?.GetAllItems().Exists(i => ConstructAssembly.TryKit(i, out _)) == true;
					preview.Contents = contents;
				}
				if (!preview.HasKit) return "Put an assembled construct kit in Haul";
			}
			return null;
		}

		internal static string Dispatch(long peer, ZDO player, ZDO worker, CompanionAbility ability)
		{
			if (worker == null || worker.GetOwner() == 0) return "Select a loaded tamed enemy.";
			long actor = GameAccess.PlayerId(player);
			float range = CompanionNetwork.CommandRangeFor(peer == ZNet.GetUID() ? Leadership.Level(Player.m_localPlayer) : Leadership.Level(player), worker, actor);
			string blocked = Check(player, worker, ability, range);
			if (blocked != null) return blocked;
			long stamp = sequence = Math.Max(DateTime.UtcNow.Ticks, sequence + 1);
			int action = worker.GetLong(Duty, 0L) == actor ? 0 : 1;
			if (ability == CompanionAbility.DeployGolem)
			{
				blocked = Deployment.PermitWorker(peer, player, worker, out stamp);
				if (blocked != null) return blocked;
				action = 2;
			}
			ZRoutedRpc.instance.InvokeRoutedRPC(worker.GetOwner(), Apply, worker.m_uid, actor, action, stamp);
			return null;
		}

		private static void Receive(long sender, ZDOID id, long actor, int action, long stamp)
		{
			if (sender != (CompanionNetwork.IsHost ? ZNet.GetUID() : ZNet.instance.GetServerPeer()?.m_uid)) return;
			var worker = ZDOMan.instance.GetZDO(id);
			if (worker?.IsOwner() != true || !Handler(worker, actor) || (uint)action > 2 || stamp <= worker.GetLong(Last, 0L)) return;
			worker.Set(Last, stamp);
			if (action == 2)
			{
				if (GameAccess.Instance(id)?.GetComponent<Character>() is Character creature) Deployment.ThrowFromCargo(creature, worker, stamp);
			}
			else worker.Set(Duty, action == 1 ? actor : 0L);
			ZDOMan.instance.ForceSendZDO(id);
		}

		private static bool CanService(ZDO target, long actor)
		{
			if (!Construct.Valid(target)) return false;
			var state = Construct.State(target);
			return (state.Borrower != 0 ? state.Borrower : state.Owner) == actor;
		}

		private static void ShareControl(long sender, ZDOID workerId, ZDOID targetId)
		{
			var worker = ZDOMan.instance.GetZDO(workerId);
			long actor = worker?.GetLong(Duty, 0L) ?? 0;
			var target = ZDOMan.instance.GetZDO(targetId);
			if (!ConstructFeature.Enabled || !CompanionNetwork.CanUseAbilities || target?.IsOwner() != true || worker?.GetOwner() != sender || !Handler(worker, actor)
				|| !CanService(target, actor) || (target.GetPosition() - worker.GetPosition()).sqrMagnitude > (Reach + 1f) * (Reach + 1f)) return;
			target.SetOwner(sender);
			ZDOMan.instance.ForceSendZDO(targetId);
		}

		internal static void Tick(MonsterAI ai, ZDO worker, float dt)
		{
			long actor = worker.GetLong(Duty, 0L);
			if (actor == 0 || !ConstructFeature.Enabled || !CompanionNetwork.CanUseAbilities || Construct.Loaded == 0) return;
			var scan = scans.GetOrCreateValue(ai);
			float now = Time.time;
			if (!scan.Target && now < scan.Next) return;
			bool recheck = !scan.Target || now >= scan.Recheck;
			if (recheck) scan.Recheck = now + .5f;
			if (BehaviorPatches.HasCombatTarget(ai) || GameAccess.Tame(ai)?.HaveRider() == true
				|| recheck && (!Handler(worker, actor) || FollowerRetreat.Current(worker, Loyalty.Now) != RetreatReason.None || CompanionNetwork.TacticEnd(worker) > 0))
			{
				scan.Target = null;
				scan.Next = now + 1f;
				return;
			}
			var origin = ai.transform.position;
			if (!scan.Target)
			{
				scan.Next = now + 3f + (ai.GetInstanceID() & 7) * .1f;
				float best = SearchRange * SearchRange;
				bool healing = false;
				Inventory cargo = null;
				foreach (var other in Character.GetAllCharacters())
				{
					if (!other || other.IsDead()) continue;
					float distance = (other.transform.position - origin).sqrMagnitude;
					if (distance > SearchRange * SearchRange || !other.TryGetComponent<Construct>(out var candidate)
						|| candidate == scan.LastUnreachable || !CanService(candidate.Data, actor)) continue;
					if (!candidate.NeedsMaintenance || healing && (distance >= best || !candidate.NeedsHealthRepair)) continue;
					cargo ??= WardenCargo.Read(worker);
					if (!candidate.PerformMaintenance(worker, actor, cargo, preview: true, out bool heals)
						|| healing && !heals || healing == heals && distance >= best) continue;
					scan.Target = candidate;
					healing = heals;
					best = distance;
				}
				scan.LastUnreachable = null;
				scan.Deadline = now + 15f;
				scan.RetryControl = 0f;
			}
			var target = scan.Target;
			if (!target) return;
			var data = target.Data;
			var point = target.transform.position;
			float range = (point - origin).sqrMagnitude;
			if (now >= scan.Deadline || range > SearchRange * SearchRange || data == null || recheck && (!CanService(data, actor) || !target.NeedsMaintenance))
			{
				if (now >= scan.Deadline) scan.LastUnreachable = target;
				scan.Target = null;
				return;
			}
			long clock = Loyalty.Now;
			if (clock > 0 && worker.GetLong(WorkingUntil, 0L) - clock is <= 1 or > 3) worker.Set(WorkingUntil, clock + 3);
			if (range > Reach * Reach)
			{
				BehaviorPatches.MoveForMood(ai, dt, point, Reach - .5f, run: true);
				return;
			}
			ai.StopMoving();
			if (data.IsOwner())
			{
				if (CanService(data, actor) && Handler(worker, actor))
					target.PerformMaintenance(worker, actor, WardenCargo.Read(worker), preview: false, out _);
				scan.Target = null;
				scan.Next = now + 3f;
			}
			else if (now >= scan.RetryControl && data.GetOwner() != 0)
			{
				scan.RetryControl = now + 2f;
				ZRoutedRpc.instance.InvokeRoutedRPC(data.GetOwner(), Transfer, worker.m_uid, data.m_uid);
			}
		}
	}

	internal sealed partial class Construct
	{
		private static readonly Dictionary<string, int> OneResin = new() { { "Resin", 1 } }, OneCoal = new() { { "Coal", 1 } };
		internal bool NeedsHealthRepair => Body && Body.GetHealth() > 0f && Body.GetHealth() < Body.GetMaxHealth() && !ReadRepair(Data).Busy;
		internal bool NeedsMaintenance => NeedsHealthRepair || OilRemaining(Data) == 0 || LowestCondition(Data) <= 90f;

		internal bool PerformMaintenance(ZDO worker, long actor, Inventory cargo, bool preview, out bool heals)
		{
			heals = false;
			var data = Data;
			if (!worker.IsOwner() || !preview && !data.IsOwner()) return false;
			var pockets = ConstructPockets.Tier(data) > 0 ? WardenCargo.Read(data) : null;
			if (NeedsHealthRepair && (Pay(OneResin) || Pay(OneCoal)))
			{
				heals = true;
				if (!preview)
				{
					repairElapsed = 0;
					StoreRepair(data, RepairProgress.Start(Body.GetMaxHealth()));
				}
				return true;
			}
			var condition = Integrity(data);
			foreach (var part in ConstructAssembly.Parts)
			{
				int index = (int)part;
				if (condition[index] > 90f || PartMissing(part)) continue;
				var costs = ConstructAssembly.RepairCosts(Materials, part, condition[index]);
				if (costs.Count == 0 || !Pay(costs)) continue;
				if (preview) return true;
				condition[index] = 100f;
				CommitCondition(data, condition);
				if (part == ConstructPart.Joints) jointRunSeconds = 0;
				return true;
			}
			long now = Loyalty.Now;
			if (now > 0 && OilRemaining(data) == 0 && Pay(OneResin))
			{
				if (preview) return true;
				data.Set(OilKey, now + OilDuration);
				CompanionBond.Gain(data, State(data), actor, 0.5f, now);
				UpdatePartPerformance(condition);
				return true;
			}
			return false;

			bool Pay(Dictionary<string,int> costs)
			{
				var removals = new List<(Inventory Pack, ItemDrop.ItemData Item, int Count)>();
				bool useCargo = false, usePockets = false;
				foreach (var pair in costs)
				{
					int left = pair.Value;
					Collect(cargo, pair.Key, ref left);
					Collect(pockets, pair.Key, ref left);
					if (left > 0) return false;
				}
				if (preview) return true;
				// Both inventory snapshots are private to this service operation.
				foreach (var take in removals)
				{
					take.Pack.RemoveItem(take.Item, take.Count);
					if (take.Pack == cargo) useCargo = true; else usePockets = true;
				}
				string cargoText = "", pocketText = "";
				int cargoCount = 0, pocketCount = 0;
				if (useCargo && !WardenCargo.Encode(cargo, out cargoText, out cargoCount)
					|| usePockets && !WardenCargo.Encode(pockets, out pocketText, out pocketCount))
				{
					cargo = WardenCargo.Read(worker);
					pockets = ConstructPockets.Tier(data) > 0 ? WardenCargo.Read(data) : null;
					return false;
				}
				if (useCargo) WardenCargo.Store(worker, cargoText, cargoCount);
				if (usePockets) WardenCargo.Store(data, pocketText, pocketCount);
				return true;

				void Collect(Inventory pack, string prefab, ref int left)
				{
					if (pack == null || left == 0) return;
					foreach (var item in pack.GetAllItems())
					{
						if (!Deployment.IsItem(item, prefab)) continue;
						int take = Math.Min(left, item.m_stack);
						removals.Add((pack, item, take));
						left -= take;
						if (left == 0) break;
					}
				}
			}
		}
	}
}
