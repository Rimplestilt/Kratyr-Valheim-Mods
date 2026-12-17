using System;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class DynamicEpisodes
	{
		internal static bool Enabled => TamedProgression.Foundation?.Episodes == true;
		private static readonly int StateKey = "KratyrCompanions.EpisodeStateV1".GetStableHashCode();
		private static readonly int UntilKey = "KratyrCompanions.EpisodeUntilV1".GetStableHashCode();
		private static readonly int EmergencyKey = "KratyrCompanions.EpisodeEmergencyReady".GetStableHashCode();
		private static ConditionalWeakTable<ZDO, Live> owners = new();
		private static bool riskOpen, careOpen;
		private static int expandedMask, expandedEpoch;
		internal static void SyncRisk(LoyaltyRules rules)
		{
			if(rules is not { Enabled:true, OriginProfiles:true, DriveFaults:true }) DriveHesitation.Reset();
			int mask=rules?.Enabled==true && rules.Immersion.Enabled ? rules.Immersion.FamilyMask : 0;
			if((expandedMask & ~mask)!=0) expandedEpoch++;
			expandedMask=mask;
			bool care = rules?.Enabled == true && rules.DynamicSelected && rules.Care.Enabled && rules.Care.Strength > 0;
			if (careOpen && !care) CompanionCare.Invalidate();
			careOpen = care;
			bool open = rules?.DynamicSelected == true && rules.Enabled && rules.RiskPercent > 0;
			if (riskOpen && !open) InvalidateOwners();
			riskOpen = open;
		}
		internal static void InvalidateOwners() => owners = new ConditionalWeakTable<ZDO, Live>();

		private sealed class Live
		{
			internal bool ConsoleEligible;
			internal Character Creature, Threat;
			internal Player Handler;
			internal Tameable Tame;
			internal ushort Epoch;
			internal int ExpandedEpoch;
			internal long Revision, Last, HitAt, RolledAt;
			internal TemperamentRelationship Inputs;
			internal double MoodFactor, Chance, RallyCredit;
			internal bool Emergency;
			internal bool WasEligible, FrightRecorded;
			internal CreatureMood Family;
			internal Vector3 Destination, Origin;
			internal ItemDrop Food;
			internal EpisodeClock Clock;
		}

		private static bool HasLease(ZDO data, Live live) => live.Creature && live.Epoch == data.OwnerRevision
			&& ReferenceEquals(GameAccess.Data(live.Creature), data);

		private static bool Available(ZDO data, Character creature, Player handler, Tameable tame, bool mountedRoll=false) =>
			handler && !handler.IsDead() && !handler.IsTeleporting() && !creature.IsDead() && !creature.IsTeleporting()
			&& (mountedRoll || !tame.HaveRider()) && GameAccess.Tamed(data) && !Loyalty.BondBroken(data) && !CompanionFading.Blocking(data)
			&& data.GetLong(CompanionState.LostKey) == 0 && data.GetLong(CompanionState.AwaitingSlotKey) == 0
			&& !LeadershipAbilities.Holding(data) && LeadershipAbilities.FocusRank(data)==0 && LeadershipAbilities.EnrageRank(data) == 0 && LeadershipAbilities.GuardianRank(data) == 0
			&& !AbilityEffects.FearActive(data) && !CompanionNetwork.TravelingToMark(data)
			&& !CompanionNetwork.IsStationed(data,handler.GetPlayerID()) && CompanionNetwork.TacticEnd(data) == 0;

		private static bool Expanded(CreatureMood family) => family is CreatureMood.Restlessness or CreatureMood.FoodSeeking or CreatureMood.SocialDistress;
		private static bool AllowExpanded => ExperienceArchive.Enabled && ExperienceArchive.Policy.Families;
		private static class FoodTarget { internal static readonly System.Reflection.FieldInfo Field=typeof(MonsterAI).GetField("m_consumeTarget",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic); }
		internal static ItemDrop CurrentFood(MonsterAI ai) => ai && FoodTarget.Field?.FieldType==typeof(ItemDrop) ? FoodTarget.Field.GetValue(ai) as ItemDrop : null;
		private static bool FitsOrigin(Vector3 origin,Vector3 goal) => (origin-goal).sqrMagnitude<=9 && Math.Abs(origin.y-goal.y)<1.5f && Character.InInterior(goal)==Character.InInterior(origin);
		internal static bool TryImmersionMove(MonsterAI ai,ZDO data,CreatureMood family,float dt)
		{
			if(!Expanded(family)) return false;
			if(!AllowExpanded || !owners.TryGetValue(data,out var live) || !HasLease(data,live) || !Available(data,live.Creature,live.Handler,live.Tame)
				|| ai.GetFollowTarget()!=live.Handler.gameObject || ai.IsAlerted() || BehaviorPatches.HasCombatTarget(ai) || !FitsOrigin(live.Origin,ai.transform.position))
				{ Recover(data); return true; }
			var goal=live.Destination;
			if(family==CreatureMood.FoodSeeking)
			{
				if(!live.Food || !live.Tame.IsHungry() || CurrentFood(ai)!=live.Food) { Recover(data); return true; }
				goal=live.Food.transform.position;
			}
			else if(family==CreatureMood.SocialDistress)
			{
				if(ai.GetFollowTarget()!=live.Handler.gameObject || (live.Handler.transform.position-ai.transform.position).sqrMagnitude<=4)
					{ Recover(data); return true; }
				goal=Vector3.MoveTowards(live.Origin,live.Handler.transform.position,2f);
			}
			if(!FitsOrigin(live.Origin,goal)) { Recover(data); return true; }
			BehaviorPatches.MoveForMood(ai,dt,goal,1f);
			return true;
		}
		private static EpisodeStage Limit(TemperamentRelationship r,CreatureMood family)
		{
			var cap=EpisodeRules.Cap(r);
			if(ExperienceArchive.Enabled) cap=(EpisodeStage)Math.Min((int)cap,(int)EpisodeStage.Minor+ExperienceArchive.Policy.Severity-1);
			return Expanded(family) ? (EpisodeStage)Math.Min((int)cap,(int)(family==CreatureMood.Restlessness ? EpisodeStage.Moderate : EpisodeStage.Minor)) : cap;
		}
		private static bool SafeFamily(CreatureMood family) => Expanded(family) ? AllowExpanded : MoodRules.IsMild(family) || family == CreatureMood.Independent;
		private static int Published(ZDO data, long now)
		{
			int packed = data?.GetInt(StateKey) ?? 0;
			if (packed == 0 || CompanionNetwork.LoyaltyRules?.Enabled != true || CompanionNetwork.LoyaltyRules.RiskPercent <= 0) return 0;
			long remaining = data.GetLong(UntilKey) - now;
			var phase = (EpisodeStage)(packed & 15);
			var family = (CreatureMood)(packed >> 4);
			if (data.GetBool(ZDOVars.s_dead) || data.GetLong(CompanionState.LostKey) != 0 || data.GetLong(CompanionState.AwaitingSlotKey) != 0
				|| data.GetLong(ZDOVars.s_user) != 0 || !GameAccess.Tamed(data) || Loyalty.BondBroken(data)) return 0;
			if (remaining <= 0 || remaining > 300 || phase < EpisodeStage.Developing || phase > EpisodeStage.Recovery
				|| (phase != EpisodeStage.Recovery && !SafeFamily(family))) return 0;
			if (data.IsOwner() && phase != EpisodeStage.Recovery &&
				(!owners.TryGetValue(data,out var live) || !HasLease(data,live) || live.Revision != data.GetLong(CompanionState.RevisionKey)
				|| Expanded(family) && live.ExpandedEpoch!=expandedEpoch || !Available(data,live.Creature,live.Handler,live.Tame))) return 0;
			return packed;
		}

		internal static EpisodeStage Stage(ZDO data) => Enabled ? (EpisodeStage)(Published(data,Loyalty.Now) & 15) : EpisodeStage.Normal;
		internal static CreatureMood Current(ZDO data)
		{
			int packed = Published(data,Loyalty.Now);
			var phase = (EpisodeStage)(packed & 15);
			return phase >= EpisodeStage.Minor && phase <= EpisodeStage.Extreme ? (CreatureMood)(packed >> 4) : CreatureMood.Normal;
		}
		internal static long Remaining(ZDO data, long now) => Math.Max(0, data.GetLong(UntilKey) - now);
		internal static Character Threat(ZDO data) => owners.TryGetValue(data,out var live) ? live.Threat : null;
		internal static Vector3 Destination(ZDO data, Vector3 fallback) => owners.TryGetValue(data,out var live) ? live.Destination : fallback;

		private static void Publish(ZDO data, Live live)
		{
			var stage = live.Clock.Stage;
			if (stage == EpisodeStage.Developing) CompanionCare.Cancel(data);
			int packed = stage == EpisodeStage.Normal ? 0 : (int)stage | (stage == EpisodeStage.Recovery ? 0 : (int)live.Family << 4);
			data.Set(UntilKey, stage == EpisodeStage.Normal ? 0L : live.Clock.Until);
			data.Set(StateKey, packed);
			if (PerformanceTrace.Sampling) PerformanceTrace.EpisodeTransitions++;
		}

		internal static void Reset(ZDO data)
		{
			owners.Remove(data);
			if (data.GetInt(StateKey) != 0) { data.Set(StateKey,0); data.Set(UntilKey,0L); }
		}

		internal static string LastRoll(ZDO data)
		{
			if (!owners.TryGetValue(data,out var live) || !HasLease(data,live) || live.RolledAt == 0) return "";
			var r = live.Inputs;
			return $" Last {(live.Emergency ? "emergency" : "scheduled")} check at {live.RolledAt}: {live.Chance:P4}, handler {r.Handler}, T {r.Trust:F1}, R {r.Reliability:F1}, B {r.Bond:F1}, L {r.Leadership}, S {r.Stars}, M {live.MoodFactor:F2}, D {r.Difficulty:F2}, C {r.Chance:F1}, G {r.Reductions:F3}.";
		}

		internal static bool Ease(ZDO data,long consoleActor=0)
		{
			if (!owners.TryGetValue(data,out var live) || !HasLease(data,live) || !data.IsOwner()) return false;
			if (live.Clock.Stage is EpisodeStage.Normal or EpisodeStage.Recovery) return false;
			bool ended = live.Clock.Ease(Loyalty.Now);
			if (ended) live.Threat=null;
			if (live.Family == CreatureMood.Independent && live.Clock.Stage == EpisodeStage.Minor) live.Family = CreatureMood.Lazy;
			Publish(data,live);
			if(consoleActor!=0 && live.ConsoleEligible && live.Handler && live.Handler.GetPlayerID()==consoleActor)
			{
				live.ConsoleEligible=false;
				Chronicle.WorkerActivity(consoleActor,"care.console_effect",1);
			}
			return ended;
		}

		internal static void KeepReassuredOrder(ZDO data,long previous,long next)
		{
			if (owners.TryGetValue(data,out var live) && HasLease(data,live) && live.Revision == previous) live.Revision = next;
		}

		internal static bool Recover(ZDO data)
		{
			if (!data.IsOwner() || !owners.TryGetValue(data,out var live) || !HasLease(data,live)
				|| live.Clock.Stage is EpisodeStage.Normal or EpisodeStage.Recovery) return false;
			live.Clock.Recover(Loyalty.Now);
			live.Threat = null;
			Publish(data,live);
			return true;
		}

		internal static bool ValidThreat(Character creature, Character threat) => threat && !threat.IsDead() && !threat.IsTeleporting()
			&& (threat.transform.position - creature.transform.position).sqrMagnitude <= 14f * 14f
			&& BehaviorPatches.IsWildCombatTarget(threat,GameAccess.Data(threat)) && BaseAI.IsEnemy(threat,creature);

		internal static void RememberFright(ZDO data)
		{
			if(ExperienceArchive.Enabled && owners.TryGetValue(data,out var live) && !live.FrightRecorded)
			{ live.FrightRecorded=true; ExperienceArchive.Record(data,Experience.Fright,2,Loyalty.Now); }
		}
		internal static void RecordHit(Character creature, ZDO data, Character attacker, float lost)
		{
			if (!data.IsOwner() || !owners.TryGetValue(data,out var live) || !HasLease(data,live) || !live.WasEligible
				|| live.Clock.Stage != EpisodeStage.Normal || lost < .25f * creature.GetMaxHealth() || !ValidThreat(creature,attacker)) return;
			live.HitAt = Loyalty.Now;
		}

		internal static void Tick(Tameable tame, Character creature, ZDO data, Player handler, bool nearby, long now, LoyaltyRules rules)
		{
			if (!data.IsOwner()) return;
			if (!owners.TryGetValue(data,out var live) || !HasLease(data,live) || live.Creature != creature)
			{
				if (!nearby && data.GetInt(StateKey) == 0) return;
				owners.Remove(data);
				live = new Live { Creature=creature,Tame=tame,Epoch=data.OwnerRevision,Last=now };
				owners.Add(data,live);
				// A new simulation owner never resumes an old movement override or replays a target.
				if (data.GetInt(StateKey) != 0)
				{
					long remaining = data.GetLong(UntilKey) - now;
					if (remaining > 0 && remaining <= 300)
					{
						live.Clock.Recover(now);
						if ((data.GetInt(StateKey) & 15) == (int)EpisodeStage.Recovery)
							live.Clock.Until = now + Math.Min(60,remaining);
					}
					Publish(data,live);
				}
			}
			bool mountedRoll = tame.HaveRider() && live.Clock.Stage==EpisodeStage.Normal
				&& KratyrTamingIntegration.RiderRebellion!=null && !CompanionNetwork.StaffGroundActive(data);
			bool eligible = nearby && Available(data,creature,handler,tame,mountedRoll);
			bool sameOrder = live.Handler == handler && live.Revision == data.GetLong(CompanionState.RevisionKey);
			long elapsed = eligible && live.WasEligible && sameOrder ? now - live.Last : 0;
			live.Last = now;
			live.WasEligible = eligible;
			bool hit = sameOrder && live.HitAt > 0 && now >= live.HitAt && now - live.HitAt <= 12;
			live.HitAt = 0;
			live.Handler = handler;
			live.Revision = data.GetLong(CompanionState.RevisionKey);
			var previous = live.Clock.Stage;
			if (previous == EpisodeStage.Recovery)
			{
				live.Clock.Advance(now,EpisodeStage.Normal,0,0);
				if (previous != live.Clock.Stage) Publish(data,live);
				return;
			}
			if (!eligible || Expanded(live.Family) && (!AllowExpanded || live.ExpandedEpoch!=expandedEpoch) && previous!=EpisodeStage.Normal || (previous != EpisodeStage.Normal && (!sameOrder || now < live.Clock.Since ||
				live.Family == CreatureMood.Scared && !ValidThreat(creature,live.Threat))))
			{
				if (previous != EpisodeStage.Normal) Recover(data);
				return;
			}
			bool emergency = false;
			if (previous == EpisodeStage.Normal)
			{
				long saved = data.GetLong(Loyalty.FollowSecondsKey), seconds = saved;
				bool due = EpisodeRules.Opportunity(ref seconds,elapsed,rules.CheckSeconds);
				if (seconds != saved) data.Set(Loyalty.FollowSecondsKey,seconds);
				long ready = data.GetLong(EmergencyKey);
				emergency = hit && !due && (ready <= now || ready - now > 180);
				if (!due && !emergency) return;
			}
			if (!TamedProgression.ShadowSample(creature,data,out var axes,out _,out var context) || !Loyalty.TryTemperamentRelationship(creature,out var rel)
				|| rel.Handler != handler.GetPlayerID())
			{
				if (previous != EpisodeStage.Normal) Recover(data);
				return;
			}
			double factor = TemperamentRules.MoodFactor(axes);
			if (previous != EpisodeStage.Normal)
			{
				long oldEnd = live.Clock.Until;
				if (previous >= EpisodeStage.Minor && elapsed > 0 && elapsed <= 20)
				{
					long through = Math.Min(now,Warden.RallyEnd(data));
					long from = Math.Max(live.Clock.Since,Math.Max(now - elapsed,data.GetLong(Warden.RallyStart)));
					if (through > from)
					{
						live.RallyCredit += (through - from) * data.GetVec3(Warden.RallyPower,Vector3.zero).y;
						long credit = (long)live.RallyCredit;
						live.Clock.Until = Math.Max(from,live.Clock.Until - credit);
						live.RallyCredit -= credit;
					}
				}
				live.Clock.Advance(now,Limit(rel,live.Family),factor,UnityEngine.Random.value);
				if (previous != live.Clock.Stage && live.Clock.Stage is >= EpisodeStage.Minor and <= EpisodeStage.Extreme)
				{
					var recovery = live.Family == CreatureMood.Scared ? HandlingEffect.PanicRecovery : HandlingEffect.MoodRecovery;
					var bonus = Specializations.BenefitsFor(data,rel.Handler)[recovery];
					live.Clock.Until = now + SpecializationRules.ScaledDuration((int)(live.Clock.Until - now),bonus);
				}
				if (live.Family == CreatureMood.Independent && live.Clock.Stage == EpisodeStage.Minor) live.Family = CreatureMood.Lazy;
				if (previous != live.Clock.Stage || oldEnd != live.Clock.Until) Publish(data,live);
				if (previous != live.Clock.Stage && live.Clock.TakeNearbyAlert())
				{
					string name = GameAccess.CommandLabel(tame,data);
					string behavior = MoodRules.Description(live.Family,0,false);
					Loyalty.Notify(tame,CompanionState.Read(data,false),rel.Handler,
						$"{live.Clock.Stage} misbehavior · {name} {behavior}.", nearbyAlert: true);
				}
				return;
			}
			double risk = rel.Risk(factor);
			if(data.GetLong(LeadershipAbilities.ReassuredUntil)>Loyalty.Now) risk*=.9;
			if (emergency)
			{
				risk = EpisodeRules.EmergencyRisk(risk,factor,hit);
				if (risk <= 0) return;
				data.Set(EmergencyKey,now + 180);
			}
			live.RolledAt = now;
			live.Inputs = rel;
			live.MoodFactor = factor;
			live.Chance = risk;
			live.Emergency = emergency;
			if (PerformanceTrace.Sampling) PerformanceTrace.EpisodeChecks++;
			if (risk <= 0 || UnityEngine.Random.value >= risk) return;
			if (TemperamentRecord.Decode(TemperamentStorage.Read(data),out var frozen) != TemperamentDataStatus.Valid) return;
			var severity = EpisodeRules.Severity(rel,UnityEngine.Random.value);
			if (severity == EpisodeStage.Normal) return;
			if (mountedRoll)
			{
				if (severity>Limit(rel,CreatureMood.Independent)) severity=Limit(rel,CreatureMood.Independent);
				if (severity<EpisodeStage.Minor) return;
				// Reuse the handler's usual check and severity. Never start a competing foot AI episode.
				if (creature.GetBaseAI() is MonsterAI mount)
					KratyrTamingIntegration.RiderRebellion(mount,severity>=EpisodeStage.Severe,
						severity>=EpisodeStage.Moderate && (CombatMode)data.GetLong(CompanionState.CombatKey)==CombatMode.Aggressive);
				return;
			}
			var threat = BehaviorPatches.RecordedThreat(data);
			bool canFlee = (CombatMode)data.GetLong(CompanionState.CombatKey) != CombatMode.Passive && ValidThreat(creature,threat);
			live.Family = EpisodeRules.Family(axes,frozen.Personality,severity,canFlee,UnityEngine.Random.value);
			live.Food=null; live.FrightRecorded=false; live.ExpandedEpoch=expandedEpoch;
			if(AllowExpanded && creature.GetBaseAI() is MonsterAI ai && !ai.IsAlerted() && !BehaviorPatches.HasCombatTarget(ai) && ai.GetFollowTarget()==handler.gameObject)
			{
				double draw=UnityEngine.Random.value;
				live.Origin=creature.transform.position;
				var food=severity==EpisodeStage.Minor && draw<.30 && (context & ShadowContext.Hungry)!=0 && tame.IsHungry()
					&& (frozen.Capabilities & TemperamentCapabilities.Eats)!=0 ? CurrentFood(ai) : null;
				bool foodInReach=food && FitsOrigin(live.Origin,food.transform.position);
				bool separation=severity==EpisodeStage.Minor && draw<.30 && axes.Loneliness>=50 && rel.Trust<90 &&
					(ExperienceArchive.Sample(data,now,out _) & (1<<(int)Experience.Separation))!=0;
				live.Family=ImmersionRules.SelectFamily(live.Family,axes,frozen.Personality,severity,foodInReach,separation,rel.Trust,draw,ExperienceArchive.Policy.FamilyMask);
				if(live.Family==CreatureMood.FoodSeeking) live.Food=food;
			}
			severity=(EpisodeStage)Math.Min((int)severity,(int)Limit(rel,live.Family));
			live.Threat = live.Family == CreatureMood.Scared ? threat : null;
			if (live.Family is CreatureMood.Distracted or CreatureMood.Restlessness)
			{
				var offset = UnityEngine.Random.insideUnitCircle * (live.Family==CreatureMood.Restlessness || severity == EpisodeStage.Minor ? 2f : 5f);
				live.Destination = creature.transform.position + new Vector3(offset.x,0,offset.y);
			}
			live.RallyCredit = 0;
			live.ConsoleEligible=true;
			live.Clock.Begin(now,severity,factor,UnityEngine.Random.Range(10,31));
			Publish(data,live);
			Loyalty.Notify(tame,CompanionState.Read(data,false),rel.Handler,GameAccess.CommandLabel(tame,data) + " is becoming unsettled.", episodeWarning: true);
		}
	}
}
