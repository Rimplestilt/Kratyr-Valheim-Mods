using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class LeadershipAbilities
	{
		private const string OrderRpc = "KC_LeadershipOrder_v1", OrderApplyRpc = "KC_LeadershipOrderApply_v1",
			OrderResultRpc = "KC_LeadershipOrderResult_v1", OrderCooldownRpc = "KC_LeadershipOrderCooldown_v1";
		private const string HoldKey = "KratyrCompanions.LeadershipHold", HoldPosition = "KratyrCompanions.LeadershipHoldPosition";
		private const string HoldDamageRequest = "KC_HoldDamageRequest_v1", HoldDamageApply = "KC_HoldDamageApply_v1";
		private const string HoldMoveRequest = "KC_HoldMoveRequest_v1", HoldMoveApply = "KC_HoldMoveApply_v1";
		private static readonly int HoldMoveKey = "KratyrCompanions.HoldMovementOverride".GetStableHashCode();
		private static readonly int HoldDamageKey = "KratyrCompanions.HoldResumeOnDamage".GetStableHashCode();
		private const string EnragedUntil = "KratyrCompanions.EnragedUntil", EnrageRankKey = "KratyrCompanions.EnrageRank",
			EnrageRecovery = "KratyrCompanions.EnrageRecovery", GuardianUntil = "KratyrCompanions.GuardianUntil",
			GuardianRankKey = "KratyrCompanions.GuardianRank", SootheReady = "KratyrCompanions.EnrageSootheReady";
		private static readonly Dictionary<long, PendingOrder> pendingOrders = new Dictionary<long, PendingOrder>();
		private static readonly Dictionary<(long, CompanionAbility), long> cooldowns = new Dictionary<(long, CompanionAbility), long>();
		private static readonly List<long> staleOrders = new List<long>();
		private static readonly Dictionary<ZDOID, float> holdTravelGuards = new Dictionary<ZDOID, float>();
		private static readonly List<ZDOID> expiredHoldGuards = new List<ZDOID>();
		private static long orderSequence;
		private const string GuardianAlly = "KC.Guardian.Ally";
		private static readonly List<Character> Guardians = new List<Character>();
		private static readonly ConditionalWeakTable<Character, TargetSample> targets = new ConditionalWeakTable<Character, TargetSample>();
		private sealed class TargetSample { internal Character Target; internal float Next, NextMark; }
		private sealed class PendingOrder
		{
			internal long Peer;
			internal CompanionAbility Ability;
			internal int Rank, Confirmed, Requested;
			internal HashSet<long> WaitingMeals;
			internal float Deadline;
			internal bool Group;
			internal List<string> Refusals;
			internal List<string> SleepRefusals;
			internal bool Waking;
			internal string ConsoleReaction;
			internal readonly Dictionary<long, (long Owner, ZDOID Target)> Receipts = new();
		}

		private static void RegisterOrders(ZRoutedRpc rpc)
		{
			CompanionActivity.Register(rpc);
			meals.Clear();
			rpc.Register<ZDOID,long,long>("KC_MealApproved",ApproveMeal);
			rpc.Register<ZDOID, int, bool>(OrderRpc, ReceiveOrder);
			rpc.Register<ZPackage>(OrderApplyRpc, ReceiveOrderApply);
			rpc.Register<long, long>(OrderResultRpc, ReceiveOrderResult);
			rpc.Register<long,long,int>("KC_SleepDenied", ReceiveSleepDenied);
			rpc.Register<long,long,int>("KC_ConsoleResult",ReceiveConsoleResult);
			rpc.Register<long,long>("KC_ClearRefused", ReceiveClearRefusal);
			rpc.Register<int, long>(OrderCooldownRpc, ReceiveOrderCooldown);
			rpc.Register<ZDOID, bool>(HoldDamageRequest, (sender, id, value) => ReceiveHoldOption(sender, id, value, false));
			rpc.Register<ZDOID, long, bool>(HoldDamageApply, (sender, id, actor, value) => ApplyHoldOption(sender, id, actor, value, HoldDamageKey));
			rpc.Register<ZDOID, bool>(HoldMoveRequest, (sender, id, value) => ReceiveHoldOption(sender, id, value, true));
			rpc.Register<ZDOID, long, bool>(HoldMoveApply, (sender, id, actor, value) => ApplyHoldOption(sender, id, actor, value, HoldMoveKey));
			pendingOrders.Clear(); cooldowns.Clear();
			mountedSaddle = null;
			holdTravelGuards.Clear(); expiredHoldGuards.Clear();
			orderSequence = DateTime.UtcNow.Ticks;
		}
		private static void TickOrders()
		{
			TickMeals();
			foreach (var order in pendingOrders)
				if (Time.unscaledTime >= order.Value.Deadline) staleOrders.Add(order.Key);
			foreach (long actor in staleOrders) FinishOrder(actor, pendingOrders[actor]);
			staleOrders.Clear();
			foreach (var guard in holdTravelGuards)
				if (Time.unscaledTime >= guard.Value) expiredHoldGuards.Add(guard.Key);
			foreach (var id in expiredHoldGuards) holdTravelGuards.Remove(id);
			expiredHoldGuards.Clear();
		}

		internal static int Cooldown(CompanionAbility ability, int rank) => ability switch
		{
			CompanionAbility.Regroup or CompanionAbility.FocusFire => 90-2*(Math.Max(1,rank)-1),
			CompanionAbility.Console => 300-10*(Math.Max(1,rank)-1),
			CompanionAbility.CallFollower => RecallRules.CallCooldown(rank),
			CompanionAbility.Enrage => (int)Math.Max(0L, 900L - 15L * (Math.Max(1, rank) - 1)),
			CompanionAbility.Guardian => (int)Math.Max(30L, 300L - 10L * (Math.Max(1, rank) - 1)),
			_ => 0
		};
		internal static string ReadyKey(CompanionAbility ability) => ability == CompanionAbility.Regroup ? "KC.Regroup.Ready" : ability == CompanionAbility.FocusFire ? "KC.FocusFire.Ready" : ability == CompanionAbility.Console ? "KC.Console.Ready" : ability == CompanionAbility.Enrage ? "KratyrCompanions.EnrageReady" : "KratyrCompanions.GuardianReady";
		internal static long Remaining(ZDO player, CompanionAbility ability)
		{
			if (ability == CompanionAbility.Hold || CompanionAbilities.FreeOrder(ability) || player == null) return 0L;
			long actor = GameAccess.PlayerId(player);
			long now = Loyalty.Now, cap = Cooldown(ability, 1);
			long stored = CompanionDeadlines.CooldownRemaining(player, ReadyKey(ability).GetStableHashCode(), now, cap);
			if (!CompanionNetwork.IsHost || !cooldowns.TryGetValue((actor, ability), out long ready)) return stored;
			long bounded = CompanionDeadlines.BoundCooldown(ready, now, cap);
			if (now > 0L && ready > now && bounded < ready - now) cooldowns[(actor, ability)] = now + bounded;
			return bounded;
		}
		internal static bool Holding(ZDO data, long actor) => actor != 0L && data?.GetLong(HoldKey, 0L) == actor
			&& (data.GetLong(CompanionState.ControllerKey, 0L)==actor ||
				LoanHandler(data, actor) || Rules.ParkedByOwner(actor,OrderOwner(data),data.GetLong(CompanionState.ControllerKey),data.GetLong(CompanionState.BorrowerKey)) ||
				UnclaimedCommand(data,actor));
		private static long OrderOwner(ZDO data) => GameAccess.IsSummon(data) ? GameAccess.SummonerId(data) : data.GetLong(CompanionState.OwnerKey);
		internal static bool Holding(ZDO data) => Holding(data, data?.GetLong(HoldKey, 0L) ?? 0L);
		internal static bool HoldingForTravel(ZDO data)
			=> data.GetLong(HoldKey, 0L) != 0L || holdTravelGuards.TryGetValue(data.m_uid, out float until) && Time.unscaledTime < until;
		internal static bool ResumesHoldOnDamage(ZDO data) => data?.GetBool(HoldDamageKey, false) == true;
		internal static bool MovementOverridesHold(ZDO data) => data?.GetBool(HoldMoveKey, false) == true;
		internal static void OnStaffMoveAccepted(ZDO data, long actor)
		{
			if (Holding(data, actor) && MovementOverridesHold(data)) ApplyHold(data, actor, resume: true);
		}
		internal static void ResetHoldOptions(ZDO data)
		{
			if (ResumesHoldOnDamage(data)) data.Set(HoldDamageKey, false);
			if (MovementOverridesHold(data)) data.Set(HoldMoveKey, false);
		}
		internal static void SetHoldOption(ZDOID id, bool enable, bool movement = false)
		{
			if (CompanionNetwork.IsHost) DispatchHoldOption(GameAccess.Data(Player.m_localPlayer), id, enable, movement);
			else if (ZNet.instance.GetServerPeer() is ZNetPeer host)
				ZRoutedRpc.instance.InvokeRoutedRPC(host.m_uid, movement ? HoldMoveRequest : HoldDamageRequest, id, enable);
		}
		private static void ReceiveHoldOption(long sender, ZDOID id, bool enable, bool movement)
		{
			if (!CompanionNetwork.IsHost || ZNet.instance.GetPeer(sender) is not ZNetPeer peer || !peer.IsReady()) return;
			var player = ZDOMan.instance.GetZDO(peer.m_characterID);
			if (player?.GetOwner() == sender) DispatchHoldOption(player, id, enable, movement);
		}
		private static bool MaySetHoldOptions(ZDO data, long actor)
			=> actor != 0L && (Construct.Valid(data) || GameAccess.Eligible(data)) && data.GetLong(CompanionState.BorrowerKey, 0L) == 0L
				&& (GameAccess.IsSummon(data) ? GameAccess.SummonerId(data) : data.GetLong(CompanionState.OwnerKey, 0L)) == actor;
		private static void DispatchHoldOption(ZDO player, ZDOID id, bool enable, bool movement)
		{
			if (!CompanionNetwork.CanUseAbilities || player == null || player.GetBool(ZDOVars.s_dead, false) || Rank(player, CompanionAbility.Hold) == 0) return;
			var data = ZDOMan.instance.GetZDO(id);
			long actor = GameAccess.PlayerId(player);
			if (!MaySetHoldOptions(data, actor) || data.GetOwner() == 0L || CompanionFading.Blocking(data)) return;
			float range = CompanionNetwork.CommandRangeFor(Leadership.Level(player), data, actor);
			if ((data.GetPosition() - player.GetPosition()).sqrMagnitude > range * range) return;
			ZRoutedRpc.instance.InvokeRoutedRPC(data.GetOwner(), movement ? HoldMoveApply : HoldDamageApply, id, actor, enable);
		}
		private static void ApplyHoldOption(long sender, ZDOID id, long actor, bool enable, int key)
		{
			if (!IsHostSender(sender)) return;
			var data = ZDOMan.instance.GetZDO(id);
			if (data?.IsOwner() != true || !MaySetHoldOptions(data, actor) || CompanionFading.Blocking(data)
				|| data.GetBool(key, false) == enable) return;
			data.Set(key, enable);
			ZDOMan.instance.ForceSendZDO(id);
		}
		private static Sadle mountedSaddle;
		internal static void CheckMountedHold()
		{
			var player = Player.m_localPlayer;
			if (!player || player.GetDoodadController() is not Sadle saddle || !saddle || !player.IsAttached())
			{
				mountedSaddle = null;
				return;
			}
			if (mountedSaddle == saddle) return;
			var mount = saddle.GetCharacter();
			if (!mount || mount.IsDead()) return;
			var data = GameAccess.Data(mount);
			// Ownership can arrive after attachment. Retry until this rider owns the mount ZDO.
			if (data == null || !Rules.ConfirmedRide(player.IsAttached(), data.IsOwner(),
				player.GetZDOID().UserID, data.GetLong(ZDOVars.s_user))) return;
			mountedSaddle = saddle;
			CompanionNetwork.MountFollow(data);
			var holder = data.GetLong(HoldKey);
			if (holder == 0L) return;
			holdTravelGuards.Remove(data.m_uid);
			// A guest may release Hold without taking over the handler's follow order.
			ApplyHold(data, holder, resume: true);
			if (IsPermanentTame(data)) mount.GetBaseAI()?.ResetPatrolPoint();
			ZDOMan.instance.ForceSendZDO(data.m_uid);
		}

		internal static void ReleaseFadingHold(Character creature, ZDO data)
		{
			holdTravelGuards.Remove(data.m_uid);
			long holder = data.GetLong(HoldKey);
			if (holder == 0L) return;
			ApplyHold(data, holder, resume: true);
			if (IsPermanentTame(data)) creature.GetBaseAI()?.ResetPatrolPoint();
		}

		internal static void ResumeHoldAfterDamage(Character character, ZDO data)
		{
			if (!ResumesHoldOnDamage(data) || !Holding(data) || data.IsOwner() != true) return;
			ApplyHold(data,data.GetLong(HoldKey),true);
			var handler = GameAccess.FindPlayer(data.GetLong(CompanionState.ControllerKey, 0L));
			if (handler && !CompanionFading.Blocking(data) && !Loyalty.RefusesFollow(data)
				&& character.GetBaseAI() is MonsterAI ai && GameAccess.Tame(ai) is Tameable tame && tame)
				GameAccess.ApplyMovement(tame, handler, GameAccess.IsSummon(data));
			ZDOMan.instance.ForceSendZDO(data.m_uid);
		}
		private static readonly int EnrageEndHash = EnragedUntil.GetStableHashCode(), GuardianEndHash = GuardianUntil.GetStableHashCode();
		internal static int EnrageRank(ZDO data) => data != null && data.GetLong(EnrageEndHash) != 0
			&& (GameAccess.Tamed(data) || Construct.Valid(data)) && ActiveLeadership(data, EnrageEndHash, 120L) ? data.GetInt(EnrageRankKey) : 0;
		internal static int GuardianRank(ZDO data) => data != null && data.GetLong(GuardianEndHash) != 0
			&& (GameAccess.Tamed(data) || Construct.Valid(data)) && ActiveLeadership(data, GuardianEndHash, 19L + data.GetInt(GuardianRankKey)) ? data.GetInt(GuardianRankKey) : 0;
		private static bool ActiveLeadership(ZDO data, int key, long cap)
			=> CompanionDeadlines.ActiveEnd(data, key, Loyalty.Now, cap, Loyalty.LastUpdate(data)) > 0L;
		internal static long EnrageEnds(ZDO data) => EnrageRank(data) > 0 ? data.GetLong(EnragedUntil, 0L) : 0L;
		internal static long GuardianEnds(ZDO data) => GuardianRank(data) > 0 ? data.GetLong(GuardianUntil, 0L) : 0L;
		internal static float DamageFactor(ZDO attacker, ZDO defender)
		{
			int furious = EnrageRank(attacker), exposed = EnrageRank(defender), guardian = GuardianRank(defender);
			float dealt = furious > 0 ? 1.05f + 0.01f * (furious - 1) : GuardianRank(attacker) > 0 ? 0.8f : 1f;
			float received = exposed > 0 ? 1.10f + 0.02f * (exposed - 1) : guardian > 0 ? 1f - Defense(guardian) : 1f;
			return dealt * received * (1f + TargetPursuit.Damage(FocusRank(attacker)));
		}
		internal static float Defense(int rank) => Math.Min(0.90f, 0.10f + 0.01f * (Math.Max(1, rank) - 1));
		internal static float Speed(ZDO data, bool attack)
		{
			int rank = EnrageRank(data);
			if (!attack && Regrouping(data)) return .15f+.01f*(data.GetInt(TacticalRank)-1);
			return attack ? rank > 0 ? 0.05f + 0.01f * (rank - 1) : 0f : GuardianRank(data) > 0 ? -0.2f : 0f;
		}
		internal static bool ShouldResumeHold(ZDO player, IEnumerable<ZDO> companions)
		{
			bool held = false;
			foreach (var data in companions)
			{
				bool resume = Holding(data, GameAccess.PlayerId(player));
				if (BlockOrder(player, data, CompanionAbility.Hold, resume) != null) continue;
				if (!resume) return false;
				held = true;
			}
			return held;
		}

		internal static string BlockOrder(ZDO player, ZDO data, CompanionAbility ability, bool resume, bool checkCasterCooldown = true, bool checkRange = true)
		{
			long actor = GameAccess.PlayerId(player);
			if (!(Construct.Valid(data) || GameAccess.Eligible(data) || CompanionAbilities.FreeOrder(ability) && GameAccess.IsPlayerSummon(data)) || actor == 0L || data.GetBool(ZDOVars.s_dead, false)
				|| CompanionFading.Blocking(data) || data.GetLong(CompanionState.LostKey, 0L) != 0L) return "Select a living companion";
			long owner = OrderOwner(data);
			bool unclaimedOrder = ability is CompanionAbility.Hold or CompanionAbility.Sleep && UnclaimedCommand(data,actor);
			bool personal = owner == actor && data.GetLong(CompanionState.BorrowerKey) == 0L || LoanHandler(data, actor);
			if(personal && ability is (CompanionAbility.Hold or CompanionAbility.Sleep) && OtherFollower(data,actor)) return "Following another player";
			if (!personal && !unclaimedOrder && !(ability == CompanionAbility.ClearOrders && CanRecallGroundOrder(data,actor)))
				return "Requires a companion you own or are borrowing";
			if (ability == CompanionAbility.Hold)
			{
				// A borrower can also hold a parked loan without taking a follower slot.
				if (!resume && data.GetLong(CompanionState.AwaitingSlotKey)!=0) return "Waiting for a follower slot";
				if (resume && !Holding(data,actor)) return "Already released";
				if (resume && !unclaimedOrder) return null;
				if (!resume && Holding(data)) return "Already holding";
			}
			else if (ability == CompanionAbility.Enrage && (Holding(data) || GuardianRank(data) > 0)) return "End Hold or Guardian first";
			if (GameAccess.Instance(data.m_uid)?.GetComponent<Growup>()) return "Wait for the companion to mature";
			if (data.GetLong(ZDOVars.s_user, 0L) != 0L && (!CompanionNetwork.RiderCanCommand(data,actor) ||
				ability is not (CompanionAbility.Guardian or CompanionAbility.Enrage or CompanionAbility.Hold or CompanionAbility.ClearOrders or CompanionAbility.Target or CompanionAbility.FocusFire or CompanionAbility.Console))) return ability == CompanionAbility.Sleep && !resume ? SleepRefusal(data,SleepBlock.Rider) : "Dismount first";
			if (EnrageRank(data) > 0) return "The companion is enraged";
			float range = CompanionNetwork.CommandRangeFor(Leadership.Level(player), data, actor);
			if (checkRange && (data.GetPosition() - player.GetPosition()).sqrMagnitude > range * range) return "Companion is out of range";
			if (ability is CompanionAbility.Regroup or CompanionAbility.Target or CompanionAbility.FocusFire && data.GetLong(CompanionState.ControllerKey)!=actor
				&& (ability==CompanionAbility.Regroup || data.GetLong(ZDOVars.s_user)==0 || OtherFollower(data,actor))) return "Requires an active follower";
			if (ability is (CompanionAbility.Target or CompanionAbility.FocusFire) && (!CompanionNetwork.CanAttackTactically || (CombatMode)data.GetLong(CompanionState.CombatKey)==CombatMode.Passive)) return "Requires a combat-ready follower";
			if (ability == CompanionAbility.Console && (!CompanionCare.Enabled || Construct.IsPrefab(data))) return "Requires a companion with temperament";
			if (ability == CompanionAbility.Feed) return MealBlock(player,data);
			if (ability == CompanionAbility.ClearOrders && !HasCancelableOrder(data,actor)) return "No active order to clear";
			long wait = checkCasterCooldown ? Remaining(player, ability) : 0L;
			if (wait > 0L) return $"Ready in {wait / 60}:{wait % 60:D2}";
			if (ability == CompanionAbility.Enrage && CompanionDeadlines.CooldownRemaining(data, EnrageRecovery.GetStableHashCode(), Loyalty.Now, 1800L) > 0L) return "Companion is recovering from Enrage";
			return null;
		}

		private static bool CanRecallGroundOrder(ZDO data,long actor)
		{
			if (!CompanionNetwork.HasGroundOrderFrom(data,actor) && !Construct.HasRechargeOrder(data,actor)) return false;
			var state = Construct.Valid(data) ? Construct.State(data) : CompanionState.Read(data,readNames:false);
			return state.CanControl(actor) && !state.AwaitingSlot && (state.Borrower == actor || state.Controller == actor);
		}

		private static bool TryClearOrders(ZDO data, long actor)
		{
			// Called by the simulation owner after the host and owner have both checked control and range.
			if (Loyalty.RefusesHold(data)) return false;
			if (CompanionNetwork.HasGroundOrderFrom(data,actor)) CompanionNetwork.CancelStaffTravel(data);
			if (Construct.HasRechargeOrder(data,actor)) Construct.CancelRecharge(data);
			// Unclaimed handlers may recall their own destination only.
			long owner = GameAccess.IsSummon(data) ? GameAccess.SummonerId(data) : data.GetLong(CompanionState.OwnerKey);
			if ((owner != actor || data.GetLong(CompanionState.BorrowerKey) != 0L) && !LoanHandler(data, actor)) return true;
			if (CompanionActivity.Commanded(data)) CompanionActivity.Interrupt(data);
			ClearTacticalFocus(data);
			if (Holding(data,actor)) ApplyHold(data,actor,true);
			CompanionNetwork.ClearAssignedTasks(data);
			if (Construct.HasModuleOrder(data,actor)) Construct.CancelModuleOrder(data);
			return true;
		}
		private static bool HasCancelableOrder(ZDO data,long actor) => HasDirective(data) || Holding(data,actor) || CompanionActivity.Commanded(data)
			|| CompanionNetwork.HasGroundOrderFrom(data,actor) || CompanionNetwork.HasCancelableTask(data) || Construct.HasModuleOrder(data,actor) || Construct.HasRechargeOrder(data,actor);

		internal static void RequestOrder(CompanionAbility ability, ZDOID id, bool resumeFromRoster = false)
		{
			if (ability == CompanionAbility.Feed) PrepareFeed(new[]{id});
			if (ability == CompanionAbility.CallFollower) { RecallNetwork.CallFollower(id); return; }
			if (CommandStaff.LeadershipMarks(ability) is { Length: > 0 } marks)
			{
				CompanionNetwork.RequestStaffOrder(StaffOrder.Leadership, (int)ability, 0, new[] { id }, marks);
				return;
			}
			var player = GameAccess.Data(Player.m_localPlayer);
			bool resume = ability == CompanionAbility.Sleep ? CompanionActivity.SleepRequested(ZDOMan.instance.GetZDO(id)) : ability == CompanionAbility.Hold && (resumeFromRoster || Holding(ZDOMan.instance.GetZDO(id), GameAccess.PlayerId(player)));
			if (CompanionNetwork.IsHost) DispatchOrder(ZNet.GetUID(), player, id, ability, resume);
			else if (ZNet.instance.GetServerPeer() is ZNetPeer host) ZRoutedRpc.instance.InvokeRoutedRPC(host.m_uid, OrderRpc, id, (int)ability, resume);
		}
		private static void ReceiveOrder(long sender, ZDOID id, int value, bool resume)
		{
			if (!CompanionNetwork.IsHost || ZNet.instance.GetPeer(sender) is not ZNetPeer peer || !peer.IsReady()) return;
			var player = ZDOMan.instance.GetZDO(peer.m_characterID);
			if (player?.GetOwner() == sender) DispatchOrder(sender, player, id, (CompanionAbility)value, resume);
		}
		internal static void StaffLeadership(long sender, ZDO player, ZDOID[] ids, CompanionAbility ability, bool resume, ZDOID[] enemies)
			=> DispatchOrders(sender, player, ids, ability, resume, group: true, enemies: enemies);

		private static void DispatchOrder(long sender, ZDO player, ZDOID id, CompanionAbility ability, bool resume)
			=> DispatchOrders(sender, player, new[] { id }, ability, resume, group: false);

		private static void DispatchOrders(long sender, ZDO player, ZDOID[] ids, CompanionAbility ability, bool resume, bool group, ZDOID[] enemies = null)
		{
			if (!CompanionNetwork.CanUseAbilities || !CompanionAbilities.IsLeadership(ability) || ability == CompanionAbility.CallFollower
				|| player == null || player.GetBool(ZDOVars.s_dead, false)) return;
			long actor = GameAccess.PlayerId(player);
			int rank = Rank(player, ability);
			if (actor == 0L) return;
			if (!CompanionAbilities.OverLimitAbility(ability) && CompanionNetwork.BlockOrderFor(player,sender)) return;
			if (rank == 0 || pendingOrders.ContainsKey(actor))
			{
				SummonLifetime.Notify(sender == ZNet.GetUID() ? 0L : sender, rank == 0 ? "Unlock this Leadership ability first." : "The previous Leadership order is still pending.");
				return;
			}
			if (ability==CompanionAbility.Console && ids.Length!=1) { SummonLifetime.Notify(sender==ZNet.GetUID()?0:sender,"Select one companion to console."); return; }
			if (ability==CompanionAbility.Target && !(enemies is { Length: > 0 and <= AbilityProgression.StaffObjectMarks })) { SummonLifetime.Notify(sender==ZNet.GetUID()?0:sender,"Mark at least one enemy first."); return; }
			if (ability==CompanionAbility.FocusFire && (enemies==null || enemies.Length!=1)) { SummonLifetime.Notify(sender==ZNet.GetUID()?0:sender,"Mark exactly one hostile target first."); return; }
			var order = new PendingOrder { Peer = sender, Ability = ability, Rank = rank, Requested = ids.Length,
				Deadline = Time.unscaledTime + 8f, Group = group, Waking = ability == CompanionAbility.Sleep && resume };
			var ready = new List<(ZDOID Id, long Owner, long Token)>();
			var seen = new HashSet<ZDOID>();
			string failure = null;
			foreach (var id in ids)
			{
				if (!seen.Add(id)) continue;
				var data = ZDOMan.instance.GetZDO(id);
				if (CompanionNetwork.HasPendingCommand(id) || RecallNetwork.TargetBusy(id))
				{
					if (ability == CompanionAbility.Sleep && !resume && data != null)
						(order.SleepRefusals ??= new()).Add(SleepRefusal(data,SleepBlock.Duty));
					continue;
				}
				if (ability == CompanionAbility.Guardian && enemies is { Length: > 0 } && (enemies.Length != 1 || !StaffFriendlies.GuardTarget(player, data, enemies[0], requireLoaded: false)))
				{
					failure = "The marked friendly is unavailable or out of reach.";
					continue;
				}
				string problem = BlockOrder(player, data, ability, resume);
				if (problem != null) { failure ??= problem; continue; }
				long owner = data.GetOwner();
				if (ability == CompanionAbility.Hold)
				{
					if (!resume && Loyalty.RefusesHold(data))
					{
						(order.Refusals ??= new List<string>()).Add(CompanionNetwork.RosterName(data));
						continue;
					}
					if (resume) holdTravelGuards.Remove(id);
					else if (owner != 0L) holdTravelGuards[id] = order.Deadline;
				}
				if (ability == CompanionAbility.Hold && owner == 0L)
				{
					ApplyHold(data, actor, resume);
					ZDOMan.instance.ForceSendZDO(id);
					order.Confirmed++;
					continue;
				}
				if (owner == 0L) continue;
				long token = ++orderSequence;
				order.Receipts.Add(token, (owner, id));
				ready.Add((id, owner, token));
			}
			if (ready.Count == 0)
			{
				if (order.Confirmed != 0 || order.Refusals != null || order.SleepRefusals != null) FinishOrder(actor, order);
				else if (group || failure != null) SummonLifetime.Notify(sender == ZNet.GetUID() ? 0L : sender, failure ?? "No selected companion is ready.");
				return;
			}
			pendingOrders.Add(actor, order);
			foreach (var target in ready)
			{
				var packet = new ZPackage();
				packet.Write(target.Id); packet.Write(player.m_uid); packet.Write(target.Token); packet.Write((int)ability); packet.Write(rank); packet.Write(resume);
				if (ability is CompanionAbility.Enrage or CompanionAbility.Target or CompanionAbility.FocusFire or CompanionAbility.Guardian && enemies is { Length: > 0 }) CompanionNetwork.WriteStaffIds(packet, enemies);
				ZRoutedRpc.instance.InvokeRoutedRPC(target.Owner, OrderApplyRpc, packet);
			}
		}
		private static bool IsHostSender(long sender) => CompanionNetwork.IsHost ? sender == ZNet.GetUID() : ZNet.instance.GetServerPeer()?.m_uid == sender;
		private static void ReceiveOrderApply(long sender, ZPackage packet)
		{
			if (!IsHostSender(sender)) return;
			var id = packet.ReadZDOID(); var player = ZDOMan.instance.GetZDO(packet.ReadZDOID()); long token = packet.ReadLong();
			var ability = (CompanionAbility)packet.ReadInt(); int rank = packet.ReadInt(); bool resume = packet.ReadBool();
			var data = ZDOMan.instance.GetZDO(id);
			var enemies = ability is CompanionAbility.Enrage or CompanionAbility.Target or CompanionAbility.FocusFire or CompanionAbility.Guardian && packet.GetPos() < packet.Size()
				? CompanionNetwork.ReadStaffIds(packet, AbilityProgression.StaffObjectMarks) : Array.Empty<ZDOID>();
			long actor = GameAccess.PlayerId(player);
			// Hold is issued at the departure point. The host already checked range there, and the caster may now be inside a portal.
			if (enemies == null || packet.GetPos() != packet.Size() || data?.IsOwner() != true
				|| ability == CompanionAbility.Guardian && enemies.Length != 0 && (enemies.Length != 1 || !StaffFriendlies.GuardTarget(player, data, enemies[0], requireLoaded: true))
				|| BlockOrder(player, data, ability, resume, checkCasterCooldown: false, checkRange: ability != CompanionAbility.Hold) != null)
			{
				ZRoutedRpc.instance.InvokeRoutedRPC(sender, OrderResultRpc, actor, -token);
				return;
			}
			if (ability is CompanionAbility.Guardian or CompanionAbility.Enrage && data.GetLong(ZDOVars.s_user)!=0
				&& (GameAccess.Instance(id)?.GetComponent<MonsterAI>() is not MonsterAI mount
					|| KratyrTamingIntegration.RiderAutomatic?.Invoke(mount,true)!=true))
			{
				ZRoutedRpc.instance.InvokeRoutedRPC(sender,OrderResultRpc,actor,-token);
				return;
			}
			if (ability is CompanionAbility.Hold or CompanionAbility.Guardian or CompanionAbility.Enrage)
			{
				ClearTacticalFocus(data);
				CompanionActivity.Interrupt(data);
			}
			if (ability == CompanionAbility.Feed)
			{
				// Like Conditioning, let the inventory owner debit and feed in one operation.
				long payer = player.GetOwner();
				if (payer != 0 && payer != ZNet.GetUID())
				{
					data.SetOwner(payer);
					ZDOMan.instance.ForceSendZDO(payer,id);
				}
				ZRoutedRpc.instance.InvokeRoutedRPC(sender,OrderResultRpc,actor,token);
				return;
			}
			if (ability == CompanionAbility.ClearOrders)
			{
				if (!TryClearOrders(data,actor))
				{
					ZRoutedRpc.instance.InvokeRoutedRPC(sender, "KC_ClearRefused", actor, token);
					return;
				}
			}
			else if (ability == CompanionAbility.Sleep)
			{
				if (!CompanionActivity.Command(data, actor, resume, out var reason))
				{
					ZRoutedRpc.instance.InvokeRoutedRPC(sender, "KC_SleepDenied", actor, token, (int)reason);
					return;
				}
				if (!resume) ClearTacticalFocus(data);
			}
			else if (ability==CompanionAbility.Console)
			{
				if (data.GetLong("KC.Console.Receipt")>=token) return;
				var animal=GameAccess.Instance(id)?.GetComponent<Character>();
				var response=CompanionCare.Console(animal,data,GameAccess.FindPlayer(actor),rank);
				if(response!=CareResponse.None) data.Set("KC.Console.Receipt",token);
				ZRoutedRpc.instance.InvokeRoutedRPC(sender,"KC_ConsoleResult",actor,token,(int)response);
				return;
			}
			else if (ability is CompanionAbility.Regroup or CompanionAbility.Target or CompanionAbility.FocusFire)
			{
				if (!ApplyExpansionOrder(ability,data,player,enemies,rank)) { ZRoutedRpc.instance.InvokeRoutedRPC(sender,OrderResultRpc,actor,-token); return; }
			}
			else if (ability == CompanionAbility.Hold) ApplyHold(data, actor, resume);
			else if (ability == CompanionAbility.Enrage)
			{
				SetEnrageMarks(data, player, enemies);
				data.Set(EnrageRankKey, rank);
				data.Set(EnrageRecovery, Loyalty.Now + CreatureTraining.StartCooldown(data, 1800));
				CompanionCare.Cancel(data);
				data.Set(EnragedUntil, Loyalty.Now + 120L);
			}
			else
			{
				data.Set(GuardianAlly, enemies.Length == 0 ? ZDOID.None : enemies[0]);
				data.Set(GuardianRankKey, rank);
				data.Set(GuardianUntil, Loyalty.Now + 19L + rank);
			}
			ZDOMan.instance.ForceSendZDO(id);
			ZRoutedRpc.instance.InvokeRoutedRPC(sender, OrderResultRpc, actor, token);
		}
		private static string SleepRefusal(ZDO companion, SleepBlock reason)
		{
			if (companion == null) return "The companion is unavailable.";
			var kind = Construct.IsPrefab(companion) ? CompanionKind.Construct : GameAccess.IsSummon(companion) ? CompanionKind.Summon : CompanionKind.Beast;
			return ActivityRules.SleepRefusal(CompanionNetwork.RosterName(companion),kind,reason);
		}
		private static void ReceiveConsoleResult(long sender,long actor,long token,int outcome)
		{
			if(!CompanionNetwork.IsHost || token<=0 || outcome<0 || outcome>(int)CareResponse.Receptive
				|| !pendingOrders.TryGetValue(actor,out var order) || order.Ability!=CompanionAbility.Console
				|| !order.Receipts.TryGetValue(token,out var receipt) || receipt.Owner!=sender) return;
			var companion=ZDOMan.instance.GetZDO(receipt.Target);
			string name=companion==null ? "The companion" : CompanionNetwork.RosterName(companion);
			order.ConsoleReaction=name+" "+(CompanionCare.Reaction((CareResponse)outcome) ?? "is unavailable")+".";
			ReceiveOrderResult(sender,actor,outcome==0 ? -token : token);
		}
		private static void ReceiveClearRefusal(long sender,long actor,long token)
		{
			if (!CompanionNetwork.IsHost || token<=0 || !pendingOrders.TryGetValue(actor,out var order)
				|| order.Ability!=CompanionAbility.ClearOrders || !order.Receipts.TryGetValue(token,out var receipt) || receipt.Owner!=sender) return;
			var data=ZDOMan.instance.GetZDO(receipt.Target);
			(order.Refusals ??= new()).Add(data!=null ? CompanionNetwork.RosterName(data) : "The companion");
			ReceiveOrderResult(sender,actor,-token);
		}
		private static void ReceiveSleepDenied(long sender,long actor,long token,int reason)
		{
			if (!CompanionNetwork.IsHost || token <= 0 || !pendingOrders.TryGetValue(actor,out var order)
				|| order.Ability!=CompanionAbility.Sleep || order.Waking || !order.Receipts.TryGetValue(token,out var receipt) || receipt.Owner!=sender) return;
			(order.SleepRefusals ??= new()).Add(SleepRefusal(ZDOMan.instance.GetZDO(receipt.Target),(SleepBlock)reason));
			ReceiveOrderResult(sender,actor,-token);
		}
		private static void ReceiveOrderResult(long sender, long actor, long token)
		{
			if (token == 0L || token == long.MinValue || !CompanionNetwork.IsHost || !pendingOrders.TryGetValue(actor, out var order)
				|| !order.Receipts.TryGetValue(Math.Abs(token), out var receipt) || receipt.Owner != sender) return;
			if (token > 0 && order.Ability == CompanionAbility.Feed && (order.WaitingMeals ??= new HashSet<long>()).Add(token))
			{
				order.Receipts[token] = (order.Peer,receipt.Target);
				ZRoutedRpc.instance.InvokeRoutedRPC(order.Peer,"KC_MealApproved",receipt.Target,token,sender);
				return;
			}
			order.Receipts.Remove(Math.Abs(token));
			if (token > 0L && ++order.Confirmed == 1 && order.Ability != CompanionAbility.Hold && !CompanionAbilities.FreeOrder(order.Ability))
			{
				long ticks = Loyalty.Now + Cooldown(order.Ability, order.Rank);
				cooldowns[(actor, order.Ability)] = ticks;
				ZRoutedRpc.instance.InvokeRoutedRPC(order.Peer, OrderCooldownRpc, (int)order.Ability, ticks);
			}
			if (order.Receipts.Count == 0) FinishOrder(actor, order);
		}
		private static void FinishOrder(long actor, PendingOrder order)
		{
			pendingOrders.Remove(actor);
			Chronicle.Cast(actor, order.Ability, order.Confirmed);
			string message = order.Group ? $"{(order.Waking ? "Wake" : CompanionAbilities.Name(order.Ability))} applied to {order.Confirmed} of {order.Requested} selected companions." : order.Ability == CompanionAbility.Sleep && order.Confirmed == 0 ? "The companion did not confirm the order." : null;
			if (order.Ability == CompanionAbility.Feed && !order.Group) message = order.Confirmed > 0 ? "Companion fed." : "Could not feed this companion.";
			if (order.Ability == CompanionAbility.ClearOrders && !order.Group && order.Refusals == null)
				message = order.Confirmed > 0 ? "Orders cleared." : "The companion did not confirm the order.";
			if(order.ConsoleReaction!=null) message=order.ConsoleReaction;
			if (order.SleepRefusals != null)
			{
				var refusals = string.Join("\n",order.SleepRefusals);
				message = order.Group ? message + "\n" + refusals : refusals;
			}
			if (order.Refusals != null)
			{
				string refusal = string.Join(", ", order.Refusals) + " refused the command.";
				message = message == null ? refusal : message + "\n" + refusal;
			}
			if (message != null) SummonLifetime.Notify(order.Peer == ZNet.GetUID() ? 0L : order.Peer, message);
		}
		private static void ReceiveOrderCooldown(long sender, int ability, long ready)
		{
			if (IsHostSender(sender) && ((CompanionAbility)ability is CompanionAbility.Enrage or CompanionAbility.Guardian or CompanionAbility.Console or CompanionAbility.Regroup or CompanionAbility.FocusFire))
				PlayerAbilityCooldowns.Record(ReadyKey((CompanionAbility)ability), ready);
		}

		// Keep the next roll with the creature across network ownership changes.
		private static readonly int MoodHoldCheck = "KratyrCompanions.MoodHoldCheck".GetStableHashCode();
		internal static void ResetMoodHoldCheck(ZDO data)
		{
			if (data.GetLong(MoodHoldCheck) != 0L) data.Set(MoodHoldCheck, 0L);
		}

		private static void DelayMoodHoldCheck(ZDO data, CreatureMood mood)
		{
			// Lashing out lasts only eight seconds.
			data.Set(MoodHoldCheck, Loyalty.Now + (mood == CreatureMood.Vicious ? 5 : UnityEngine.Random.Range(5, 11)));
		}

		internal static void CheckMoodHold(Tameable tame, ZDO data, long controller)
		{
			var mood = CompanionMood.Current(data);
			if (!MoodRules.HoldCheckDue(mood, Loyalty.Now, data.GetLong(MoodHoldCheck)) || CompanionFading.Blocking(data)) return;
			if (UnityEngine.Random.value >= MoodRules.HoldRefusalChance(mood))
			{
				DelayMoodHoldCheck(data, mood);
				return;
			}
			ApplyHold(data, controller, true);
			GameAccess.ApplyMovement(tame, GameAccess.FindPlayer(controller), GameAccess.IsSummon(data), patrol: false);
			ZDOMan.instance.ForceSendZDO(data.m_uid);
		}

		private static void ApplyHold(ZDO data, long actor, bool resume)
		{
			CompanionNetwork.ClearStaffGroundOrder(data);
			if (!resume)
			{
				var instance = GameAccess.Instance(data.m_uid);
				var position = instance ? instance.transform.position : data.GetPosition();
				SetHoldPosition(data, position);
				if (instance) instance.GetComponent<MonsterAI>()?.SetFollowTarget(null);
				if (IsPermanentTame(data)) SyncNativeHold(data, position);
			}
			data.Set(HoldKey, resume ? 0L : actor);
			// A new Hold already passed its refusal roll.
			if (!resume)
			{
				var mood = CompanionMood.Current(data);
				if (MoodRules.ChallengesHold(mood)) DelayMoodHoldCheck(data, mood);
			}
			if (resume && IsPermanentTame(data))
			{
				data.Set(ZDOVars.s_patrol, false);
				var handler = GameAccess.FindPlayer(actor);
				if (handler && data.GetLong(CompanionState.ControllerKey)==actor) data.Set(ZDOVars.s_follow, handler.GetPlayerName());
			}
		}

		private static bool IsPermanentTame(ZDO data) => GameAccess.Tamed(data) && !Construct.IsPrefab(data) && !GameAccess.IsSummon(data);

		internal static void SyncNativeHold(ZDO data, Vector3 position)
		{
			if (!string.IsNullOrEmpty(GameAccess.SavedFollow(data))) data.Set(ZDOVars.s_follow, "");
			if (data.GetVec3(ZDOVars.s_patrolPoint, Vector3.positiveInfinity) != position) data.Set(ZDOVars.s_patrolPoint, position);
			if (!data.GetBool(ZDOVars.s_patrol)) data.Set(ZDOVars.s_patrol, true);
		}

		internal static void SetHoldPosition(ZDO data, Vector3 position)
		{
			data.Set(HoldPosition, position);
			if (Holding(data) && IsPermanentTame(data)) SyncNativeHold(data, position);
		}
		internal const float HoldCombatRadius = 6f;
		internal static Vector3 HeldPosition(ZDO data) => data.GetVec3(HoldPosition, data.GetPosition());
		internal static void MoveToHold(MonsterAI ai, ZDO data, float dt)
		{
			var anchor = HeldPosition(data);
			var delta = anchor - ai.transform.position;
			// Native MoveTo raises flying destinations to the minimum cruising
			// altitude. Keep the actual post when hovering near a hearth instead.
			if (delta.sqrMagnitude <= HoldCombatRadius * HoldCombatRadius &&
				ai.TryGetComponent<Character>(out var body) && body.IsFlying())
			{
				if (GameAccess.Tame(ai)?.HaveRider() == true) return;
				float distance = delta.magnitude;
				float input = Rules.HoverCorrection(distance, body.m_flySlowSpeed);
				if (input <= 0f) ai.StopMoving();
				else
				{
					body.SetRun(false);
					body.SetMoveDir(delta * (input / distance));
				}
				return;
			}
			MoveToHoldPoint(ai, anchor, dt);
		}
		internal static void MoveToHoldPoint(MonsterAI ai, Vector3 position, float dt)
		{
			if ((ai.transform.position - position).sqrMagnitude > 4f) BehaviorPatches.MoveForMood(ai, dt, position, 1.2f);
			else ai.StopMoving();
		}
		internal static void ClearHold(ZDO data) { if (data.GetLong(HoldKey, 0L) != 0L) data.Set(HoldKey, 0L); }

		internal static bool TryCalmEnrage(ZDO data)
		{
			if (EnrageRank(data) == 0 || CompanionDeadlines.CooldownRemaining(data, SootheReady.GetStableHashCode(), Loyalty.Now, 10L) > 0L) return false;
			data.Set(SootheReady, Loyalty.Now + 10L);
			if (UnityEngine.Random.value >= 0.02f) return false;
			data.Set(EnragedUntil, 0L);
			return true;
		}

		private static readonly string[] EnrageMarks = { "KC.EnrageMark1", "KC.EnrageMark2", "KC.EnrageMark3" };
		private const string EnrageFocus = "KC.EnrageFocus", EnrageCaster = "KC.EnrageCaster";
		private static void SetEnrageMarks(ZDO data, ZDO player, ZDOID[] enemies)
		{
			for (int i = 0; i < EnrageMarks.Length; i++)
				data.Set(EnrageMarks[i], i < enemies.Length ? enemies[i] : ZDOID.None);
			data.Set(EnrageCaster, player.m_uid);
			var first = StaffEnemies.Nearest(enemies, CompanionAbility.Enrage, player.GetPosition(), data);
			var self = GameAccess.Instance(data.m_uid)?.GetComponent<Character>();
			if (self) targets.Remove(self);
			data.Set(EnrageFocus, first?.m_uid ?? ZDOID.None);
		}

		internal static Character EnrageMark(ZDO data)
		{
			if (data.GetZDOID(EnrageMarks[0]) == ZDOID.None || EnrageRank(data) == 0) return null;
			var caster = ZDOMan.instance.GetZDO(data.GetZDOID(EnrageCaster));
			if (caster == null || caster.GetBool(ZDOVars.s_dead)) return null;
			var id = data.GetZDOID(EnrageFocus);
			var current = GameAccess.Instance(id)?.GetComponent<Character>();
			if (BehaviorPatches.IsWildCombatTarget(current, GameAccess.Data(current)) && !BehaviorPatches.IgnoresTarget(data, current)
				&& StaffEnemies.InReach(data.GetPosition(), current.transform.position) && StaffEnemies.InReach(caster.GetPosition(), current.transform.position)) return current;
			if (!data.IsOwner()) return null;
			var self = GameAccess.Instance(data.m_uid)?.GetComponent<Character>();
			if (!self) return null;
			var sample = targets.GetOrCreateValue(self);
			if (Time.time < sample.NextMark) return null;
			sample.NextMark = Time.time + .25f;
			var marks = Array.ConvertAll(EnrageMarks, key => data.GetZDOID(key));
			var next = StaffEnemies.Nearest(marks, CompanionAbility.Enrage, caster.GetPosition(), data);
			var nextId = next?.m_uid ?? ZDOID.None;
			if (nextId != id) data.Set(EnrageFocus, nextId);
			return GameAccess.Instance(nextId)?.GetComponent<Character>();
		}

		internal static Character EnragedTarget(MonsterAI ai, Character self)
		{
			var data = GameAccess.Data(self);
			var marked = EnrageMark(data);
			if (marked) return marked;
			var sample = targets.GetOrCreateValue(self);
			if (Time.time < sample.Next)
				return sample.Target && !sample.Target.IsDead() && !BehaviorPatches.IgnoresTarget(data, sample.Target) ? sample.Target : null;
			sample.Next = Time.time + 0.5f;
			sample.Target = null;
			float best = 18f * 18f;
			foreach (var candidate in Character.GetAllCharacters())
			{
				if (!candidate || candidate == self || candidate.IsDead() || candidate.m_aiSkipTarget && BehaviorPatches.SkipCombatTarget(candidate, GameAccess.Data(candidate))
					|| BehaviorPatches.IgnoresTarget(data, candidate) || CompanionFading.Blocking(candidate)) continue;
				float distance = (candidate.transform.position - self.transform.position).sqrMagnitude;
				if (distance > 18f * 18f) continue;
				float priority = distance + (candidate.IsPlayer() || GameAccess.IsCompanion(GameAccess.Data(candidate)) ? 18f * 18f : 0f);
				if (sample.Target && priority >= best || !ai.CanSenseTarget(candidate)) continue;
				best = priority;
				sample.Target = candidate;
			}
			return sample.Target;
		}
		internal static Character PreferredGuardian(MonsterAI ai, Character self)
		{
			if (Guardians.Count == 0 || GameAccess.IsCompanion(GameAccess.Data(self))) return null;
			float best = 12f * 12f;
			Character chosen = null;
			foreach (var guard in Guardians)
			{
				if (!guard || guard.IsDead() || !BaseAI.IsEnemy(self, guard) || CompanionFading.Blocking(guard)) continue;
				float distance = (guard.transform.position - self.transform.position).sqrMagnitude;
				if (distance >= best) continue;
				var guardData = GameAccess.Data(guard);
				if (guardData == null) continue;
				var ward = guardData.GetZDOID(GuardianAlly);
				if (ward != ZDOID.None)
				{
					var ally = GameAccess.Instance(ward)?.GetComponent<Character>();
					if (!ally || !StaffFriendlies.FriendlyTo(guard, ally) || (guard.transform.position - ally.transform.position).sqrMagnitude > 144f) continue;
					var threatTarget = ai.GetTargetCreature();
					if (threatTarget != ally && threatTarget != guard && BehaviorPatches.RecordedThreat(GameAccess.Data(ally)) != self) continue;
				}
				else if ((self.GetZDOID().GetHashCode() & 3) == 0) continue;
				if (!ai.CanSenseTarget(guard)) continue;
				chosen = guard;
				best = distance;
			}
			return chosen;
		}
	}
}
