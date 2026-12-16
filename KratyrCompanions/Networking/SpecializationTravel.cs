using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionNetwork
	{
		private const float MaximumTravelStep = 40f;
		private static readonly int TravelSequenceKey = "KratyrCompanions.SpecializationTeleport".GetStableHashCode();
		private readonly struct TravelSample
		{
			internal readonly long Actor;
			internal readonly bool Mounted;
			internal readonly Vector3 Position;
			internal readonly float Time;
			internal readonly long Teleport;
			internal TravelSample(long actor, bool mounted, Vector3 position, float time, long teleport = 0L)
			{
				Actor = actor; Mounted = mounted; Position = position; Time = time; Teleport = teleport;
			}
		}
		private static readonly Dictionary<ZDOID, TravelSample> companionTravel = new Dictionary<ZDOID, TravelSample>();
		private static Dictionary<long, TravelSample> playerTravel = new Dictionary<long, TravelSample>();
		private static Dictionary<long, TravelSample> nextPlayerTravel = new Dictionary<long, TravelSample>();
		private static readonly Dictionary<(long Actor, CompanionKind Kind, SpecializationActivity Activity), (int Count, float Distance)> travelAwards
			= new Dictionary<(long, CompanionKind, SpecializationActivity), (int, float)>();
		private static readonly Dictionary<long, float> leadershipTravel = new Dictionary<long, float>();
		private static readonly Dictionary<(long Handler, long Lender), float> loanTravel = new Dictionary<(long, long), float>();
		private static long NearbyLender(ZDO data, long handler)
		{
			var state = CompanionState.Read(data, readNames: false);
			long lender = state.IsSummon ? GameAccess.SummonerId(data) : state.Owner;
			return state.Borrower == handler && lender != 0L && lender != handler && HandlerInRange(lender, data, 0f) ? lender : 0L;
		}
		private static bool TracksTravelExperience => Chronicle.Enabled || SpecializationEnabled || LeadershipTraining.Nearby > 0f;
		internal static void RecordSpecializationTeleport(Player player)
		{
			var data = TracksTravelExperience ? GameAccess.Data(player) : null;
			if (data != null && data.IsOwner()) data.Set(TravelSequenceKey, data.GetLong(TravelSequenceKey, 0L) + 1L);
		}

		private static void ClearSpecializationTravel()
		{
			companionTravel.Clear();
			playerTravel.Clear();
			nextPlayerTravel.Clear();
			travelAwards.Clear();
			leadershipTravel.Clear();
			loanTravel.Clear();
		}

		private static void SampleSpecializationTravel(ZDO data, bool mounted, float now)
		{
			var activity = mounted ? SpecializationActivity.MountedTravel : SpecializationActivity.Travel;
			long actor = ActivityHandler(data, activity);
			var id = data.m_uid;
			if (!handlers.TryGetValue(actor, out var handler) || RecallNetwork.TargetBusy(id) || HasPendingCommand(id))
			{
				companionTravel.Remove(id);
				return;
			}

			var position = data.GetPosition();
			bool sampled = companionTravel.TryGetValue(id, out var previous);
			companionTravel[id] = new TravelSample(actor, mounted, position, now);
			float range = mounted ? 6f : Math.Min(handler.Range, 30f);
			if (!sampled || previous.Actor != actor || previous.Mounted != mounted
				|| !playerTravel.TryGetValue(actor, out var previousPlayer) || previous.Time != previousPlayer.Time
				|| previousPlayer.Teleport != handler.Teleport
				|| now - previous.Time > 4f || (position - handler.Position).sqrMagnitude > range * range
				|| (previous.Position - previousPlayer.Position).sqrMagnitude > range * range) return;

			var handlerMove = handler.Position - previousPlayer.Position;
			var creatureMove = position - previous.Position;
			if (Math.Abs(handlerMove.y) > 12f || Math.Abs(creatureMove.y) > 12f) return;
			handlerMove.y = creatureMove.y = 0f;
			float handlerDistance = handlerMove.magnitude, creatureDistance = creatureMove.magnitude;
			if (!(handlerDistance >= 1f && handlerDistance <= MaximumTravelStep && creatureDistance >= 1f && creatureDistance <= MaximumTravelStep)
				|| Vector3.Dot(handlerMove, creatureMove) < 0.5f * handlerDistance * creatureDistance) return;

			if(!mounted && Chronicle.Enabled && !LeadershipAbilities.Holding(data,actor))
				Chronicle.Journey(data,actor,now,now-previous.Time,handlerDistance,creatureDistance);
			if (SpecializationEnabled)
			{
				float distance = Math.Min(handlerDistance, creatureDistance);
				var key = (actor, Specializations.Classify(data), activity);
				travelAwards.TryGetValue(key, out var award);
				travelAwards[key] = (award.Count + 1, Math.Max(award.Distance, distance));
			}
			if (LeadershipTraining.Nearby > 0f)
			{
				float seconds = Math.Min(3f, now - previous.Time);
				leadershipTravel[actor] = seconds;
				long lender = NearbyLender(data, actor);
				if (lender != 0L) loanTravel[(actor, lender)] = seconds;
			}
		}

		private static void FinishSpecializationTravel(float now)
		{
			foreach (var pair in travelAwards)
				GrantSpecialization(pair.Key.Actor, pair.Key.Kind, pair.Key.Activity, pair.Value.Distance / 100f, pair.Value.Count);
			foreach (var pair in leadershipTravel)
				AwardPlayerExperience(pair.Key, LeadershipAward, LeadershipTraining.Nearby * pair.Value / 60f);
			foreach (var pair in loanTravel)
				AwardPlayerExperience(pair.Key.Lender, LeadershipAward, LeadershipTraining.Nearby * pair.Value / 600f);
			travelAwards.Clear();
			leadershipTravel.Clear();
			loanTravel.Clear();
			nextPlayerTravel.Clear();
			foreach (var pair in handlers)
				nextPlayerTravel.Add(pair.Key, new TravelSample(pair.Key, false, pair.Value.Position, now, pair.Value.Teleport));
			(playerTravel, nextPlayerTravel) = (nextPlayerTravel, playerTravel);
		}
	}
}
