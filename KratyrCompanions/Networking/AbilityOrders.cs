using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionNetwork
	{
		private const string AbilityRpc = "KC_AbilityOrder_v1";
		private const string PocketsRpc = "KC_CollectPockets_v1";
		private static readonly int AbilityRankKey = "KratyrCompanions.ActiveAbilityRank".GetStableHashCode();
		private static readonly int AbilityPulseKey = "KratyrCompanions.AbilityPulse".GetStableHashCode();
		private static readonly int RestTrainedKey = "KratyrCompanions.RestTrained".GetStableHashCode();
		private static readonly int RestReadyKey = "KratyrCompanions.RestReady".GetStableHashCode();
		private static readonly int WorkReadyKey = "KratyrCompanions.WorkReady".GetStableHashCode();
		private static readonly int TrailReadyKey = "KratyrCompanions.TrailReady".GetStableHashCode();
		private static readonly int PackReadyKey = "KratyrCompanions.PackReady".GetStableHashCode();
		private static readonly int HaulReadyKey = "KratyrCompanions.HaulReady".GetStableHashCode();
		private static readonly int IntimidateReadyKey = "KratyrCompanions.IntimidateReady".GetStableHashCode();
		private static readonly int TrailUntilKey = "KratyrCompanions.TrailUntil".GetStableHashCode();
		private static readonly int TrailRankKey = "KratyrCompanions.TrailRank".GetStableHashCode();
		private static readonly int PackCastKey = "KratyrCompanions.PackCast".GetStableHashCode();
		internal const float RestRange = 18f, WorkRange = 18f;
		internal const int WorkCooldown = 30;
		private static bool remoteAbilities;
		private static string remoteForagePrefabs = "";
		internal static string ForagePrefabs => IsHost ? Plugin.Settings.ForagePrefabs.Value : remoteForagePrefabs;
		private static string remoteHaulPrefabs = "";
		internal static bool CanUseAbilities => IsReady && (IsHost ? Plugin.Settings.AbilitiesEnabled.Value : hasBounds && remoteAbilities);
		internal static string AbilityBlockReason => CanUseAbilities ? null
			: !IsHost && hostProtocolMismatch ? "Companions version mismatch"
			: !IsReady || !HasMovementSettings ? "Waiting for host ability settings" : "Abilities disabled by the host";
		internal static string HaulPrefabs => IsHost ? Plugin.Settings.HaulItemPrefabs.Value : remoteHaulPrefabs;

		private static bool IsAbilityOrder(TacticalOrder order) => order >= TacticalOrder.Rest && order <= TacticalOrder.AllowBreeding;
		private static CompanionAbility AbilityOf(TacticalOrder order) => order switch
		{
			TacticalOrder.PreventBreeding or TacticalOrder.AllowBreeding => CompanionAbility.PreventBreeding,
			TacticalOrder.Forage => CompanionAbility.Forage, TacticalOrder.WardenRally => CompanionAbility.Rally, TacticalOrder.BloodScent => CompanionAbility.BloodScent,
			TacticalOrder.Cripple => CompanionAbility.Cripple,
			TacticalOrder.Rest => CompanionAbility.Rest, TacticalOrder.WorkDetail => CompanionAbility.WorkDetail,
			TacticalOrder.Trailblaze => CompanionAbility.Trailblaze, TacticalOrder.PackHunt => CompanionAbility.PackHunt,
			TacticalOrder.Haul => CompanionAbility.Haul, TacticalOrder.Stockpile => CompanionAbility.Stockpile,
			TacticalOrder.TreasureHunter => CompanionAbility.TreasureHunter, TacticalOrder.IronClimb => CompanionAbility.IronClimb, _ => CompanionAbility.Intimidate
		};
		private static TacticalOrder OrderFor(CompanionAbility ability) => ability switch
		{
			CompanionAbility.PreventBreeding => TacticalOrder.PreventBreeding,
			CompanionAbility.Forage => TacticalOrder.Forage, CompanionAbility.Rally => TacticalOrder.WardenRally, CompanionAbility.BloodScent => TacticalOrder.BloodScent,
			CompanionAbility.Cripple => TacticalOrder.Cripple,
			CompanionAbility.Rest => TacticalOrder.Rest, CompanionAbility.WorkDetail => TacticalOrder.WorkDetail,
			CompanionAbility.Trailblaze => TacticalOrder.Trailblaze, CompanionAbility.PackHunt => TacticalOrder.PackHunt,
			CompanionAbility.Haul => TacticalOrder.Haul, CompanionAbility.Stockpile => TacticalOrder.Stockpile,
			CompanionAbility.TreasureHunter => TacticalOrder.TreasureHunter, CompanionAbility.IronClimb => TacticalOrder.IronClimb, _ => TacticalOrder.Intimidate
		};
		private static int CooldownKey(CompanionAbility ability) => ability switch
		{
			CompanionAbility.Rally => Warden.RallyReady, CompanionAbility.Cripple => Beastmaster.CrippleReady, CompanionAbility.BloodScent => Beastmaster.ScentReady,
			CompanionAbility.Conditioning => Beastmaster.ConditionReady, CompanionAbility.Rest => RestReadyKey, CompanionAbility.WorkDetail => WorkReadyKey,
			CompanionAbility.Trailblaze => TrailReadyKey, CompanionAbility.PackHunt => PackReadyKey,
			CompanionAbility.TreasureHunter => BeastUtilities.TreasureReady, CompanionAbility.IronClimb => BeastUtilities.ClimbReady,
			CompanionAbility.Haul => HaulReadyKey, CompanionAbility.Stockpile => "KratyrCompanions.StockpileReady".GetStableHashCode(), _ => IntimidateReadyKey
		};
		internal static int AbilityCooldown(CompanionAbility ability, int rank) => ability switch
		{
			CompanionAbility.Rally => AbilityProgression.RallyCooldown(rank), CompanionAbility.Cripple => AbilityProgression.CrippleCooldown(rank),
			CompanionAbility.BloodScent => AbilityProgression.BloodScentCooldown(rank),
			CompanionAbility.Conditioning => AbilityProgression.ConditioningCooldown(rank),
			CompanionAbility.Rest => AbilityProgression.RestCooldown(rank), CompanionAbility.WorkDetail => WorkCooldown, CompanionAbility.Trailblaze => 60,
			CompanionAbility.Forage or CompanionAbility.PreventBreeding => 0, CompanionAbility.PackHunt => 40, CompanionAbility.Haul => 25, CompanionAbility.Stockpile => 25,
			CompanionAbility.TreasureHunter or CompanionAbility.IronClimb => AbilityProgression.BeastUtilityCooldown(rank), _ => 75
		};
		internal static int CastCooldown(CompanionAbility ability, int rank, ZDO caster)
		{
			int seconds = AbilityCooldown(ability, rank);
			if (Warden.Labor(ability)) return Mathf.RoundToInt(seconds * SubclassProgress.Factor(caster, Subclass.Industrialist, -.05f));
			return Beastmaster.Hunting(ability) ? AbilityProgression.HuntCooldown(seconds, ability == CompanionAbility.PackHunt ? 1 : 60, SubclassProgress.Strength(caster, Subclass.Huntmaster)) : seconds;
		}
		internal static bool NeedsIdle(CompanionAbility ability) => ability is CompanionAbility.Rest or CompanionAbility.WorkDetail or CompanionAbility.Haul or CompanionAbility.Stockpile;
		internal static bool NeedsEnemy(CompanionAbility ability) => ability is CompanionAbility.Cripple or CompanionAbility.PackHunt or CompanionAbility.Intimidate;
		internal static bool HasActiveAbilityOrder(ZDO data)
		{
			return (TacticalOrder)data.GetInt(TacticKey, 0) is TacticalOrder.Rest or TacticalOrder.WorkDetail or TacticalOrder.Haul or TacticalOrder.Stockpile or TacticalOrder.TreasureHunter
				&& TacticEnd(data) > 0L;
		}

		internal static int AbilityRemaining(ZDO data, CompanionAbility ability)
			=> ability is CompanionAbility.Forage or CompanionAbility.PreventBreeding ? 0 : (int)CompanionDeadlines.CooldownRemaining(data, CooldownKey(ability), Loyalty.Now, AbilityCooldown(ability, 1));

		internal static bool AbilityApplies(CompanionAbility ability, CompanionKind kind) =>
			CompanionAbilities.Kind(ability) == kind || ability == CompanionAbility.Haul && kind == CompanionKind.Construct;
		internal static bool TaskApplies(TacticalOrder order, CompanionKind kind) => !IsAbilityOrder(order) || AbilityApplies(AbilityOf(order), kind);

		internal static long TacticEnd(ZDO data)
		{
			var order = (TacticalOrder)data.GetInt(TacticKey);
			if (order == TacticalOrder.Forage) return 0L; // Old timed jobs expire without enabling a permanent preference.
			if (IsAbilityOrder(order) && data.GetLong(TacticExpiryKey) > 0 && !TaskApplies(order, Specializations.Classify(data)))
			{
				if (data.IsOwner()) data.Set(TacticExpiryKey, 0L);
				return 0L;
			}
			int rank = data.GetInt(AbilityRankKey, 1);
			long duration = order switch
			{
				TacticalOrder.Rest => AbilityProgression.RestDuration(rank), TacticalOrder.Haul => AbilityProgression.HaulDuration(rank),
				TacticalOrder.TreasureHunter => AbilityProgression.BeastUtilityDuration(rank),
				TacticalOrder.WorkDetail => AbilityProgression.WorkDuration(rank), TacticalOrder.PackHunt => 15L,
				TacticalOrder.Retreat => 8L, TacticalOrder.Cripple or TacticalOrder.Attack or TacticalOrder.Stockpile => 20L, _ => 0L
			};
			if (Warden.Labor(AbilityOf(order))) duration = (long)Math.Round(duration * (double)data.GetFloat(Warden.WorkSpeed, 1f));
			return CompanionDeadlines.ActiveEnd(data, TacticExpiryKey, Loyalty.Now, duration, Loyalty.LastUpdate(data));
		}
		internal static void RepairTimedOrders(ZDO data)
		{
			TacticEnd(data);
			TrailRank(data);
		}

		internal static float OrderRange(CompanionAbility ability, long actor, float customRange = 0f)
		{
			float range = customRange > 0f ? customRange : ability == CompanionAbility.Rest ? RestRange : WorkRange;
			return Beastmaster.Explorer(ability) ? range * (1f + .1f * Beastmaster.Strength(actor, Subclass.Ranger)) : range;
		}

		private static readonly int ForageActor = "KC.Forage.Actor".GetStableHashCode();
		private static readonly int ForageSession = "KC.Forage.Session".GetStableHashCode();
		internal static bool Foraging(ZDO data) => data != null && data.GetLong(ForageActor) != 0;
		internal static float ForageReach(long actor, int radius)
			=> OrderRange(CompanionAbility.Forage, actor, radius + 4f);

		// Forage is a preference. It never occupies a tactical order slot or owns a combat target.
		internal static bool CanGather(ZDO data, long actor) =>
			actor != 0 && data.GetLong(CompanionState.ControllerKey) == actor && CanUseAbilities
			&& !BehaviorPatches.HasRecentThreat(data) && !LeadershipAbilities.HasDirective(data)
			&& !HasStationOrder(data) && !StaffGroundActive(data) && !CompanionActivity.SleepRequested(data)
			&& !LeadershipAbilities.Holding(data) && LeadershipAbilities.EnrageRank(data) == 0
			&& (data.GetLong(TacticExpiryKey) <= Loyalty.Now || TacticEnd(data) == 0L)
			&& FollowerRetreat.Current(data,Loyalty.Now) == RetreatReason.None && CompanionMood.Current(data) == CreatureMood.Normal;

		internal static bool ValidHarvest(ZDO worker, long actor, long session, Vector3 plant)
		{
			if (worker.GetLong(ForageActor) != actor || worker.GetLong(ForageSession) != session || !CanGather(worker, actor)) return false;
			var player = GameAccess.FindPlayer(actor);
			if (player && (player.IsDead() || player.IsTeleporting())) return false;
			var handler = Specializations.PlayerRecord(actor);
			int rank = CompanionAbilities.Rank(handler, CompanionAbility.Forage);
			if (rank <= 0 || !WardenCargo.CanCollect(worker)) return false;
			var pos = player ? player.transform.position : handler.GetPosition();
			int radius=SpeciesPerks.Radius(worker,rank);
			float range = ForageReach(actor, radius);
			return (plant - pos).sqrMagnitude <= range * range
				&& AbilityFollower(worker, actor, GameAccess.PlayerName(actor, ""), CompanionAbility.Forage, pos, continuing: true,
					customRange: radius + 4f);
		}

		internal static bool TryForage(MonsterAI ai, ZDO data, float dt)
		{
			long actor = data.GetLong(ForageActor);
			return actor != 0 && WardenCargo.Gather(ai, data, actor, dt, data.GetLong(ForageSession));
		}

		internal static bool AbilityFollower(ZDO data, long actor, string actorName, CompanionAbility ability, Vector3 position, bool continuing = false, float customRange = 0f)
		{
			float range = OrderRange(ability, actor, customRange);
			bool riddenRest = ability==CompanionAbility.Rest && data.GetLong(ZDOVars.s_user)!=0;
			if (riddenRest && !RiderCanCommand(data,actor)) return false;
			if (ability == CompanionAbility.PreventBreeding)
			{
				if (actor == 0 || !Beastmaster.Beast(data) || !GameAccess.Eligible(data) || data.GetBool(ZDOVars.s_dead) || CompanionFading.Blocking(data)
					|| !RiderCanCommand(data,actor) || (data.GetPosition() - position).sqrMagnitude > WorkRange * WorkRange) return false;
				var keeper = GameAccess.ControlState(CompanionState.Read(data, readNames: false), false, GameAccess.SavedFollow(data), actor, actorName);
				return !keeper.Lost && !keeper.AwaitingSlot && keeper.CanControl(actor) && (keeper.Owner == actor || keeper.Borrower == actor || keeper.Controller == actor);
			}
			if (ability == CompanionAbility.Forage && (data.GetLong(CompanionState.OwnerKey) == 0 || data.GetLong(CompanionState.ControllerKey) != actor)) return false;
			if (ability == CompanionAbility.Haul && Construct.Valid(data))
			{
				var construct = Construct.State(data);
				return construct.Controller == actor && construct.CanControl(actor) && ConstructPockets.Tier(data) > 0
					&& !data.GetBool(ZDOVars.s_dead, false) && !LeadershipAbilities.Holding(data) && LeadershipAbilities.EnrageRank(data) == 0
					&& !BehaviorPatches.HasRecentThreat(data) && (continuing || !HasActiveAbilityOrder(data))
					&& (data.GetPosition() - position).sqrMagnitude <= range * range;
			}
			if (!GameAccess.Tamed(data) || data.GetBool(ZDOVars.s_dead, false) || !GameAccess.Eligible(data)
				|| (data.GetPosition() - position).sqrMagnitude > range * range || NeedsIdle(ability) && BehaviorPatches.HasRecentThreat(data)
				|| (ability != CompanionAbility.Rest && LeadershipAbilities.Holding(data))
				|| LeadershipAbilities.EnrageRank(data) > 0 || CompanionMood.Current(data) != CreatureMood.Normal
				|| !AbilityApplies(ability, Specializations.Classify(data))) return false;
			var state = GameAccess.ControlState(CompanionState.Read(data, readNames: false), false, GameAccess.SavedFollow(data), actor, actorName);
			return (!NeedsEnemy(ability) || CanAttackTactically && !state.IsPassive)
				&& (!NeedsIdle(ability) || continuing || !HasActiveAbilityOrder(data))
				&& (ability != CompanionAbility.WorkDetail || customRange <= 0f || state.Controller == actor)
				&& (IsTacticalFollower(data, state, actor) || ability == CompanionAbility.Rest && CanRestOutsideParty(data,state,actor)
					|| ability == CompanionAbility.IronClimb && BeastUtilities.CanClimb(data, state, actor));
		}

		internal static bool Resting(ZDO data) => RestRemaining(data) > 0;
		internal static long RestRemaining(ZDO data)
			=> data != null && (TacticalOrder)data.GetInt(TacticKey, 0) == TacticalOrder.Rest
				&& CanUseAbilities && GameAccess.Tamed(data) && !data.GetBool(ZDOVars.s_dead, false) && !CompanionFading.Blocking(data)
				? Math.Max(0L, TacticEnd(data) - Loyalty.Now)
				: 0L;

		internal static void StopHauling(ZDO data)
		{
			if ((TacticalOrder)data.GetInt(TacticKey, 0) == TacticalOrder.Haul && HasActiveAbilityOrder(data))
				data.Set(TacticExpiryKey, 0L);
		}

		internal static string PocketsBlock(Player player, ZDO data, ZDOID marked)
		{
			if (!CanUseAbilities) return AbilityBlockReason;
			long actor = player.GetPlayerID();
			if (!AbilityFollower(data, actor, player.GetPlayerName(), CompanionAbility.Haul, player.transform.position))
				return "An idle golem must be following you within 18 m.";
			int remaining = AbilityRemaining(data, CompanionAbility.Haul);
			if (remaining > 0) return $"Ready in {remaining}s";
			if (!WardenCargo.CanCollect(data)) return "Pockets are full.";
			if (marked == ZDOID.None && WardenCargo.PickupSettings(data).Mode == WardenCargo.PickupMode.Marked) return "Mark an item with the Command Staff first.";
			return null;
		}

		internal static void RequestPockets(ZDOID id, ZDOID marked)
		{
			var player = Player.m_localPlayer;
			if (!player || !CanUseAbilities) return;
			if (IsHost) CollectPockets(0L, GameAccess.Data(player), player.GetPlayerName(), id, marked);
			else if (ZNet.instance.GetServerPeer() is ZNetPeer host) registered.InvokeRoutedRPC(host.m_uid, PocketsRpc, id, marked);
		}

		private static void ReceivePockets(long sender, ZDOID id, ZDOID marked)
		{
			if (!IsHost || ZNet.instance.GetPeer(sender) is not ZNetPeer peer || !peer.IsReady()) return;
			var player = ZDOMan.instance.GetZDO(peer.m_characterID);
			if (player?.GetOwner() == sender) CollectPockets(sender, player, peer.m_playerName, id, marked);
		}

		private static void CollectPockets(long sender, ZDO player, string name, ZDOID id, ZDOID marked)
		{
			if (!CanUseAbilities || !BeginCommand(sender) || player == null || player.GetBool(ZDOVars.s_dead, false)) return;
			var data = ZDOMan.instance.GetZDO(id);
			long actor = GameAccess.PlayerId(player);
			int tier = ConstructPockets.Tier(data);
			if (actor == 0L || !Construct.Valid(data) || tier == 0 || !AbilityFollower(data, actor, name, CompanionAbility.Haul, player.GetPosition())
				|| AbilityRemaining(data, CompanionAbility.Haul) > 0 || !WardenCargo.CanCollect(data) || HasPendingCommand(id)
				|| RecallNetwork.TargetBusy(id)
				|| marked != ZDOID.None && !WardenCargo.CanMark(ZDOMan.instance.GetZDO(marked), player.GetPosition(), actor)
				|| marked == ZDOID.None && WardenCargo.PickupSettings(data).Mode == WardenCargo.PickupMode.Marked)
			{ Reply(sender, "The golem or marked item is unavailable."); return; }
			var state = Construct.State(data);
			var next = state;
			next.Revision++;
			try
			{
				var plan = new TacticalPlan(TacticalOrder.Haul, actor, marked, tier);
				if (Dispatch(id, data, state, state, next, false, sender, Construct.DisplayName(data) + " is collecting items.", tactical: plan)) return;
			}
			catch (InvalidOperationException error) { Plugin.Log.LogDebug(error.Message); }
			Reply(sender, "Could not start collection. Move closer and try again.");
		}

		internal static void RequestAbility(CompanionAbility ability, ZDOID target, ZDOID worker = default)
		{
			if (!CompanionAbilities.OverLimitAbility(ability) && BlockLocalOrder()) return;
			var player = Player.m_localPlayer;
			if (!player || !CanUseAbilities || CompanionAbilities.IsPassive(ability) || CompanionAbilities.LocalRank(ability) == 0) return;
			if (ability == CompanionAbility.Conditioning) { BeastConditioning.Request(player, worker == ZDOID.None ? target : worker); return; }
			if (CompanionAbilities.ConstructOrder(ability))
			{
				Construct.Find(target)?.RequestOperation(player, ability);
				return;
			}
			if (ability == CompanionAbility.Tinker) { ConstructWorkbench.OpenTinker(player); return; }
			if (ability == CompanionAbility.ReclaimGolem)
			{
				Construct.Reclaim(player,Construct.Find(target));
				return;
			}
			if (ability == CompanionAbility.Repair)
			{
				var construct = Construct.Find(target);
				if (construct) construct.StartRepair(player);
				return;
			}
			if (CompanionAbilities.IsLeadership(ability)) { LeadershipAbilities.RequestOrder(ability, target); return; }
			if (ability == CompanionAbility.Sustain) { SummonLifetime.RequestRestSustain(); return; }
			if (CompanionAbilities.Kind(ability) == CompanionKind.Summon) { SummonActions.RequestSummonerSpell(ability, target); return; }
			int handTier = 0;
			long request = ability == CompanionAbility.Rations ? WardenRations.NewRequest(out handTier) : 0L;
			if (IsHost) HandleAbility(0L, GameAccess.Data(player), player.GetPlayerName(), ability, target, worker, rationRequest: request, handTier: handTier);
			else if (ZNet.instance.GetServerPeer() is ZNetPeer server)
			{
				var packet = new ZPackage();
				packet.Write(Protocol); packet.Write((int)ability); packet.Write(target); packet.Write(worker);
				if (ability == CompanionAbility.Rations) { packet.Write(request); packet.Write(handTier); }
				registered.InvokeRoutedRPC(server.m_uid, AbilityRpc, packet);
			}
		}

		private static void ReceiveAbility(long sender, ZPackage packet)
		{
			if (!IsHost || !CanUseAbilities || packet == null || packet.Size() is not (32 or 44) || packet.ReadInt() != Protocol) return;
			var peer = ZNet.instance.GetPeer(sender);
			var ability = (CompanionAbility)packet.ReadInt();
			if (peer == null || (uint)ability >= (uint)CompanionAbilities.All.Length || CompanionAbilities.IsLeadership(ability)
				|| CompanionAbilities.Kind(ability) is CompanionKind.Summon or CompanionKind.Construct) return;
			bool rations = ability == CompanionAbility.Rations;
			if (packet.Size() != (rations ? 44 : 32)) return;
			var player = ZDOMan.instance.GetZDO(peer.m_characterID);
			if ((rations || CompanionAbilities.GolemOrder(ability) || ability == CompanionAbility.RevivalDuty) && (!peer.IsReady() || player?.GetOwner() != sender)) return;
			HandleAbility(sender, player, peer.m_playerName, ability, packet.ReadZDOID(), packet.ReadZDOID(),
				rationRequest: rations ? packet.ReadLong() : 0L, handTier: rations ? packet.ReadInt() : 0);
		}

		private static void HandleAbility(long sender, ZDO player, string name, CompanionAbility ability, ZDOID target, ZDOID worker,
			ZDOID[] workers = null, ZDOID[] workQueue = null, long rationRequest = 0L, int handTier = 0)
		{
			if (!BeginCommand(sender) || player == null || player.GetBool(ZDOVars.s_dead, false)) return;
			long actor = GameAccess.PlayerId(player);
			int rank = CompanionAbilities.Rank(player, ability);
			if (actor == 0L || rank == 0) { Reply(sender, "Unlock this ability from the Player tab."); return; }
			if (BlockOrderFor(player,sender)) return;
			if (ability == CompanionAbility.Conditioning) return; // Paid locally when the beast is simulated by the caster.
			if (CompanionAbilities.GolemOrder(ability))
			{
				var id = workers is { Length: > 0 } ? workers[0] : worker == ZDOID.None ? target : worker;
				string problem = GolemDuty.Dispatch(sender == 0 ? ZNet.GetUID() : sender, player, ZDOMan.instance.GetZDO(id), ability);
				if (problem != null) Reply(sender, problem);
				return;
			}
			if (ability == CompanionAbility.RevivalDuty)
			{
				string blocked = WardenRevivalDuty.Dispatch(player, target, worker, workers);
				if (blocked != null) Reply(sender, blocked);
				return;
			}
			Vector3 position = player.GetPosition();
			int leadership = sender == 0L ? Leadership.Level(Player.m_localPlayer) : Leadership.Level(player);
			if (ability == CompanionAbility.Rations)
			{
				if (!WardenRations.AcceptRequest(sender, rationRequest)) return;
				string problem = null;
				foreach (var id in workers ?? new[] { worker == ZDOID.None ? target : worker })
				{
					var data = ZDOMan.instance.GetZDO(id);
					float range = CommandRangeFor(leadership, data, actor);
					string blocked = WardenRations.Dispatch(player, data, actor, rank, range, handTier: handTier, request: rationRequest);
					if (blocked == null) return;
					problem ??= blocked;
				}
				Reply(sender, problem ?? "Choose a tamed enemy.");
				return;
			}
			bool breeding = ability == CompanionAbility.PreventBreeding;
			if (breeding && workers == null && worker == ZDOID.None)
			{
				if (target == ZDOID.None) { Reply(sender, "Aim at a beast or mark your party first."); return; }
				worker = target;
			}
			bool working = ability == CompanionAbility.WorkDetail;
			if (ability == CompanionAbility.IronClimb && worker == ZDOID.None && target != ZDOID.None) worker = target;
			bool staffWork = working && workQueue != null;
			var staffTargets = staffWork ? FilterWorkTargets(workQueue, rank, actor, position, CommandRangeFor(leadership)) : null;
			if (staffWork && staffTargets.Count == 0) { Reply(sender, "Mark an accessible tree, log, or ore deposit within command range."); return; }
			bool stockpiling = ability == CompanionAbility.Stockpile;
			var chest = stockpiling ? ZDOMan.instance.GetZDO(target) : null;
			if (stockpiling && !WardenCargo.CanStockpile(chest, position, actor))
			{ Reply(sender, "Aim at an accessible, closed chest within 18 m."); return; }
			var marked = ability == CompanionAbility.Haul && target != ZDOID.None ? ZDOMan.instance.GetZDO(target) : null;
			var haulMarks = ability == CompanionAbility.Haul && workQueue is { Length: > 0 }
				? Array.FindAll(workQueue, id => WardenCargo.CanMark(ZDOMan.instance.GetZDO(id), position, actor)) : null;
			if (haulMarks != null)
			{
				if (haulMarks.Length == 0) { Reply(sender, "No marked drops are available for Haul."); return; }
				target = haulMarks[0];
				marked = ZDOMan.instance.GetZDO(target);
			}
			if (ability == CompanionAbility.Haul && target != ZDOID.None && !WardenCargo.CanMark(marked, position, actor))
			{ Reply(sender, "The marked drop is no longer available for Haul."); return; }
			var resource = working ? ZDOMan.instance.GetZDO(target) : null;
			if (working && !staffWork && !AbilityWork.InWorkRange(resource, position, WorkRange))
			{ Reply(sender, "Aim at a live tree or ore deposit within 18 m."); return; }
			bool markedEnemies = StaffEnemies.Supports(ability) && workQueue is { Length: > 0 };
			bool enemyAbility = NeedsEnemy(ability) || ability == CompanionAbility.BloodScent && target != ZDOID.None;
			var enemy = enemyAbility ? ZDOMan.instance.GetZDO(target) : null;
			if (ability == CompanionAbility.BloodScent && enemyAbility && !CanAttackTactically)
			{ Reply(sender, "Host disabled attack orders."); return; }
			if (enemyAbility && !markedEnemies && (!IsAttackCandidate(enemy) || (enemy.GetPosition() - position).sqrMagnitude > WorkRange * WorkRange))
			{ Reply(sender, "Aim at a living hostile creature within 18 m."); return; }

			var batch = new FollowerOrder
			{
				Requester = sender,
				Label = ability == CompanionAbility.Rest ? "resting" : $"assigned to {CompanionAbilities.Name(ability)}",
				OnConfirmed = breeding || ability == CompanionAbility.Forage ? null : () => AwardAbilityExperience(actor, CompanionAbilities.Kind(ability), specialty: SubclassProgress.Specialty(ability))
			};
			batch.OnConfirmed += () => Chronicle.Cast(actor, ability, batch.Updated);
			if (ability == CompanionAbility.Rally) batch.OnApplied = id => Warden.Rally(id, actor, rank);
			var intimidateTargets = ability == CompanionAbility.Intimidate ? new Dictionary<ZDOID, ZDOID>() : null;
			if (intimidateTargets != null) batch.OnApplied = id => AbilityEffects.Intimidate(registered, id, intimidateTargets[id], rank);
			var plan = new TacticalPlan(OrderFor(ability), actor, target, rank, ability == CompanionAbility.PackHunt ? DateTime.UtcNow.Ticks : 0L, haulMarks);
			if (GameAccess.Objects is not { } world) return;
			ZDO nearest = null;
			var nearestPlan = plan;
			float best = float.PositiveInfinity;
			var claimedWork = staffWork ? new HashSet<ZDOID>() : null;
			var acceptedWork = staffWork ? new HashSet<ZDOID>() : null;
			if (staffWork) batch.OnConfirmed += () => WorkAccepted(sender, acceptedWork);
			var pack = ability == CompanionAbility.PackHunt ? new System.Collections.Generic.List<ZDO>() : null;
			var forageGroup = ability == CompanionAbility.Forage && workers is { Length: > 0 } ? new List<ZDO>() : null;
			var breedingGroup = breeding ? new List<ZDO>() : null;
			IEnumerable<ZDO> candidates = breeding ? Array.ConvertAll(workers ?? new[] { worker }, id => ZDOMan.instance.GetZDO(id)) : RosterIndex.Entries(world);
			foreach (var data in candidates)
			{
				if (data == null) continue;
				if (worker != ZDOID.None && ability != CompanionAbility.PackHunt && data.m_uid != worker) continue;
				if (workers is { Length: > 0 } && Array.IndexOf(workers, data.m_uid) < 0) continue;
				float customRange = staffWork ? CommandRangeFor(leadership, data, actor) : 0f;
				if (!AbilityFollower(data, actor, name, ability, position, customRange: customRange) || AbilityRemaining(data, ability) > 0
					|| HasPendingCommand(data.m_uid) || RecallNetwork.TargetBusy(data.m_uid)) continue;
				var instance = GameAccess.Instance(data.m_uid);
				if (NeedsIdle(ability) && instance && instance.GetComponent<Tameable>() is Tameable tame && !Idle(tame,ability==CompanionAbility.Rest)) continue;
				if (breeding) { breedingGroup.Add(data); continue; }
				if (staffWork)
				{
					var queue = WorkFor(data, staffTargets, claimedWork, rank);
					if (queue.Length > 0 && Order(data, new TacticalPlan(TacticalOrder.WorkDetail, actor, queue[0], rank, workQueue: queue)))
					{
						claimedWork.Add(queue[0]);
						acceptedWork.UnionWith(queue);
					}
					continue;
				}
				if (working && !AbilityWork.CanWork(data, resource, rank) || ability == CompanionAbility.Haul && !WardenCargo.CanCollect(data)) continue;
				if (stockpiling && (WardenCargo.Count(data) == 0 || !WardenCargo.CanView(data, actor))) continue;
				var orderPlan = plan;
				var chosen = enemy;
				if (markedEnemies)
				{
					chosen = StaffEnemies.Nearest(workQueue, ability, position, data);
					if (chosen == null || ability == CompanionAbility.BloodScent && data.GetLong(CompanionState.CombatKey) == (long)CombatMode.Passive) continue;
					orderPlan = new TacticalPlan(plan.Order, actor, chosen.m_uid, rank, plan.Stamp);
				}
				else if (enemy != null && !StaffEnemies.InReach(data.GetPosition(), enemy.GetPosition())) continue;
				if (forageGroup != null) { forageGroup.Add(data); continue; }
				if (pack != null) { pack.Add(data); continue; }
				if (ability is CompanionAbility.Rest or CompanionAbility.Trailblaze || workers is { Length: > 0 }) { Order(data, orderPlan); continue; }
				float distance = (data.GetPosition() - (working ? resource.GetPosition() : (chest ?? chosen ?? marked)?.GetPosition() ?? position)).sqrMagnitude;
				if (distance < best) { best = distance; nearest = data; nearestPlan = orderPlan; }
			}
			if (pack?.Count >= 2 && (worker == ZDOID.None || pack.Exists(data => data.m_uid == worker)))
			{
				var shared = markedEnemies ? StaffEnemies.PackTarget(workQueue, position, pack) : enemy;
				if (shared != null)
					foreach (var beast in pack)
						if ((!markedEnemies || !BehaviorPatches.IgnoresTarget(beast, shared.GetPrefab())) && StaffEnemies.InReach(beast.GetPosition(), shared.GetPosition()))
							Order(beast, new TacticalPlan(plan.Order, actor, shared.m_uid, rank, plan.Stamp));
			}
			if (breeding && breedingGroup.Count > 0)
			{
				bool prevent = breedingGroup.Exists(beast => !Beastmaster.BreedingPaused(beast));
				var setting = new TacticalPlan(prevent ? TacticalOrder.PreventBreeding : TacticalOrder.AllowBreeding, actor, ZDOID.None, rank);
				batch.Label = prevent ? "set to prevent breeding" : "allowed to breed";
				foreach (var beast in breedingGroup)
					if (Beastmaster.BreedingPaused(beast) != prevent) Order(beast, setting);
			}
			if (forageGroup != null)
			{
				bool enable = forageGroup.Exists(data => !Foraging(data));
				batch.Label = enable ? "enabled Forage" : "disabled Forage";
				foreach (var beast in forageGroup)
					if (Foraging(beast) != enable) Order(beast, plan);
			}
			if (nearest != null)
			{
				if (ability == CompanionAbility.Forage) batch.Label = Foraging(nearest) ? "disabled Forage" : "enabled Forage";
				Order(nearest, nearestPlan);
			}
			batch.Dispatched = true;
			if (batch.Waiting == 0 && batch.Failed == 0)
				Reply(sender, pack != null ? "Pack Hunt needs two available beasts." : $"No follower is ready for {CompanionAbilities.Name(ability)}.");
			else if (batch.Waiting == 0) ReportFollowerOrder(batch);

			bool Order(ZDO data, TacticalPlan orderPlan)
			{
				var stored = CompanionState.Read(data);
				var next = stored;
				next.Revision++;
				if (intimidateTargets != null) intimidateTargets[data.m_uid] = orderPlan.Target;
				batch.Waiting++;
				try { if (Dispatch(data.m_uid, data, stored, stored, next, false, sender, "", order: batch, tactical: orderPlan)) return true; }
				catch (Exception ex) { Plugin.Log.LogDebug("Ability order skipped. " + ex.Message); }
				batch.Waiting--;
				batch.Failed++;
				return false;
			}
		}

		private static void ValidateAbilityOrder(Tameable tame, ZDO data, Player player, TacticalPlan plan)
		{
			var ability = AbilityOf(plan.Order);
			float customRange = ability == CompanionAbility.WorkDetail && plan.WorkQueue != null ? StaffWorkRange(player, data, plan.Actor) : 0f;
			if (!CanUseAbilities || plan.Rank < 1 || AbilityRemaining(data, ability) > 0 || NeedsIdle(ability) && !Construct.Valid(data) && !Idle(tame,ability==CompanionAbility.Rest)
				|| !AbilityFollower(data, plan.Actor, player.GetPlayerName(), ability, player.transform.position, customRange: customRange))
				throw new InvalidOperationException("Follower is no longer ready for the ability.");
			if (ability == CompanionAbility.WorkDetail && !AbilityWork.TryTarget(data, plan.Target, plan.Actor, player.transform.position, plan.Rank,
				out _, customRange > 0f ? customRange : WorkRange))
				throw new InvalidOperationException("The marked resource cannot be worked from here.");
			if (ability == CompanionAbility.Haul && (!WardenCargo.CanCollect(data) || plan.Target != ZDOID.None
				&& !WardenCargo.CanMark(ZDOMan.instance.GetZDO(plan.Target), player.transform.position, plan.Actor)))
				throw new InvalidOperationException("The follower has no cargo space or the marked drop is unavailable.");
			if (ability == CompanionAbility.Stockpile && (WardenCargo.Count(data) == 0 || !WardenCargo.CanView(data, plan.Actor)
				|| !WardenCargo.CanStockpile(ZDOMan.instance.GetZDO(plan.Target), player.transform.position, plan.Actor)))
				throw new InvalidOperationException("The worker or chest is unavailable.");
			if (NeedsEnemy(ability) || ability == CompanionAbility.BloodScent && plan.Target != ZDOID.None)
			{
				var enemy = AttackTarget(tame.GetComponent<Character>(), plan.Target);
				if (!CanAttackTactically || !enemy || BehaviorPatches.IgnoresTarget(data, enemy) || data.GetLong(CompanionState.CombatKey) == (long)CombatMode.Passive || ability == CompanionAbility.Intimidate && enemy.IsBoss()
					|| (enemy.transform.position - player.transform.position).sqrMagnitude > WorkRange * WorkRange
					|| (enemy.transform.position - tame.transform.position).sqrMagnitude > WorkRange * WorkRange)
					throw new InvalidOperationException("The marked enemy is no longer available.");
			}
		}

		private static bool CanRestOutsideParty(ZDO data,CompanionState state,long actor) =>
			(data.GetLong(ZDOVars.s_user)!=0
				? RiderCanCommand(data,actor) && state.CanControl(actor) && (state.Owner==actor || state.Borrower==actor) && !state.AwaitingSlot
				: Rules.CanRestParked(actor,state) && !HasStationOrder(data))
			&& !CompanionFading.Blocking(data) && !Loyalty.BondBroken(data) && !Loyalty.RefusesFollow(data);

		private static bool StationaryMount(MonsterAI ai,Character body) =>
			body && body.IsOnGround() && !body.IsSwimming() && !body.InAttack()
			&& body.GetVelocity().sqrMagnitude<.04f && KratyrTamingIntegration.RiderControl?.Invoke(ai)!=2;

		internal static bool Idle(Tameable tame, bool allowMountedRest=false)
		{
			if (!tame) return false;
			if (tame.HaveRider() && (!allowMountedRest || !StationaryMount(GameAccess.Monster(tame),tame.GetComponent<Character>()))) return false;
			var ai = GameAccess.Monster(tame);
			if (!ai) return false;
			var target = ai.GetTargetCreature();
			return !target || target.IsDead();
		}

		private static void StartAbilityOrder(ZDO data, TacticalPlan plan)
		{
			long now = Loyalty.Now;
			var ability = AbilityOf(plan.Order);
			int cooldown = CastCooldown(ability, plan.Rank, Specializations.PlayerRecord(plan.Actor));
			int floor = ability switch
			{
				CompanionAbility.Rest => AbilityProgression.RestFloor,
				CompanionAbility.Cripple or CompanionAbility.BloodScent or CompanionAbility.Conditioning or CompanionAbility.Rally => 60,
				_ => 1
			};
			cooldown = CreatureTraining.StartCooldown(data, cooldown, floor);
			data.Set(CooldownKey(ability), now + cooldown);
			if (ability == CompanionAbility.Rally) return; // The host distributes the shout after the worker confirms the cast.
			if (ability == CompanionAbility.BloodScent)
			{
				if (plan.Target != ZDOID.None && (TacticalOrder)data.GetInt(TacticKey) is TacticalOrder.Attack or TacticalOrder.PackHunt or TacticalOrder.Cripple)
					data.Set(TacticExpiryKey, 0L);
				Beastmaster.StartScent(data, plan.Actor, plan.Rank, plan.Target);
				return;
			}
			if (ability == CompanionAbility.Cripple) Beastmaster.ArmCripple(data, plan.Target, plan.Actor, plan.Rank);
			if (ability == CompanionAbility.Trailblaze)
			{
				data.Set(TrailRankKey, plan.Rank);
				data.Set(TrailUntilKey, now + 25L);
				return;
			}
			if (ability == CompanionAbility.Intimidate) return;
			if (ability == CompanionAbility.IronClimb)
			{
				BeastUtilities.StartClimb(data, plan.Rank, now);
				return;
			}
			data.Set(TacticKey, (int)plan.Order);
			data.Set(TacticActorKey, plan.Actor);
			data.Set(TacticTargetKey, plan.Target);
			if (ability == CompanionAbility.Haul) WardenCargo.Start(data, plan.Target, plan.WorkQueue);
			if (ability == CompanionAbility.WorkDetail)
			{
				AbilityWork.BeginOrder(data);
				SaveWorkQueue(data, plan.WorkQueue);
			}
			data.Set(AbilityRankKey, plan.Rank);
			if (ability == CompanionAbility.PackHunt) data.Set(PackCastKey, plan.Stamp);
			data.Set(AbilityPulseKey, now);
			long duration = ability switch
			{
				CompanionAbility.Rest => AbilityProgression.RestDuration(plan.Rank),
				CompanionAbility.TreasureHunter => AbilityProgression.BeastUtilityDuration(plan.Rank),
				CompanionAbility.Haul => AbilityProgression.HaulDuration(plan.Rank),
				CompanionAbility.PackHunt => 15L,
				CompanionAbility.WorkDetail => AbilityProgression.WorkDuration(plan.Rank),
				_ => 20L
			};
			if (Warden.Labor(ability))
			{
				float speed = Warden.Industry(plan.Actor);
				data.Set(Warden.WorkSpeed, speed);
				data.Set(Warden.NextWork, 0L);
				duration = (long)Math.Round(duration * (double)speed);
			}
			data.Set(TacticExpiryKey, now + duration);
		}

		internal static int TrailRank(ZDO data) => data != null && TrailEnd(data) > 0L
			? Mathf.Max(data.GetInt(TrailRankKey, 0), 0) : 0;
		private static long TrailEnd(ZDO data) => CompanionDeadlines.ActiveEnd(data, TrailUntilKey, Loyalty.Now, 25L, Loyalty.LastUpdate(data));

		internal static float PackBonus(ZDO data, ZDO target)
		{
			if (data == null || target == null || (TacticalOrder)data.GetInt(TacticKey, 0) != TacticalOrder.PackHunt
				|| data.GetZDOID(TacticTargetKey) != target.m_uid || TacticEnd(data) == 0L) return 0f;
			long actor = data.GetLong(TacticActorKey, 0L), cast = data.GetLong(PackCastKey, 0L);
			var state = CompanionState.Read(data, readNames: false);
			if (actor == 0L || cast == 0L || state.IsPassive || !IsTacticalFollower(data, state, actor)) return 0f;
			float bonus = AbilityEffects.PackStrike(target, cast, data.m_uid, data.GetInt(AbilityRankKey, 1));
			return bonus > 0f ? bonus * CreatureTraining.TaskMultiplier(data) * Beastmaster.HuntPower(actor) : bonus;
		}

		internal static void InterruptMountedRest(ZDO data)
		{
			if (Resting(data)) data.Set(TacticExpiryKey,0L);
		}

		internal static bool UpdateAbilityOrder(MonsterAI ai, ZDO data, float dt)
		{
			if (!HasActiveAbilityOrder(data)) return false;
			var order = (TacticalOrder)data.GetInt(TacticKey, 0);
			long actor = data.GetLong(TacticActorKey, 0L);
			var player = GameAccess.FindPlayer(actor);
			var ability = AbilityOf(order);
			bool staffWork = order == TacticalOrder.WorkDetail && StoredWorkQueue(data) != null;
			float customRange = staffWork && player ? StaffWorkRange(player, data, actor) : 0f;
			var creature = ai.GetComponent<Character>();
			var threat = ai.GetTargetCreature();
			if (order == TacticalOrder.TreasureHunter)
			{
				if (!CanUseAbilities || !player || player.IsDead() || player.IsTeleporting() || !creature || creature.IsDead()
					|| !AbilityFollower(data, actor, player.GetPlayerName(), ability, player.transform.position, continuing: true))
					data.Set(TacticExpiryKey, 0L);
				else if ((!threat || threat.IsDead()) && !GameAccess.Tame(ai).HaveRider())
				{
					BeastUtilities.Search(ai, creature, player, data.GetInt(AbilityRankKey, 1), dt);
					return true;
				}
				return false;
			}
			if (!CanUseAbilities || !player || player.IsDead() || player.IsTeleporting() || !creature || creature.IsDead()
				|| threat && !threat.IsDead() || !RiderCanCommand(data,actor)
				|| order==TacticalOrder.Rest && data.GetLong(ZDOVars.s_user)!=0 && !StationaryMount(ai,creature)
				|| !AbilityFollower(data, actor, player.GetPlayerName(), ability, player.transform.position, continuing: true, customRange: customRange))
			{
				data.Set(TacticExpiryKey, 0L);
				return false;
			}
			int rank = data.GetInt(AbilityRankKey, 1);
			long now = Loyalty.Now;
			bool labor = Warden.Labor(ability);
			long millis = (long)(ZNet.instance.GetTimeSeconds() * 1000d);
			long next = data.GetLong(Warden.NextWork);
			bool pulse = labor ? millis >= next || next - millis > 2000L : data.GetLong(AbilityPulseKey, 0L) <= now;
			void ScheduleLabor(int seconds) => data.Set(Warden.NextWork, millis + (long)(CreatureTrainingRecord.WorkInterval(1000f * seconds / data.GetFloat(Warden.WorkSpeed, 1f),
				order == TacticalOrder.WorkDetail ? CreatureTraining.Ingenuity(data) : 0f)));
			if (order == TacticalOrder.Rest)
			{
				ai.StopMoving();
				if (!pulse) return true;
				data.Set(AbilityPulseKey, now + 1L);
				float max = creature.GetMaxHealth(), before = creature.GetHealth();
				float recovery = CreatureTraining.HealingMultiplier(data) * Warden.Support(actor) * AbilityProgression.RestBondMultiplier(CompanionBond.Value(data, actor));
				float heal = AbilityProgression.RestHeal(before, max, rank, recovery * (1f + CreatureTraining.Potency(data)));
				if (heal > 0f)
				{
					creature.SetHealth(before + heal);
					long cast = data.GetLong(RestReadyKey);
					if (creature.GetHealth() > before && cast > data.GetLong(RestTrainedKey) && CreatureTraining.HasRecoveryCredit(creature))
					{
						data.Set(RestTrainedKey, cast);
						CreatureTraining.Award(data, 1f, TrainingActivity.Rest);
					}
					CreatureTraining.Recover(creature, data, creature.GetHealth() - before, showHealing: true);
					Chronicle.Healing(actor, "beastmaster.rest_hp_restored", creature.GetHealth() - before);
					if (CompanionCare.Enabled && TamedProgression.Observe(creature,data)?.RestPulse(TacticEnd(data),actor,now,before,creature.GetHealth(),max) == true)
						CompanionCare.Rested(creature,data);
				}
				return true;
			}
			if (order == TacticalOrder.Haul)
			{
				if (pulse) ScheduleLabor(1);
				return WardenCargo.Update(ai, creature, data, actor, dt, data.GetZDOID(TacticTargetKey), pulse);
			}
			if (order == TacticalOrder.Stockpile)
			{
				if (WardenCargo.Stockpile(ai, creature, data, data.GetZDOID(TacticTargetKey), player, dt, pulse))
				{
					if (pulse) ScheduleLabor(1);
					return true;
				}
				data.Set(TacticExpiryKey, 0L);
				return false;
			}
			if (!UpdateWorkQueue(ai, creature, data, actor, player.transform.position, dt, rank, pulse, customRange, out bool struck))
			{
				data.Set(TacticExpiryKey, 0L);
				return false;
			}
			if (struck) ScheduleLabor(2);
			return true;
		}
		internal static bool StockpileOrder(ZDO worker, ZDOID chest, long actor) => worker != null && HasActiveAbilityOrder(worker)
			&& (TacticalOrder)worker.GetInt(TacticKey, 0) == TacticalOrder.Stockpile && worker.GetZDOID(TacticTargetKey) == chest
			&& worker.GetLong(TacticActorKey, 0L) == actor;
	}
}
