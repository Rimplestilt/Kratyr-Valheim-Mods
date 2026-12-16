using System;
using System.Diagnostics;
using UnityEngine;

namespace Kratyr.Companions
{
	internal sealed class ShadowTemperament
	{
		internal static readonly int Key = TemperamentStorage.EmotionKey;
		private readonly ZDOID id;
		private readonly ushort epoch;
		private readonly TemperamentRecord frozen;
		private readonly ShadowEmotionRules rules;
		private byte[] checkpoint;
		private EmotionAxes savedAxes;
		private long victoryStamp;
		private readonly ZDO neck;
		private uint revision;
		private double last, due, flushAt, lastWrite, environmentAt, hungrySince = -1;
		private bool hungry, interior, sheltered;
		private static class ShelterProbe
		{
			internal static readonly int Layers = LayerMask.GetMask("Default","static_solid","piece");
		}
		private double nextHandlerLookup, nextShelterProbe;
		private long cachedActor;
		private Player nearbyPlayer;
		private Vector3 position;
		private MoodView projection;
		private long updates, writes, cpuTicks, journeyHandler;
		private double travelSeconds, restSeconds, habitatDue, glanceDue;
		private long observedHandler;
		private bool wasNear, recordedRest, wasResting;
		private Vector3 previousHandlerPosition;
		private Habitat habitat;
		private SpecificMood combined;
		private SpecificMood magical;
		private string originPrefab;
		private double affinityDue;
		private OriginSources affinitySources;
		private ModifierAffinity affinity;
		private bool journeyTried;
		private RestCare rest;
		internal bool RestPulse(long end,long handler,long now,float before,float after,float maximum) => rest.Pulse(end,handler,now,before,after,maximum);
		internal PersonalityAxes Personality => frozen.Personality;
		// A newly loaded companion already has its validated saved axes. Care can use
		// those before the staggered environmental sample, without advancing its clock.
		internal bool TryCareAxes(out EmotionAxes axes)
		{
			axes = rules == null ? default : rules.Axes;
			return rules != null;
		}
		internal void Console(double strength) => rules?.Console(strength);
		internal void Reassure(CareResponse response) => rules?.Reassure(response,ExperienceArchive.Enabled ? ExperienceArchive.Policy.CareRelief/100d : 1);

		internal ShadowTemperament(ZDO data, double now, Vector3 position)
		{
			victoryStamp=data.GetLong(CreatureHistory.VictoryStamp);
			if (data.GetPrefab()==SpeciesPerks.Neck) neck=data;
			id = data.m_uid; epoch = data.OwnerRevision; this.position = position;
			checkpoint = Bytes(data);
			if (TemperamentRecord.Decode(TemperamentStorage.Read(data), out frozen) != TemperamentDataStatus.Valid) return;
			savedAxes = frozen.Emotions;
			long stamp = 0;
			if (checkpoint != null && !ShadowCheckpoint.Read(checkpoint, out savedAxes, out revision, out stamp)) return;
			uint seed = unchecked(id.ID * 2654435761u ^ (uint)id.UserID ^ (uint)((ulong)id.UserID >> 32));
			rules = new ShadowEmotionRules(frozen, savedAxes, seed);
			if (stamp > 0) rules.Settle((double)Loyalty.Now - stamp);
			lastWrite = last = now; due = now + ShadowEmotionRules.InitialDelay(seed);
			flushAt = now + 60;
		}

		internal static byte[] Bytes(ZDO data) => data.GetByteArray(Key,(byte[])null);
		internal bool Matches(ZDO data) => data != null && Owns(data.m_uid,data.OwnerRevision,data.IsOwner());
		internal bool Owns(ZDOID current, ushort ownerRevision, bool owner) => owner && id == current && epoch == ownerRevision;
		internal static bool Same(byte[] a, byte[] b) => TemperamentStorage.Same(a,b);
		internal bool Current(ZDO data) => Matches(data) && Same(checkpoint,Bytes(data));
		internal bool Due(double now) => now >= due || now < last;

		internal void Visit(Character creature, Tameable tame, ZDO data, double now)
		{
			if (rules == null) { due = now + 30; return; }
			if (now < last) { last = now; due = now + 1; position = creature.transform.position; return; }
			double elapsed = now - last;
			if (elapsed <= 0) return;
			victoryStamp=data.GetLong(CreatureHistory.VictoryStamp);
			long start = PerformanceTrace.Sampling ? Stopwatch.GetTimestamp() : 0;
			var ai = creature.GetBaseAI() as MonsterAI;
			var target = ai ? ai.GetFollowTarget() : null;
			var handler = target ? target.GetComponent<Player>() : null;
			var here = creature.transform.position;
			float distance = (here-position).sqrMagnitude;
			var context = ShadowContext.Idle;
			bool sleeping = CompanionActivity.Started(data) > 0;
			if (sleeping) context |= ShadowContext.Sleeping;
			if (!sleeping && handler && !handler.IsDead() && !LeadershipAbilities.Holding(data))
			{
				context |= ShadowContext.Following;
				if (distance >= 4 && distance < Math.Pow(8*Math.Min(elapsed,30),2) && !creature.IsTeleporting()) context |= ShadowContext.Traveling;
			}
			long actor = CompanionNetwork.HandlingActor(data,false);
			if (actor != cachedActor) { cachedActor = actor; nearbyPlayer = null; nextHandlerLookup = 0; }
			if (handler && handler.GetPlayerID() == actor) nearbyPlayer = handler;
			else if (actor != 0 && !nearbyPlayer && now >= nextHandlerLookup)
			{
				nearbyPlayer = GameAccess.FindPlayer(actor);
				nextHandlerLookup = now + 30;
			}
			if (nearbyPlayer && !nearbyPlayer.IsDead() && (nearbyPlayer.transform.position-here).sqrMagnitude <= 225)
				context |= ShadowContext.NearHandler;
			if (creature.InAttack() && ai && BehaviorPatches.HasCombatTarget(ai)) context |= ShadowContext.Fighting;
			if (CompanionNetwork.Resting(data) || ai && ai.IsSleeping()) context |= ShadowContext.Resting;
			if (creature.GetHealth() < .35f * creature.GetMaxHealth()) context |= ShadowContext.LowHealth;
			bool immersion=ExperienceArchive.Enabled;
			bool quiet = (CompanionCare.Enabled || immersion) && distance < 4 && ai && !ai.IsAlerted() && !BehaviorPatches.HasCombatTarget(ai) && !creature.InAttack() && !BehaviorPatches.RecentlyThreatened(data)
				&& (context & (ShadowContext.Traveling | ShadowContext.LowHealth)) == 0;
			if (now >= environmentAt)
			{
				environmentAt = now + (sleeping ? 90 : ai && CompanionActivity.Settled(ai,data) ? 60 : 30);
				interior = Character.InInterior(here);
				if (!quiet) sheltered = false;
				else if (now >= nextShelterProbe)
				{
					nextShelterProbe = now + 30;
					if (PerformanceTrace.Sampling) PerformanceTrace.CareRoofChecks++;
					sheltered = Physics.Raycast(here+Vector3.up*.2f,Vector3.up,20f,ShelterProbe.Layers,QueryTriggerInteraction.Ignore);
				}
				hungry = (frozen.Capabilities & TemperamentCapabilities.Eats) != 0 && tame && (!OriginRuntime.Enabled || CompanionTemperament.CanEat(ai)) && tame.IsHungry();
				if (!hungry) hungrySince = -1;
				else if (hungrySince < 0) hungrySince = now;
			}
			if (quiet) context |= ShadowContext.Quiet;
			if (quiet && sheltered) context |= ShadowContext.Sheltered;
			if (interior) context |= ShadowContext.Interior;
			if (hungry && hungrySince >= 0 && now - hungrySince >= 120) context |= ShadowContext.Hungry;
			long stamp=Loyalty.Now;
			var policy=ExperienceArchive.Policy;
			if(immersion)
			{
				if(now>=habitatDue)
				{
					habitatDue=now+(sleeping ? 90 : 30);
					habitat=HabitatObservation.Read(creature,data,frozen.Profile,now,quiet && sheltered);
				}
				bool near=(context & ShadowContext.NearHandler)!=0;
				bool following=handler && !handler.IsTeleporting() && handler.GetPlayerID()==actor && (context & ShadowContext.Following)!=0;
				if(following && elapsed<=20 && actor==observedHandler && wasNear && !near && (context & ShadowContext.Traveling)!=0
					&& (handler.transform.position-previousHandlerPosition).sqrMagnitude>=9 && (handler.transform.position-here).sqrMagnitude<900)
					ExperienceArchive.Record(data,Experience.Separation,1,stamp);
				wasNear=near && following; observedHandler=actor;
				if(handler) previousHandlerPosition=handler.transform.position;
				if((context & ShadowContext.Resting)!=0 && elapsed<=32)
				{
					if(wasResting) restSeconds+=Math.Min(elapsed,30);
					wasResting=true;
					if(restSeconds>=60 && !recordedRest) { ExperienceArchive.Record(data,Experience.Rest,1,stamp); recordedRest=true; }
				}
				else { restSeconds=0; wasResting=recordedRest=false; }
				if((habitat & Habitat.Familiar)!=0) context|=ShadowContext.Company;
				if((habitat & Habitat.Group)!=0) context|=ShadowContext.Group;
				double comfort=ImmersionRules.Comfort(frozen.Profile,habitat);
				if(comfort>0) context|=ShadowContext.FavoredHabitat;
				if(comfort<0) context|=ShadowContext.Exposed;
				if((context & ShadowContext.Traveling)!=0 && frozen.Preference==Preference.Exploration) comfort+=Personality.Energy*.015;
				if((context & ShadowContext.Resting)!=0 && frozen.Preference==Preference.Quiet) comfort+=Personality.Patience*.015;
				int memory=ExperienceArchive.Sample(data,stamp,out double influence);
				if (data.GetLong(LeadershipAbilities.ReassuredUntil)>Loyalty.Now) rules.OriginResponse(elapsed,1,.5,0);
				rules.Advance(elapsed,stamp,context,comfort,influence,policy.Rate,policy.Noise);
				combined=ImmersionRules.Combined(rules.Axes,Personality,rules.LastContext,memory);
				if(policy.Natural && quiet && following && !ai.IsSleeping() && now>=glanceDue && DynamicEpisodes.Stage(data)==EpisodeStage.Normal
					&& !AbilityWork.EnabledForHandler(data) && !CompanionNetwork.TravelingToMark(data) && !CompanionNetwork.IsStationed(data,actor)
					&& CompanionNetwork.TacticEnd(data)==0 && tame && !tame.HaveRider() && !CompanionFading.Blocking(data)
					&& Personality.Sociability>=65 && rules.Axes.Happiness>=55 && !creature.IsStaggering()
					&& !creature.IsTeleporting() && LeadershipAbilities.EnrageRank(data)==0 && !AbilityEffects.FearActive(data))
				{
					var direction=handler.transform.position-here; direction.y=0;
					if(direction.sqrMagnitude>.25f && direction.sqrMagnitude<=9) { creature.SetLookDir(direction.normalized,0f); glanceDue=now+90; }
				}
			}
			else { habitat=0; wasNear=wasResting=recordedRest=false; restSeconds=0; combined=SpecificMood.Unknown; rules.Advance(elapsed,stamp,context); }
			if(OriginRuntime.Enabled) VisitOrigin(creature,data,context,now,elapsed,stamp,immersion ? policy.Rate : 100);
			else magical=SpecificMood.Unknown;
			if (CompanionCare.Enabled)
			{
				var axes = rules.Axes;
				if (!CareRules.Calm(axes) || (context & ShadowContext.LowHealth) != 0) CompanionCare.Cancel(data);
				bool traveling = handler && handler.GetPlayerID() == actor && data.GetLong(ZDOVars.s_user) == 0
					&& (context & (ShadowContext.Traveling | ShadowContext.NearHandler)) == (ShadowContext.Traveling | ShadowContext.NearHandler);
				if (!traveling || actor != journeyHandler || elapsed > 20)
				{
					travelSeconds = 0; journeyTried = false; journeyHandler = actor;
				}
				else if (!journeyTried && BondSpeedPatches.MovementAvailable && (travelSeconds += elapsed) >= 60)
				{
					journeyTried = true;
					CompanionCare.Earn(creature,data,ExceptionalState.Invigorated,axes);
				}
			}
			else { travelSeconds=0; journeyTried=false; }
			position = here; last = now;
			due = now + ((context & ShadowContext.Following) != 0 ? 10 : 30);
			updates++;
			if (now >= flushAt) Flush(data,now,false);
			if (start != 0) cpuTicks += Stopwatch.GetTimestamp() - start;
		}

		private void VisitOrigin(Character creature,ZDO data,ShadowContext context,double now,double elapsed,long stamp,int rate)
		{
			originPrefab??=TamedProgression.PrefabName(creature.gameObject);
			var nature=OriginRuntime.Nature(data,frozen,originPrefab);
			bool summoned=(frozen.Capabilities & TemperamentCapabilities.Summoned)!=0;
			if(summoned && !OriginRuntime.Admitted(data)) { magical=SpecificMood.Unknown; return; }
			var sources=OriginRuntime.EffectiveSources & (OriginSources.Stars|OriginSources.Elites);
			if(now>=affinityDue || sources!=affinitySources)
			{
				affinity=sources==0 ? ModifierAffinity.None : OriginRuntime.Affinities(creature,sources);
				affinityDue=now+60; affinitySources=sources;
				if(sources!=0 && PerformanceTrace.Sampling) PerformanceTrace.OriginSamples++;
			}
			bool magic=OriginRules.Magical(nature);
			bool linked=magic && data.GetLong(SummonAuras.BondEnd)>stamp;
			bool conduit=magic && data.GetLong(SummonAuras.ConduitEnd)>stamp;
			bool connected=linked || conduit || (context & ShadowContext.NearHandler)!=0;
			OriginRules.Rates(nature,context,connected,(habitat & Habitat.Cold)!=0,affinity,out double relief,out double confidence,out double excitement);
			if(relief!=0 || confidence!=0 || excitement!=0) rules.OriginResponse(elapsed,relief*rate/100,confidence*rate/100,excitement*rate/100);
			magical=magic ? OriginRules.MagicalMood(rules.Axes,rules.LastContext,linked,conduit,false,false,false) : SpecificMood.Unknown;
			var primary=magic ? Project(rules.Axes,now).Primary : SpecificMood.Unknown;
			var value=OriginRules.MagicLabel(primary) ? primary : SpecificMood.Unknown;
			if(data.GetInt(OriginRuntime.MoodKey)!=(int)value)
			{
				data.Set(OriginRuntime.MoodKey,(int)value);
				if(PerformanceTrace.Sampling) PerformanceTrace.OriginMoodWrites++;
			}
		}
		private MoodView Project(EmotionAxes axes,double now)
		{
			var extra=OriginRuntime.Enabled && magical!=SpecificMood.Unknown ? magical : ExperienceArchive.Enabled ? combined : SpecificMood.Unknown;
			if(!OriginRuntime.Enabled && OriginRules.MagicLabel(projection.Primary)) projection=default;
			return projection=TemperamentRules.Project(MoodAxes(axes),now,projection,extra);
		}
		private EmotionAxes MoodAxes(EmotionAxes axes)
		{
			long now=Loyalty.Now;
			int joy=CreatureHistory.Victorious(victoryStamp,now)?15:0;
			if (SpeciesPerks.Energized(neck)) joy+=SpeciesPerkRules.Joy;
			return SpeciesPerkRules.AddJoy(axes,joy);
		}
		internal void Meal(long stamp, ZDO data, long feeder)
		{
			if (OriginRuntime.Enabled && (frozen.Capabilities & TemperamentCapabilities.Eats)==0) return;
			double scale = 1;
			if (CompanionCare.Enabled)
			{
				float bond = feeder == 0 ? 0 : CompanionBond.Value(data,feeder);
				scale = .7 + .002 * Personality.Sensitivity + .002 * bond;
			}
			if(rules!=null && (frozen.Capabilities & TemperamentCapabilities.Eats)!=0) ExperienceArchive.Record(data,Experience.Meal,1,Loyalty.Now);
			if(ExperienceArchive.Enabled) scale*=ExperienceArchive.Policy.CareRelief/100d;
			rules?.Meal(stamp,scale); hungry = false; hungrySince = -1; environmentAt = 0;
		}
		internal void Pet(long stamp) => rules?.Pet(stamp);
		internal void Hurt(Character creature, Character attacker, ZDO data, float lost)
		{
			if (rules == null || !(creature.GetMaxHealth() > 0)) return;
			bool handler = attacker is Player player && player.GetPlayerID() == CompanionNetwork.HandlingActor(data,false);
			rules.Hurt(lost / creature.GetMaxHealth(), handler);
			if(lost>0) ExperienceArchive.Record(data,handler ? Experience.HandlerHit : Experience.Injury,lost>=.25f*creature.GetMaxHealth() ? 3 : 1,Loyalty.Now);
			if (CompanionCare.Enabled && (handler || lost >= creature.GetMaxHealth()*.15f || creature.GetHealth() < creature.GetMaxHealth()*.35f)) CompanionCare.Cancel(data);
		}

		internal void Flush(ZDO data, double now, bool lifecycle = true)
		{
			if (rules == null || !Current(data)) return;
			rules.Drain();
			flushAt = now + 60;
			var axes = rules.Axes;
			int tolerance = lifecycle || now - lastWrite >= 240 ? 0 : 1;
			if (ShadowCheckpoint.Within(axes,savedAxes,tolerance)) return;
			uint nextRevision = revision == uint.MaxValue ? 1 : revision + 1;
			var bytes = ShadowCheckpoint.Pack(axes,nextRevision,Loyalty.Now);
			data.Set(Key,bytes);
			checkpoint = bytes; revision = nextRevision; savedAxes = axes; lastWrite = now; writes++;
		}

		internal bool Sample(out EmotionAxes axes, out MoodView mood, out ShadowContext context)
		{
			axes=default; mood=default; context=default;
			if (rules == null || updates == 0) return false;
			axes=rules.Axes; context=rules.LastContext;
			mood=Project(axes,Time.timeAsDouble);
			axes=MoodAxes(axes);
			return true;
		}

		internal string Inspect(Character creature, ZDO data, double now)
		{
			if (rules == null) return " Shadow temperament: unsupported record.";
			var e = rules.Axes;
			projection=Project(e,now);
			double factor = TemperamentRules.MoodFactor(e);
			string risk = Loyalty.TryTemperamentRelationship(creature,out var relationship)
				? $"{relationship.Risk(factor):P4} (handler {relationship.Handler}, T {relationship.Trust:F1}, R {relationship.Reliability:F1}, B {relationship.Bond:F1}, L {relationship.Leadership}, S {relationship.Stars}, star coefficient {relationship.StarCoefficient:F2}, M {factor:F2}, D {relationship.Difficulty:F2}, C {relationship.Chance:F1}, G {relationship.Reductions:F3})" : "unavailable";
			string label = DynamicEpisodes.Enabled ? "Temperament" : "Shadow temperament";
			return $" {label}: owner {data.GetOwner()} epoch {epoch}, revision {revision}, {projection.General}/{projection.Primary}/{projection.Secondary}."
				+ $" Happiness {e.Happiness}, anger {e.Anger}, fear {e.Fear}, stress {e.Stress}, excitement {e.Excitement}, fatigue {e.Fatigue}, boredom {e.Boredom}, loneliness {e.Loneliness}, confidence {e.Confidence}."
				+ $" Last context {rules.LastContext}, p180 {risk}, updates {updates}, writes {writes}, sampled CPU {1000d*cpuTicks/Stopwatch.Frequency:F3} ms." + (DynamicEpisodes.Enabled ? DynamicEpisodes.LastRoll(data) : "");
		}
	}
}
