using System;

namespace Kratyr.Companions
{
	[Flags]
	internal enum RevivalTargets
	{
		None = 0, KeeperPlayers = 1, Companions = 2, OtherPlayers = 8, OtherCompanions = 16,
		Default = KeeperPlayers | Companions | OtherPlayers, All = Default | OtherCompanions
	}

	internal static class RevivalDutyRules
	{
		internal const int BaseCooldown = 300, MinimumCooldown = 15, MaxRank = 58, OrderSeconds = 20;
		internal const float Reach = 2.5f, SearchRange = 18f;
		internal static int Cooldown(int rank) => BaseCooldown - 5 * (Math.Max(1, Math.Min(MaxRank, rank)) - 1);
		internal const int AutomaticBit = 4, VersionedBit = 32;
		internal static RevivalTargets Mode(int flags)
		{
			var mode = (RevivalTargets)(flags & (int)RevivalTargets.All);
			if ((flags & VersionedBit) == 0 && (mode & RevivalTargets.KeeperPlayers) != 0) mode |= RevivalTargets.OtherPlayers;
			return mode;
		}
		internal static bool Allows(RevivalTargets mode, bool player, bool personal)
			=> (mode & (player ? personal ? RevivalTargets.KeeperPlayers : RevivalTargets.OtherPlayers
				: personal ? RevivalTargets.Companions : RevivalTargets.OtherCompanions)) != 0;
	}
}
