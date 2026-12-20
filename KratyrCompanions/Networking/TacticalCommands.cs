using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal enum TacticalOrder { Follow = 1, Hold, Attack, Retreat, Rally, Rest, WorkDetail, Trailblaze, PackHunt, Haul, Intimidate, Stockpile, TreasureHunter, IronClimb, Cripple, BloodScent, WardenRally, Forage, PreventBreeding, AllowBreeding }

	internal static partial class CompanionNetwork
	{
		private const string TacticalRpc = "KC_TacticalOrder_v1";
		private static readonly int StationKey = "KratyrCompanions.TacticalStation".GetStableHashCode();
		private static readonly int TacticKey = "KratyrCompanions.TacticalOrder".GetStableHashCode();
		private static readonly int TacticActorKey = "KratyrCompanions.TacticalActor".GetStableHashCode();
		private static readonly int TacticExpiryKey = "KratyrCompanions.TacticalExpiry".GetStableHashCode();
		private const string TacticTargetKey = "KratyrCompanions.TacticalTarget";
		private static TacticalSettings remoteTactics;
		private readonly struct TacticalSettings
		{
			internal readonly bool Enabled;
			internal readonly float Base, Bonus, Reference, Maximum;
			internal TacticalSettings(bool enabled, float baseRange, float bonus, float reference, float maximum)
			{
				Enabled = enabled; Base = baseRange; Bonus = bonus; Reference = reference; Maximum = maximum;
			}
		}

		private readonly struct TacticalPlan
		{
			internal readonly TacticalOrder Order;
			internal readonly long Actor;
			internal readonly ZDOID Target;
			internal readonly int Rank;
			internal readonly long Stamp;
			internal readonly ZDOID[] WorkQueue;
			internal TacticalPlan(TacticalOrder order, long actor, ZDOID target, int rank = 0, long stamp = 0L, ZDOID[] workQueue = null)
			{
				Order = order; Actor = actor; Target = target; Rank = rank; Stamp = stamp; WorkQueue = workQueue;
			}
			internal void Write(ZPackage packet)
			{
				packet.Write((int)Order); packet.Write(Actor); packet.Write(Target);
				if (IsAbilityOrder(Order)) packet.Write(Rank);
				if (Order == TacticalOrder.PackHunt) packet.Write(Stamp);
				if (Order is TacticalOrder.WorkDetail or TacticalOrder.Haul && WorkQueue != null) WriteStaffIds(packet, WorkQueue);
			}
			internal static TacticalPlan Read(ZPackage packet)
			{
				var order = (TacticalOrder)packet.ReadInt();
				long actor = packet.ReadLong();
				var target = packet.ReadZDOID();
				int rank = IsAbilityOrder(order) ? packet.ReadInt() : 0;
				long stamp = order == TacticalOrder.PackHunt ? packet.ReadLong() : 0L;
				var queue = order is TacticalOrder.WorkDetail or TacticalOrder.Haul && packet.GetPos() < packet.Size()
					? ReadStaffIds(packet, order == TacticalOrder.Haul ? AbilityProgression.StaffObjectMarks : AbilityProgression.MaxWorkTargets)
						?? throw new InvalidOperationException("Invalid resource selection.") : null;
				return new TacticalPlan(order, actor, target, rank, stamp, queue);
			}
		}

		private static TacticalSettings Tactics => IsHost
			? new TacticalSettings(Plugin.Settings.TacticalEnabled.Value, Plugin.Settings.TacticalBaseRange.Value,
				Plugin.Settings.LeadershipEnabled.Value ? Plugin.Settings.TacticalLeadershipBonus.Value : 0f,
				Plugin.Settings.TacticalReference.Value, Plugin.Settings.TacticalMaxRange.Value)
			: remoteTactics;
		internal static bool CanUseTactics => IsReady && Tactics.Enabled;
		internal static bool CanAttackTactically => CanUseTactics && CanOrderFollowerCombat;
		private static float remotePulseWear=.25f, remoteBarrierCap=500f, remoteCoreReserve=1f;
		internal static float ModulePulseWear => IsHost ? Plugin.Settings.ModulePulseWear.Value : remotePulseWear;
		internal static float ModuleBarrierCap => IsHost ? Plugin.Settings.ModuleBarrierCap.Value : remoteBarrierCap;
		internal static float ModuleCoreReserve => IsHost ? Plugin.Settings.ModuleCoreReserve.Value : remoteCoreReserve;
		private static void WriteTacticalSettings(ZPackage packet)
		{
			var settings = Tactics;
			packet.Write(settings.Enabled); packet.Write(settings.Base); packet.Write(settings.Bonus);
			packet.Write(settings.Reference); packet.Write(settings.Maximum);
			packet.Write(Plugin.Settings.AbilitiesEnabled.Value);
			packet.Write(Plugin.Settings.HaulItemPrefabs.Value);
			packet.Write(Plugin.Settings.ForagePrefabs.Value);
			WardenRations.WriteSettings(packet);
			packet.Write(ModulePulseWear); packet.Write(ModuleBarrierCap); packet.Write(ModuleCoreReserve);
			AbilityMilestones.Write(packet);
		}
		private static void ReadTacticalSettings(ZPackage packet)
		{
			var tactics = new TacticalSettings(packet.ReadBool(), packet.ReadSingle(), packet.ReadSingle(), packet.ReadSingle(), packet.ReadSingle());
			bool abilities = packet.ReadBool();
			string haulPrefabs = packet.ReadString();
			remoteForagePrefabs = packet.ReadString();
			WardenRations.ReadSettings(packet);
			remotePulseWear=packet.ReadSingle(); remoteBarrierCap=packet.ReadSingle(); remoteCoreReserve=packet.ReadSingle();
			AbilityMilestones.Read(packet);
			remoteTactics = tactics;
			remoteAbilities = abilities;
			remoteHaulPrefabs = haulPrefabs;
		}

		internal static float TacticalRange(int leadership, ZDO creature = null, long actor = 0L)
		{
			var settings = Tactics;
			float extra = Specializations.BenefitsFor(creature, actor)[HandlingEffect.CommandRange];
			return Rules.TacticalRange(settings.Base + extra, settings.Bonus, settings.Reference, settings.Maximum, leadership,
				creature == null ? 0f : CreatureTraining.RangeBonus(creature));
		}
		private static bool CancelableTactic(TacticalOrder order) => order is TacticalOrder.Attack or TacticalOrder.Retreat
			or TacticalOrder.Rest or TacticalOrder.WorkDetail or TacticalOrder.Haul or TacticalOrder.Stockpile
			or TacticalOrder.TreasureHunter or TacticalOrder.PackHunt or TacticalOrder.Cripple;

		internal static bool HasCancelableTask(ZDO data) => HasStationOrder(data)
			|| data.GetLong(TacticExpiryKey) > Loyalty.Now && CancelableTactic((TacticalOrder)data.GetInt(TacticKey));

		internal static void ClearAssignedTasks(ZDO data)
		{
			ClearStaffGroundOrder(data);
			if (HasStationOrder(data)) data.Set(StationKey,0L);
			if (data.GetLong(GroundStationActor)!=0) data.Set(GroundStationActor,0L);
			ClearTacticalArrival(data);
			var task = (TacticalOrder)data.GetInt(TacticKey);
			if (data.GetLong(TacticExpiryKey)<=Loyalty.Now || !CancelableTactic(task)) return;
			if (task == TacticalOrder.WorkDetail) SaveWorkQueue(data,null);
			if (task == TacticalOrder.Cripple) Beastmaster.DisarmCripple(data);
			if (task is TacticalOrder.Attack or TacticalOrder.Cripple or TacticalOrder.PackHunt && CompanionMood.Current(data)==CreatureMood.Normal)
			{
				var instance=GameAccess.Instance(data.m_uid);
				if (instance && instance.TryGetComponent<MonsterAI>(out var ai) && ai.GetTargetCreature() is Character target
					&& target && target.GetZDOID()==data.GetZDOID(TacticTargetKey)) BehaviorPatches.ClearTargets(ai);
			}
			data.Set(TacticExpiryKey,0L);
		}

		internal static bool HasStationOrder(ZDO data) => data.GetLong(StationKey, 0L) != 0L;
		internal static bool IsStationed(ZDO data, long actor) => actor != 0 && data.GetLong(StationKey, 0L) == actor;
		internal static bool IsTacticalFollower(ZDO data, CompanionState state, long actor)
			=> Rules.CanGiveTacticalOrder(actor, state, data.GetLong(StationKey, 0L))
				&& (!state.IsSummon || TracksSummons) && !CompanionFading.Blocking(data) && !Loyalty.BondBroken(data) && !Loyalty.RefusesFollow(data);

		internal static void RequestTactical(TacticalOrder order, Character follower, Character enemy)
		{
			var player = Player.m_localPlayer;
			if (!CanUseTactics || !player) return;
			var data = GameAccess.Data(follower);
			if (!ReferenceEquals(follower, null) && data == null) { Plugin.Notify("That follower is no longer available."); return; }
			var enemyData = GameAccess.Data(enemy);
			var id = data?.m_uid ?? ZDOID.None;
			var target = enemyData?.m_uid ?? ZDOID.None;
			if (IsHost) HandleTactical(0, GameAccess.Data(player), player.GetPlayerID(), player.GetPlayerName(), order, id, target);
			else if (ZNet.instance.GetServerPeer() is ZNetPeer server)
			{
				var packet = new ZPackage();
				packet.Write(Protocol); packet.Write((int)order); packet.Write(id); packet.Write(target);
				CompanionMenu.Status = "Sending order…";
				registered.InvokeRoutedRPC(server.m_uid, TacticalRpc, packet);
			}
		}

		private static void ReceiveTactical(long sender, ZPackage packet)
		{
			if (!IsHost || !Plugin.Active) return;
			try
			{
				var peer = ZNet.instance.GetPeer(sender);
				if (peer == null || packet.ReadInt() != Protocol) return;
				var player = ZDOMan.instance.GetZDO(peer.m_characterID);
				HandleTactical(sender, player, GameAccess.PlayerId(player), peer.m_playerName, (TacticalOrder)packet.ReadInt(),
					packet.ReadZDOID(), packet.ReadZDOID());
			}
			catch (Exception ex) { Plugin.Log.LogWarning("Tactical request rejected. " + ex.Message); }
		}

		private static void HandleTactical(long sender, ZDO player, long actor, string actorName, TacticalOrder command, ZDOID id, ZDOID target)
		{
			if (!CanUseTactics || command < TacticalOrder.Follow || command > TacticalOrder.Rally || !BeginCommand(sender)) return;
			if (actor == 0 || player == null || player.GetBool(ZDOVars.s_dead, false)) return;
			if (BlockOrderFor(player,sender)) return;
			if (command == TacticalOrder.Attack && !CanAttackTactically) { Reply(sender, "Attack orders are disabled by the host."); return; }
			int leadership = sender == 0 ? Leadership.Level(Player.m_localPlayer) : Leadership.Level(player);
			Vector3 origin = player.GetPosition();
			var enemy = command == TacticalOrder.Attack ? ZDOMan.instance.GetZDO(target) : null;
			if (command == TacticalOrder.Attack && !IsAttackCandidate(enemy))
			{
				Reply(sender, "Aim at a living hostile creature before opening the Command menu.");
				return;
			}
			var objects = GameAccess.Objects;
			if (objects == null) return;
			var targets = new List<(ZDO Data, CompanionState Stored, CompanionState Current, float Distance)>();
			if (id == ZDOID.None)
			{
				foreach (var item in RosterIndex.Entries(objects))
					if (item.GetLong(CompanionState.ControllerKey, 0L) == actor || IsStationed(item, actor)
						|| item.GetLong(CompanionState.RevisionKey, 0L) == 0 && GameAccess.Tamed(item) && GameAccess.SavedFollow(item) == actorName)
						AddCandidate(item);
			}
			else if (objects.TryGetValue(id, out var item)) AddCandidate(item);
			if (targets.Count == 0) { Reply(sender, "No available followers in command range."); return; }
			if (command == TacticalOrder.Hold)
			{
				var companions = targets.ConvertAll(candidate => candidate.Data);
				bool resume = LeadershipAbilities.ShouldResumeHold(player, companions);
				LeadershipAbilities.StaffLeadership(sender == 0L ? ZNet.GetUID() : sender, player,
					companions.ConvertAll(data => data.m_uid).ToArray(), CompanionAbility.Hold, resume, null);
				return;
			}
			targets.Sort((left, right) => left.Distance.CompareTo(right.Distance));
			var batch = new FollowerOrder { Requester = sender };
			bool follows = command == TacticalOrder.Follow || command == TacticalOrder.Rally || command == TacticalOrder.Retreat;
			var usage = follows ? CountRoster(actor, actorName, leadership) : default;
			foreach (var candidate in targets)
			{
				var data = candidate.Data;
				var state = candidate.Current;
				var prior = candidate.Stored;
				if (HasPendingCommand(data.m_uid) || RecallNetwork.TargetBusy(data.m_uid)
					|| follows && state.Controller != actor && !usage.Fits(usage.Quote(data)))
				{
					batch.Skipped++;
					continue;
				}
				if (follows) state.Controller = actor;
				state.Revision++;
				try
				{
					batch.Waiting++;
					if (Dispatch(data.m_uid, data, prior, candidate.Current, state, follows, sender, "", order: batch,
						tactical: new TacticalPlan(command, actor, target)))
					{
						if (follows && candidate.Current.Controller != actor) usage.Add(data);
						continue;
					}
				}
				catch (Exception ex) { Plugin.Log.LogWarning("Tactical order could not be applied. " + ex.Message); }
				batch.Waiting--;
				batch.Failed++;
			}
			batch.Dispatched = true;
			if (batch.Waiting == 0) ReportFollowerOrder(batch);
			else Tick();

			void AddCandidate(ZDO data)
			{
				float distance = (data.GetPosition() - origin).sqrMagnitude;
				float range = TacticalRange(leadership, data, actor);
				if (!TamedStatRules.Finite(distance) || distance > range * range || data.GetBool(ZDOVars.s_dead, false)
					|| data.GetOwner() == 0 || !GameAccess.Eligible(data)) return;
				if (enemy != null && ((enemy.GetPosition() - origin).sqrMagnitude > range * range
					|| (enemy.GetPosition() - data.GetPosition()).sqrMagnitude > range * range)) return;
				var local = GameAccess.Instance(data.m_uid);
				if (local && local.GetComponent<Tameable>() is Tameable tame && tame.HaveRider()) return;
				var stored = CompanionState.Read(data);
				var current = GameAccess.ControlState(stored, GameAccess.IsSummon(data), GameAccess.SavedFollow(data), actor, actorName);
				if (WeightedFollowers && current.Controller != actor && command is not (TacticalOrder.Follow or TacticalOrder.Rally or TacticalOrder.Retreat)) return;
				if (IsTacticalFollower(data, current, actor) && (command != TacticalOrder.Attack || !current.IsPassive))
					targets.Add((data, stored, current, distance));
			}
		}

		private static bool IsAttackCandidate(ZDO data)
			=> data != null && data.GetOwner() != 0 && GameAccess.PlayerId(data) == 0L && !GameAccess.Tamed(data) && !data.GetBool(ZDOVars.s_dead, false);

		private static void ValidateTacticalApply(Tameable tame, ZDO data, CompanionState before, CompanionState next, TacticalPlan tactical)
		{
			var player = GameAccess.FindPlayer(tactical.Actor);
			if (!player || player.IsDead() || tame.HaveRider() && (tactical.Order is not (TacticalOrder.IronClimb or TacticalOrder.Rest)
				|| player.GetDoodadController() is not Sadle saddle || saddle.GetCharacter() != tame.GetComponent<Character>()))
				throw new InvalidOperationException("Follower or commanding player is unavailable.");
			var current = GameAccess.ControlState(before, next.IsSummon, GameAccess.SavedFollow(data), tactical.Actor, player.GetPlayerName());
			if (tactical.Order is TacticalOrder.PreventBreeding or TacticalOrder.AllowBreeding)
			{
				ValidateAbilityOrder(tame, data, player, tactical);
				return;
			}
			if (!IsTacticalFollower(data, current, tactical.Actor)
				&& !(tactical.Order==TacticalOrder.Rest && CanRestOutsideParty(data,current,tactical.Actor)) && !(tactical.Order == TacticalOrder.IronClimb
				&& BeastUtilities.CanClimb(data, current, tactical.Actor))) throw new InvalidOperationException("Tactical control changed.");
			if (IsAbilityOrder(tactical.Order))
			{
				ValidateAbilityOrder(tame, data, player, tactical);
				return;
			}
			float range = TacticalRange(player == Player.m_localPlayer ? Leadership.Level(player) : Leadership.Level(GameAccess.Data(player)), data, tactical.Actor);
			if ((player.transform.position - tame.transform.position).sqrMagnitude > range * range)
				throw new InvalidOperationException("The follower moved out of command range.");
			if (tactical.Order == TacticalOrder.Attack)
			{
				if (current.IsPassive) throw new InvalidOperationException("A passive follower cannot attack.");
				var target = AttackTarget(tame.GetComponent<Character>(), tactical.Target);
				if (!target || (target.transform.position - player.transform.position).sqrMagnitude > range * range)
					throw new InvalidOperationException("The attack target must be a loaded hostile creature in command range.");
			}
		}

		private static void ApplyTactical(Tameable tame, ZDO data, CompanionState before, CompanionState next, bool movement, TacticalPlan plan)
		{
			if (plan.Order is TacticalOrder.PreventBreeding or TacticalOrder.AllowBreeding)
			{
				data.Set(Beastmaster.BreedingPausedKey, plan.Order == TacticalOrder.PreventBreeding);
				return;
			}
			if (plan.Order == TacticalOrder.Forage)
			{
				data.Set(ForageSession, next.Revision);
				data.Set(ForageActor, Foraging(data) ? 0L : plan.Actor);
				WardenCargo.RememberCapacity(data);
				return;
			}
			if ((before.Owner != next.Owner || before.Borrower != next.Borrower) && Foraging(data)) data.Set(ForageActor, 0L);
			if (movement || before.Owner != next.Owner || before.Controller != next.Controller || before.Borrower != next.Borrower
				|| before.Mode != next.Mode || plan.Order != 0 && plan.Order is not (TacticalOrder.WardenRally or TacticalOrder.Trailblaze or TacticalOrder.IronClimb or TacticalOrder.Intimidate))
				LeadershipAbilities.ClearTacticalFocus(data);
			if (plan.Order == TacticalOrder.Follow || before.Controller != next.Controller || before.Owner != next.Owner || before.Borrower != next.Borrower)
			{
				LeadershipAbilities.ClearHold(data);
				ClearStaffGroundOrder(data);
			}
			if (plan.Order == 0)
			{
				if (movement || before.Owner != next.Owner || before.Borrower != next.Borrower)
				{
					ClearTacticalArrival(data);
					if (data.GetLong(StationKey, 0L) != 0L) data.Set(StationKey, 0L);
					if (data.GetLong(TacticExpiryKey, 0L) != 0L) data.Set(TacticExpiryKey, 0L);
				}
				else if (next.IsPassive && !before.IsPassive && (TacticalOrder)data.GetInt(TacticKey, 0) is TacticalOrder.Attack or TacticalOrder.PackHunt or TacticalOrder.Cripple)
					data.Set(TacticExpiryKey, 0L);
				return;
			}
			bool newStation = plan.Order == TacticalOrder.Hold && !IsStationed(data, plan.Actor);
			if (plan.Order == TacticalOrder.Hold)
			{
				ClearStaffGroundOrder(data);
				if (data.GetLong(GroundStationActor, 0L) != 0L) data.Set(GroundStationActor, 0L);
				data.Set(StationKey, plan.Actor);
			}
			else if (movement && data.GetLong(StationKey, 0L) != 0L) data.Set(StationKey, 0L);
			var ai = GameAccess.Monster(tame);
			if (ai && plan.Order is not (TacticalOrder.WardenRally or TacticalOrder.BloodScent or TacticalOrder.Trailblaze or TacticalOrder.Intimidate or TacticalOrder.IronClimb or TacticalOrder.TreasureHunter))
				BehaviorPatches.ClearTargets(ai);
			if (IsAbilityOrder(plan.Order))
			{
				if (NeedsIdle(AbilityOf(plan.Order))) ClearTacticalArrival(data);
				StartAbilityOrder(data, plan);
				return;
			}
			if (plan.Order == TacticalOrder.Attack || plan.Order == TacticalOrder.Retreat)
			{
				data.Set(TacticKey, (int)plan.Order);
				data.Set(TacticActorKey, plan.Actor);
				data.Set(TacticTargetKey, plan.Target);
				data.Set(TacticExpiryKey, Loyalty.Now + (plan.Order == TacticalOrder.Attack ? 20L : 8L));
			}
			else if (data.GetLong(TacticExpiryKey, 0L) != 0L) data.Set(TacticExpiryKey, 0L);
			ClearTacticalArrival(data);
			if (newStation) TrainTacticalDiscipline(data);
			else if (plan.Order is TacticalOrder.Rally or TacticalOrder.Retreat
				|| plan.Order == TacticalOrder.Follow && before.Controller != next.Controller)
				TrackTacticalArrival(tame, data, plan);
		}

		internal static bool TryActiveTactic(MonsterAI ai, ZDO data, out Character target)
		{
			target = null;
			if (!Tactics.Enabled || TacticEnd(data) == 0L) return false;
			long actor = data.GetLong(TacticActorKey, 0L);
			if (!Rules.CanGiveTacticalOrder(actor, CompanionState.Read(data, readNames: false), data.GetLong(StationKey, 0L))
				|| GameAccess.Tame(ai)?.HaveRider() == true) return false;
			var order = (TacticalOrder)data.GetInt(TacticKey, 0);
			if (order == TacticalOrder.Retreat) return true;
			if (order != TacticalOrder.Attack && order != TacticalOrder.PackHunt && order != TacticalOrder.Cripple) return false;
			if ((CombatMode)data.GetLong(CompanionState.CombatKey, 0L) == CombatMode.Passive) return false;
			target = AttackTarget(ai.GetComponent<Character>(), data.GetZDOID(TacticTargetKey));
			if (!target) return false;
			var player = GameAccess.FindPlayer(actor);
			float range = TacticalRange(player == Player.m_localPlayer ? Leadership.Level(player) : Leadership.Level(GameAccess.Data(player)), data, actor);
			return player && !player.IsDead() && (target.transform.position - player.transform.position).sqrMagnitude <= range * range
				&& (target.transform.position - ai.transform.position).sqrMagnitude <= range * range;
		}

		internal static Character DirectedEnemy(MonsterAI ai, ZDO data)
		{
			if (!ai || data == null || !CanUseAbilities || data.GetLong(CompanionState.AwaitingSlotKey) != 0L
				|| data.GetLong(CompanionState.LostKey) != 0L || CompanionFading.Blocking(data)) return null;
			if (LeadershipAbilities.EnrageRank(data) > 0) return LeadershipAbilities.EnrageMark(data);
			if (!CanAttackTactically || data.GetLong(CompanionState.CombatKey) == (long)CombatMode.Passive
				|| CompanionMood.Current(data) != CreatureMood.Normal || GameAccess.Tame(ai)?.HaveRider() == true) return null;
			var order = (TacticalOrder)data.GetInt(TacticKey);
			if (order is TacticalOrder.Cripple or TacticalOrder.PackHunt && TryActiveTactic(ai, data, out var tactic))
				return BehaviorPatches.IgnoresTarget(data, tactic) ? null : tactic;
			if (!Beastmaster.DirectedScent(data)) return null;
			var target = Beastmaster.ScentTargetFor(data);
			return BehaviorPatches.IsWildCombatTarget(target, GameAccess.Data(target)) && !BehaviorPatches.IgnoresTarget(data, target) ? target : null;
		}

		private static Character AttackTarget(Character attacker, ZDOID id)
		{
			var obj = id == ZDOID.None ? null : GameAccess.Instance(id);
			var target = obj ? obj.GetComponent<Character>() : null;
			return attacker && target != attacker && BehaviorPatches.IsWildCombatTarget(target, GameAccess.Data(target)) ? target : null;
		}
	}
}
