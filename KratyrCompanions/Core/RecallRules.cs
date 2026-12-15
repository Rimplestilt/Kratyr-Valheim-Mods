using System;

namespace Kratyr.Companions
{
	internal static class RecallRules
	{
		internal const int MaxQuality = 20, MaxBatch = 32;
		internal const float MaxArrivalRadius = 16f;
		internal const float CallArrivalRadius = 8f;
		internal const int MinCallCooldown = 30, BaseCallCooldown = 300, CallRankReduction = 5;
		internal const int MaxCallRank = 1 + (BaseCallCooldown - MinCallCooldown) / CallRankReduction;
		internal static int CallCooldown(int rank) => BaseCallCooldown - (Math.Max(1, Math.Min(MaxCallRank, rank)) - 1) * CallRankReduction;
		internal static bool CanCall(CompanionState state, long actor)
			=> state.Controller == actor && !state.AwaitingSlot && state.CanControl(actor);
		internal static bool CanCallFallen(CompanionState state, long actor)
			=> state.Handler == actor && !state.AwaitingSlot && state.CanControl(actor);
		internal static int Cooldown(int quality, float reduction = 0f) =>
			Math.Max(30, (int)Math.Ceiling((600 - (Quality(quality) - 1) * 30) * (1d - reduction)));
		internal static int Sickness(int quality) => Math.Max(0, 180 - (Quality(quality) - 1) * 10);
		internal static int Quality(int quality) => Math.Max(1, Math.Min(MaxQuality, quality));
		internal static float CostFactor(float skill) => 1f - Math.Max(0f, Math.Min(1f, skill)) / 3f;
		internal static int Cores(int creatures)
		{
			if (creatures <= 0) return 0;
			if (creatures <= 3) return 1;
			if (creatures <= 6) return 2;
			if (creatures <= 10) return 3;
			return creatures <= 15 ? 4 : 5;
		}
		internal static bool AllowsPortalFollow(CompanionState state, long actor, bool held)
			=> !held && CanRecall(state, actor, staff: true);

		internal static bool CanRecall(CompanionState state, long actor, bool staff)
		{
			if (actor == 0 || state.Lost || state.AwaitingSlot || state.Borrower != 0 && state.Borrower != actor
				|| state.Controller != 0 && state.Controller != actor) return false;
			return staff ? state.Controller == actor : state.Owner == actor;
		}
	}
}
