namespace Kratyr.Companions
{
	// Presentation only. The host still validates each command independently.
	internal readonly struct OverviewControls
	{
		internal readonly bool Following, Owner, Borrower, Available, Control, CanClaim, CanFollow,
			BorrowOnFollow, CanTransfer, Reassure, Combat;
		internal static bool ClaimUnowned(CompanionState state, long actor, bool enabled) =>
			enabled && state.CanTakeClaim(actor);

		internal OverviewControls(CompanionState state, long actor, CreatureMood mood, bool allowed, bool inRange,
			bool claimingAllowed, bool unclaimedFollow, bool claimingEnabled, bool combatAllowed)
		{
			Following = state.Controller == actor;
			Owner = actor != 0 && state.Owner == actor;
			Borrower = actor != 0 && state.Borrower == actor;
			Available = allowed && inRange;
			Control = Available && state.CanControl(actor);
			CanClaim = Owner && !state.Community ? Control && !state.IsSummon && claimingAllowed
				: Available && ClaimUnowned(state, actor, claimingAllowed);
			CanFollow = Available && !MoodRules.RefusesFollow(mood) && state.CanFollow(actor, unclaimedFollow);
			BorrowOnFollow = !state.Community && CanFollow && !Following && !Owner && !Borrower && state.Owner != 0;
			CanTransfer = !state.Community && Owner && state.Borrower != 0 && !state.AwaitingSlot && claimingEnabled;
			Reassure = !(Owner && state.Borrower != 0) && MoodRules.IsMild(mood);
			Combat = Control && combatAllowed;
		}
	}
}
