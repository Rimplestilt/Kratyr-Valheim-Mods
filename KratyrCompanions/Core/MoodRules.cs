using System;

namespace Kratyr.Companions
{
	internal enum CreatureMood
	{
		Normal, Scared, Lazy, Distracted, Independent, Vicious, Rebellious, Angry, Destructive, Restlessness, FoodSeeking, SocialDistress
	}

	internal enum DestructiveTargets { EnvironmentOnly, CraftingStations, PlayerStructures }
	internal enum MoodExpiry { Active, Expired, ClockRollback, InvalidTimestamp, ExcessDuration }

	internal readonly struct MoodOptions
	{
		internal readonly bool DestructiveEnabled;
		internal readonly DestructiveTargets Targets;
		internal readonly int ContentMin, ContentMax, ContentCooldown;
		internal MoodOptions(bool destructiveEnabled, DestructiveTargets targets, int contentMin, int contentMax, int contentCooldown)
		{
			DestructiveEnabled = destructiveEnabled;
			Targets = targets;
			ContentMin = contentMin;
			ContentMax = Math.Max(contentMin, contentMax);
			ContentCooldown = contentCooldown;
		}
	}

	internal static class MoodRules
	{
		private static readonly int[,] weights =
		{
			// Mild, Independent, Vicious, Rebellious, Angry
			{ 34, 24, 18, 10, 14 },
			{ 53, 22, 12, 6, 7 },
			{ 68, 18, 8, 4, 2 },
			{ 83, 11, 5, 1, 0 }
		};
		private static readonly string[] NormalText =
		{
			"is close to breaking away", "resents you", "is restless around you", "is wary of you", "is unsure of you",
			"is getting used to you", "is comfortable with you", "trusts you", "is happy to see you", "loves you"
		};

		internal static bool IsMild(CreatureMood mood) => mood == CreatureMood.Scared || mood == CreatureMood.Lazy || mood == CreatureMood.Distracted || mood is CreatureMood.Restlessness or CreatureMood.FoodSeeking or CreatureMood.SocialDistress;
		internal static bool IsHostile(CreatureMood mood) => mood == CreatureMood.Vicious || mood == CreatureMood.Rebellious || mood == CreatureMood.Angry;
		internal static bool ChallengesHold(CreatureMood mood) => mood is CreatureMood.Angry or CreatureMood.Vicious;
		internal static float HoldRefusalChance(CreatureMood mood) => ChallengesHold(mood) ? .8f : mood == CreatureMood.Rebellious ? .75f : 0f;
		internal static bool HoldCheckDue(CreatureMood mood, long now, long deadline)
			=> ChallengesHold(mood) && (deadline <= now || deadline > now + 10L);
		internal static bool CountsTime(bool followingNearby, bool riding, CreatureMood mood) => followingNearby && !riding && mood == CreatureMood.Normal;
		internal static bool RefusesFollow(CreatureMood mood) => mood == CreatureMood.Independent;
		internal static CreatureMood Active(CreatureMood mood, long expiry, long now)
			=> Expiration(mood, expiry, now, 0L, 0L, 0) == MoodExpiry.Active ? mood : CreatureMood.Normal;

		internal static MoodExpiry Expiration(CreatureMood mood, long expiry, long now, long started, long observed, int durationLimit)
		{
			int maximum = Duration(mood).Max;
			if (maximum == 0 || expiry <= 0 || started < 0 || durationLimit < 0 || durationLimit > maximum) return MoodExpiry.InvalidTimestamp;
			if (ClockRolledBack(now, started) || ClockRolledBack(now, observed)) return MoodExpiry.ClockRollback;
			if (expiry <= now) return MoodExpiry.Expired;
			int allowed = durationLimit == 0 ? maximum : durationLimit;
			// A Vicious swing may renew its eight-second window once without changing its normal roll.
			int swing = mood == CreatureMood.Vicious ? 8 : 0;
			if (expiry - now > Math.Max(allowed, swing) || started > 0 && expiry - started > allowed + swing)
				return MoodExpiry.ExcessDuration;
			return MoodExpiry.Active;
		}
		internal static bool ClockRolledBack(long now, long observed) => now >= 0L && observed > now && observed - now > 2L;

		internal static (int Min, int Max) Duration(CreatureMood mood)
		{
			switch (mood)
			{
				case CreatureMood.Scared: return (6, 20);
				case CreatureMood.Lazy: return (10, 25);
				case CreatureMood.Distracted: return (10, 30);
				case CreatureMood.Independent: return (60, 180);
				case CreatureMood.Vicious: return (8, 8);
				case CreatureMood.Rebellious: return (5, 15);
				case CreatureMood.Angry: return (120, 600);
				case CreatureMood.Destructive: return (5, 10);
				default: return (0, 0);
			}
		}

		internal static float Chance(float loyalty, float effectiveness, float riskScale, int stars, int leadership, bool content)
		{
			float distrust = 1f - LoyaltyRules.Clamp(loyalty, 0, 100) / 100f;
			float unreliability = 1f - LoyaltyRules.Clamp(effectiveness, 0, 100) / 100f;
			float chance = (0.025f + 0.24f * unreliability) * distrust * distrust + 0.02f * unreliability * unreliability;
			chance *= riskScale * (1f + stars * 0.20f) * (1f - LoyaltyRules.LeadershipFactor(leadership) * 0.65f);
			if (content) chance *= 0.10f + 0.75f * unreliability;
			return LoyaltyRules.Clamp(chance, 0f, 0.90f);
		}

		internal static CreatureMood Roll(float loyalty, int outcome, bool canFlee, bool destructiveEnabled)
		{
			int band = loyalty < 20f ? 0 : loyalty < 40f ? 1 : loyalty < 70f ? 2 : 3;
			int mild = weights[band, 0];
			int independent = weights[band, 1];
			int destructive = destructiveEnabled ? band < 2 ? 2 : band == 2 ? 1 : 0 : 0;
			if (outcome < mild)
			{
				if (canFlee && outcome * 2 < mild) return CreatureMood.Scared;
				return outcome % 2 == 0 ? CreatureMood.Lazy : CreatureMood.Distracted;
			}
			outcome -= mild;
			if (outcome < destructive) return CreatureMood.Destructive;
			if (outcome < independent) return CreatureMood.Independent;
			outcome -= independent;
			if (outcome < weights[band, 2]) return CreatureMood.Vicious;
			outcome -= weights[band, 2];
			return outcome < weights[band, 3] ? CreatureMood.Rebellious : CreatureMood.Angry;
		}

		internal static bool CanSootheByCommand(Command command) => command == Command.Reassure || command == Command.Follow ||
			command == Command.SetDistance || Rules.IsCombatOrder(command);

		internal static float RecoveryChance(CreatureMood mood, bool pet, float loyalty, float effectiveness)
		{
			switch (mood)
			{
				case CreatureMood.Scared: return pet ? 0.55f : 0.35f;
				case CreatureMood.Lazy: return pet ? 0.90f : 0.85f;
				case CreatureMood.Distracted: return pet ? 0.55f : 0.20f;
				case CreatureMood.Vicious:
				case CreatureMood.Rebellious:
				case CreatureMood.Angry:
					return pet ? (0.10f + 0.003f * loyalty + 0.0015f * effectiveness) * (mood == CreatureMood.Angry ? 0.65f : 1f) : 0f;
				default: return 0f;
			}
		}
		internal static int RecoveryCooldown(CreatureMood mood) => IsMild(mood) ? 5 : mood == CreatureMood.Angry ? 30 : 15;
		internal static int ContentSeconds(MoodOptions options, float effectiveness) =>
			options.ContentMin + (int)((options.ContentMax - options.ContentMin) * LoyaltyRules.Clamp(effectiveness, 0f, 100f) / 100f);
		internal static bool CanStartContent(CreatureMood mood, long contentUntil, long nextContent, long now) =>
			mood == CreatureMood.Normal && now >= contentUntil && now >= nextContent;

		internal static string Description(CreatureMood mood, int loyalty, bool content)
		{
			switch (mood)
			{
				case CreatureMood.Scared: return "is scared";
				case CreatureMood.Lazy: return "is feeling lazy";
				case CreatureMood.Distracted: return "is distracted";
				case CreatureMood.Restlessness: return "is pacing";
				case CreatureMood.FoodSeeking: return "is looking for food";
				case CreatureMood.SocialDistress: return "is seeking company";
				case CreatureMood.Independent: return "is doing its own thing";
				case CreatureMood.Vicious: return "is lashing out";
				case CreatureMood.Rebellious: return "is rebellious";
				case CreatureMood.Angry: return "is angry";
				case CreatureMood.Destructive: return "feels destructive";
				default: return content ? "is content" : NormalText[Math.Min(9, Math.Max(0, loyalty / 10))];
			}
		}
		internal static bool CanTargetPiece(DestructiveTargets selection, bool playerPlaced, bool craftingStation) =>
			!playerPlaced || selection == DestructiveTargets.PlayerStructures || selection == DestructiveTargets.CraftingStations && craftingStation;
	}
}
