using System;

namespace Kratyr.Companions
{
	[Flags]
	internal enum FollowNavigation : byte { None = 0, Detours = 1, Hop = 2, ClearSaplings = 4 }

	internal static class FollowRecovery
	{
		// Distances along the gate normal. A follower at the threshold can
		// finish crossing, but a gate behind the handler is never a shortcut.
		internal static int GateDirection(float follower, float handler)
		{
			if (Math.Abs(handler) < .75f || Math.Abs(follower) > 5f) return 0;
			int direction = Math.Sign(handler);
			return follower * direction <= .2f ? direction : 0;
		}

		internal static bool GateFloor(float start, float previous, float floor)
			=> Math.Abs(floor - previous) <= .32f && Math.Abs(floor - start) <= .8f;

		internal static float SeparationSquared(float x, float y, float z, bool drakeFlight)
			=> x * x + z * z + (drakeFlight ? 0f : y * y);

		internal static bool RemoteDrakeFlight(long rider, long occupant, long landed)
			=> rider != 0L && rider == occupant && rider != landed;

		internal static bool AcrossLip(float goalDistance, float alignment, float faceDistance)
			=> alignment > 0f && goalDistance * alignment >= faceDistance + .05f;

		internal static bool ShortDrop(float drop, float targetDrop)
			=> drop >= .12f && drop <= 1.25f && drop <= targetDrop + .2f;
		internal const float StepHeight = .5f;
		internal static float RiseLimit(float jumpHeight) => Math.Max(StepHeight, Math.Min(1.6f, jumpHeight - .18f));
		internal static bool CanLand(float rise, float jumpHeight, float distance, float reach)
			=> rise >= .1f && rise <= RiseLimit(jumpHeight) && distance > 0f
				&& distance <= (rise <= StepHeight ? Math.Max(3.5f, reach) : reach);

		internal struct TravelProgress
		{
			private float best, deadline;
			internal bool Blocked(float distance, float now)
			{
				// Lateral detours get time to work. Pacing back and forth cannot renew the order.
				if (deadline == 0f || distance <= best - .5f)
				{
					best = distance;
					deadline = now + 20f;
				}
				return now >= deadline;
			}
		}

		internal const int DetourCount = 8;
		internal const float RetrySeconds = 3f;
		internal const float StallSeconds = 2.5f;
		internal const float MaximumDetour = 16f;

		internal static (float Side, float Forward) Detour(int attempt, int firstSide, float clearance)
		{
			int width = (attempt / 4) * 2 + attempt % 2;
			float lateral = width switch { 0 => 2.5f, 1 => 5f, 2 => 9f, _ => 14f };
			int side = attempt % 4 < 2 ? firstSide : -firstSide;
			return (side * Math.Min(MaximumDetour, lateral + clearance), -width);
		}

		// A valid navmesh route may lead away from the handler while going around an obstacle.
		internal static bool HasProgress(float displacementSquared) => displacementSquared >= 0.25f;
		internal static bool WalkableStep(float start, float previous, float floor)
			=> floor >= start - 1f && floor <= start + .15f && floor >= previous - .75f && floor <= previous + .15f;
		internal static bool RestartForMovedGoal(float displacementSquared) => displacementSquared >= 4f;

		// The existing Auto Fill flag is stored as a byte. Older peers still read any nonzero byte as true.
		internal static byte Pack(bool autoFill, FollowNavigation navigation) => (byte)((autoFill ? 1 : 0) | ((byte)navigation << 1));
		internal static FollowNavigation Unpack(byte flags) => (FollowNavigation)((flags >> 1) & 7);
	}
}
