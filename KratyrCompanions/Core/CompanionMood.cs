using System;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class CompanionMood
	{
		private static readonly int MoodKey = "KratyrCompanions.Mood".GetStableHashCode();
		private static readonly int UntilKey = "KratyrCompanions.MoodUntil".GetStableHashCode();
		private static readonly int StartedKey = "KratyrCompanions.MoodStarted".GetStableHashCode();
		private static readonly int LimitKey = "KratyrCompanions.MoodDurationLimit".GetStableHashCode();
		private static readonly int FormerFollowerKey = "KratyrCompanions.MoodFormerHandler".GetStableHashCode();
		private const string TargetKey = "KratyrCompanions.MoodTarget";
		private static readonly int DestinationKey = "KratyrCompanions.MoodDestination".GetStableHashCode();
		private static readonly int RecoveryKey = "KratyrCompanions.NextSoothe".GetStableHashCode();
		private static readonly int ContentKey = "KratyrCompanions.ContentUntil".GetStableHashCode();
		private static readonly int ContentCooldownKey = "KratyrCompanions.NextContent".GetStableHashCode();
		private static readonly int SwingKey = "KratyrCompanions.MoodSwing".GetStableHashCode();
		private static readonly int StaggerKey = "KratyrCompanions.MoodStaggerTried".GetStableHashCode();
		private const float VictimRange = 16f;
		private sealed class Search { internal float Next; }
		private static readonly ConditionalWeakTable<Character, Search> searches = new ConditionalWeakTable<Character, Search>();

		internal static CreatureMood Current(ZDO data)
		{
			if (data == null) return CreatureMood.Normal;
			if (CompanionNetwork.LoyaltyRules?.DynamicSelected == true) return DynamicEpisodes.Enabled ? DynamicEpisodes.Current(data) : CreatureMood.Normal;
			var mood = (CreatureMood)data.GetInt(MoodKey, 0);
			return mood != CreatureMood.Normal && CompanionNetwork.LoyaltyRules?.Enabled == true
				&& Validate(data, mood, Loyalty.Now) == MoodExpiry.Active ? mood : CreatureMood.Normal;
		}
		private static MoodExpiry Validate(ZDO data, CreatureMood mood, long now) => MoodRules.Expiration(mood, data.GetLong(UntilKey, 0L), now,
			data.GetLong(StartedKey, 0L), Loyalty.LastUpdate(data), data.GetInt(LimitKey, 0));
		internal static long Remaining(ZDO data, long now) => Current(data) == CreatureMood.Normal ? 0L : DynamicEpisodes.Enabled ? DynamicEpisodes.Remaining(data,now) : Math.Max(0L, data.GetLong(UntilKey, 0L) - now);
		internal static bool ReportsIndependent(ZDO data, long handler)
			=> handler != 0L && data.GetLong(CompanionState.ControllerKey, 0L) == 0L
				&& data.GetLong(FormerFollowerKey, data.GetLong(CompanionState.OwnerKey, 0L)) == handler
				&& Current(data) == CreatureMood.Independent;
		internal static bool Content(ZDO data, long now) => Loyalty.LastUpdate(data) <= now && CompanionNetwork.LoyaltyRules is { } rules
			&& data.GetLong(ContentKey, 0L) is long until && until > now && until - now <= rules.Moods.ContentMax;

		private static void ApplyRallyCredit(ZDO data, long now, long observed)
		{
			long through = Math.Min(now, Warden.RallyEnd(data));
			long from = Math.Max(Math.Max(observed, data.GetLong(StartedKey)), Math.Max(data.GetLong(Warden.RallyStart), data.GetLong(Warden.MoodSample)));
			if (from > 0 && through > from && data.GetLong(UntilKey) > from)
			{
				float credit = data.GetFloat(Warden.MoodCredit) + (through - from) * data.GetVec3(Warden.RallyPower, Vector3.zero).y;
				long seconds = (long)credit;
				if (seconds > 0) data.Set(UntilKey, Math.Max(from, data.GetLong(UntilKey) - seconds));
				data.Set(Warden.MoodCredit, credit - seconds);
				data.Set(Warden.MoodSample, through);
			}
		}

		internal static void Repair(Character creature, ZDO data, long now, MoodOptions? options)
		{
			if (!data.IsOwner() || now <= 0L) return;
			long observed = Loyalty.LastUpdate(data);
			var mood = (CreatureMood)data.GetInt(MoodKey, 0);
			if (mood != CreatureMood.Normal)
			{
				bool migrating = CompanionNetwork.LoyaltyRules?.DynamicSelected == true;
				if (!migrating) ApplyRallyCredit(data,now,observed);
				var result = migrating ? MoodExpiry.Expired : Validate(data, mood, now);
				if (result != MoodExpiry.Active)
				{
					long until = data.GetLong(UntilKey, 0L);
					var target = MoodRules.IsHostile(mood) ? Target(data) : null;
					if (creature.GetBaseAI() is MonsterAI ai)
					{
						if (target && ai.GetTargetCreature() == target) BehaviorPatches.ClearTargets(ai);
						if (mood == CreatureMood.Destructive) DestructiveMood.Reset(ai);
					}
					Clear(data);
					searches.Remove(creature);
					if (result != MoodExpiry.Expired)
						Plugin.Log.LogInfo($"Repaired mood on {TamedProgression.PrefabName(creature.gameObject)} ({data.m_uid}): {mood}, saved expiration {until}, current time {now}, reason {result}.");
				}
			}
			if (options is not MoodOptions rule) return;
			long content = data.GetLong(ContentKey, 0L);
			if (content != 0L && (content <= now || observed > now || content - now > rule.ContentMax)) data.Set(ContentKey, 0L);
			long cooldown = data.GetLong(ContentCooldownKey, 0L);
			long cap = Math.Max(rule.ContentMax, rule.ContentCooldown);
			if (observed > now && cooldown > now && cooldown <= observed) data.Set(ContentCooldownKey, 0L);
			else if (cooldown > now && cooldown - now > cap) data.Set(ContentCooldownKey, now + cap);
			long soothe = data.GetLong(RecoveryKey, 0L);
			if (soothe > now && soothe - now > MoodRules.RecoveryCooldown(mood)) data.Set(RecoveryKey, now + MoodRules.RecoveryCooldown(mood));
		}
		internal static Vector3 Destination(ZDO data, Vector3 fallback) => DynamicEpisodes.Enabled ? DynamicEpisodes.Destination(data,fallback) : data.GetVec3(DestinationKey, fallback);
		internal static bool HasSwung(ZDO data) => data.GetLong(SwingKey, 0L) != 0L;
		internal static void MarkSwing(ZDO data)
		{
			long now = Loyalty.Now;
			data.Set(SwingKey, now + 1L);
			data.Set(UntilKey, Math.Max(data.GetLong(UntilKey, 0L), now + 8L));
		}
		internal static void FinishSingleSwing(ZDO data, Character creature)
		{
			long swing = data.GetLong(SwingKey, 0L);
			if (swing != 0L && Loyalty.Now >= swing && !creature.InAttack()) Clear(data);
		}
		internal static void Clear(ZDO data)
		{
			data.Set(MoodKey, 0);
			LeadershipAbilities.ResetMoodHoldCheck(data);
			if (data.GetFloat(Warden.MoodCredit) != 0f) data.Set(Warden.MoodCredit, 0f);
			data.Set(UntilKey, 0L);
			data.Set(StartedKey, 0L);
			data.Set(LimitKey, 0);
			if (data.GetLong(FormerFollowerKey, 0L) != 0L) data.Set(FormerFollowerKey, 0L);
			data.Set(TargetKey, ZDOID.None);
			data.Set(DestinationKey, Vector3.zero);
			data.Set(RecoveryKey, 0L);
			data.Set(SwingKey, 0L);
			data.Set(StaggerKey, false);
		}
		internal static void ResetBond(ZDO data)
		{
			DynamicEpisodes.Reset(data);
			Clear(data);
			data.Set(ContentKey, 0L);
			data.Set(ContentCooldownKey, 0L);
		}
		internal static string Text(Character creature, ZDO data) =>
			MoodRules.Description(Current(data), Loyalty.Display(creature, data) ?? 0, Content(data, Loyalty.Now));

		internal static void Start(ZDO data, Character creature, CreatureMood mood, Character threat, Specializations.Handling handling, long handler)
		{
			Clear(data);
			var duration = MoodRules.Duration(mood);
			int seconds = UnityEngine.Random.Range(duration.Min, duration.Max + 1);
			float recovery = mood == CreatureMood.Scared || mood == CreatureMood.Angry
				? handling[HandlingEffect.PanicRecovery] : handling[HandlingEffect.MoodRecovery];
			long now = Loyalty.Now;
			data.Set(StartedKey, now);
			data.Set(LimitKey, SpecializationRules.ScaledDuration(duration.Max, recovery));
			data.Set(UntilKey, now + SpecializationRules.ScaledDuration(seconds, recovery));
			if (mood == CreatureMood.Independent) data.Set(FormerFollowerKey, handler);
			if (mood == CreatureMood.Distracted)
			{
				var offset = UnityEngine.Random.insideUnitCircle * 5f;
				data.Set(DestinationKey, creature.transform.position + new Vector3(offset.x, 0f, offset.y));
			}
			var target = mood == CreatureMood.Scared ? threat : MoodRules.IsHostile(mood) ? ChooseVictim(creature, mood) : null;
			if (target) data.Set(TargetKey, target.GetZDOID());
			data.Set(MoodKey, (int)mood);
		}

		internal static void OfferedMeal(ZDO data, float effectiveness, MoodOptions options)
		{
			long now = Loyalty.Now;
			if (!MoodRules.CanStartContent(Current(data), data.GetLong(ContentKey, 0L), data.GetLong(ContentCooldownKey, 0L), now)) return;
			int seconds = MoodRules.ContentSeconds(options, effectiveness);
			if (seconds <= 0) return;
			data.Set(ContentKey, now + seconds);
			data.Set(ContentCooldownKey, now + Math.Max(seconds, options.ContentCooldown));
		}

		internal static bool Soothe(ZDO data, bool pet, float loyalty, float effectiveness, out bool attempted, long actor = 0L)
		{
			attempted = false;
			var mood = Current(data);
			float chance = MoodRules.RecoveryChance(mood, pet, loyalty, effectiveness);
			var handling = Specializations.BenefitsFor(data, actor);
			float bonus = handling[HandlingEffect.Reassurance];
			if (bonus > 0f) chance = Mathf.Min(0.95f, chance * (1f + bonus));
			long now = Loyalty.Now;
			if (chance <= 0 || now < data.GetLong(RecoveryKey, 0L)) return false;
			data.Set(RecoveryKey, now + SpecializationRules.ScaledDuration(MoodRules.RecoveryCooldown(mood), handling[HandlingEffect.MoodRecovery]));
			attempted = true;
			if (UnityEngine.Random.value >= chance) return false;
			if (DynamicEpisodes.Enabled)
			{
				if (!DynamicEpisodes.Recover(data)) return false;
			}
			else Clear(data);
			CreatureTraining.Award(data, pet ? 6f : 3f, TrainingActivity.Discipline);
			return true;
		}

		internal static bool ReactToHandlerHit(ZDO data, float loyalty, bool staggered)
		{
			if (Current(data) != CreatureMood.Angry) return false;
			if (loyalty <= 10f && UnityEngine.Random.value < 0.08f) return true;
			if (staggered && !data.GetBool(StaggerKey, false))
			{
				data.Set(StaggerKey, true);
				if (UnityEngine.Random.value < 0.25f) Clear(data);
			}
			return false;
		}

		internal static Character Target(ZDO data)
		{
			ZDOID id = data.GetZDOID(TargetKey);
			if (id == ZDOID.None) return null;
			var target = GameAccess.Instance(id);
			return target ? target.GetComponent<Character>() : null;
		}
		internal static bool IsVictim(ZDO data, Character victim) =>
			victim && data.GetZDOID(TargetKey) == victim.GetZDOID();

		internal static Character HostileTarget(ZDO data, Character creature, CreatureMood mood)
		{
			var target = Target(data);
			if (CanAttack(creature, target, mood)) return target;
			if (mood == CreatureMood.Vicious && HasSwung(data)) return null;
			var search = searches.GetValue(creature, _ => new Search());
			if (Time.time < search.Next) return null;
			search.Next = Time.time + 0.75f;
			target = ChooseVictim(creature, mood);
			data.Set(TargetKey, target ? target.GetZDOID() : ZDOID.None);
			return target;
		}
		private static Character ChooseVictim(Character creature, CreatureMood mood)
		{
			Character chosen = null;
			int count = 0;
			foreach (var candidate in Character.GetAllCharacters())
				if (CanAttack(creature, candidate, mood) && UnityEngine.Random.Range(0, ++count) == 0) chosen = candidate;
			return chosen;
		}
		private static bool CanAttack(Character creature, Character target, CreatureMood mood)
		{
			if (!target || target == creature || target.IsDead() || target.GetZDOID() == ZDOID.None
				|| (target.transform.position - creature.transform.position).sqrMagnitude > VictimRange * VictimRange) return false;
			if (target.IsPlayer()) return true;
			var data = GameAccess.Data(target);
			if (GameAccess.Tamed(data))
				return data.GetLong(CompanionState.ControllerKey, 0L) != 0 ||
					data.GetLong(CompanionState.RevisionKey, 0L) == 0 && GameAccess.SavedFollow(data).Length > 0;
			return mood == CreatureMood.Angry && BehaviorPatches.IsWildCombatTarget(target, data);
		}

		internal static Character ScaryEnemy(Character creature)
		{
			Character closest = null;
			float best = 14f * 14f;
			foreach (var target in Character.GetAllCharacters())
			{
				if (!target || target == creature || target.IsDead() || target.IsPlayer() || GameAccess.Tamed(GameAccess.Data(target))) continue;
				float distance = (target.transform.position - creature.transform.position).sqrMagnitude;
				if (distance >= best || !BaseAI.IsEnemy(creature, target)) continue;
				closest = target;
				best = distance;
			}
			return closest;
		}
	}
}
