using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class Beastmaster
	{
		internal const string Raiser = "KratyrCompanions.BeastRaiser";
		internal static readonly int CrippleReady = Key("CrippleReady"), ScentReady = Key("BloodScentReady"), ConditionReady = Key("ConditioningReady");
		private const string CrippleTarget = "KratyrCompanions.CrippleTarget", ScentTarget = "KratyrCompanions.BloodScentTarget";
		private static readonly int StrikeEnd = Key("CrippleStrikeEnd"), StrikePower = Key("CripplePower"),
			StrikeMovement = Key("CrippleStrikeMovement"), SlowMovement = Key("CrippleSlowMovement"),
			StrikeDuration = Key("CrippleDuration"), SlowEnd = Key("CrippleSlowEnd"), SlowPower = Key("CrippleSlowPower"),
			ScentEnd = Key("BloodScentEnd"), ScentBonus = Key("BloodScentDamage"), Pursuit = Key("BloodScentPursuit");
		internal static int Key(string name) => ("KratyrCompanions." + name).GetStableHashCode();
		internal static float Strength(long actor, Subclass choice) => actor == 0 ? 0f : SubclassProgress.Strength(Specializations.PlayerRecord(actor), choice);
		internal static bool Beast(ZDO data) => GameAccess.Tamed(data) && !GameAccess.IsPlayerSummon(data) && Specializations.Classify(data) == CompanionKind.Beast;
		internal static readonly int BreedingPausedKey = Key("BreedingPaused");
		internal static bool BreedingPaused(ZDO data) => data != null && data.GetBool(BreedingPausedKey) && GameAccess.Tamed(data);
		internal static bool Explorer(CompanionAbility ability) => ability is CompanionAbility.Trailblaze or CompanionAbility.IronClimb or CompanionAbility.TreasureHunter or CompanionAbility.Forage;
		internal static bool Hunting(CompanionAbility ability) => ability is CompanionAbility.Cripple or CompanionAbility.BloodScent or CompanionAbility.PackHunt;
		internal static float Benefits(ZDO data, Subclass choice)
		{
			if (!Beast(data)) return 0f;
			long actor = CompanionNetwork.HandlingActor(data, false);
			return Strength(actor != 0 ? actor : data.GetLong(CompanionState.OwnerKey), choice);
		}
		// Mounted perks belong to the rider regardless of species, owner, loan or companion class.
		internal static float Ranger(ZDO data, bool mountedOnly = false)
		{
			if (data == null || !Plugin.Active) return 0f;
			long user = data.GetLong(ZDOVars.s_user);
			if (user != 0L) return Strength(CompanionNetwork.SaddleActor(user), Subclass.Ranger);
			return mountedOnly ? 0f : Benefits(data, Subclass.Ranger);
		}
		internal static float HuntPower(long actor) => 1f + .1f * Strength(actor, Subclass.Huntmaster);
		internal static float ExplorePower(ZDO data) => 1f + .1f * Benefits(data, Subclass.Ranger);
		internal static float Raised(ZDO data)
		{
			if (data == null) return 0f;
			long actor = data.GetLong(CompanionState.OwnerKey);
			if (actor == 0) actor = data.GetLong(Raiser);
			return Strength(actor != 0 ? actor : TamingExperience.Feeder(data), Subclass.Trainer);
		}
		internal static float TrainerGain(ZDO data, long actor = 0) => 1f + .1f * (Beast(data) ? actor != 0 ? Strength(actor, Subclass.Trainer) : Raised(data) : 0f);

		internal static void Install(Harmony harmony)
		{
			HarmonyMethod Hook(string name) => new HarmonyMethod(typeof(Beastmaster), name);
			harmony.Patch(AccessTools.Method(typeof(Tameable), "DecreaseRemainingTime", new[] { typeof(float) }), prefix: Hook(nameof(Taming)));
			harmony.Patch(AccessTools.Method(typeof(Procreation), "IsDue"), prefix: Hook(nameof(Pregnancy)), finalizer: Hook(nameof(RestorePregnancy)));
			harmony.Patch(AccessTools.Method(typeof(Growup), "GrowUpdate"), prefix: Hook(nameof(Growth)), finalizer: Hook(nameof(RestoreGrowth)));
			harmony.Patch(AccessTools.Method(typeof(EggGrow), "GrowUpdate"), prefix: Hook(nameof(Egg)), finalizer: Hook(nameof(RestoreEgg)));
		}
		private static void Taming(Tameable __instance, ref float __0)
		{
			var data = GameAccess.Data(__instance);
			if (Plugin.Active && data != null && !GameAccess.Tamed(data)) __0 /= 1f - .25f * Strength(TamingExperience.Feeder(data), Subclass.Trainer);
		}
		private static void Pregnancy(Procreation __instance, ref float ___m_pregnancyDuration, out float? __state)
		{
			__state = null;
			float strength = Plugin.Active ? Raised(GameAccess.Data(__instance)) : 0f;
			if (strength > 0f) { __state = ___m_pregnancyDuration; ___m_pregnancyDuration /= 1f + .1f * strength; }
		}
		private static void RestorePregnancy(ref float ___m_pregnancyDuration, float? __state) { if (__state.HasValue) ___m_pregnancyDuration = __state.Value; }
		private static void Growth(Growup __instance, ref float ___m_growTime, out float? __state)
		{
			__state = null;
			float strength = Plugin.Active ? Raised(GameAccess.Data(__instance)) : 0f;
			if (strength > 0f) { __state = ___m_growTime; ___m_growTime /= 1f + .1f * strength; }
		}
		private static void Egg(EggGrow __instance, ref float ___m_growTime, out float? __state)
		{
			__state = null;
			float strength = Plugin.Active ? NaturalBreeding.TrainerEgg(__instance) : 0f;
			if (strength > 0f) { __state = ___m_growTime; ___m_growTime /= 1f + .1f * strength; }
		}
		private static void RestoreGrowth(ref float ___m_growTime, float? __state) { if (__state.HasValue) ___m_growTime = __state.Value; }
		private static void RestoreEgg(ref float ___m_growTime, float? __state) { if (__state.HasValue) ___m_growTime = __state.Value; }

		internal static void ArmCripple(ZDO source, ZDOID target, long actor, int rank)
		{
			source.Set(CrippleTarget, target);
			source.Set(StrikeEnd, Loyalty.Now + 20);
			float hunt = HuntPower(actor);
			source.Set(StrikePower, hunt);
			source.Set(StrikeMovement, AbilityProgression.CrippleMovementSlow(rank, hunt));
			source.Set(StrikeDuration, AbilityProgression.CrippleDuration(rank));
		}
		internal static void DisarmCripple(ZDO source) => source.Set(StrikeEnd,0L);
		internal static bool Armed(ZDO source, ZDO victim) => source != null && source.GetLong(StrikeEnd) > Loyalty.Now
			&& source.GetZDOID(CrippleTarget) == victim.m_uid;
		internal static void ApplyCripple(ZDO source, ZDO victim)
		{
			long cast = source.GetLong(StrikeEnd);
			int receipt = Key("CrippleHit." + source.m_uid);
			if (victim.GetLong(receipt) == cast) return;
			victim.Set(receipt, cast);
			victim.Set(SlowEnd, Loyalty.Now + source.GetLong(StrikeDuration));
			float hunt = source.GetFloat(StrikePower, 1f);
			victim.Set(SlowPower, hunt);
			victim.Set(SlowMovement, source.GetFloat(StrikeMovement, .5f * hunt));
		}
		private static float Slow(ZDO data) => data != null && data.GetLong(SlowEnd) > Loyalty.Now ? data.GetFloat(SlowPower) : 0f;
		internal static bool DirectedScent(ZDO data) => data != null && data.GetBool("KC.DirectedScent") && ScentUntil(data) > Loyalty.Now;
		internal static void StartScent(ZDO data, long actor, int rank, ZDOID target)
		{
			float power = HuntPower(actor);
			data.Set(ScentEnd, Loyalty.Now + AbilityProgression.BloodScentDuration(rank));
			data.Set(ScentBonus, AbilityProgression.BloodScentBonus(rank) * power);
			data.Set(Pursuit, .15f * power);
			data.Set(ScentTarget, target);
			data.Set("KC.DirectedScent", target != ZDOID.None);
			var ai = GameAccess.Instance(data.m_uid)?.GetComponent<MonsterAI>();
			if (ai) TrackScent(ai, data);
		}
		internal static void TrackScent(MonsterAI ai, ZDO data)
		{
			if (data.GetLong(ScentEnd) <= Loyalty.Now) return;
			var selected = data.GetZDOID(ScentTarget);
			if (selected != ZDOID.None)
			{
				var target = ZDOMan.instance.GetZDO(selected);
				if (target == null || GameAccess.IsCompanion(target) || GameAccess.Tamed(target) || target.GetBool(ZDOVars.s_dead) || target.GetFloat(ZDOVars.s_health, 1f) <= 0f)
					data.Set(ScentEnd, 0L);
				return;
			}
			var enemy = ai.GetTargetCreature();
			if (enemy && BehaviorPatches.IsWildCombatTarget(enemy, GameAccess.Data(enemy))) data.Set(ScentTarget, enemy.GetZDOID());
		}
		private static bool Tracking(ZDO source, ZDOID enemy) => source != null && enemy != ZDOID.None && source.GetLong(ScentEnd) > Loyalty.Now && source.GetZDOID(ScentTarget) == enemy;
		internal static Character ScentTargetFor(ZDO data)
		{
			if (ScentUntil(data) <= Loyalty.Now) return null;
			var id = data.GetZDOID(ScentTarget);
			return id == ZDOID.None ? null : GameAccess.Instance(id)?.GetComponent<Character>();
		}
		internal static long ScentUntil(ZDO data) => data?.GetLong(ScentEnd) ?? 0L;
		internal static float DamageFactor(ZDO source, ZDO victim) => (1f + .05f * Benefits(source, Subclass.Huntmaster))
			* (Tracking(source, victim.m_uid) ? 1f + source.GetFloat(ScentBonus) : 1f);
		internal static float MoveFactor(Character creature)
		{
			var data = GameAccess.Data(creature);
			float hunt = Slow(data);
			float slow = hunt > 0f ? data.GetFloat(SlowMovement, .5f * hunt) : 0f;
			float factor = (1f - slow) * (1f + .05f * Ranger(data))
				* (1f + TargetPursuit.Speed(LeadershipAbilities.FocusRank(data)));
			if (data == null || data.GetLong(ScentEnd) <= Loyalty.Now || creature.InAttack()) return factor;
			var enemy = creature.GetComponent<MonsterAI>()?.GetTargetCreature();
			return enemy && Tracking(data, enemy.GetZDOID()) ? factor * (1f + data.GetFloat(Pursuit)) : factor;
		}
		internal static float AttackFactor(Character creature)
		{
			var data = GameAccess.Data(creature);
			return (1f - .20f * Slow(data)) * (1f + .05f * Benefits(data, Subclass.Huntmaster));
		}
	}
}
