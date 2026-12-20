using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class FollowerNavigation
	{
		private sealed class Route
		{
			internal Player Handler;
			internal int GateRevision;
			internal FollowRecovery.TravelProgress Travel;
			internal float GateScan, GateUntil, NextGate, GateReport;
			internal Door Gate;
			internal Vector3 Entry, Exit, Across;
			internal bool Align;
			internal long Revision;
			internal float LastUpdate, NextSight, NextProbe, ProgressAt, LegUntil, RecoverUntil, RetryAt, NextClear, Desired;
			internal Vector3 LastPosition, LastHandlerPosition, CheckPosition, Origin, Heading, Waypoint, RecoveryTarget, BlockedDirection;
			internal bool Clear, Approaching, Recovering, HasWaypoint, TryHandler, Climbing;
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
				Recovering = HasWaypoint = Climbing = false;
				BlockedDirection = Vector3.zero;
				RetryAt = 0f;
				StartLeg(position, now);
			}
		}

		private static readonly int drakeHash = "Hatchling".GetStableHashCode();
		private static readonly int constructedDrakeHash = "KC_Construct_Hatchling".GetStableHashCode();
		private static readonly int summonedDrakeHash = "BMP_HatchlingFriendly".GetStableHashCode();
		internal static bool Drake(ZDO mount) => mount != null &&
			(mount.GetPrefab() == drakeHash || mount.GetPrefab() == constructedDrakeHash || mount.GetPrefab() == summonedDrakeHash);

		// Remote players have no local saddle controller. Use the same attachment
		// and landed-rider state as Kratyr Taming's observer animation.
		internal static bool DrakeFlight(Player handler, ZDO player)
		{
			if (handler && handler == Player.m_localPlayer)
				return handler.GetDoodadController() is Sadle seat && seat && seat.GetCharacter() is Character body
					&& body && body.IsFlying() && Drake(GameAccess.Data(body));
			if (player == null || ZDOMan.instance == null) return false;
			var parent = player.GetConnectionZDOID(ZDOExtraData.ConnectionType.SyncTransform);
			if (parent == ZDOID.None) return false;
			var mount = ZDOMan.instance.GetZDO(parent);
			return Drake(mount) && FollowRecovery.RemoteDrakeFlight(player.GetOwner(),
				mount.GetLong(ZDOVars.s_user), mount.GetLong("KT.DrakeLanded.v1"));
		}

		internal static float Separation(Vector3 offset, bool flight) =>
			FollowRecovery.SeparationSquared(offset.x, offset.y, offset.z, flight);

		private sealed class GroundSample { internal int Frame = -1; internal float Height; internal bool Found; }
		private static readonly ConditionalWeakTable<Player, GroundSample> groundSamples = new();

		internal static bool BelowDrake(Player handler, Character follower, ref Vector3 target)
		{
			if (!handler || !follower || follower.IsFlying() || !ZoneSystem.instance ||
				!DrakeFlight(handler, handler == Player.m_localPlayer ? null : GameAccess.Data(handler))) return false;
			// All followers of this player share one terrain query per frame.
			var sample = groundSamples.GetOrCreateValue(handler);
			if (sample.Frame != Time.frameCount)
			{
				sample.Frame = Time.frameCount;
				sample.Found = ZoneSystem.instance.GetGroundHeight(target, out sample.Height);
			}
			if (!sample.Found) return false;
			target.y = Mathf.Max(sample.Height, ZoneSystem.instance.m_waterLevel);
			return true;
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
			openGates.Clear();
			staffRoutes = new();
			gateRevision = 0;
		}

		// BaseAI.MoveTo treats matching XZ as arrival even if the destination is a whole floor higher.
		// Take the first horizontal leg of the native agent path, then hand movement back to BaseAI.Follow.
		private sealed class FloorLeg { internal Vector3 Corner, Target; internal float Next; internal bool Found; }
		private static readonly ConditionalWeakTable<BaseAI, FloorLeg> floors = new();
		internal static bool FollowStackedFloor(BaseAI ai, Vector3 target, float dt, Func<BaseAI, float, Vector3, float, bool, bool> move)
		{
			var from = ai.transform.position;
			if (Mathf.Abs(from.y - target.y) < 3f || Horizontal(target - from).sqrMagnitude > 4f || !Pathfinding.instance
				|| !ai.TryGetComponent<Character>(out var creature) || creature.IsFlying()) return false;
			var leg = floors.GetOrCreateValue(ai);
			if (Time.time >= leg.Next || (target - leg.Target).sqrMagnitude > 4f)
			{
				leg.Next = Time.time + 1f;
				leg.Target = target;
				leg.Found = false;
				if (Pathfinding.instance.GetPath(from, target, corners, ai.m_pathAgentType, requireFullPath: true, cleanup: false, havePath: false))
					foreach (var corner in corners)
						if (Horizontal(corner - from).sqrMagnitude > 1f)
						{
							leg.Corner = corner;
							leg.Found = true;
							break;
						}
			}
			if (!leg.Found) return false;
			move(ai, dt, leg.Corner, .2f, false);
			return true;
		}

		private sealed class StepAttempt
		{
			internal Player Handler;
			internal Vector3 Anchor, Landing, Direction, Destination;
			internal float LastSeen, CheckAt, WalkUntil, AirUntil, NextReport;
			internal int Probe;
		}
		private static readonly ConditionalWeakTable<BaseAI, StepAttempt> steps = new();

		// A short drop at a crypt entrance can disconnect otherwise walkable floors on a large agent's navmesh.
		internal static bool WalkDungeonStep(BaseAI ai, Character creature, Player handler)
			=> handler && !handler.IsDead() && !handler.IsTeleporting() && DungeonStep(ai,creature,handler.transform.position,handler);

		private static bool DungeonStep(BaseAI ai, Character creature, Vector3 target, Player handler = null)
		{
			if (!creature || creature.IsDead() || creature.IsTeleporting() || creature.InAttack()
				|| creature.IsFlying() || creature.IsSwimming() || creature.IsStaggering()) return false;
			if (!creature.IsOnGround()) return steps.TryGetValue(ai, out var airborne) && airborne.Handler == handler && Time.time < airborne.AirUntil;
			var position = creature.transform.position;
			var offset = target - position;
			var heading = Horizontal(offset).normalized;
			if ((offset.sqrMagnitude <= 9f && offset.y > -.6f) || Horizontal(offset).sqrMagnitude < 1f
				|| offset.y > .4f || heading.sqrMagnitude < .5f) return false;

			var step = steps.GetOrCreateValue(ai);
			float now = Time.time;
			if (step.Handler != handler || !handler && step.Destination != target || now - step.LastSeen > 1f || (position - step.Anchor).sqrMagnitude > 16f)
			{
				step.Handler = handler;
				step.Destination = target;
				step.Anchor = position;
				step.CheckAt = now + FollowRecovery.StallSeconds;
				step.WalkUntil = 0f;
				step.Probe = 0;
			}
			step.LastSeen = now;
			var remaining = Horizontal(step.Landing - position);
			if (now < step.WalkUntil && Vector3.Dot(heading, step.Direction) > .5f
				&& Vector3.Dot(remaining, step.Direction) > .15f && remaining.sqrMagnitude <= 6.25f)
			{
				BeastUtilities.MoveTowards(ai, remaining.normalized, false);
				return true;
			}
			step.WalkUntil = 0f;
			if (now < step.CheckAt) return false;
			if (FollowRecovery.HasProgress((position - step.Anchor).sqrMagnitude))
			{
				step.Anchor = position;
				step.CheckAt = now + FollowRecovery.StallSeconds;
				step.Probe = 0;
				return false;
			}
			if (lastProbeFrame == Time.frameCount || now < nextProbeTime) return false;
			lastProbeFrame = Time.frameCount;
			nextProbeTime = now + .05f;
			step.CheckAt = now + .45f;
			int attempt = step.Probe;
			step.Probe = (attempt + 1) % 6;
			int lane = attempt % 3;
			int side = (ai.GetInstanceID() & 1) == 0 ? 1 : -1;
			var direction = Quaternion.AngleAxis(lane == 0 ? 0f : lane == 1 ? side * 25f : -side * 25f, Vector3.up) * heading;
			BodySize(creature, out float radius, out float height);
			float reach = Mathf.Clamp(radius + 1f, 1.2f, 2.3f);
			if ((CompanionNetwork.Navigation & FollowNavigation.Hop) != 0
				&& HopLedge(creature, direction, Mathf.Min(Horizontal(offset).magnitude, attempt < 3 ? reach + .8f : reach),
					out float flight, targetY: target.y, dungeonGoal: target))
			{
				step.WalkUntil = 0f;
				step.AirUntil = now + flight + .2f;
				step.CheckAt = step.AirUntil + 1f;
				step.Anchor = position;
				return true;
			}
			if (!TryStepDown(position, direction, reach, radius, height, out var landing)
				|| !FollowRecovery.DungeonLanding(position.y - landing.y,-offset.y,Horizontal(offset).magnitude,Vector3.Dot(direction,heading),reach)
				|| Occupied(landing + Vector3.up * radius, landing + Vector3.up * Mathf.Max(radius,height-radius), radius,creature))
			{
				if (attempt == 5 && now >= step.NextReport)
				{
					step.NextReport = now + 60f;
					Plugin.Log.LogInfo($"Dungeon follower stalled: {creature.name}, agent {ai.m_pathAgentType}, collider {creature.GetCollider()?.bounds.size}, " +
						$"{(handler ? "follow" : "staff")} offset {offset}; no usable landing in six probes.");
				}
				return false;
			}
			step.Anchor = position;
			step.Landing = landing;
			step.Direction = direction;
			step.WalkUntil = now + 1.5f;
			step.CheckAt = step.WalkUntil;
			BeastUtilities.MoveTowards(ai, direction, false);
			return true;
		}

		private sealed class LedgeAttempt
		{
			internal float NextCheck, AirUntil, BackUntil, RetryAfter, WalkUntil, CheckProgress, AvoidUntil;
			internal Vector3 Approach, Anchor;
			internal Vector3 Start, Heading, Goal;
			internal int Lane;
		}
		private static readonly ConditionalWeakTable<BaseAI, LedgeAttempt> ledges = new();

		internal static bool TryRise(BaseAI ai, ZDO data, Vector3 target, bool pursuing = false)
		{
			if ((CompanionNetwork.Navigation & FollowNavigation.Hop) == 0 || !data.IsOwner()
				|| !ai.TryGetComponent<Character>(out var creature) || creature.IsFlying() || creature.IsSwimming()
				|| creature.IsTeleporting() || creature.IsDead() || creature.IsStaggering() || creature.InAttack()
				|| GameAccess.Tame(ai)?.HaveRider() == true) return false;
			float now = Time.time;
			if (!creature.IsOnGround()) return ledges.TryGetValue(ai, out var active) && now < active.AirUntil;
			var offset = target - creature.transform.position;
			if (Mathf.Abs(offset.y) < .07f || Horizontal(offset).sqrMagnitude < .36f) return false;
			var state = ledges.GetOrCreateValue(ai);
			var direction = Horizontal(offset).normalized;
			bool retry = state.BackUntil > 0f && now < state.BackUntil + .25f && Vector3.Dot(direction, state.Goal) > .8f;
			if (retry && now < state.BackUntil && Vector3.Dot(state.Start - creature.transform.position, state.Heading) < .57f)
			{
				creature.SetMoveDir(-state.Heading);
				return true;
			}
			state.BackUntil = 0f;
			if (pursuing && !retry && Vector3.Dot(creature.GetMoveDir(), direction) < -.1f) return false;
			if (!retry && now < state.NextCheck)
			{
				if (now >= state.WalkUntil || Vector3.Dot(direction, state.Approach) < .92f) return false;
				BeastUtilities.MoveTowards(ai, direction, false);
				return true;
			}
			state.NextCheck = now + (state.WalkUntil > now ? .07f : .15f) + (ai.GetInstanceID() & 7) * .006f;
			float distance = Horizontal(offset).magnitude;
			bool down = offset.y < 0f;
			BodySize(creature, out float radius, out float height);
			state.Goal = direction;
			if (!HopLedge(creature, direction, distance, out float flight, down ? null : data, target.y, state))
			{
				if (state.BackUntil > now) return true;
				if (now < state.AvoidUntil || !ApproachEdge(creature.transform.position, direction, distance, offset.y, radius, height))
				{
					state.WalkUntil = 0f;
					return false;
				}
				if (state.WalkUntil == 0f || now > state.WalkUntil + .3f || now >= state.CheckProgress)
				{
					if (state.WalkUntil > 0f && now <= state.WalkUntil + .3f && now >= state.CheckProgress
						&& Vector3.Dot(creature.transform.position - state.Anchor, direction) < .25f)
					{
						state.WalkUntil = 0f;
						state.AvoidUntil = now + 2.5f;
						return false;
					}
					state.Anchor = creature.transform.position;
					state.CheckProgress = now + 1.2f;
				}
				state.Approach = direction;
				state.WalkUntil = state.NextCheck + .05f;
				BeastUtilities.MoveTowards(ai, direction, false);
				return true;
			}
			state.WalkUntil = 0f;
			state.AirUntil = now + flight + .2f;
			state.NextCheck = state.AirUntil + .35f;
			return true;
		}

		// A foot-level ray passes under raised boards. Sweep a narrow vertical
		// column instead, then independently validate the top and the whole jump.
		private static bool RiserFace(Vector3 feet, Vector3 direction, float range, out RaycastHit hit)
		{
			return Physics.BoxCast(feet + Vector3.up * .85f, new Vector3(.025f, .78f, .025f),
				direction, out hit, Quaternion.identity, range, solidMask, QueryTriggerInteraction.Ignore)
				&& hit.distance > 0f && Mathf.Abs(hit.normal.y) <= .6f;
		}

		// Choose a nearby ledge before MoveTo commits to the distant navmesh ramp.
		// Only steer across the next short stretch of supported ground, then probe again.
		private static bool ApproachEdge(Vector3 start, Vector3 direction, float distance, float delta, float radius, float height)
		{
			float look = Mathf.Min(8f, distance);
			if (look < 1f) return false;
			float run = look;
			if (delta > 0f)
			{
				if (!RiserFace(start, direction, look, out var face) || face.distance <= radius + .25f) return false;
				run = face.distance;
				var top = start + direction * (run + .25f) + Vector3.up * 1.85f;
				if (!Physics.Raycast(top, Vector3.down, out var surface, 1.8f, solidMask, QueryTriggerInteraction.Ignore)
					|| surface.normal.y < .7f || surface.point.y > start.y + delta + .15f || !WalkSurface(surface)) return false;
			}
			else
			{
				if (!Physics.Raycast(start + direction * look + Vector3.up * .25f, Vector3.down, out var lower,
					FollowRecovery.MaxDrop + .25f, solidMask, QueryTriggerInteraction.Ignore) || lower.normal.y < .7f
					|| !FollowRecovery.ShortDrop(start.y - lower.point.y, -delta)) return false;
			}
			// Recheck the edge before steering across it. A long stride can
			// reject the last supported half-metre of a perfectly usable approach.
			float stride = delta < 0f ? Mathf.Min(.55f,run) : Mathf.Min(1.25f, run - radius - .12f);
			if (stride <= .1f) return false;
			var low = start + Vector3.up * (radius + .1f);
			var high = start + Vector3.up * Mathf.Max(radius + .1f, height - radius);
			if (Physics.CapsuleCast(low, high, radius, direction, stride, solidMask, QueryTriggerInteraction.Ignore)) return false;
			for (int i = 1; i <= 3; i++)
			{
				var probe = start + direction * (stride * i / 3f) + Vector3.up * .25f;
				if (!Physics.Raycast(probe, Vector3.down, out var support, .45f, solidMask, QueryTriggerInteraction.Ignore)
					|| support.normal.y < .7f) return false;
			}
			return true;
		}

		private static bool WalkSurface(RaycastHit floor)
		{
			if (floor.rigidbody || floor.collider.GetComponentInParent<Door>() || floor.collider.GetComponentInParent<Container>()) return false;
			var piece = floor.collider.GetComponentInParent<Piece>();
			if (!piece) return true;
			string name = piece.name.ToLowerInvariant();
			return name.Contains("floor") || name.Contains("stair") || name.Contains("step") || name.Contains("ramp")
				|| name.Contains("platform") || name.Contains("slab");
		}

		// A goal nearly parallel to the lip can be several metres along it but only a
		// metre across. Find the face with a narrow fan, then confirm the shortest crossing.
		private static bool FindRiser(Vector3 feet, Vector3 goal, float distance, float radius,
			out Vector3 crossing, out float landing)
		{
			var side = Vector3.Cross(Vector3.up, goal);
			float range = radius + 1.15f;
			for (int i = 0; i < 3; i++)
			{
				var ray = i == 0 ? goal : goal * .5f + side * (i == 1 ? .8660254f : -.8660254f);
				if (!RiserFace(feet, ray, range, out var face)) continue;
				crossing = -Horizontal(face.normal).normalized;
				float alignment = Vector3.Dot(goal, crossing);
				if (alignment <= 0f || !RiserFace(feet, crossing, range, out var lip)
					|| Vector3.Dot(lip.normal, crossing) > -.8f
					|| !FollowRecovery.AcrossLip(distance, alignment, lip.distance)) continue;
				landing = lip.distance + radius + .18f;
				return true;
			}
			crossing = goal;
			landing = 0f;
			return false;
		}

		// Probe from the top, not from the destination. A second, lower step may be
		// much closer than the mark. Reject gaps and gradual slopes.
		private static bool DropEdge(Vector3 feet, Vector3 direction, float radius, float distance,
			float targetY, float alignment, out float reach)
		{
			reach = 0f;
			float scan = Mathf.Min(radius + 1.15f, distance + .1f);
			float previous = feet.y;
			for (int i = 1; i <= 7; ++i)
			{
				float run = scan * i / 7f;
				if (!Physics.Raycast(feet + direction * run + Vector3.up * .25f, Vector3.down, out var hit,
					FollowRecovery.MaxDrop + .25f, solidMask, QueryTriggerInteraction.Ignore) || hit.normal.y < .7f) return false;
				float drop = feet.y - hit.point.y;
				if (previous - hit.point.y >= .12f && FollowRecovery.ShortDrop(drop, feet.y - targetY))
				{
					if (!WalkSurface(hit)) return false;
					reach = FollowRecovery.DropReach(run, radius, alignment);
					return FollowRecovery.CloserLanding(distance, alignment, reach);
				}
				previous = hit.point.y;
			}
			return false;
		}

		// Dungeon drops and upward jumps share the actual scaled body, landing and swept arc checks.
		private static bool HopLedge(Character creature, Vector3 direction, float reach, out float flight,
			ZDO rising = null, float targetY = 0f, LedgeAttempt state = null, Vector3? dungeonGoal = null)
		{
			flight = 0f;
			var capsule = creature.GetCollider();
			float gravity = -Physics.gravity.y;
			if (!capsule || gravity <= 0f || creature.InAttack() || (state == null && rising == null && reach < 1f)) return false;
			var tr = capsule.transform;
			int axis = capsule.direction;
			var scale = tr.lossyScale;
			float radius = capsule.radius * Mathf.Max(Mathf.Abs(scale[(axis + 1) % 3]), Mathf.Abs(scale[(axis + 2) % 3]));
			float halfAxis = Mathf.Max(0f, capsule.height * Mathf.Abs(scale[axis]) * .5f - radius);
			var extent = tr.TransformDirection(axis == 0 ? Vector3.right : axis == 1 ? Vector3.up : Vector3.forward) * halfAxis;
			var center = tr.TransformPoint(capsule.center);
			var endA = center - extent;
			var endB = center + extent;
			var feet = new Vector3(center.x, Mathf.Min(endA.y, endB.y) - radius, center.z);
			if ((state != null || dungeonGoal.HasValue) && (!Physics.Raycast(feet + Vector3.up * .18f, Vector3.down, out var support, .43f,
				solidMask, QueryTriggerInteraction.Ignore) || support.normal.y < .7f))
				return false; // Do not use another companion as a launch platform.
			// Try straight ahead first, then one alternating side per probe to bound physics work.
			int lane = state == null ? 0 : state.Lane++ & 3;
			float angle = (lane < 2 ? 32f : 52f) * ((lane & 1) == 0 ? 1f : -1f);
			if (!Plan(direction,reach,0f,out var launch,out float duration)
				&& (state == null || state.BackUntil > Time.time || !Plan(direction,reach,angle,out launch,out duration))) return false;
			flight = duration;
			creature.SetMoveDir(launch.direction);
			creature.OnAutoJump(launch.direction, launch.up, launch.forward);
			return !creature.IsOnGround();

			bool Plan(Vector3 direction, float reach, float turn, out (Vector3 direction,float up,float forward) launch, out float flight)
			{
				launch = default;
				flight = 0f;
				float apex = .28f, speed = 6f, limit = 0f, jump = 0f;
				MountProfile profile = default;
				if (rising != null)
				{
					if (!FindRiser(feet, direction, reach, radius, out var crossing, out var landingDistance)) return false;
					var approach = Quaternion.AngleAxis(turn,Vector3.up) * crossing;
					float length = landingDistance / Mathf.Max(.5f,Vector3.Dot(approach,crossing));
					if (turn != 0f && !FollowRecovery.CloserLanding(reach,Vector3.Dot(direction,approach),length)) return false;
					direction = approach;
					reach = length;
					profile = CreatureTraining.MountProfileFor(rising);
					jump = FollowRecovery.ClimbJump(profile.Height(CreatureTraining.MountJump(rising), 0f, 0f));
					limit = FollowRecovery.RiseLimit(jump);
				}
				else if (state != null)
				{
					var sideDirection = Quaternion.AngleAxis(turn,Vector3.up) * direction;
					if (!DropEdge(feet,sideDirection,radius,reach,targetY,Vector3.Dot(direction,sideDirection),out float length)) return false;
					direction = sideDirection;
					reach = length;
					apex = .58f;
				}
				var probe = feet + direction * reach + Vector3.up * (limit + .35f);
				if (!Physics.Raycast(probe, Vector3.down, out var floor, limit + 2.5f, solidMask, QueryTriggerInteraction.Ignore) || floor.normal.y < .7f) return false;
				float drop = feet.y - floor.point.y;
				if (rising == null)
				{
					if (drop < .12f || drop > FollowRecovery.MaxDrop) return false;
					if (!WalkSurface(floor) || !FollowRecovery.ShortDrop(drop, feet.y - targetY)) return false;
					if (dungeonGoal.HasValue)
					{
						var goal = Horizontal(dungeonGoal.Value - feet);
						if (!FollowRecovery.CloserLanding(goal.magnitude,Vector3.Dot(direction,goal.normalized),reach)) return false;
					}
					// Preserve the actual drop limit above. Raise only the swept arc endpoint for sloped rock.
					if (Character.InInterior(feet) && capsule.direction == 1)
						drop -= Mathf.Min(drop - .05f, FollowRecovery.LandingLift(radius, floor.normal.y));
				}
				else
				{
					float rise = -drop;
					// The profile limits travel between lips. Allow room for a scaled
					// body on both sides without granting a longer jump across open gaps.
					float stepReach = profile.JumpReach > 0f ? Mathf.Max(profile.JumpReach, Mathf.Min(3.5f, 2f * radius + .95f)) : 0f;
					if (!FollowRecovery.CanLand(rise, jump, reach, stepReach) || floor.point.y > targetY + .15f
						|| !WalkSurface(floor)) return false;
					if (rise > FollowRecovery.StepHeight)
					{
						apex = Mathf.Min(jump, rise + .68f);
						speed = profile.JumpSpeed;
					}
					else apex = rise + .42f;
				}
				// Both sides of the landing need support; a narrow rim on the far wall is insufficient.
				var side = Vector3.Cross(Vector3.up, direction) * Mathf.Min(.55f, radius * .65f);
				if (!Supported(floor.point + side) || !Supported(floor.point - side)) return false;
				float up = Mathf.Sqrt(2f * gravity * apex);
				flight = (up + Mathf.Sqrt(up * up + 2f * gravity * drop)) / gravity;
				float forward = reach / flight;
				if (forward > speed) return false;
				var previous = Vector3.zero;
				float clearance = Mathf.Max(.02f, radius - .04f);
				for (int i = 1; i <= 8; i++)
				{
					float t = flight * i / 8f;
					var next = direction * (forward * t) + Vector3.up * (up * t - .5f * gravity * t * t);
					var segment = next - previous;
					// A small skin avoids treating initial contact with the supporting floor as an obstruction.
					if (Physics.CapsuleCast(endA + previous, endB + previous, clearance, segment.normalized, out var obstruction,
						segment.magnitude, solidMask, QueryTriggerInteraction.Ignore))
					{
						// A grounded body touching the riser needs a short run-up. Never back off an edge.
						if (turn == 0f && rising != null && state != null && i <= 4 && obstruction.normal.y > -.1f && Time.time >= state.RetryAfter
							&& reach < radius * 2f + .58f && Supported(feet - direction * .4f)
							&& Supported(feet - direction * .85f + side) && Supported(feet - direction * .85f - side)
							&& !Physics.CapsuleCast(endA, endB, clearance, -direction, .85f, solidMask, QueryTriggerInteraction.Ignore)
							&& !Occupied(endA - direction * .75f, endB - direction * .75f, clearance, creature))
						{
							state.Start = creature.transform.position;
							state.Heading = direction;
							state.BackUntil = Time.time + .55f;
							state.RetryAfter = Time.time + 5f;
							creature.SetMoveDir(-direction);
						}
						return false;
					}
					if (Occupied(endA + next, endB + next, clearance, creature)) return false;
					previous = next;
				}
				if (Physics.CheckCapsule(endA + previous, endB + previous, Mathf.Max(.02f, radius - .04f), solidMask, QueryTriggerInteraction.Ignore)) return false;
				launch = (direction, MountProfile.UpwardSpeed(apex, gravity, Time.fixedDeltaTime), forward);
				return true;
			}

			static bool Supported(Vector3 point) => Physics.Raycast(point + Vector3.up * .35f, Vector3.down, out var hit,
				.7f, solidMask, QueryTriggerInteraction.Ignore) && hit.normal.y >= .7f;
		}

		private static readonly int crowdMask = LayerMask.GetMask("character", "character_net");
		private static readonly Collider[] occupants = new Collider[16];
		private static bool Occupied(Vector3 a, Vector3 b, float radius, Character mover)
		{
			int count = Physics.OverlapCapsuleNonAlloc(a, b, radius, occupants, crowdMask, QueryTriggerInteraction.Ignore);
			if (count == occupants.Length) return true;
			for (int i = 0; i < count; i++)
				if (!occupants[i].transform.IsChildOf(mover.transform)) return true;
			return false;
		}

		private sealed class Pursuit
		{
			internal Vector3 From, To;
			internal float Until;
			internal bool Reachable;
		}
		private static readonly ConditionalWeakTable<BaseAI, ConditionalWeakTable<Character, Pursuit>> pursuits = new();
		private static int pathFrame, pathsThisFrame;
		internal static bool DungeonPursuit(BaseAI ai, Character target)
		{
			var from = ai.transform.position;
			if (!Character.InInterior(from)) return true;
			var to = target.transform.position;
			if (!Character.InInterior(to)) return false;
			var cached = pursuits.GetOrCreateValue(ai).GetOrCreateValue(target);
			float now = Time.time;
			if (now < cached.Until && (from - cached.From).sqrMagnitude < 1f && (to - cached.To).sqrMagnitude < 1f) return cached.Reachable;
			cached.From = from;
			cached.To = to;
			cached.Until = now + .65f + (ai.GetInstanceID() & 7) * .05f;
			if (Mathf.Abs(to.y - from.y) <= 1.5f && ClearLine(from, to, .65f)) return cached.Reachable = true;
			if (pathFrame != Time.frameCount) { pathFrame = Time.frameCount; pathsThisFrame = 0; }
			if (pathsThisFrame >= 2) { cached.Until = now + .12f; return cached.Reachable = false; }
			pathsThisFrame++;
			return cached.Reachable = LocalDungeonPath(ai, from, to);
		}

		private static bool LocalDungeonPath(BaseAI ai, Vector3 from, Vector3 to)
		{
			if (!Pathfinding.instance || !Pathfinding.instance.GetPath(from, to, corners, ai.m_pathAgentType,
				requireFullPath: true, cleanup: false, havePath: false) || corners.Count == 0) return false;
			var last = from;
			float length = 0f;
			float limit = Mathf.Min(26f, 2f * Vector3.Distance(from, to) + 5f);
			foreach (var corner in corners)
			{
				length += Vector3.Distance(last, corner);
				if (length > limit || !ClearLine(last, corner, .65f)) return false;
				last = corner;
			}
			float remaining = Vector3.Distance(last, to);
			return remaining <= 1.5f && length + remaining <= limit && ClearLine(last, to, .65f);
		}

		private static bool TryStepDown(Vector3 start, Vector3 direction, float reach, float radius, float height, out Vector3 landing)
		{
			landing = start;
			// Sweep the body for walls and closed doors. Sample the floor beneath the entire short walk,
			// including the landing, so steering cannot carry a follower across a pit to another floor.
			var lower = start + Vector3.up * (radius + .15f);
			var upper = start + Vector3.up * Mathf.Max(radius + .15f, height - radius);
			if (Physics.CapsuleCast(lower, upper, radius, direction, reach, solidMask, QueryTriggerInteraction.Ignore)) return false;
			int samples = Mathf.CeilToInt(reach / .22f);
			for (int i = 1; i <= samples; i++)
			{
				var sample = start + direction * (reach * i / samples);
				if (!Physics.Raycast(sample + Vector3.up * .3f, Vector3.down, out var hit, 1.35f, solidMask, QueryTriggerInteraction.Ignore)
					|| hit.normal.y < .7f || !FollowRecovery.WalkableStep(start.y, landing.y, hit.point.y)) return false;
				landing = hit.point;
			}
			return start.y - landing.y >= .12f && FootprintClear(landing, radius, height);
		}

		internal static bool Follow(BaseAI ai, Character creature, Player handler, Vector3 target, ZDO data, float dt, float desired,
			FollowNavigation settings, Func<BaseAI, float, Vector3, float, bool, bool> move)
		{
			// This runs only from the native follow branch on the creature's current network owner.
			if (!creature || !handler || handler.IsDead() || handler.IsTeleporting() || creature.IsTeleporting()
				|| creature.IsFlying() || ai.m_randomFly || creature.IsSwimming() || !Pathfinding.instance) return false;
			float now = Time.time;
			Vector3 position = ai.transform.position;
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
			return Navigate(ai, creature, handler, target, data, dt, desired, settings, move, route, now, position);
		}

		internal static bool StaffMove(MonsterAI ai, Vector3 target, ZDO data, float dt,
			Func<BaseAI, float, Vector3, float, bool, bool> move)
		{
			var settings = CompanionNetwork.Navigation & ~FollowNavigation.ClearSaplings;
			if ((settings & FollowNavigation.Detours) == 0 || !Pathfinding.instance
				|| !ai.TryGetComponent<Character>(out var creature) || creature.IsFlying() || ai.m_randomFly
				|| creature.IsSwimming() || creature.IsTeleporting() || GameAccess.Tame(ai)?.HaveRider() == true
				|| !staffRoutes.TryGetValue(ai, out var route)) return false;
			if (Character.InInterior(ai.transform.position))
				return DungeonStep(ai, creature, target) || FollowStackedFloor(ai, target, dt, move);
			return Navigate(ai, creature, null, target, data, dt, .6f, settings, move, route, Time.time, ai.transform.position);
		}

		// Ignore ordinary slopes and players jumping in place. Test the upper support
		// so a follower can approach from either side of a built platform.
		internal static bool SeparateLevels(Vector3 position, Vector3 target)
		{
			float delta = target.y - position.y;
			if (!FollowRecovery.WrongFloor(delta)) return false;
			var upper = delta > 0f ? target : position;
			bool floor = Physics.Raycast(upper + Vector3.up * .18f, Vector3.down, out var hit,
				.48f, solidMask, QueryTriggerInteraction.Ignore) && hit.normal.y > .95f
				&& hit.collider.GetComponentInParent<Piece>() && WalkSurface(hit);
			return FollowRecovery.SeparateLevels(delta, floor);
		}

		internal static bool BackOffLosesFloor(Vector3 position, Vector3 destination)
		{
			if (!Physics.Raycast(position + Vector3.up * .18f, Vector3.down, out var floor,
				.48f, solidMask, QueryTriggerInteraction.Ignore) || floor.normal.y < .95f
				|| !floor.collider.GetComponentInParent<Piece>() || !WalkSurface(floor)) return false;
			return !Physics.Raycast(destination + Vector3.up * .25f, Vector3.down, out var support,
				.65f, solidMask, QueryTriggerInteraction.Ignore) || support.normal.y < .7f
				|| FollowRecovery.WrongFloor(support.point.y - floor.point.y);
		}

		private static bool Navigate(BaseAI ai, Character creature, Player handler, Vector3 target, ZDO data, float dt,
			float desired, FollowNavigation settings, Func<BaseAI, float, Vector3, float, bool, bool> move,
			Route route, float now, Vector3 position)
		{
			float distance = Horizontal(target - position).magnitude;
			var spacing = Rules.FollowSpacing(distance, desired);
			bool sameHeight = handler ? !SeparateLevels(position,target) : !FollowRecovery.WrongFloor(target.y-position.y);
			if (!sameHeight)
			{
				// A cached clear sightline must not stop the path short of the next tread.
				route.Clear = false;
				desired = 0f;
				spacing = FollowMovement.Approach;
			}
			if (now >= route.NextSight)
			{
				bool clear = sameHeight && ClearLine(position, target, 0.65f);
				if (clear && !route.Clear && (route.Recovering || route.RetryAt > 0f)) route.EndRecovery(position, now);
				route.Clear = clear;
				if (handler) RememberTrail(route, handler, target);
				route.NextSight = now + 0.49f + (ai.GetInstanceID() & 7) * 0.025f;
			}
			if (handler && SteerGate(ai, creature, route, position, target, now, spacing == FollowMovement.Approach)) return true;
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
					if (route.Climbing && BeastUtilities.RouteClimbAngle(creature, data) > 0f)
						BeastUtilities.MoveTowards(ai, Horizontal(route.Waypoint - position).normalized, true);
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
			float limit = target.y > position.y + 0.7f && creature.IsOnGround() ? BeastUtilities.RouteClimbAngle(creature, data) : 0f;
			if (limit > 0f && TryClimbPoint(position, heading, radius, height, limit, out var climbPoint))
			{
				route.Waypoint = climbPoint;
				route.Climbing = route.HasWaypoint = true;
				route.LegUntil = now + 0.75f;
				route.StartLeg(position, now);
				BeastUtilities.MoveTowards(ai, heading, true);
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

		internal static bool ClearLine(Vector3 from, Vector3 to, float height)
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
	}
}
