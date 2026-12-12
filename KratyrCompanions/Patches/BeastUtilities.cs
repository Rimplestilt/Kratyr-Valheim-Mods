using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class BeastUtilities
	{
		internal static readonly int TreasureReady = "KratyrCompanions.TreasureReady".GetStableHashCode(),
			ClimbReady = "KratyrCompanions.IronClimbReady".GetStableHashCode();
		private static readonly int ClimbUntil = "KratyrCompanions.IronClimbUntil".GetStableHashCode(),
			ClimbRank = "KratyrCompanions.IronClimbRank".GetStableHashCode();
		private sealed class Hunt { internal float Scan, Ping; internal Beacon Target; }
		private static readonly ConditionalWeakTable<MonsterAI, Hunt> hunts = new ConditionalWeakTable<MonsterAI, Hunt>();
		private static readonly AccessTools.FieldRef<List<Beacon>> beacons =
			AccessTools.StaticFieldRefAccess<List<Beacon>>(AccessTools.DeclaredField(typeof(Beacon), "m_instances"));
		private static readonly Action<BaseAI, float, Vector3, float, bool> Wander =
			AccessTools.MethodDelegate<Action<BaseAI, float, Vector3, float, bool>>(AccessTools.DeclaredMethod(typeof(BaseAI), "RandomMovementArroundPoint"));
		internal static readonly Action<BaseAI, Vector3, bool> MoveTowards =
			AccessTools.MethodDelegate<Action<BaseAI, Vector3, bool>>(AccessTools.DeclaredMethod(typeof(BaseAI), "MoveTowards", new[] { typeof(Vector3), typeof(bool) }));
		private static SE_Finder finder;

		internal static void Install(Harmony harmony)
		{
			harmony.Patch(AccessTools.DeclaredMethod(typeof(Character), "GetSlideAngle"),
				postfix: new HarmonyMethod(typeof(BeastUtilities), nameof(SlideAngle)));
			harmony.Patch(AccessTools.DeclaredMethod(typeof(Character), "ApplyGroundForce"),
				prefix: new HarmonyMethod(typeof(BeastUtilities), nameof(GroundForce)));
		}

		internal static bool CanClimb(ZDO data, CompanionState state, long actor) => actor != 0L
			&& (state.Owner == actor || state.Borrower == actor) && state.CanControl(actor)
			&& !state.Lost && !state.AwaitingSlot && !CompanionFading.Blocking(data) && !Loyalty.BondBroken(data);

		internal static void StartClimb(ZDO data, int rank, long now)
		{
			data.Set(ClimbRank, rank);
			data.Set(ClimbUntil, now + AbilityProgression.BeastUtilityDuration(rank));
		}

		internal static long ClimbEnd(ZDO data) => data == null || data.GetLong(ClimbUntil, 0L) == 0L ? 0L
			: CompanionDeadlines.ActiveEnd(data, ClimbUntil, Loyalty.Now,
				AbilityProgression.BeastUtilityDuration(data.GetInt(ClimbRank, 1)), Loyalty.LastUpdate(data));

		internal static float Climbing(ZDO data)
		{
			if (!GameAccess.Tamed(data)) return 0f;
			return (ClimbEnd(data) > Loyalty.Now ? 0.30f * Beastmaster.ExplorePower(data) : 0f) + CreatureTraining.TraitBonus(data, TraitEffect.Climbing);
		}

		internal static float ClimbLimit(float bonus) => Mathf.Min(70f, 45f * (1f + bonus));

		internal static float RouteClimbAngle(Character creature, ZDO data)
		{
			if (Construct.IsPrefab(data) && creature.TryGetComponent<Construct>(out var golem))
			{
				float strength = golem.Bonus("surefooted");
				return strength > 0f ? ConstructConditionRules.ClimbAngle(strength) : 0f;
			}
			float bonus = Climbing(data);
			return bonus > 0f ? ClimbLimit(bonus) : 0f;
		}

		private static void SlideAngle(Character __instance, ref float __result)
		{
			if (!Plugin.Active || !__instance.HaveRider()) return;
			__result = Mathf.Max(__result, RouteClimbAngle(__instance, GameAccess.Data(__instance)));
		}

		private static void GroundForce(Character __instance, ref Vector3 __0, Vector3 __1)
		{
			if (!Plugin.Active || !__instance.IsOnGround()) return;
			if (Construct.Loaded > 0 && __1.y > 0f && __instance.TryGetComponent<Construct>(out var golem))
			{
				float strength = golem.Bonus("surefooted");
				if (strength <= 0f || Vector3.Angle(Vector3.up, __instance.GetLastGroundNormal()) > ConstructConditionRules.ClimbAngle(strength)) return;
				var heading = new Vector3(__1.x, 0f, __1.z);
				float horizontalSpeed = heading.magnitude;
				if (horizontalSpeed <= .001f || Vector3.Dot(heading, __instance.GetMoveDir()) <= 0f) return;
				heading /= horizontalSpeed;
				float extra = ConstructConditionRules.UphillRecovery(__1.magnitude, horizontalSpeed, Vector3.Dot(__0, heading), strength);
				__0 += heading * extra;
				return;
			}
			if (!__instance.IsTamed()) return;
			var normal = __instance.GetLastGroundNormal();
			var direction = __instance.GetMoveDir();
			direction.y = 0f;
			float uphill = Vector3.ProjectOnPlane(direction.normalized, normal).y;
			if (uphill < 0.15f || Vector3.Angle(Vector3.up, normal) > 70f) return;
			float bonus = Climbing(GameAccess.Data(__instance));
			if (bonus <= 0f || Vector3.Angle(Vector3.up, normal) > ClimbLimit(bonus)) return;
			var horizontal = new Vector3(__0.x, 0f, __0.z);
			__0 += direction.normalized * Mathf.Max(0f, Vector3.Dot(horizontal, direction.normalized)) * (bonus * uphill);
		}

		internal static void Search(MonsterAI ai, Character creature, Player player, int rank, float dt)
		{
			if ((creature.transform.position - player.transform.position).sqrMagnitude > 121f)
				BehaviorPatches.MoveForMood(ai, dt, player.transform.position, 6f);
			else Wander(ai, dt, player.transform.position, 7f, false);

			var hunt = hunts.GetOrCreateValue(ai);
			float now = Time.time;
			float power = Beastmaster.ExplorePower(GameAccess.Data(creature));
			float scale = AbilityProgression.TreasureRange(rank) * power;
			var position = creature.transform.position;
			if (now >= hunt.Scan)
			{
				hunt.Scan = now + 1f / power;
				Beacon target = null;
				float nearest = float.PositiveInfinity;
				foreach (var beacon in beacons())
				{
					if (!beacon) continue;
					float distance = (beacon.transform.position - position).sqrMagnitude;
					float range = beacon.m_range * scale;
					if (distance >= nearest || distance >= range * range) continue;
					target = beacon;
					nearest = distance;
				}
				if (target != hunt.Target) hunt.Ping = now;
				hunt.Target = target;
			}
			if (!hunt.Target || now < hunt.Ping) return;
			if (!finder && ObjectDB.instance)
			{
				var item = ObjectDB.instance.GetItemPrefab("Wishbone");
				if (item) finder = item.GetComponent<ItemDrop>()?.m_itemData.m_shared.m_equipStatusEffect as SE_Finder;
				if (!finder) finder = ObjectDB.instance.GetStatusEffect("Wishbone".GetStableHashCode()) as SE_Finder;
			}
			if (!finder) return;
			float fraction = Mathf.Clamp01(Utils.DistanceXZ(position, hunt.Target.transform.position) / (hunt.Target.m_range * scale));
			hunt.Ping = now + Mathf.Max(0.1f, Mathf.Lerp(finder.m_closeFrequency, finder.m_distantFrequency, fraction)) / power;
			var effect = fraction < 0.2f ? finder.m_pingEffectNear : fraction < 0.6f ? finder.m_pingEffectMed : finder.m_pingEffectFar;
			effect.Create(position, creature.transform.rotation, creature.transform, 1f, -1, creature.GetZDOID());
		}
	}
}
