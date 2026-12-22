using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal enum StaffOrder { Command, Hold, Ability, Leadership, Resize, Dismiss }

	internal static partial class CompanionNetwork
	{
		private const string StaffOrderRpc = "KC_StaffOrder_v1";
		internal const int StaffSelectionLimit = 24;

		private static bool UtilityOrder(StaffOrder order,int value) => order is StaffOrder.Resize or StaffOrder.Hold ||
			order == StaffOrder.Command && value == (int)Command.Wander ||
			order==StaffOrder.Leadership && value==(int)CompanionAbility.Hold;


		internal static void RequestStaffOrder(StaffOrder order, int value, int argument, ZDOID[] workers, ZDOID[] targets)
		{
			if (!UtilityOrder(order,value) && BlockLocalOrder()) return;
			var player = Player.m_localPlayer;
			if (!IsReady || !player || player.IsDead() || player.IsTeleporting() || !CommandStaff.Equipped(player)) return;
			workers ??= Array.Empty<ZDOID>();
			targets ??= Array.Empty<ZDOID>();
			if (workers.Length > StaffSelectionLimit || targets.Length > AbilityProgression.StaffObjectMarks) return;
			if (order==StaffOrder.Leadership && value==(int)CompanionAbility.Feed) LeadershipAbilities.PrepareFeed(workers);
			if (order==StaffOrder.Leadership && value==(int)CompanionAbility.Target) CommandStaff.TimeTargetMarks(targets);
			long request = order == StaffOrder.Ability && value == (int)CompanionAbility.Rations ? WardenRations.NewRequest(out argument) : 0L;
			if (IsHost) HandleStaffOrder(0L, GameAccess.Data(player), player.GetPlayerName(), order, value, argument, workers, targets, request);
			else if (ZNet.instance.GetServerPeer() is ZNetPeer server)
			{
				var packet = new ZPackage();
				packet.Write(Protocol); packet.Write((int)order); packet.Write(value); packet.Write(argument);
				WriteStaffIds(packet, workers); WriteStaffIds(packet, targets);
				if (request != 0L) packet.Write(request);
				registered.InvokeRoutedRPC(server.m_uid, StaffOrderRpc, packet);
			}
		}

		private static void ReceiveStaffOrder(long sender, ZPackage packet)
		{
			if (!IsHost || packet == null || packet.Size() < 24 || packet.Size() > 32 + 12 * (StaffSelectionLimit + AbilityProgression.StaffObjectMarks)
				|| packet.ReadInt() != Protocol || ZNet.instance.GetPeer(sender) is not ZNetPeer peer || !peer.IsReady()) return;
			var player = ZDOMan.instance.GetZDO(peer.m_characterID);
			if (player?.GetOwner() != sender) return;
			var order = (StaffOrder)packet.ReadInt();
			int value = packet.ReadInt(), argument = packet.ReadInt();
			var workers = ReadStaffIds(packet, StaffSelectionLimit);
			var targets = ReadStaffIds(packet, AbilityProgression.StaffObjectMarks);
			bool rations = order == StaffOrder.Ability && value == (int)CompanionAbility.Rations;
			if (workers != null && targets != null && packet.Size() - packet.GetPos() == (rations ? 8 : 0))
				HandleStaffOrder(sender, player, peer.m_playerName, order, value, argument, workers, targets, rations ? packet.ReadLong() : 0L);
		}

		private static void HandleStaffOrder(long sender, ZDO player, string name, StaffOrder order, int value, int argument, ZDOID[] workers, ZDOID[] targets, long rationRequest)
		{
			if (player == null || player.GetBool(ZDOVars.s_dead, false) || !CommandStaff.Equipped(player)) return;
			long actor = GameAccess.PlayerId(player);
			if (actor == 0L) return;
			if (!UtilityOrder(order,value) && BlockOrderFor(player,sender)) return;
			long peer = sender == 0L ? ZNet.GetUID() : sender;
			if (order == StaffOrder.Ability)
			{
				var ability = (CompanionAbility)value;
				if (!CanUseAbilities || (uint)value >= (uint)CompanionAbilities.All.Length || CompanionAbilities.IsLeadership(ability)
					|| targets.Length > 1 && ability is not (CompanionAbility.WorkDetail or CompanionAbility.Haul) && !StaffEnemies.Supports(ability)) return;
				var selected = workers.Length == 0 ? null : AvailableStaffTargets(sender, player, name, actor, workers);
				if (workers.Length != 0 && selected.Count == 0) { Reply(sender, "No marked companions are available in command range."); return; }
				if (CompanionAbilities.Kind(ability) == CompanionKind.Summon)
				{
					if (selected != null && targets.Length == 0 && BeginCommand(sender)) SummonActions.StaffSummonSpell(peer, player, ability, selected);
					return;
				}
				HandleAbility(sender, player, name, ability, targets.Length == 0 ? ZDOID.None : targets[0], ZDOID.None,
					selected?.ToArray(), ability is CompanionAbility.WorkDetail or CompanionAbility.Haul || StaffEnemies.Supports(ability) && targets.Length > 0 ? targets : null, rationRequest, ability == CompanionAbility.Rations ? argument : 0);
				return;
			}
			var command = (Command)value;
			bool leadershipOrder = order is StaffOrder.Hold or StaffOrder.Leadership;
			var leadershipAbility = order == StaffOrder.Hold ? CompanionAbility.Hold : (CompanionAbility)value;
			if (leadershipOrder && (!CompanionAbilities.IsLeadership(leadershipAbility) || leadershipAbility == CompanionAbility.CallFollower)) return;
			if (!leadershipOrder && order is not (StaffOrder.Resize or StaffOrder.Dismiss) && (order != StaffOrder.Command || !(Rules.IsCombatOrder(command)
				|| command is Command.Follow or Command.Wander or Command.SetDistance or Command.PrioritizeClosest or Command.PrioritizeWeak or Command.PrioritizeStrong or Command.ConstructService))) return;
			if (workers.Length == 0 || !BeginCommand(sender)) return;
			var available = AvailableStaffTargets(sender, player, name, actor, workers);
			if (available.Count == 0) { Reply(sender, "No selected companions are available in command range."); return; }
			if (order == StaffOrder.Dismiss) { SummonActions.StaffDismiss(peer, player, available); return; }
			if (leadershipOrder)
			{
				LeadershipAbilities.StaffLeadership(peer, player, available.ToArray(), leadershipAbility, argument != 0, leadershipAbility is CompanionAbility.Enrage or CompanionAbility.Target or CompanionAbility.FocusFire or CompanionAbility.Guardian ? targets : null);
				return;
			}
			foreach (var id in available)
			{
				if (order == StaffOrder.Command && command is Command.Follow or Command.Wander)
				{
					// Recheck the requested direction on the host. Never toggle a stale selection.
					if (argument == 0 && StaffFollowTarget(ZDOMan.instance.GetZDO(id), actor, name, command))
						Handle(sender, player, name, id, command, 0, 0L, 0L, rateLimit: false);
					continue;
				}
				if (order == StaffOrder.Command && command == Command.ConstructService && !Construct.Valid(ZDOMan.instance.GetZDO(id))) continue;
				if (order == StaffOrder.Resize) LeadershipAbilities.StaffResize(player, id, argument);
				else Handle(sender, player, name, id, command, argument, 0L, 0L, rateLimit: false);
			}
		}

		private static List<ZDOID> AvailableStaffTargets(long sender, ZDO player, string name, long actor, ZDOID[] workers)
		{
			var local = sender == 0L ? Player.m_localPlayer : null;
			int leadership = local ? Leadership.Level(local) : Leadership.Level(player);
			var position = local ? local.transform.position : player.GetPosition();
			var available = new List<ZDOID>(workers.Length);
			foreach (var id in workers)
				if (!available.Contains(id) && StaffTarget(ZDOMan.instance.GetZDO(id), actor, name, position, leadership)) available.Add(id);
			return available;
		}

		// Caller has already checked StaffTarget (including permission and range).
		internal static bool StaffFollowTarget(ZDO data, long actor, string name, Command command)
		{
			if (data == null || data.GetLong(ZDOVars.s_user) != 0 || HasPendingCommand(data.m_uid) ||
				RecallNetwork.TargetBusy(data.m_uid)) return false;
			bool construct = Construct.Valid(data);
			var state = construct ? Construct.State(data) :
				GameAccess.ControlState(CompanionState.Read(data, readNames: false), GameAccess.IsSummon(data), GameAccess.SavedFollow(data), actor, name);
			return Rules.NeedsStaffFollow(command, actor, state, Plugin.Settings.UnclaimedFollow.Value)
				&& (command != Command.Follow || construct || !Loyalty.RefusesFollow(data));
		}

		internal static bool RiderCanCommand(ZDO data,long actor)
		{
			long rider=data.GetLong(ZDOVars.s_user,0L);
			return rider==0 || actor!=0 && KratyrTamingIntegration.RiderControl!=null && SaddleActor(rider)==actor;
		}

		internal static bool StaffTarget(ZDO data, long actor, string name, Vector3 origin, int leadership, bool followersOnly = false)
		{
			bool construct = Construct.Valid(data);
			if (actor == 0L || !construct && !GameAccess.Eligible(data) || data.GetBool(ZDOVars.s_dead, false) || CompanionFading.Blocking(data)
				|| !RiderCanCommand(data,actor)) return false;
			var state = construct ? Construct.State(data)
				: GameAccess.ControlState(CompanionState.Read(data, readNames: false), GameAccess.IsSummon(data), GameAccess.SavedFollow(data), actor, name);
			float range = CommandRangeFor(leadership, data, actor);
			return !state.Lost && !state.AwaitingSlot && state.CanControl(actor)
				&& (state.Controller == actor || !followersOnly && (state.Owner == actor || state.Borrower == actor))
				&& (data.GetPosition() - origin).sqrMagnitude <= range * range;
		}

		internal static void WriteStaffIds(ZPackage packet, ZDOID[] ids)
		{
			packet.Write(ids?.Length ?? 0);
			if (ids != null) foreach (var id in ids) packet.Write(id);
		}

		internal static ZDOID[] ReadStaffIds(ZPackage packet, int maximum)
		{
			if (packet == null || packet.Size() - packet.GetPos() < 4) return null;
			int count = packet.ReadInt();
			if (count < 0 || count > maximum || packet.Size() - packet.GetPos() < count * 12) return null;
			var ids = new ZDOID[count];
			for (int i = 0; i < count; i++) ids[i] = packet.ReadZDOID();
			return ids;
		}
	}
}
