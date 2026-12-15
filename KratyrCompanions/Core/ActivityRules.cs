using System;

namespace Kratyr.Companions
{
	internal enum ActivityStage { Active, Idle, Settled, Sleeping }

	internal enum SleepBlock { None, Unavailable, Threat, Rider, Danger, Duty, Food, Episode }

	internal struct ForageProgress
	{
		private float best, deadline;
		internal bool Stalled(float distance, float now)
		{
			if (deadline == 0 || distance <= best - .35f)
			{
				best = distance;
				deadline = now + 6f;
			}
			return now >= deadline;
		}
	}

	internal static class ActivityRules
	{
		internal static bool NeedsFoodWake(bool commanded, bool hungry, bool alreadyHungry, bool seekingFood) =>
			hungry && (!commanded || !alreadyHungry || seekingFood);
		internal static string SleepRefusal(string name, CompanionKind kind, SleepBlock reason)
		{
			string action = kind switch
			{
				CompanionKind.Summon => "go dormant",
				CompanionKind.Construct => "enter standby",
				_ => "sleep"
			};
			string detail = reason switch
			{
				SleepBlock.Threat => " while on alert.",
				SleepBlock.Rider => " with a rider.",
				SleepBlock.Danger => " until it is safe and the ground is stable.",
				SleepBlock.Duty => " while carrying out another order.",
				SleepBlock.Food => " until it finishes feeding.",
				SleepBlock.Episode => " during this behavior episode.",
				_ => " right now."
			};
			return $"{name} does not want to {action}{detail}";
		}
		internal static ActivityStage IdleStage(float idle, int settleAfter) =>
			idle >= settleAfter ? ActivityStage.Settled : ActivityStage.Idle;
		internal static bool Ready(ActivityStage stage,float now,float awakeUntil,float idle,float threshold) =>
			stage == ActivityStage.Settled && now >= awakeUntil && idle >= threshold;
		internal static float Duration(int seconds, int energy, int stress, int fatigue) =>
			seconds * Math.Max(.65f,Math.Min(1.35f,1f + (energy - 50 + stress - fatigue) * .003f));
		internal static bool Completed(long now, long since, int duration) =>
			since <= 0 || since > now || now - since >= duration;
	}
}
