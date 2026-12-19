using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionNetwork
	{
		private readonly struct HandlerPosition
		{
			internal readonly float Range;
			internal readonly Vector3 Position;
			internal readonly string Name;
			internal readonly long Teleport;
			internal readonly bool DrakeFlight;

			internal HandlerPosition(float range, Vector3 position, string name, ZDO player, Player local = null)
			{
				DrakeFlight = FollowerNavigation.DrakeFlight(local, player);
				Range = range; Position = position; Name = name; Teleport = player?.GetLong(TravelSequenceKey, 0L) ?? 0L;
			}
		}

		private static readonly HashSet<ZDOID> trackedFollowers = new HashSet<ZDOID>();
		private static readonly Dictionary<ZDOID, float> separatedSince = new Dictionary<ZDOID, float>();
		private static readonly Dictionary<long, HandlerPosition> handlers = new Dictionary<long, HandlerPosition>();
		private static float nextLossCheck, nextFollowerScan;

		private static void TrackFollower(ZDOID id) => trackedFollowers.Add(id);

		private static void ClearFollowerLoss()
		{
			trackedFollowers.Clear();
			separatedSince.Clear();
			handlers.Clear();
			nextLossCheck = nextFollowerScan = 0f;
		}

		private static void TickFollowerLoss()
		{
			bool tracksLoss = FollowerLoss.Enabled, tracksTravel = TracksTravelExperience;
			if (!tracksLoss && !tracksTravel)
			{
				if (trackedFollowers.Count != 0 || separatedSince.Count != 0) ClearFollowerLoss();
				if (playerTravel.Count != 0 || companionTravel.Count != 0) ClearSpecializationTravel();
				return;
			}
			float now = Time.unscaledTime;
			if (now < nextLossCheck || GameAccess.Objects is not Dictionary<ZDOID, ZDO> objects) return;
			nextLossCheck = now + 2f;
			if (now >= nextFollowerScan)
			{
				// Reconcile saved assignments and growth replacements. Commands update the index immediately.
				nextFollowerScan = now + 20f;
				foreach (var data in RosterIndex.Entries(objects))
					if (tracksTravel && Construct.Valid(data) && Construct.State(data).Controller != 0L
						|| (data.GetLong(CompanionState.ControllerKey, 0L) != 0 || tracksTravel
						&& (data.GetLong(ZDOVars.s_user, 0L) != 0 || data.GetLong(CompanionState.RevisionKey, 0L) == 0L && GameAccess.SavedFollow(data).Length != 0))
						&& data.GetLong(CompanionState.LostKey, 0L) == 0 && GameAccess.Tamed(data))
						TrackFollower(data.m_uid);
			}
			if (!tracksTravel && (playerTravel.Count != 0 || companionTravel.Count != 0)) ClearSpecializationTravel();
			if (!tracksLoss && separatedSince.Count != 0) separatedSince.Clear();
			if (trackedFollowers.Count == 0)
			{
				if (playerTravel.Count != 0) ClearSpecializationTravel();
				return;
			}
			handlers.Clear();
			var local = Player.m_localPlayer;
			if (local && !local.IsDead() && !local.IsTeleporting() && !RecallNetwork.IsTravelling(local.GetPlayerID()))
				handlers[local.GetPlayerID()] = new HandlerPosition(CommandRangeFor(Leadership.Level(local)),
					local.transform.position, local.GetPlayerName(), GameAccess.Data(local), local);
			foreach (var peer in ZNet.instance.GetPeers())
			{
				var player = ZDOMan.instance.GetZDO(peer.m_characterID);
				long actor = GameAccess.PlayerId(player);
				if (actor != 0 && !player.GetBool(ZDOVars.s_dead, false) && !RecallNetwork.IsTravelling(actor))
					handlers[actor] = new HandlerPosition(CommandRangeFor(Leadership.Level(player)), player.GetPosition(), peer.m_playerName, player);
			}
			var bounds = HostBounds;
			trackedFollowers.RemoveWhere(id =>
			{
				if (tracksTravel && objects.TryGetValue(id, out var construct) && Construct.Valid(construct) && Construct.State(construct).Controller != 0L)
				{
					SampleSpecializationTravel(construct, mounted: false, now);
					return false;
				}
				if (!objects.TryGetValue(id, out var data) || !GameAccess.Tamed(data) || data.GetBool(ZDOVars.s_dead, false)
					|| data.GetLong(CompanionState.LostKey, 0L) == 1)
				{
					separatedSince.Remove(id);
					companionTravel.Remove(id);
					return true;
				}
				long actor = data.GetLong(CompanionState.ControllerKey, 0L);
				if (CompanionFading.Blocking(data))
				{
					separatedSince.Remove(id);
					companionTravel.Remove(id);
					return false;
				}
				bool mounted = data.GetLong(ZDOVars.s_user, 0L) != 0L;
				if (tracksTravel) SampleSpecializationTravel(data, mounted, now);
				if (actor == 0)
				{
					separatedSince.Remove(id);
					return !(tracksTravel && (mounted || data.GetLong(CompanionState.RevisionKey, 0L) == 0L && GameAccess.SavedFollow(data).Length != 0))
						&& !HasPendingCommand(id);
				}
				if (!tracksLoss || mounted || LeadershipAbilities.Holding(data)) { separatedSince.Remove(id); return false; }
				if (!handlers.TryGetValue(actor, out var handler) || HasPendingCommand(id) || RecallNetwork.TargetBusy(id))
				{
					separatedSince.Remove(id);
					return false;
				}
				float range = handler.Range + Specializations.BenefitsFor(data, actor)[HandlingEffect.CommandRange];
				float threshold = Rules.LostDistance(FollowerLoss.Distance, range,
					bounds.Effective(data.GetLong(CompanionState.DistanceKey, 0L)) / 100f);
				if (!(FollowerNavigation.Separation(data.GetPosition() - handler.Position, handler.DrakeFlight) > threshold * threshold))
				{
					separatedSince.Remove(id);
					return false;
				}
				if (!separatedSince.TryGetValue(id, out float since)) separatedSince[id] = now;
				else if (now - since >= 12f)
					MarkFollowerLost(id, data.GetLong(CompanionState.RevisionKey, 0L), actor, handler.Name, handler.Position, range);
				return false;
			});
			if (tracksTravel) FinishSpecializationTravel(now);
		}
	}
}
