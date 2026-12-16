using System;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class CompanionCare
	{
		private static readonly int Effect = "KratyrCompanions.ExceptionalV1".GetStableHashCode();
		private static readonly int Ready = "KratyrCompanions.ExceptionalReadyV1".GetStableHashCode();
		private static readonly int CareReady = "KratyrCompanions.CareReadyV1".GetStableHashCode();
		private sealed class Lease
		{
			internal Character Creature;
			internal long Handler;
			internal ushort Epoch;
		}
		private static ConditionalWeakTable<ZDO,Lease> leases = new();
		internal static void Invalidate() => leases = new ConditionalWeakTable<ZDO,Lease>();
		private static CarePolicy Policy => CompanionNetwork.LoyaltyRules?.Care ?? default;
		internal static bool Enabled => DynamicEpisodes.Enabled && CompanionNetwork.LoyaltyRules is { Enabled: true } rules && rules.Care.Enabled;

		internal static CareResponse Reassure(Character animal, ZDO data, long actor, bool pet, bool acceptedPet, out bool resolved)
		{
			resolved = false;
			var stage = DynamicEpisodes.Stage(data);
			bool episode = stage >= EpisodeStage.Developing && stage <= EpisodeStage.Extreme;
			if (!animal || data?.IsOwner() != true || actor == 0 || !episode && !acceptedPet || !Enabled) return CareResponse.None;
			var person = GameAccess.FindPlayer(actor);
			if (!person || person.IsDead() || person.IsTeleporting()) return CareResponse.None;
			long now = Loyalty.Now;
			if (now <= 0 || CompanionDeadlines.CooldownRemaining(data,CareReady,now,30) > 0) return CareResponse.None;
			var shadow = TamedProgression.Observe(animal,data);
			if (shadow == null || !shadow.Sample(out var e,out _,out _)) return CareResponse.None;
			data.Set(CareReady, now + (stage >= EpisodeStage.Severe && stage <= EpisodeStage.Extreme ? 30 : 10));
			var response = CareRules.Response(shadow.Personality,e,Loyalty.ProgressionValue(data),CompanionBond.Value(data,actor),
				person == Player.m_localPlayer ? Leadership.Level(person) : Leadership.Level(GameAccess.Data(person)),stage,UnityEngine.Random.value);
			shadow.Reassure(response);
			if (PerformanceTrace.Sampling) PerformanceTrace.CareResponses++;
			if (episode && response == CareResponse.Receptive)
			{
				bool countedSoothe = MoodRules.RecoveryChance(CompanionMood.Current(data),pet,Loyalty.ProgressionValue(data),50f) > 0f;
				resolved = DynamicEpisodes.Ease(data) && countedSoothe;
				if (resolved) CreatureTraining.Award(data,pet ? 6f : 3f,TrainingActivity.Discipline);
			}
			return response;
		}

		internal static CareResponse Console(Character animal,ZDO data,Player person,int rank)
		{
			if (!Enabled || !person || !animal || !data.IsOwner()) return CareResponse.None;
			var shadow=TamedProgression.Observe(animal,data);
			if(shadow==null || !shadow.TryCareAxes(out var emotions)) return CareResponse.None;
			var stage=DynamicEpisodes.Stage(data);
			long actor=person.GetPlayerID();
			var response=CareRules.Response(shadow.Personality,emotions,Loyalty.ProgressionValue(data),CompanionBond.Value(data,actor),
				Leadership.Level(GameAccess.Data(person)),stage,UnityEngine.Random.value);
			double strength=response==CareResponse.Receptive ? 1 : response==CareResponse.Partial ? .45 : 0;
			if(strength>0)
			{
				shadow.Console(strength*(.85+.003*(Loyalty.DisplayReliability(data) ?? 50))*(1+.03*(rank-1)));
				shadow.Flush(data, Time.timeAsDouble);
				data.Set(LeadershipAbilities.ReassuredUntil,Loyalty.Now+90+5*(rank-1));
				if(response==CareResponse.Receptive && stage>=EpisodeStage.Developing && stage<=EpisodeStage.Extreme) DynamicEpisodes.Ease(data,actor);
			}
			return response; // An attempted interaction consumes its cooldown even on resistance.
		}

		internal static string Reaction(CareResponse response) => response switch
		{
			CareResponse.Receptive => "responds to reassurance", CareResponse.Partial => "relaxes a little",
			CareResponse.Unresponsive => "needs more time", CareResponse.Resistant => "pulls away", _ => null
		};

		internal static void Cancel(ZDO data)
		{
			if (data?.IsOwner() != true || data.GetLong(Effect) == 0) return;
			data.Set(Effect,0L);
			leases.Remove(data);
		}

		private static bool Available(ZDO data) => GameAccess.Tamed(data) && !data.GetBool(ZDOVars.s_dead) && !Loyalty.BondBroken(data)
			&& data.GetLong(CompanionState.LostKey) == 0 && data.GetLong(CompanionState.AwaitingSlotKey) == 0
			&& data.GetLong(ZDOVars.s_user) == 0 && !CompanionFading.Blocking(data)
			&& LeadershipAbilities.EnrageRank(data) == 0 && DynamicEpisodes.Stage(data) == EpisodeStage.Normal;

		internal static long Published(ZDO data)
		{
			if (!Enabled || data == null) return 0;
			long packed = data.GetLong(Effect);
			if (packed == 0) return 0;
			if (Policy.Strength > 0 && CareRules.Active(packed,Loyalty.Now) != ExceptionalState.None && Available(data)
				&& (!data.IsOwner() || leases.TryGetValue(data,out var l) && l.Epoch == data.OwnerRevision
				&& l.Creature && !l.Creature.IsDead() && !l.Creature.IsTeleporting() && ReferenceEquals(GameAccess.Data(l.Creature),data)
				&& l.Handler == data.GetLong(CompanionState.ControllerKey))) return packed;
			return 0;
		}

		internal static void Maintain(ZDO data)
		{
			if (data.GetLong(Effect) != 0 && Published(data) == 0) Cancel(data);
		}

		internal static float Bonus(ZDO data, ExceptionalState state)
		{
			if (data?.IsOwner() != true) return 0;
			long packed = Published(data);
			return packed != 0 && (ExceptionalState)(packed & 15) == state ? CareRules.Bonus(state,Policy.Strength) : 0f;
		}

		internal static void Victory(ZDO data,long creditedHandler,bool boss)
		{
			if (!Enabled || creditedHandler == 0 || creditedHandler != data.GetLong(CompanionState.ControllerKey)) return;
			var obj = GameAccess.Instance(data.m_uid);
			if (!obj || !obj.TryGetComponent<Character>(out var creature) || !TamedProgression.ShadowSample(creature,data,out var axes,out _,out _)) return;
			var state = boss && BehaviorPatches.StaggerAvailable && CareRules.Eligible(axes,ExceptionalState.Determined) ? ExceptionalState.Determined :
				CreatureTraining.Settings.Levels && CareRules.Eligible(axes,ExceptionalState.Inspired) ? ExceptionalState.Inspired :
				BondSpeedPatches.AttackAvailable && CareRules.Eligible(axes,ExceptionalState.Focused) ? ExceptionalState.Focused :
				ProgressionPatches.LevelDamageActive ? ExceptionalState.Emboldened : ExceptionalState.None;
			Earn(creature,data,state,axes);
		}

		internal static void Rested(Character creature,ZDO data)
		{
			if (Enabled && SpecializationPatches.NativeRecoveryActive && (NeckRecovery.IsNeck(data) ? CompanionNetwork.NeckHealing.PassivePercentPerDay > 0 : creature.m_regenAllHPTime > 0 || CompanionNetwork.TameRecovery.Base > 0)
				&& !GameAccess.IsSummon(data) && TamedProgression.ShadowSample(creature,data,out var axes,out _,out _))
				Earn(creature,data,ExceptionalState.Restored,axes);
		}

		internal static void Earn(Character creature, ZDO data, ExceptionalState state, EmotionAxes axes)
		{
			if (!Enabled || !creature || creature.IsDead() || creature.IsTeleporting() || creature.GetHealth() < .35f * creature.GetMaxHealth() || data?.IsOwner() != true
				|| !Available(data) || !CareRules.Eligible(axes,state) || Published(data) != 0) return;
			long handler = data.GetLong(CompanionState.ControllerKey);
			if (handler == 0 || handler != CompanionNetwork.HandlingActor(data,false) || !Loyalty.NearbyPartner(handler,creature.transform.position)) return;
			long now = Loyalty.Now;
			long ready = CompanionDeadlines.CooldownRemaining(data,Ready,now,1380);
			if (ready != 0) return;
			bool earned = CareRules.TryEarn(state,axes,Policy,now,0,UnityEngine.Random.value,UnityEngine.Random.value,out long packed,out long next);
			if (next > now)
			{
				data.Set(Ready,next);
				if (PerformanceTrace.Sampling) PerformanceTrace.ExceptionalTrials++;
			}
			if (!earned) return;
			leases.Remove(data);
			leases.Add(data,new Lease { Creature=creature,Epoch=data.OwnerRevision,Handler=handler });
			data.Set(Effect,packed);
			Chronicle.WorkerActivity(handler,"care.good_company",1);
			if (PerformanceTrace.Sampling) PerformanceTrace.ExceptionalGrants++;
		}
	}
}
