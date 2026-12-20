using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionNetwork
	{
		private const string SpecializationEncounterRpc = "KC_CombatEncounter_v2";
		private const int MaxPendingSpecializationEncounters = 128;

		internal readonly struct EncounterParticipant
		{
			internal readonly ZDOID Creature;
			internal readonly long Handler;
			internal readonly float Damage, SpecializationDamage, Ranged;
			internal EncounterParticipant(ZDOID creature, long handler, float damage, float specializationDamage, float ranged)
			{
				Creature = creature; Handler = handler; Damage = damage; SpecializationDamage = specializationDamage; Ranged = ranged;
			}
		}

		private sealed class SpecializationReceipt
		{
			internal ZDOID Victim, Killer;
			internal long Sender;
			internal float Maximum, Pool, Expires;
			internal bool Boss, SpecializationEligible;
			internal ChronicleKill Chronicle;
			internal List<EncounterParticipant> Participants;
		}
		private sealed class EncounterMarker { internal ZDOID Victim; }
		private static ConditionalWeakTable<ZDO, EncounterMarker> seenSpecializationEncounters = new ConditionalWeakTable<ZDO, EncounterMarker>();
		private static readonly HashSet<ZDOID> creditedSpecializationEncounters = new HashSet<ZDOID>();
		private static readonly Queue<ZDOID> recentSpecializationEncounters = new Queue<ZDOID>();
		private static readonly List<SpecializationReceipt> pendingSpecializationEncounters = new List<SpecializationReceipt>();

		internal static void ReportCombatEncounter(ZDOID victim, ZDOID killer, float maximum, float attack, List<EncounterParticipant> participants)
		{
			if (!IsReady || participants.Count == 0 || ZNet.instance.GetServerPeer() is not ZNetPeer host) return;
			try
			{
				var packet = new ZPackage();
				packet.Write(victim); packet.Write(killer); packet.Write(maximum); packet.Write(attack); packet.Write(participants.Count);
				foreach (var item in participants) { packet.Write(item.Creature); packet.Write(item.Handler); packet.Write(item.Damage); packet.Write(item.SpecializationDamage); packet.Write(item.Ranged); }
				// Send while the victim's simulation still has the ZDO, before native death destroys it.
				registered.InvokeRoutedRPC(host.m_uid, SpecializationEncounterRpc, packet);
			}
			catch (Exception ex) { Plugin.Log.LogWarning("Could not report the combat encounter. " + ex.Message); }
		}

		private static void ReceiveSpecializationEncounter(long sender, ZPackage packet)
		{
			if (!IsHost || !SpecializationEnabled && !CreatureTraining.Settings.Combat
				|| ZNet.instance.GetPeer(sender) is not ZNetPeer peer || !peer.IsReady() || packet.Size() > 32000
				|| pendingSpecializationEncounters.Count >= MaxPendingSpecializationEncounters) return;
			try
			{
				var id = packet.ReadZDOID();
				var killer = packet.ReadZDOID();
				var victim = ZDOMan.instance.GetZDO(id);
				if (victim == null || victim.GetOwner() != sender || GameAccess.PlayerId(victim) != 0 || !CombatTraining.RewardableData(victim)) return;
				var prefab = GameAccess.Prefab(victim);
				var character = prefab ? prefab.GetComponent<Character>() : null;
				if (!character || prefab.GetComponent<CharacterTimedDestruction>() || prefab.GetComponent<TimedDestruction>()) return;
				float reportedMaximum = packet.ReadSingle(), attack = packet.ReadSingle();
				float maximum = victim.GetFloat(ZDOVars.s_maxHealth, reportedMaximum);
				bool boss = character.IsBoss();
				if (!TamedStatRules.Finite(reportedMaximum) || !TamedStatRules.Finite(maximum) || !(maximum > 0f)
					|| Math.Abs(maximum - reportedMaximum) > maximum * 0.02f
					|| !TamedStatRules.Finite(attack) || attack < 0f || attack > 100000f) return;
				int count = packet.ReadInt();
				if (count <= 0 || count > CreatureTraining.Settings.MaxParticipants) return;
				var participants = new List<EncounterParticipant>(count);
				var unique = new HashSet<ZDOID>();
				float total = 0f;
				for (int i = 0; i < count; i++)
				{
					var item = new EncounterParticipant(packet.ReadZDOID(), packet.ReadLong(), packet.ReadSingle(), packet.ReadSingle(), packet.ReadSingle());
					if (item.Creature == ZDOID.None || !unique.Add(item.Creature) || !TamedStatRules.Finite(item.Damage)
						|| !TamedStatRules.Finite(item.Ranged) || item.Ranged < 0 || item.Ranged > item.Damage
						|| !TamedStatRules.Finite(item.SpecializationDamage) || item.SpecializationDamage < 0f || item.SpecializationDamage > item.Damage
						|| item.Handler == 0L && item.SpecializationDamage != 0f
						|| !(item.Damage > 0f) || (total += item.Damage) > maximum * 1.02f) return;
					participants.Add(item);
				}
				if (packet.GetPos() != packet.Size()) return;
				if (!unique.Contains(killer)) killer = ZDOID.None;
				var marker = seenSpecializationEncounters.GetValue(victim, _ => new EncounterMarker());
				if (marker.Victim == id) return;
				marker.Victim = id;
				pendingSpecializationEncounters.Add(new SpecializationReceipt
				{
					Chronicle = CaptureChronicleKill(killer, participants, victim, victim.GetInt(ZDOVars.s_level, 1) > 1),
					Victim = id, Killer = killer, Boss = boss, SpecializationEligible = boss || attack > 0f,
					Sender = sender, Maximum = maximum, Expires = Time.unscaledTime + 3f, Participants = participants,
					Pool = CombatTraining.EncounterPool(maximum, attack, victim.GetPrefab(), boss,
						victim.GetInt("ecr_mask", 0) != 0 || victim.GetInt("ecr_aspect", 0) != 0)
				});
			}
			catch (Exception ex) { Plugin.Log.LogWarning("Combat encounter rejected. " + ex.Message); }
		}

		private static void TickSpecializationCombat()
		{
			if (!IsHost || pendingSpecializationEncounters.Count == 0) return;
			if (!SpecializationEnabled && !CreatureTraining.Settings.Combat) { pendingSpecializationEncounters.Clear(); return; }
			for (int i = pendingSpecializationEncounters.Count - 1; i >= 0; i--)
			{
				var receipt = pendingSpecializationEncounters[i];
				var victim = ZDOMan.instance.GetZDO(receipt.Victim);
				bool expired = Time.unscaledTime > receipt.Expires || ZNet.instance.GetPeer(receipt.Sender) == null;
				if (!expired && (victim == null || victim.GetOwner() == receipt.Sender && !GameAccess.Tamed(victim)
					&& (victim.GetBool(ZDOVars.s_dead, false) || victim.GetFloat(ZDOVars.s_health, receipt.Maximum) <= 0f)))
					CreditCombatEncounter(receipt.Victim, receipt.Killer, receipt.Maximum, receipt.Pool, receipt.Boss,
						receipt.SpecializationEligible, receipt.Participants, receipt.Chronicle, confirmedDeath: victim!=null);
				else if (!expired && victim != null && victim.GetOwner() == receipt.Sender && !GameAccess.Tamed(victim)) continue;
				pendingSpecializationEncounters.RemoveAt(i);
			}
		}

		internal static void CreditCombatEncounter(ZDOID victim, ZDOID killer, float maximum, float pool, bool boss,
			bool specializationEligible, List<EncounterParticipant> participants, ChronicleKill chronicle, bool confirmedDeath=true)
		{
			if (!(pool > 0f) || participants.Count == 0 || !creditedSpecializationEncounters.Add(victim)) return;
			recentSpecializationEncounters.Enqueue(victim);
			if (chronicle.Actor != 0)
			{
				var wallet = SoulEssence.Wallet(chronicle.Actor, true);
				Chronicle.Account(wallet, chronicle.Actor, ChronicleActivity.Keys[chronicle.Class], 1);
				if (chronicle.Starred) Chronicle.Account(wallet, chronicle.Actor, "combat.kills_starred", 1);
				if (chronicle.Elite) Chronicle.Account(wallet, chronicle.Actor, "combat.kills_elite", 1);
				if (boss) Chronicle.Account(wallet, chronicle.Actor, "combat.kills_boss", 1);
			}
			if(Chronicle.Enabled && confirmedDeath)
			{
				if(chronicle.Actor!=0 && ZDOMan.instance.GetZDO(killer) is ZDO victor)
				{
					Chronicle.RecordKiller(victor,chronicle.Actor,chronicle.Class,chronicle.Elite);
					if(LeadershipAbilities.EnrageRank(victor)>0) Chronicle.HostActivity(chronicle.Actor,"lead.enraged_victories");
					if(chronicle.Class==3 && Construct.PoweredOverdrive(victor)) Chronicle.HostActivity(chronicle.Actor,"art.overdrive_victories");
					if(chronicle.Class==2 && Warden.RallyEnd(victor)>Loyalty.Now) Chronicle.HostActivity(chronicle.Actor,"warden.rally_victories");
					if(participants.Count>1)
						foreach(var hit in participants)
						{
							if(hit.Handler!=chronicle.Actor || hit.Creature==killer || !(hit.Damage>0) || hit.Damage<maximum*CreatureTraining.Settings.MinimumContribution) continue;
							var ally=ZDOMan.instance.GetZDO(hit.Creature);
							if(ally==null || Chronicle.Identity(ally)==Chronicle.Identity(victor) || ActivityHandler(ally,SpecializationActivity.Combat)!=hit.Handler || !HandlerInRange(hit.Handler,ally,0f)) continue;
							Chronicle.HostActivity(hit.Handler,"combat.squad");
							break;
						}
				}
				if(boss) RecordBossParty(killer,maximum,participants,Chronicle.BossBit(ZDOMan.instance.GetZDO(victim)?.GetPrefab() ?? 0));
			}
			if (recentSpecializationEncounters.Count > 2048) creditedSpecializationEncounters.Remove(recentSpecializationEncounters.Dequeue());
			if (CreatureTraining.Settings.Combat) CreditCreatureCombat(victim,killer, maximum, pool, boss, participants, confirmedDeath);
			if (SpecializationEnabled && specializationEligible && maximum >= SpecializationRuleset.MinimumEnemyHealth)
				CreditSpecializationEncounter(maximum, pool, participants);
		}

		// Called once after the existing victim receipt accepts a confirmed death.
		private static void RecordBossParty(ZDOID killer,float maximum,List<EncounterParticipant> hits,int bossBit)
		{
			var participants=new HashSet<ZDOID>();
			var parties=new Dictionary<long,int>();
			var lenders=new HashSet<long>();
			var borrowers=new HashSet<long>();
			float minimum=maximum*CreatureTraining.Settings.MinimumContribution;
			foreach(var hit in hits)
			{
				long actor=hit.Handler;
				if(actor==0 || !(hit.Damage>0) || (hit.Creature!=killer && hit.Damage<minimum)) continue;
				var data=ZDOMan.instance.GetZDO(hit.Creature);
				if(data==null || ActivityHandler(data,SpecializationActivity.Combat)!=actor || !HandlerInRange(actor,data,0f)
					|| !participants.Add(Chronicle.Identity(data))) continue;
				Chronicle.RecordBoss(data,actor,bossBit,hit.Creature==killer);
				if(hit.Creature!=killer) Chronicle.HostActivity(actor,"combat.boss_assists");
				int kind=(int)Specializations.Classify(data);
				parties.TryGetValue(actor,out int mask);
				parties[actor]=mask | ((uint)kind<4 ? 1<<kind : 0);
				var state=Construct.IsPrefab(data)?Construct.State(data):CompanionState.Read(data,false);
				if(state.Controller==actor && state.Borrower==actor && state.Owner!=0 && state.Owner!=actor)
				{
					borrowers.Add(actor);
					lenders.Add(state.Owner);
				}
			}
			foreach(var pair in parties)
			{
				int mask=pair.Value;
				Chronicle.HostActivity(pair.Key,"combat.shared_victory");
				for(int i=0;i<4;i++) if((mask&(1<<i))!=0) Chronicle.HostActivity(pair.Key,ChronicleMetrics.BossKeys[i]);
				if((mask&(mask-1))!=0) Chronicle.HostActivity(pair.Key,"lead.united_front");
				if(mask==15){Chronicle.HostActivity(pair.Key,"mythic.fellowship_victory"); Chronicle.HostActivity(pair.Key,"mask.four",bossBit);}
			}
			foreach(long actor in borrowers) Chronicle.HostActivity(actor,"loan.borrowed_boss");
			foreach(long owner in lenders) Chronicle.HostActivity(owner,"deed.lent_boss");
		}

		internal readonly struct ChronicleKill
		{
			internal readonly long Actor;
			internal readonly int Class;
			internal readonly bool Starred, Elite;
			internal ChronicleKill(long actor, int kind, bool starred, bool elite) { Actor = actor; Class = kind; Starred = starred; Elite = elite; }
		}
		internal static ChronicleKill CaptureChronicleKill(ZDOID killer, List<EncounterParticipant> participants, ZDO victim, bool starred)
		{
			if (!Chronicle.Enabled || killer == ZDOID.None) return default;
			foreach (var hit in participants)
			{
				if (hit.Creature != killer || hit.Handler == 0 || hit.Damage <= 0f) continue;
				var creature = ZDOMan.instance.GetZDO(killer);
				if (creature == null || ActivityHandler(creature, SpecializationActivity.Combat) != hit.Handler || !HandlerInRange(hit.Handler, creature, 0f)) return default;
				int kind = (int)Specializations.Classify(creature);
				bool elite = Chronicle.EliteProvider && victim != null && victim.GetBool("ecr_resolved") && victim.GetInt("ecr_tier") > 0;
				return new ChronicleKill(hit.Handler, (uint)kind < 4 ? kind : 4, starred, elite);
			}
			return default;
		}
		private static void CreditCreatureCombat(ZDOID victim,ZDOID killer, float maximum, float pool, bool boss, List<EncounterParticipant> participants,bool confirmedDeath)
		{
			var settings = CreatureTraining.Settings;
			float minimum = maximum * settings.MinimumContribution, total = 0f;
			var eligible = new List<(ZDO Data, EncounterParticipant Hit)>();
			foreach (var item in participants)
			{
				if (item.Damage < minimum && !(boss && item.Creature == killer)) continue;
				var creature = ZDOMan.instance.GetZDO(item.Creature);
				if (!CreatureTraining.EarnsExperience(creature)) continue;
				eligible.Add((creature, item));
				total += item.Damage;
			}
			foreach (var item in eligible)
			{
				float reward = CreatureTrainingRules.Share(pool, item.Hit.Damage, Math.Max(maximum, total), total, eligible.Count,
					settings.Weighted ? settings.Shared : 1f);
				if (reward > 0f) QueueCombatTraining(item.Data, reward, item.Hit.Creature == killer, boss, item.Hit.Handler, boss && confirmedDeath && item.Hit.Damage>0 && item.Hit.Handler!=0 && ActivityHandler(item.Data,SpecializationActivity.Combat)==item.Hit.Handler && HandlerInRange(item.Hit.Handler,item.Data,0f), item.Hit.Ranged / item.Hit.Damage,victim);
			}
		}

		private static void CreditSpecializationEncounter(float maximum, float pool, List<EncounterParticipant> participants)
		{
			float minimum = maximum * CreatureTraining.Settings.MinimumContribution, total = 0f;
			var groups = new Dictionary<(long Actor, CompanionKind Kind), (int Count, float Damage)>();
			foreach (var item in participants)
			{
				if (item.SpecializationDamage <= 0f || item.SpecializationDamage < minimum) continue;
				var companion = ZDOMan.instance.GetZDO(item.Creature);
				long actor = ActivityHandler(companion, SpecializationActivity.Combat);
				if (actor == 0L || actor != item.Handler || !HandlerInRange(actor, companion, 0f)) continue;
				var key = (actor, Specializations.Classify(companion));
				groups.TryGetValue(key, out var group);
				groups[key] = (group.Count + 1, group.Damage + item.SpecializationDamage);
				total += item.SpecializationDamage;
			}
			foreach (var group in groups)
				GrantSpecialization(group.Key.Actor, group.Key.Kind, SpecializationActivity.Combat,
					SpecializationRules.CombatShare(pool, group.Value.Damage, maximum, total), group.Value.Count);
		}

		private static bool HandlerInRange(long actor, ZDO creature, float fixedRange)
		{
			if (actor == 0L || creature == null || RecallNetwork.IsTravelling(actor)) return false;
			var local = Player.m_localPlayer;
			if (local && local.GetPlayerID() == actor)
				return !local.IsDead() && !local.IsTeleporting() && Within(local.transform.position, Leadership.Level(local));
			foreach (var peer in ZNet.instance.GetPeers())
			{
				var player = ZDOMan.instance.GetZDO(peer.m_characterID);
				if (GameAccess.PlayerId(player) == actor)
					return !player.GetBool(ZDOVars.s_dead, false) && Within(player.GetPosition(), Leadership.Level(player));
			}
			return false;
			bool Within(Vector3 origin, int leadership)
			{
				float range = fixedRange > 0f ? fixedRange : CommandRangeFor(leadership, creature, actor);
				return (origin - creature.GetPosition()).sqrMagnitude <= range * range;
			}
		}
	}
}
