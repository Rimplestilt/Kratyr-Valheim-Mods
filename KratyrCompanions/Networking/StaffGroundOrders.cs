using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionNetwork
	{
		private const string StaffGroundRpc = "KC_StaffGround_v1", StaffGroundApplyRpc = "KC_StaffGroundApply_v1";
		private static readonly int GroundUntil = "KratyrCompanions.StaffGroundUntil".GetStableHashCode();
		private static readonly int GroundDestination = "KratyrCompanions.StaffGroundDestination".GetStableHashCode();
		private static readonly int GroundActor = "KratyrCompanions.StaffGroundActor".GetStableHashCode();
		private static readonly int GroundStationActor = "KratyrCompanions.StaffGroundStationActor".GetStableHashCode();
		private static readonly int GroundStationPoint = "KratyrCompanions.StaffGroundStationPoint".GetStableHashCode();
		private const float ArrivalRadius = 1.75f;

		internal static bool GroundPointInRange(Vector3 origin, Vector3 point, float range)
			=> (point - origin).sqrMagnitude <= range * range && Character.InInterior(origin) == Character.InInterior(point);

		internal static void RequestStaffGroundOrder(Player player, Vector3 point, ZDOID[] companions)
		{
			if (!IsReady || !CommandStaff.Equipped(player) || companions.Length == 0 || companions.Length > StaffSelectionLimit) return;
			if (IsHost) DispatchStaffGround(0L, GameAccess.Data(player), player.GetPlayerName(), point, companions);
			else if (ZNet.instance.GetServerPeer() is ZNetPeer server)
			{
				var packet = new ZPackage();
				packet.Write(Protocol);
				packet.Write(point);
				WriteStaffIds(packet, companions);
				registered.InvokeRoutedRPC(server.m_uid, StaffGroundRpc, packet);
			}
		}

		private static void ReceiveStaffGround(long sender, ZPackage packet)
		{
			if (!IsHost || !IsReady || packet == null || packet.Size() < 32 || packet.Size() > 20 + StaffSelectionLimit * 12
				|| packet.ReadInt() != Protocol || ZNet.instance.GetPeer(sender) is not ZNetPeer peer || !peer.IsReady()) return;
			var player = ZDOMan.instance.GetZDO(peer.m_characterID);
			if (player?.GetOwner() != sender) return;
			var point = packet.ReadVector3();
			var companions = ReadStaffIds(packet, StaffSelectionLimit);
			if (companions != null && companions.Length != 0 && packet.GetPos() == packet.Size())
				DispatchStaffGround(sender, player, peer.m_playerName, point, companions);
		}

		private static void DispatchStaffGround(long sender, ZDO player, string name, Vector3 point, ZDOID[] companions)
		{
			long actor = GameAccess.PlayerId(player);
			if (actor == 0L || player.GetBool(ZDOVars.s_dead, false) || !CommandStaff.Equipped(player) || !BeginCommand(sender)) return;
			var local = sender == 0L ? Player.m_localPlayer : null;
			var origin = local ? local.transform.position : player.GetPosition();
			int leadership = local ? Leadership.Level(local) : Leadership.Level(player);
			if (!GroundPointInRange(origin, point, CommandRangeFor(leadership))) return;
			var seen = new HashSet<ZDOID>();
			int sent = 0;
			foreach (var id in companions)
			{
				if (!seen.Add(id)) continue;
				var data = ZDOMan.instance.GetZDO(id);
				if (!StaffTarget(data, actor, name, origin, leadership) || !CanTakeStaffGroundOrder(data,actor)
					|| Character.InInterior(data.GetPosition()) != Character.InInterior(point) || data.GetOwner() == 0L) continue;
				if (data.IsOwner())
				{
					if (!ApplyStaffGround(data, actor, point)) continue;
				}
				else
				{
					var packet = new ZPackage();
					packet.Write(id);
					packet.Write(data.GetLong(CompanionState.RevisionKey, 0L));
					packet.Write(actor);
					packet.Write(point);
					registered.InvokeRoutedRPC(data.GetOwner(), StaffGroundApplyRpc, packet);
				}
				sent++;
			}
			if (sent == 0) Reply(sender, "No marked companion can move to that spot right now.");
		}

		private static void ReceiveStaffGroundApply(long sender, ZPackage packet)
		{
			long host = IsHost ? ZNet.GetUID() : ZNet.instance.GetServerPeer()?.m_uid ?? 0L;
			if (!IsReady || host == 0L || sender != host || packet?.Size() != 40) return;
			var id = packet.ReadZDOID();
			long revision = packet.ReadLong(), actor = packet.ReadLong();
			var point = packet.ReadVector3();
			var data = ZDOMan.instance.GetZDO(id);
			if (data?.IsOwner() == true && data.GetLong(CompanionState.RevisionKey, 0L) == revision) ApplyStaffGround(data, actor, point);
		}

		private static bool ApplyStaffGround(ZDO data, long actor, Vector3 point)
		{
			if (!CanTakeStaffGroundOrder(data,actor)) return false;
			if (Construct.Valid(data))
			{
				var construct = Construct.State(data);
				if (!construct.CanControl(actor) || construct.Handler != actor) return false;
			}
			var obj = GameAccess.Instance(data.m_uid);
			if (!obj || !obj.TryGetComponent<MonsterAI>(out var ai) || !obj.TryGetComponent<Character>(out var creature)
				|| creature.IsDead() || creature.IsTeleporting() || !Pathfinding.instance
				|| !Physics.Raycast(point + Vector3.up * 0.75f, Vector3.down, out var surface, 1.5f, CommandStaff.GroundLayers, QueryTriggerInteraction.Ignore)
				|| surface.normal.y < 0.5f || !AbilityWork.HasAccess(surface.point, actor)) return false;
			if (data.GetLong(ZDOVars.s_user)!=0 && KratyrTamingIntegration.RiderAutomatic?.Invoke(ai,true)!=true) return false;
			// The walkable mesh can be rebuilt on demand. Let native MoveTo find and refresh the path to this surface.
			LeadershipAbilities.ClearTacticalFocus(data);
			CompanionActivity.Interrupt(data);
			// Resuming clears old travel. Do this after validation and before storing the new destination.
			LeadershipAbilities.OnStaffMoveAccepted(data, actor);
			FollowerNavigation.ForgetStaffRoute(ai);
			data.Set(GroundDestination, surface.point);
			data.Set(GroundActor, actor);
			data.Set(GroundUntil, Loyalty.Now + 90L);
			BehaviorPatches.ClearTargets(ai);
			return true;
		}

		private static bool CanTakeStaffGroundOrder(ZDO data,long actor)
			=> Construct.Valid(data) || GameAccess.Tamed(data) && !data.GetBool(ZDOVars.s_dead, false) && !CompanionFading.Blocking(data)
				&& data.GetLong(CompanionState.LostKey, 0L) == 0L && data.GetLong(CompanionState.AwaitingSlotKey, 0L) == 0L
				&& RiderCanCommand(data,actor) && !Loyalty.BondBroken(data) && !Loyalty.RefusesFollow(data)
				&& CompanionMood.Current(data) == CreatureMood.Normal && LeadershipAbilities.EnrageRank(data) == 0
				&& !AbilityEffects.FearActive(data) && !Resting(data);

		internal static bool HasGroundOrderFrom(ZDO data, long actor) => actor != 0L
			&& data.GetLong(GroundActor) == actor && data.GetLong(GroundUntil) > Loyalty.Now;

		internal static void CancelStaffTravel(ZDO data)
		{
			ClearStaffGroundOrder(data);
			var obj = GameAccess.Instance(data.m_uid);
			if (!obj || !obj.TryGetComponent<MonsterAI>(out var ai)) return;
			FollowerNavigation.ForgetStaffRoute(ai);
			if (CompanionMood.Current(data) == CreatureMood.Normal && !ai.IsAlerted() && !BehaviorPatches.HasCombatTarget(ai))
				ai.StopMoving();
		}

		internal static bool TravelingToMark(ZDO data)
			=> data != null && data.GetLong(GroundUntil, 0L) > Loyalty.Now
				&& data.GetLong(GroundActor, 0L) == data.GetLong(CompanionState.ControllerKey, 0L);

		internal static bool StaffGroundActive(ZDO data)
			=> data?.IsOwner() == true && data.GetLong(GroundUntil, 0L) > Loyalty.Now && CanTakeStaffGroundOrder(data,data.GetLong(GroundActor,0L))
				&& (!Construct.Valid(data) || Construct.State(data).Handler == data.GetLong(GroundActor, 0L));

		internal static void ClearStaffGroundOrder(ZDO data)
		{
			if (data.GetLong(GroundUntil, 0L) != 0L) data.Set(GroundUntil, 0L);
		}

		internal static bool UpdateStaffGroundOrder(MonsterAI ai, ZDO data, float dt)
		{
			if (data.GetLong(GroundUntil, 0L) == 0L) return false;
			if (!StaffGroundActive(data)) { ClearStaffGroundOrder(data); FollowerNavigation.ForgetStaffRoute(ai); return false; }
			var destination = data.GetVec3(GroundDestination, ai.transform.position);
			var delta = destination - ai.transform.position;
			float horizontal = delta.x * delta.x + delta.z * delta.z;
			if (FollowerNavigation.StaffBlocked(ai, destination))
			{
				CancelStaffTravel(data);
				return false;
			}
			// The normal arrival tolerance can straddle a gate. Finish the crossing first.
			if (!ai.IsSleeping() && (FollowerNavigation.StaffGate(ai, destination)
				|| FollowerNavigation.TryRise(ai, data, destination))) return true;
			if (horizontal > ArrivalRadius * ArrivalRadius || FollowRecovery.WrongFloor(delta.y) && !ai.GetComponent<Character>().IsFlying()
				|| FollowerNavigation.StaffGateBetween(ai.transform.position, destination))
			{
				if (!ai.IsSleeping() && !BehaviorPatches.MoveToStaffMark(ai, destination, data, dt))
					BehaviorPatches.MoveForMood(ai, dt, destination, 0.6f, run: horizontal > 64f);
				return true;
			}
			long actor = data.GetLong(GroundActor, 0L);
			if (LeadershipAbilities.Holding(data, actor)) LeadershipAbilities.SetHoldPosition(data, destination);
			else if (IsStationed(data, actor))
			{
				data.Set(GroundStationPoint, destination);
				data.Set(GroundStationActor, actor);
			}
			ClearStaffGroundOrder(data);
			FollowerNavigation.ForgetStaffRoute(ai);
			ai.StopMoving();
			return true;
		}

		internal static bool UpdateStaffStation(MonsterAI ai, ZDO data, float dt)
		{
			long actor = data.GetLong(GroundStationActor, 0L);
			if (!IsStationed(data, actor) || !CanTakeStaffGroundOrder(data,actor) || ai.IsSleeping() || ai.GetTargetCreature()) return false;
			LeadershipAbilities.MoveToHoldPoint(ai, data.GetVec3(GroundStationPoint, ai.transform.position), dt);
			return true;
		}
	}
}
