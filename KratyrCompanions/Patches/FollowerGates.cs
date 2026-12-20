using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class FollowerNavigation
	{
		private static readonly List<Door> openGates = new();
		private static int gateRevision;
		private static AccessTools.FieldRef<BaseAI, float> lastPathTime;

		internal static void InstallGates(Harmony harmony)
		{
			lastPathTime = AccessTools.FieldRefAccess<BaseAI, float>("m_lastFindPathTime");
			harmony.Patch(AccessTools.DeclaredMethod(typeof(Door), "SetState", new[] { typeof(int) }),
				postfix: new HarmonyMethod(typeof(FollowerNavigation), nameof(GateChanged)));
		}

		private static void GateChanged(Door __instance, int __0)
		{
			if (!Plugin.Active) return;
			for (int i = openGates.Count - 1; i >= 0; --i)
			{
				if (!openGates[i]) openGates.RemoveAt(i);
				else if (openGates[i] == __instance)
				{
					if (__0 == 0) openGates.RemoveAt(i);
					return;
				}
			}
			if (__0 == 0) return;
			openGates.Add(__instance);
			gateRevision++;
		}

		private static bool IsOpen(Door gate) => gate && gate.isActiveAndEnabled &&
			GameAccess.Data(gate)?.GetInt(ZDOVars.s_state, 0) is 1 or -1;

		private static bool FindGate(Vector3 from, Vector3 target, out Door gate, out Vector3 across)
		{
			gate = null;
			across = default;
			float nearest = 30f;
			foreach (var door in openGates)
			{
				if (!door) continue;
				var center = door.transform.position;
				var offset = from - center;
				if (Mathf.Abs(offset.y) > 2.8f || offset.sqrMagnitude >= nearest) continue;
				var normal = Horizontal(door.transform.forward).normalized;
				int sign = FollowRecovery.GateDirection(Vector3.Dot(offset, normal), Vector3.Dot(target - center, normal));
				if (sign == 0 || Mathf.Abs(Vector3.Dot(offset, Vector3.Cross(Vector3.up, normal))) > 3f || !IsOpen(door)) continue;
				nearest = offset.sqrMagnitude;
				gate = door;
				across = normal * sign;
			}
			return gate;
		}

		// Staff destinations bypass BaseAI.Follow. Never reuse a handler's trail
		// or an unfinished crossing from a previous order for these moves.
		private static ConditionalWeakTable<BaseAI, Route> staffRoutes = new();

		internal static void ForgetStaffRoute(MonsterAI ai) => staffRoutes.Remove(ai);

		internal static bool StaffGateBetween(Vector3 from, Vector3 target)
			=> (CompanionNetwork.Navigation & FollowNavigation.Detours) != 0
				&& FindGate(from, target, out var gate, out var across)
				&& Vector3.Dot(from - gate.transform.position, across) < 0f
				&& Mathf.Abs(Vector3.Dot(from - gate.transform.position, Vector3.Cross(Vector3.up, across))) <= 2f;

		internal static bool StaffBlocked(MonsterAI ai, Vector3 target)
		{
			float now = Time.time;
			var position = ai.transform.position;
			if (!staffRoutes.TryGetValue(ai, out var route) || route.LastHandlerPosition != target
				|| now - route.LastUpdate > 1.5f || (route.LastPosition - position).sqrMagnitude > 64f)
			{
				staffRoutes.Remove(ai);
				route = new Route { LastHandlerPosition = target };
				route.StartLeg(position, now);
				staffRoutes.Add(ai, route);
			}
			route.LastUpdate = now;
			route.LastPosition = position;
			return route.Travel.Blocked(Vector3.Distance(position, target), now);
		}

		internal static bool StaffGate(MonsterAI ai, Vector3 target)
		{
			if (openGates.Count == 0 || (CompanionNetwork.Navigation & FollowNavigation.Detours) == 0
				|| !ai.TryGetComponent<Character>(out var creature) || creature.IsFlying() || creature.IsSwimming()
				|| creature.IsTeleporting() || GameAccess.Tame(ai)?.HaveRider() == true) return false;
			return staffRoutes.TryGetValue(ai, out var route)
				&& SteerGate(ai, creature, route, ai.transform.position, target, Time.time, true);
		}

		private static bool SteerGate(BaseAI ai, Character creature, Route route, Vector3 from, Vector3 target, float now, bool approach)
		{
			if (route.Gate) return WalkGate(ai, creature, route, from, target, now);
			if (!approach || openGates.Count == 0 || now < nextProbeTime || lastProbeFrame == Time.frameCount) return false;
			if (route.GateRevision != gateRevision)
			{
				route.GateRevision = gateRevision;
				route.GateScan = route.NextGate = 0f;
			}
			if (now < route.GateScan || now < route.NextGate) return false;
			route.GateScan = now + .28f + (ai.GetInstanceID() & 7) * .015f;
			if (!creature.IsOnGround() || creature.IsStaggering() || creature.InAttack()
				|| !FindGate(from, target, out var gate, out var across)) return false;

			// Pacing beside the fence counts as movement to the normal stall detector.
			// Share its physics budget, but don't wait for a full stall.
			lastProbeFrame = Time.frameCount;
			nextProbeTime = now + .05f;
			route.NextGate = now + .85f;
			lastPathTime(ai) = now - 6f;
			return TryGate(ai, creature, route, from, target, now, gate, across);
		}

		private static Vector3 GateFeet(Character creature, Vector3 fallback)
		{
			var collider = creature.GetCollider();
			if (!collider || !collider.enabled) return fallback;
			var bounds = collider.bounds;
			return new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
		}

		private static bool TryGate(BaseAI ai, Character creature, Route route, Vector3 position, Vector3 target, float now, Door gate, Vector3 across)
		{
			var from = GateFeet(creature, position);
			BodySize(creature, out float radius, out float height);
			var side = Vector3.Cross(Vector3.up, across);
			var center = gate.transform.position;
			center.y = from.y;
			float depth = Mathf.Clamp(radius + .65f, 1.15f, 2.5f);
			float firstSide = Vector3.Dot(from - center, side) >= 0f ? 1f : -1f;
			for (int i = 0; i < 9; i++)
			{
				var lane = center + side * (firstSide * .5f * ((i+1)/2) * (i%2 == 1 ? 1 : -1));
				var exit = lane + across * depth;
				var entry = lane - across * depth;
				bool align = !ClearGateLeg(from, exit, radius, height, out _);
				if (align && (!ClearGateLeg(from, entry, radius, height, out entry)
					|| !ClearGateLeg(entry, exit, radius, height, out _))) continue;
				route.Gate = gate;
				route.Across = across;
				route.Entry = entry;
				route.Exit = exit;
				route.Align = align;
				route.GateUntil = now + 5f;
				route.EndRecovery(position, now);
				return WalkGate(ai, creature, route, position, target, now);
			}
			ReportGate(ai, creature, route, gate, now, "no clear supported lane");
			return false;
		}

		private static bool WalkGate(BaseAI ai, Character creature, Route route, Vector3 from, Vector3 target, float now)
		{
			var feet = GateFeet(creature, from);
			if (route.Align && Horizontal(route.Entry - feet).sqrMagnitude < .09f) route.Align = false;
			var delta = Horizontal((route.Align ? route.Entry : route.Exit) - feet);
			if (now >= route.GateUntil || !IsOpen(route.Gate) || !creature.IsOnGround() || creature.InAttack()
				|| creature.IsStaggering() || Vector3.Dot(target - route.Gate.transform.position, route.Across) <= 0f
				|| !route.Align && Vector3.Dot(delta, route.Across) < .2f)
			{
				if (now >= route.GateUntil && IsOpen(route.Gate))
					ReportGate(ai, creature, route, route.Gate, now, "crossing timed out");
				route.Gate = null;
				route.NextGate = now + 2f;
				route.NextSight = 0f;
				route.EndRecovery(from, now);
				lastPathTime(ai) = now - 6f;
				return false;
			}
			BeastUtilities.MoveTowards(ai, delta.normalized, false);
			return true;
		}

		private static void ReportGate(BaseAI ai, Character creature, Route route, Door gate, float now, string reason)
		{
			if (now < route.GateReport) return;
			route.GateReport = now + 60f;
			Plugin.Log.LogInfo($"Follower gate recovery: {reason}, {creature.name}, agent {ai.m_pathAgentType}, " +
				$"body {creature.GetCollider()?.bounds.size}, {gate.name}, offset {creature.transform.position - gate.transform.position}.");
		}

		private static bool ClearGateLeg(Vector3 start, Vector3 end, float radius, float height, out Vector3 landing)
		{
			landing = start;
			var delta = Horizontal(end - start);
			int steps = Mathf.CeilToInt(delta.magnitude / .45f);
			for (int i = 1; i <= steps; i++)
			{
				var sample = start + delta * ((float)i / steps);
				sample.y = landing.y + .4f;
				if (!Physics.Raycast(sample, Vector3.down, out var hit, .85f, solidMask, QueryTriggerInteraction.Ignore)
					|| hit.normal.y < .72f || !FollowRecovery.GateFloor(start.y, landing.y, hit.point.y)) return false;
				var segment = hit.point - landing;
				var bottom = landing + Vector3.up * (radius + .16f);
				var top = landing + Vector3.up * Mathf.Max(radius + .16f, height - radius);
				if (Physics.CapsuleCast(bottom, top, radius, segment.normalized, segment.magnitude, solidMask, QueryTriggerInteraction.Ignore))
					return false;
				landing = hit.point;
			}
			return FootprintClear(landing, radius, height);
		}
	}
}
