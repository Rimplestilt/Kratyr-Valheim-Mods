using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class RecallNetwork
	{
		private const string CallRpc = "KC_FollowerCall_v1";
		private const string CallReadyKey = "KratyrCompanions.FollowerCallReadyAt";

		internal static long CallRemaining(ZDO data) => CompanionDeadlines.CooldownRemaining(data, CallReadyKey.GetStableHashCode(), RecallContent.Now, RecallRules.BaseCallCooldown);
		internal static void TransferCallCooldown(ZDO juvenile, ZDO adult)
		{
			long ready = juvenile.GetLong(CallReadyKey, 0L);
			if (ready > RecallContent.Now) adult.Set(CallReadyKey, ready);
		}
		internal static bool CanCallFollower(ZDO data, CompanionState state, long actor)
		{
			if (data == null || data.GetBool(ZDOVars.s_dead, false) || state.IsSummon && !CompanionNetwork.TracksSummons
				|| CompanionNetwork.IsStationed(data, actor) || LeadershipAbilities.Holding(data) || Loyalty.BondBroken(data)) return false;
			if (CompanionFading.Blocking(data))
				return CompanionFading.CanBeCalled(data) && GameAccess.Tamed(data) && RecallRules.CanCallFallen(state, actor);
			return RecallRules.CanCall(state, actor) && (Construct.Valid(data) || GameAccess.Eligible(data)) && !Loyalty.RefusesFollow(data);
		}

		internal static bool FallenStaffTarget(ZDO data, long actor, string name, Vector3 origin, int leadership)
		{
			if (!CompanionFading.CanBeCalled(data) || data.GetLong(ZDOVars.s_user, 0L) != 0L
				|| !CanCallFollower(data, RecallState(data, actor, name), actor)) return false;
			float range = CompanionNetwork.CommandRangeFor(leadership, data, actor);
			return (data.GetPosition() - origin).sqrMagnitude <= range * range
				&& Character.InInterior(data.GetPosition()) == Character.InInterior(origin);
		}

		internal static string CallBlock(Player player, ZDO data)
		{
			if (!NetworkReady || !CompanionNetwork.CanUseAbilities) return CompanionNetwork.AbilityBlockReason ?? "Abilities unavailable";
			if (!player || player.IsDead() || player.IsTeleporting() || data == null) return "Aim at a follower";
			long actor = player.GetPlayerID();
			if (!CanCallFollower(data, RecallState(data, actor, player.GetPlayerName()), actor)) return "Requires an active follower";
			var origin = player.transform.position;
			var source = data.GetPosition();
			float range = CompanionNetwork.LocalCommandRange(data);
			if ((source - origin).sqrMagnitude > range * range) return "Out of command range";
			if (Character.InInterior(source) != Character.InInterior(origin)) return "Follower is on the other side of an entrance";
			if (data.GetLong(ZDOVars.s_user, 0L) != 0L) return "Dismount first";
			long wait = CallRemaining(data);
			if (wait > 0L) return $"Ready in {wait / 60}:{wait % 60:D2}";
			return TargetBusy(data.m_uid) || CompanionNetwork.HasPendingCommand(data.m_uid) ? "Follower is busy" : null;
		}

		internal static void CallFollower(ZDOID id)
		{
			if (id == ZDOID.None) return;
			var player = Player.m_localPlayer;
			var data = ZDOMan.instance?.GetZDO(id);
			string blocked = CallBlock(player, data);
			if (blocked != null) { Plugin.Notify(blocked); return; }
			var follower = GameAccess.Instance(id)?.GetComponent<Character>();
			if (!FindCallLanding(player.transform.position, follower, out var point))
			{
				Plugin.Notify("There’s no clear spot beside you for this follower.");
				return;
			}
			var packet = new ZPackage();
			packet.Write(data.m_uid);
			packet.Write(point);
			ToHost(CallRpc, packet);
		}
		internal static bool ReadyForStaffCall(Player player, ZDO data) => CallBlock(player, data) == null;

		internal static void CallStaffFollowers(ZDOID[] selections)
		{
			var player = Player.m_localPlayer;
			if (!NetworkReady || !CompanionNetwork.CanUseAbilities || !CommandStaff.Equipped(player) || player.IsDead() || player.IsTeleporting()) return;
			var moves = new List<(ZDOID Id, Vector3 Point)>();
			var reserved = new List<(Vector3 Point, float Radius)>();
			int leadership = Leadership.Level(player);
			foreach (var id in selections)
			{
				if (moves.Count >= CompanionNetwork.StaffSelectionLimit) break;
				var data = ZDOMan.instance.GetZDO(id);
				if (!ReadyForStaffCall(player, data) || !(CompanionNetwork.StaffTarget(data, player.GetPlayerID(), player.GetPlayerName(), player.transform.position, leadership)
					|| FallenStaffTarget(data, player.GetPlayerID(), player.GetPlayerName(), player.transform.position, leadership))
					|| GameAccess.Instance(id)?.GetComponent<Character>() is not Character follower
					|| !FindCallLanding(player.transform.position, follower, out var point, reserved)) continue;
				moves.Add((id, point));
			}
			if (moves.Count == 0) { Plugin.Notify("No selected follower is ready to call to a clear spot."); return; }
			var packet = new ZPackage();
			packet.Write(moves.Count);
			foreach (var move in moves) { packet.Write(move.Id); packet.Write(move.Point); }
			ToHost(CallRpc, packet);
		}

		private static void ReceiveCall(long sender, ZPackage packet)
		{
			if (!Plugin.Active || !Host || !NetworkReady || !CompanionNetwork.CanUseAbilities || packet == null) return;
			bool group = packet.Size() != 24;
			if (group && (packet.Size() < 28 || packet.Size() > 4 + 24 * CompanionNetwork.StaffSelectionLimit)) return;
			try
			{
				var player = PlayerData(sender);
				long actor = GameAccess.PlayerId(player);
				if (actor == 0L || player.GetBool(ZDOVars.s_dead, false) || group && !CommandStaff.Equipped(player)) return;
				int count = group ? packet.ReadInt() : 1;
				if (count < 1 || count > CompanionNetwork.StaffSelectionLimit || packet.Size() - packet.GetPos() != 24 * count) return;
				if (active.ContainsKey(actor))
				{
					Reply("A companion move is already in progress.");
					return;
				}
				var recall = new Recall { Action = Request.Call, Id = ++nextId, Peer = sender, Actor = actor, Player = player.m_uid };
				int cooldown = RecallRules.CallCooldown(LeadershipAbilities.Rank(player, CompanionAbility.CallFollower));
				var seen = new HashSet<ZDOID>();
				for (int index = 0; index < count; index++)
				{
					var id = packet.ReadZDOID();
					var point = packet.ReadVector3();
					var data = ZDOMan.instance.GetZDO(id);
					if (!seen.Add(id) || TargetBusy(id) || CompanionNetwork.HasPendingCommand(id) || !CheckCallRange(sender, player, actor, data, point)) continue;
					long remaining = CallRemaining(data);
					if (remaining > 0)
					{
						if (!group) { Reply($"Call ready in {remaining / 60}:{remaining % 60:00}."); return; }
						continue;
					}
					recall.Arrivals.Add(new Arrival { Id = id, Revision = data.GetLong(CompanionState.RevisionKey, 0L), Point = point,
						CallCooldown = cooldown });
				}
				if (recall.Arrivals.Count == 0) { Reply("No ready follower within command range could be called to a clear spot."); return; }
				active.Add(actor, recall);
				StartMoves(recall);

				void Reply(string text) => Result(sender, 0L, actor, false, 0, 0, text);
			}
			catch (Exception ex) { Plugin.Log.LogWarning("Follower call: " + ex.Message); }
		}

		private static bool CheckCallRange(long sender, ZDO player, long actor, ZDO data, Vector3 point)
		{
			if (player == null || player.GetBool(ZDOVars.s_dead, false) || data == null
				|| !CanCallFollower(data, RecallState(data, actor, GameAccess.PlayerName(actor, "")), actor)) return false;
			var local = sender == LocalPeer ? Player.m_localPlayer : null;
			if (local && (local.IsDead() || local.IsTeleporting())) return false;
			Vector3 origin = local ? local.transform.position : player.GetPosition();
			Vector3 source = data.GetPosition();
			float range = CompanionNetwork.CommandRangeFor(local ? Leadership.Level(local) : Leadership.Level(player), data, actor);
			return (source - origin).sqrMagnitude <= range * range && Character.InInterior(source) == Character.InInterior(origin)
				&& ValidCallDestination(origin, point);
		}

		private static bool ValidCallDestination(Vector3 origin, Vector3 point) => (point - origin).sqrMagnitude <= RecallRules.CallArrivalRadius * RecallRules.CallArrivalRadius
			&& Mathf.Abs(point.y - origin.y) <= 3f && Character.InInterior(point) == Character.InInterior(origin);

		private static bool VerifyCallLanding(GameObject obj, long actor, Vector3 point)
		{
			var player = GameAccess.FindPlayer(actor);
			if (player && (player.IsDead() || player.IsTeleporting() || !ValidCallDestination(player.transform.position, point))) return false;
			// A dedicated host can move an unloaded follower using the caller’s ground sample and the host’s range check.
			if (!ZoneSystem.instance) return false;
			if (!ZoneSystem.instance.IsZoneLoaded(point)) return true;
			var follower = obj ? obj.GetComponent<Character>() : null;
			if (!player || !CallCapsule(follower, out var capsule)) return false;
			Vector3 origin = player.transform.position;
			var above = new Vector3(point.x, origin.y + 1.8f, point.z);
			return TryCallLanding(origin, above, capsule, CallGroundLayers(), out var checkedPoint)
				&& (checkedPoint - point).sqrMagnitude <= 0.15f * 0.15f;
		}

		private static bool FindCallLanding(Vector3 origin, Character follower, out Vector3 point, List<(Vector3 Point, float Radius)> reserved = null)
		{
			point = default;
			if (!CallCapsule(follower, out var capsule)) return false;
			var layers = CallGroundLayers();
			float first = Mathf.Max(1.6f, capsule.Radius + 0.85f);
			for (int ring = 0; ring < 4; ring++)
			{
				float radius = first + 1.6f * ring;
				if (radius > RecallRules.CallArrivalRadius) break;
				for (int i = 0; i < 12; i++)
				{
					float angle = (i + ring * 0.5f) * Mathf.PI / 6f;
					var above = origin + new Vector3(Mathf.Cos(angle) * radius, 1.8f, Mathf.Sin(angle) * radius);
					if (!TryCallLanding(origin, above, capsule, layers, out point)) continue;
					var landing = point;
					if (reserved != null && reserved.Exists(spot =>
						(spot.Point - landing).sqrMagnitude < Mathf.Pow(spot.Radius + capsule.Radius + 0.4f, 2f))) continue;
					reserved?.Add((point, capsule.Radius));
					return true;
				}
			}
			return false;
		}

		private static bool CallCapsule(Character follower, out (Vector3 A, Vector3 B, float Radius) result)
		{
			result = default;
			var collider = follower ? follower.GetCollider() : null;
			if (!collider) return false;
			var axis = collider.direction == 0 ? Vector3.right : collider.direction == 1 ? Vector3.up : Vector3.forward;
			var scale = collider.transform.lossyScale;
			float widthScale = Mathf.Abs(scale[(collider.direction + 1) % 3]);
			float depthScale = Mathf.Abs(scale[(collider.direction + 2) % 3]);
			float radius = collider.radius * Mathf.Max(widthScale, depthScale);
			if (!(radius > 0f && radius < RecallRules.CallArrivalRadius)) return false;
			float segment = Mathf.Max(0f, collider.height * Mathf.Abs(scale[collider.direction]) * 0.5f - radius);
			Vector3 end = collider.transform.TransformDirection(axis) * segment;
			Vector3 center = collider.transform.TransformPoint(collider.center) - follower.transform.position;
			result = (center - end, center + end, radius);
			return true;
		}

		private static (int Ground, int Obstacles) CallGroundLayers()
		{
			int ground = LayerMask.GetMask("terrain", "piece", "static_solid", "Default", "Default_small");
			return (ground, ground | LayerMask.GetMask("character", "character_net", "vehicle"));
		}

		private static bool TryCallLanding(Vector3 origin, Vector3 above, (Vector3 A, Vector3 B, float Radius) capsule,
			(int Ground, int Obstacles) layers, out Vector3 point)
		{
			if (!TryGroundPoint(origin, above, layers.Ground, Character.InInterior(origin), lineOfSight: true, out point)) return false;
			point += Vector3.up * Mathf.Max(0f, capsule.Radius - Mathf.Min(capsule.A.y, capsule.B.y));
			return ValidCallDestination(origin, point) && !Physics.CheckCapsule(point + capsule.A, point + capsule.B,
				capsule.Radius, layers.Obstacles, QueryTriggerInteraction.Ignore);
		}
	}
}
