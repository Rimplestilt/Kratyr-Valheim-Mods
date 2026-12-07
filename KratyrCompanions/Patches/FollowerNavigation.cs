using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class FollowerNavigation
	{
		private sealed class Route
		{
			internal Player Handler;
			internal long Revision;
			internal float LastUpdate, NextSight, NextProbe, ProgressAt, LegUntil, RecoverUntil, RetryAt, NextClear, NextHop, Desired;
			internal Vector3 LastPosition, LastHandlerPosition, CheckPosition, Origin, Heading, Waypoint, RecoveryTarget, BlockedDirection;
			internal bool Clear, Approaching, Recovering, HasWaypoint, TryHandler, Hopping, Climbing;
			internal int LastBacktrack = -1;
			internal int Attempt, TrailHead, TrailCount;
			internal readonly Vector3[] Trail = new Vector3[6];

			internal void StartLeg(Vector3 position, float now)
			{
				CheckPosition = position;
				ProgressAt = now;
			}

			internal void EndRecovery(Vector3 position, float now)
			{
				Recovering = HasWaypoint = Hopping = Climbing = false;
				BlockedDirection = Vector3.zero;
				RetryAt = 0f;
				StartLeg(position, now);
			}
		}

		private const float MinLegArrival = 0.65f;
		private static ConditionalWeakTable<BaseAI, Route> routes = new ConditionalWeakTable<BaseAI, Route>();
		private static readonly List<Vector3> corners = new List<Vector3>(32);
		private static readonly int solidMask = LayerMask.GetMask("terrain", "Default", "Default_small", "static_solid", "piece", "vehicle");
		private static readonly int terrainMask = LayerMask.GetMask("terrain");
		private static int lastProbeFrame = -1;
		private static float nextProbeTime;

		internal static void Reset()
		{
			routes = new ConditionalWeakTable<BaseAI, Route>();
			lastProbeFrame = -1;
			nextProbeTime = 0f;
		}

		internal static bool Follow(BaseAI ai, Character creature, Player handler, ZDO data, float dt, float desired,
			FollowNavigation settings, Func<BaseAI, float, Vector3, float, bool, bool> move)
		{
			// This runs only from the native follow branch on the creature's current network owner.
			if (!creature || !handler || handler.IsDead() || handler.IsTeleporting() || creature.IsTeleporting()
				|| creature.IsFlying() || ai.m_randomFly || creature.IsSwimming() || !Pathfinding.instance) return false;
			float now = Time.time;
			Vector3 position = ai.transform.position, target = handler.transform.position;
			long revision = data.GetLong(CompanionState.RevisionKey, 0L);
			if (!routes.TryGetValue(ai, out var route) || route.Handler != handler || route.Revision != revision
				|| now - route.LastUpdate > 1.5f || (route.LastPosition - position).sqrMagnitude > 64f
				|| (route.LastHandlerPosition - target).sqrMagnitude > 64f)
			{
				routes.Remove(ai);
				route = new Route { Handler = handler, Revision = revision };
				route.StartLeg(position, now);
				routes.Add(ai, route);
			}
			route.LastUpdate = now;
			route.LastPosition = position;
			route.LastHandlerPosition = target;
			if (route.Hopping)
			{
				if (!creature.IsOnGround() && now < route.ProgressAt + 2f) return true;
				route.Hopping = false;
				route.TryHandler = true;
				route.NextSight = 0f;
				route.StartLeg(position, now);
			}
			float distance = Horizontal(target - position).magnitude;
			var spacing = Rules.FollowSpacing(distance, desired);
			bool sameHeight = Mathf.Abs(target.y - position.y) < 2f;
			if (now >= route.NextSight)
			{
				bool clear = sameHeight && ClearLine(position, target, 0.65f);
				if (clear && !route.Clear && (route.Recovering || route.RetryAt > 0f)) route.EndRecovery(position, now);
				route.Clear = clear;
				RememberTrail(route, handler, target);
				route.NextSight = now + 0.49f + (ai.GetInstanceID() & 7) * 0.025f;
			}
			if (spacing != FollowMovement.Approach && sameHeight)
			{
				route.Approaching = false;
				route.EndRecovery(position, now);
				return false; // Retain the configured Hold and BackOff behavior.
			}
			if (!route.Approaching || desired != route.Desired || (route.Recovering || route.RetryAt > 0f)
				&& FollowRecovery.RestartForMovedGoal((target - route.RecoveryTarget).sqrMagnitude)) route.EndRecovery(position, now);
			route.Approaching = true;
			route.Desired = desired;
			bool run = distance > Mathf.Max(10f, desired + 7f);
			if (route.RetryAt > 0f)
			{
				if (now >= route.RetryAt) route.EndRecovery(position, now);
				else
				{
					MoveTowardHandler(ai, route, dt, target, desired, run, move);
					return true;
				}
			}
			if (!route.Recovering && !Stalled(route, position, now))
			{
				MoveTowardHandler(ai, route, dt, target, desired, run, move);
				return true;
			}
			if (!route.Recovering) BeginRecovery(route, position, target, ai, now);
			Recover(ai, creature, data, route, position, target, desired, now, dt, run, settings, move);
			return true;
		}

		private static void BeginRecovery(Route route, Vector3 position, Vector3 target, BaseAI ai, float now)
		{
			route.Origin = position;
			route.RecoveryTarget = target;
			route.Heading = Horizontal(target - position).normalized;
			if (route.Heading.sqrMagnitude < 0.5f) route.Heading = Horizontal(ai.transform.forward).normalized;
			route.Attempt = 0;
			route.LastBacktrack = -1;
			route.TryHandler = route.Recovering = true;
			route.RetryAt = 0f;
			route.RecoverUntil = now + 35f;
		}

		private static void Recover(BaseAI ai, Character creature, ZDO data, Route route, Vector3 position, Vector3 target,
			float desired, float now, float dt, bool run, FollowNavigation settings, Func<BaseAI, float, Vector3, float, bool, bool> move)
		{
			if (now >= route.RecoverUntil)
			{
				PauseProbes(route, position, target, now);
				MoveTowardHandler(ai, route, dt, target, desired, run, move);
				return;
			}
			if (route.HasWaypoint)
			{
				bool arrived = (route.Waypoint - position).sqrMagnitude <= MinLegArrival * MinLegArrival;
				if (!arrived && now < route.LegUntil && !Stalled(route, position, now))
				{
					if (route.Climbing && BeastUtilities.Climbing(data) > 0f)
						BeastUtilities.MoveUphill(ai, Horizontal(route.Waypoint - position).normalized, true);
					else move(ai, dt, route.Waypoint, 0.2f, run || (route.Waypoint - position).sqrMagnitude > 64f);
					return;
				}
				route.Climbing = false;
				route.HasWaypoint = false;
				route.TryHandler = arrived;
				if (!arrived) route.BlockedDirection = Horizontal(route.Waypoint - position).normalized;
			}
			if (now < route.NextProbe || now < nextProbeTime || lastProbeFrame == Time.frameCount)
			{
				MoveTowardHandler(ai, route, dt, target, desired, run, move);
				return;
			}
			// All followers simulated here share one extra candidate per frame and at most 20 per second.
			lastProbeFrame = Time.frameCount;
			nextProbeTime = now + 0.05f;
			route.NextProbe = now + 0.27f + (ai.GetInstanceID() & 15) * 0.012f;
			using var timing = PerformanceTrace.Measure("Follower recovery probe");
			BodySize(creature, out float radius, out float height);
			Vector3 heading = Horizontal(target - position).normalized;
			float climb = target.y > position.y + 0.7f && creature.IsOnGround() ? BeastUtilities.Climbing(data) : 0f;
			if (climb > 0f
				&& TryClimbPoint(position, heading, radius, height, BeastUtilities.ClimbLimit(climb), out var climbPoint))
			{
				route.Waypoint = climbPoint;
				route.Climbing = route.HasWaypoint = true;
				route.LegUntil = now + 0.75f;
				route.StartLeg(position, now);
				BeastUtilities.MoveUphill(ai, heading, true);
				return;
			}
			Vector3 blocked = route.BlockedDirection;
			route.BlockedDirection = Vector3.zero;
			if ((settings & FollowNavigation.ClearSaplings) != 0 && now >= route.NextClear && (route.TryHandler || blocked.sqrMagnitude > 0.5f)
				&& TryClearSapling(creature, data, route.Handler, position, blocked.sqrMagnitude > 0.5f ? blocked : heading, radius))
			{
				route.NextClear = now + 5f;
				route.TryHandler = true;
				MoveTowardHandler(ai, route, dt, target, desired, run, move);
				return;
			}
			if (route.TryHandler)
			{
				route.TryHandler = false;
				var goal = ApproachPoint(position, target, desired);
				if (!ClearLine(goal, target, 0.65f)) goal = target;
				if (FindWaypoint(ai, position, goal, radius, height, out var final) && ClearLine(final, target, 0.65f))
				{
					SetWaypoint(ai, route, position, final, now, dt, run, move);
					return;
				}
				ai.StopMoving();
				return;
			}
			if ((settings & FollowNavigation.Hop) != 0 && route.Attempt > 0 && now >= route.NextHop && creature.IsOnGround())
			{
				route.NextHop = now + 6f;
				if (TryHop(creature, data, position, heading, radius, height))
				{
					route.Hopping = true;
					route.StartLeg(position, now);
					return;
				}
			}
			if (route.Attempt >= FollowRecovery.DetourCount + route.TrailCount)
			{
				PauseProbes(route, position, target, now);
				MoveTowardHandler(ai, route, dt, target, desired, run, move);
				return;
			}
			Vector3 candidate = NextCandidate(ai, route, radius, out bool backtracking);
			if (backtracking && route.LastBacktrack != route.Attempt && (position - route.Origin).sqrMagnitude > 4f)
			{
				route.LastBacktrack = route.Attempt;
				route.Attempt--;
				candidate = route.Origin;
			}
			if (FindWaypoint(ai, position, candidate, radius, height, out var waypoint))
				SetWaypoint(ai, route, position, waypoint, now, dt, run, move);
			else MoveTowardHandler(ai, route, dt, target, desired, run, move);
		}

		private static Vector3 NextCandidate(BaseAI ai, Route route, float radius, out bool backtracking)
		{
			int attempt = route.Attempt++;
			backtracking = attempt == 2 || attempt == 6;
			if (attempt >= FollowRecovery.DetourCount)
			{
				int index = (route.TrailHead + route.Trail.Length - 1 - (attempt - FollowRecovery.DetourCount)) % route.Trail.Length;
				return (route.Trail[index] - route.Origin).sqrMagnitude <= 24f * 24f ? route.Trail[index] : route.Origin;
			}
			var offset = FollowRecovery.Detour(attempt, (ai.GetInstanceID() & 2) == 0 ? 1 : -1, Mathf.Min(2f, radius));
			Vector3 side = Vector3.Cross(Vector3.up, route.Heading);
			return route.Origin + side * offset.Side + route.Heading * offset.Forward;
		}

		private static bool FindWaypoint(BaseAI ai, Vector3 from, Vector3 candidate, float radius, float height, out Vector3 waypoint)
		{
			waypoint = default;
			if (!Pathfinding.instance.GetPath(from, candidate, corners, ai.m_pathAgentType, requireFullPath: true, cleanup: false, havePath: false)
				|| corners.Count < 2) return false;
			waypoint = corners[corners.Count - 1];
			if ((waypoint - candidate).sqrMagnitude > 1.35f * 1.35f || (waypoint - from).sqrMagnitude < 0.85f * 0.85f
				|| !FootprintClear(waypoint, radius, height)) return false;
			float length = 0f;
			for (int i = 1; i < corners.Count; i++) length += Vector3.Distance(corners[i - 1], corners[i]);
			return length <= Vector3.Distance(from, waypoint) + 2f * FollowRecovery.MaximumDetour;
		}

		private static void SetWaypoint(BaseAI ai, Route route, Vector3 position, Vector3 waypoint, float now, float dt,
			bool run, Func<BaseAI, float, Vector3, float, bool, bool> move)
		{
			route.Waypoint = waypoint;
			route.HasWaypoint = true;
			route.LegUntil = now + Mathf.Clamp(6f + Vector3.Distance(position, waypoint), 8f, 22f);
			route.StartLeg(position, now);
			move(ai, dt, waypoint, 0.2f, run);
		}

		private static void MoveTowardHandler(BaseAI ai, Route route, float dt, Vector3 target, float desired, bool run,
			Func<BaseAI, float, Vector3, float, bool, bool> move)
			=> move(ai, dt, target, route.Clear ? desired : 0f, run);

		private static void PauseProbes(Route route, Vector3 position, Vector3 target, float now)
		{
			route.EndRecovery(position, now);
			route.RecoveryTarget = target;
			route.RetryAt = now + FollowRecovery.RetrySeconds;
		}

		private static bool Stalled(Route route, Vector3 position, float now)
		{
			if (now - route.ProgressAt < FollowRecovery.StallSeconds) return false;
			if (!FollowRecovery.HasProgress(Horizontal(position - route.CheckPosition).sqrMagnitude)) return true;
			route.StartLeg(position, now);
			return false;
		}

		private static void RememberTrail(Route route, Player handler, Vector3 target)
		{
			if (!handler.IsOnGround() || handler.IsSwimming()) return;
			int previous = (route.TrailHead + route.Trail.Length - 1) % route.Trail.Length;
			if (route.TrailCount != 0 && (route.Trail[previous] - target).sqrMagnitude < 2.4f * 2.4f) return;
			route.Trail[route.TrailHead] = target;
			route.TrailHead = (route.TrailHead + 1) % route.Trail.Length;
			route.TrailCount = Mathf.Min(route.TrailCount + 1, route.Trail.Length);
		}

		private static Vector3 ApproachPoint(Vector3 position, Vector3 target, float desired)
			=> target + Horizontal(position - target).normalized * Mathf.Max(0f, desired - 0.25f);

		private static bool TryClimbPoint(Vector3 position, Vector3 heading, float radius, float height, float limit, out Vector3 point)
		{
			point = default;
			if (heading.sqrMagnitude < 0.5f) return false;
			for (int i = 1; i <= 2; i++)
			{
				var sample = position + heading * (0.75f * i);
				if (!Physics.Raycast(sample + Vector3.up * 3f, Vector3.down, out var hit, 4f, terrainMask, QueryTriggerInteraction.Ignore)
					|| Vector3.Angle(Vector3.up, hit.normal) > limit) return false;
				point = hit.point;
			}
			float rise = point.y - position.y;
			return rise > 0.5f && rise <= 1.5f * Mathf.Tan(limit * Mathf.Deg2Rad)
				&& FootprintClear(point, radius, height) && ClearLine(position, point, Mathf.Max(0.6f, radius));
		}

		private static Vector3 Horizontal(Vector3 vector) { vector.y = 0f; return vector; }

		private static bool ClearLine(Vector3 from, Vector3 to, float height)
			=> !Physics.Linecast(from + Vector3.up * height, to + Vector3.up * height, solidMask, QueryTriggerInteraction.Ignore);

		private static void BodySize(Character creature, out float radius, out float height)
		{
			var capsule = creature.GetCollider();
			Vector3 scale = capsule ? capsule.transform.lossyScale : Vector3.one;
			radius = capsule ? capsule.radius * Mathf.Max(Mathf.Abs(scale.x), Mathf.Abs(scale.z)) : 0.45f;
			height = capsule ? capsule.height * Mathf.Abs(scale.y) : 1.6f;
		}

		private static bool FootprintClear(Vector3 point, float radius, float height)
			=> !Physics.CheckCapsule(point + Vector3.up * (radius + 0.15f), point + Vector3.up * Mathf.Max(radius + 0.15f, height - radius),
				radius, solidMask, QueryTriggerInteraction.Ignore);

		private static bool TryClearSapling(Character creature, ZDO follower, Player handler, Vector3 position, Vector3 direction, float radius)
		{
			if ((CombatMode)follower.GetLong(CompanionState.CombatKey, 0L) == CombatMode.Passive || direction.sqrMagnitude < 0.5f
				|| !Physics.SphereCast(position + Vector3.up * 0.48f, Mathf.Min(0.35f, radius * 0.55f), direction,
					out var hit, Mathf.Min(radius + 1.2f, 3f), solidMask, QueryTriggerInteraction.Ignore)) return false;
			var view = hit.collider.GetComponentInParent<ZNetView>();
			var data = view && view.IsValid() ? view.GetZDO() : null;
			if (data == null || !AbilityWork.IsWildSapling(data.GetPrefab()) || data.GetLong(ZDOVars.s_creator, 0L) != 0L
				|| hit.collider.GetComponentInParent<Piece>() || hit.collider.GetComponentInParent<Plant>()
				|| !AbilityWork.HasAccess(hit.point, handler.GetPlayerID()) || !AbilityWork.HasAccess(view.transform.position, handler.GetPlayerID())) return false;
			var destructible = view.GetComponent<Destructible>();
			var tree = view.GetComponent<TreeBase>();
			IDestructible obstacle = destructible && destructible.m_minToolTier == 0 ? destructible
				: tree && tree.m_minToolTier == 0 ? tree : null;
			if (obstacle == null) return false;
			var damage = new HitData { m_point = hit.point, m_dir = direction, m_hitCollider = hit.collider };
			damage.m_damage.m_blunt = 15f;
			damage.m_damage.m_chop = 15f;
			damage.SetAttacker(creature);
			obstacle.Damage(damage);
			return true;
		}

		private static bool TryHop(Character creature, ZDO data, Vector3 position, Vector3 direction, float radius, float height)
		{
			var profile = CreatureTraining.MountProfileFor(data);
			float jumpHeight = profile.Height(CreatureTraining.MountJump(data), 0f, 0f);
			float riseLimit = Mathf.Min(0.9f, jumpHeight * 0.65f);
			if (riseLimit <= 0.25f || creature.IsStaggering() || direction.sqrMagnitude < 0.5f
				|| !Physics.Raycast(position + Vector3.up * 0.24f, direction, out var ledge, radius + 0.8f, solidMask, QueryTriggerInteraction.Ignore)
				|| (terrainMask & (1 << ledge.collider.gameObject.layer)) == 0) return false;
			float distance = ledge.distance + radius + 0.45f;
			if (distance > Mathf.Min(2.8f, profile.JumpReach)) return false;
			Vector3 landing = position + direction * distance;
			if (!Physics.Raycast(landing + Vector3.up * (riseLimit + 0.65f), Vector3.down, out var ground, riseLimit + 0.6f,
				solidMask, QueryTriggerInteraction.Ignore) || ground.normal.y < 0.72f
				|| (terrainMask & (1 << ground.collider.gameObject.layer)) == 0) return false;
			float rise = ground.point.y - position.y;
			if (rise < 0.25f || rise > riseLimit || !FootprintClear(ground.point, radius, height)) return false;
			float gravity = -Physics.gravity.y;
			if (gravity <= 0f) return false;
			float up = Mathf.Sqrt(2f * gravity * Mathf.Min(jumpHeight, rise + 0.55f));
			float flight = (up + Mathf.Sqrt(up * up - 2f * gravity * rise)) / gravity;
			float forward = distance / flight;
			if (forward > profile.JumpSpeed) return false;
			for (int step = 1; step < 8; step++)
			{
				float t = flight * step / 8f;
				Vector3 point = position + direction * (forward * t) + Vector3.up * (up * t - 0.5f * gravity * t * t);
				if (!FootprintClear(point, radius, height)) return false;
			}
			creature.SetMoveDir(direction);
			creature.OnAutoJump(direction, up, forward);
			return !creature.IsOnGround();
		}
	}
}
