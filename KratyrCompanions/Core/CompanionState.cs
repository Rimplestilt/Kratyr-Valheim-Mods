using System;
using System.Collections.Generic;
using System.Globalization;

namespace Kratyr.Companions
{
	internal enum Command
	{
		Claim = 1, Release, Follow, Wander, Aggressive, Passive, SetDistance,
		Defensive, OfferLoan, RecallLoan, ReturnLoan, Guard, Reassure, Transfer, RemoveLost,
		PrioritizeClosest, PrioritizeWeak, PrioritizeStrong, FollowPlayerCombat, ConstructService, IgnoreDeer, TargetDeer, GuardFollowers, CommunityClaim
	}
	internal enum CompanionKind { Summon, Beast, Enemy, Construct }
	internal enum SummonGroup { Following, Lost, NotFollowing, Loaned }
	internal enum CombatMode { Aggressive, Passive, Defensive, Guard, FollowPlayer, GuardFollowers }
	internal enum TargetPriority { Closest, Weak, Strong }
	internal enum FollowMovement { Hold, Approach, BackOff }
	internal struct CompanionState
	{
		internal static readonly int GuestRidingKey = "KT.GuestRiding.Owner.v1".GetStableHashCode();
		internal long SharingOwner => !AwaitingSlot && Borrower == 0 && CanControl(Owner) ? Owner : 0L;
		internal static readonly int OwnerKey = "KratyrCompanions.Owner".GetStableHashCode();
		internal static readonly int ControllerKey = "KratyrCompanions.Controller".GetStableHashCode();
		internal static readonly int RevisionKey = "KratyrCompanions.Revision".GetStableHashCode();
		internal static readonly int CombatKey = "KratyrCompanions.Combat".GetStableHashCode();
		internal static readonly int PriorityKey = "KratyrCompanions.TargetPriority".GetStableHashCode();
		internal static readonly int IgnoreDeerKey = "KratyrCompanions.IgnoreDeer".GetStableHashCode();
		internal static readonly int DistanceKey = "KratyrCompanions.DistanceCm".GetStableHashCode();
		internal static readonly int SummonKey = "KratyrCompanions.Summon".GetStableHashCode();
		internal static readonly int CommunityKey = "KratyrCompanions.Community".GetStableHashCode();
		internal static readonly int LoanableKey = "KratyrCompanions.Loanable".GetStableHashCode();
		internal static readonly int BorrowerKey = "KratyrCompanions.Borrower".GetStableHashCode();
		internal static readonly int OwnerNameKey = "KratyrCompanions.OwnerName".GetStableHashCode();
		internal static readonly int BorrowerNameKey = "KratyrCompanions.BorrowerName".GetStableHashCode();
		internal static readonly int AwaitingSlotKey = "KratyrCompanions.AwaitingSlot".GetStableHashCode();
		internal static readonly int LostKey = "KratyrCompanions.Lost".GetStableHashCode();
		internal long Owner, Controller, Revision, Combat, Priority, DistanceCm, Summon;
		internal long Borrower;
		internal bool Community, Loanable, AwaitingSlot, Lost, IgnoreDeer;
		internal string OwnerName, BorrowerName;
		internal bool CountsClaim(long actor) => actor != 0 && Owner == actor && !Community && !AwaitingSlot;
		internal bool CanShare(long actor) => !IsSummon && !Community && Borrower == 0 && CanControl(actor);
		internal bool CanTakeClaim(long actor) => !IsSummon && CanControl(actor) && (Community ? Controller == actor : Owner == 0);
		internal bool IsSummon => Summon == 1;
		internal bool FollowingUnclaimed(long actor) => actor != 0 && Owner == 0 && Borrower == 0 && !IsSummon
			&& Controller == actor && !Lost && !AwaitingSlot;
		// Loss benefits never confer claim, spending or revival permissions.
		internal int DeathRewardPool(int total) => Owner != 0 || IsSummon ? total : (int)(total * 4L / 5L);
		internal bool IdleForBondReward => Owner == 0 && Borrower == 0 && Controller == 0 && !Lost && !AwaitingSlot && !IsSummon;
		internal long LossRecipient => Owner != 0 ? Owner : FollowingUnclaimed(Controller) ? Controller : 0L;
		internal long Handler => Controller != 0 ? Controller : Borrower != 0 ? Borrower : Owner;
		internal CombatMode Mode => (CombatMode)Combat;
		internal TargetPriority PriorityMode => ReadPriority(Priority);
		internal static TargetPriority ReadPriority(long value) =>
			value == (long)TargetPriority.Weak || value == (long)TargetPriority.Strong ? (TargetPriority)value : TargetPriority.Closest;
		internal bool IsPassive => Mode == CombatMode.Passive;
		internal bool ClearOrphanedLoan()
		{
			if (Owner != 0 || Borrower == 0) return false;
			if (Controller == Borrower) { Controller = 0; Lost = false; }
			Borrower = 0;
			BorrowerName = "";
			Loanable = false;
			return true;
		}
		internal static CompanionState Read(ZDO zdo, bool readNames = true) => new CompanionState
		{
			Owner = zdo.GetLong(OwnerKey, 0L), Controller = zdo.GetLong(ControllerKey, 0L),
			Revision = zdo.GetLong(RevisionKey, 0L), Combat = zdo.GetLong(CombatKey, 0L), Priority = zdo.GetLong(PriorityKey, 0L),
			DistanceCm = zdo.GetLong(DistanceKey, 0L), Summon = zdo.GetLong(SummonKey, 0L),
			Community = zdo.GetLong(CommunityKey, 0L) == 1,
			Borrower = zdo.GetLong(BorrowerKey, 0L), Loanable = zdo.GetLong(LoanableKey, 0L) == 1,
			AwaitingSlot = zdo.GetLong(AwaitingSlotKey, 0L) == 1,
			Lost = zdo.GetLong(LostKey, 0L) == 1,
			IgnoreDeer = zdo.GetLong(IgnoreDeerKey, 0L) == 1,
			OwnerName = readNames ? zdo.GetString(OwnerNameKey, "") : null,
			BorrowerName = readNames ? zdo.GetString(BorrowerNameKey, "") : null
		};
		// Owner remembers the contributor for the zero-bond fallback. A guest is
		// a handling partner only while following, never a persistent loan.
		internal void StopFollowing()
		{
			Controller = 0;
			if (!Community) return;
			Borrower = 0;
			BorrowerName = "";
			Loanable = true;
		}
		internal void Write(ZDO zdo)
		{
			long sharedBy = zdo.GetLong(GuestRidingKey, 0L);
			if (sharedBy != 0 && (sharedBy != Owner || Borrower != 0)) zdo.Set(GuestRidingKey, 0L);
			if (Community || zdo.GetLong(CommunityKey, 0L) != 0) zdo.Set(CommunityKey, Community ? 1L : 0L);
			zdo.Set(OwnerKey, Owner);
			zdo.Set(ControllerKey, Controller);
			zdo.Set(CombatKey, Combat);
			if (Priority != 0L || zdo.GetLong(PriorityKey, 0L) != 0L) zdo.Set(PriorityKey, Priority);
			if (IgnoreDeer || zdo.GetLong(IgnoreDeerKey, 0L) != 0L) zdo.Set(IgnoreDeerKey, IgnoreDeer ? 1L : 0L);
			zdo.Set(DistanceKey, DistanceCm);
			zdo.Set(SummonKey, Summon);
			zdo.Set(BorrowerKey, Borrower);
			zdo.Set(LoanableKey, Loanable ? 1L : 0L);
			zdo.Set(AwaitingSlotKey, AwaitingSlot ? 1L : 0L);
			if (Lost || zdo.GetLong(LostKey, 0L) != 0L) zdo.Set(LostKey, Lost ? 1L : 0L);
			zdo.Set(OwnerNameKey, OwnerName ?? "");
			zdo.Set(BorrowerNameKey, BorrowerName ?? "");
			zdo.Set(RevisionKey, Revision);
		}
		internal bool CanOrderLoan(long actor) => Borrower == actor && !AwaitingSlot && CanControl(actor);

		internal bool CanControl(long player) => player != 0 && !Lost
			&& (Borrower != 0 ? Borrower == player : Owner == 0 || Owner == player)
			&& (Controller == 0 || Controller == player);

		internal bool CanFollow(long player, bool unclaimedFollow) => player != 0 && !Lost
			&& (CanControl(player) && (Owner != 0 || unclaimedFollow)
				|| Owner != 0 && Borrower == 0 && Controller == 0 && Loanable);
	}
	internal struct DistanceBounds
	{
		internal readonly int Min, Max, Default;
		internal readonly bool Enabled;
		internal DistanceBounds(int min, int max, int defaultCm, bool enabled = true)
		{
			Min = System.Math.Max(50, System.Math.Min(10000, min));
			Max = System.Math.Max(Min, System.Math.Min(10000, max));
			Default = System.Math.Max(Min, System.Math.Min(Max, defaultCm));
			Enabled = enabled;
		}
		internal int Clamp(long value) => (int)System.Math.Max(Min, System.Math.Min(Max, value));
		internal int Effective(long value) => value == 0 ? Default : Clamp(value);
	}
	internal sealed class FollowerProgression
	{
		internal const string DefaultMilestones = "4:2, 8:3, 12:4, 16:5, 20:6, 25:7, 30:8, 36:9, 42:10, 50:11, 60:12, 70:13, 80:14, 90:15, 100:16, 120:17, 150:18, 200:19, 300:20, 400:21, 500:22";
		internal static readonly FollowerProgression Default = Parse(DefaultMilestones);
		private readonly (int Level, int Slots)[] milestones;

		private FollowerProgression((int Level, int Slots)[] milestones) => this.milestones = milestones;

		internal static FollowerProgression Parse(string value)
		{
			if (string.IsNullOrWhiteSpace(value)) return new FollowerProgression(Array.Empty<(int, int)>());
			var entries = value.Split(',');
			var parsed = new (int Level, int Slots)[entries.Length];
			int previousLevel = 0, previousSlots = 0;
			for (int i = 0; i < entries.Length; i++)
			{
				var pair = entries[i].Split(':');
				if (pair.Length != 2
					|| !int.TryParse(pair[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int level) || level <= previousLevel
					|| !int.TryParse(pair[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out int slots) || slots < previousSlots || slots > 10000)
					return null;
				parsed[i] = (level, slots);
				previousLevel = level;
				previousSlots = slots;
			}
			return new FollowerProgression(parsed);
		}

		internal int Limit(int level, int baseSlots)
		{
			if (baseSlots < 0) return baseSlots;
			int slots = baseSlots;
			foreach (var milestone in milestones)
			{
				if (level < milestone.Level) break;
				slots = Math.Max(baseSlots, milestone.Slots);
			}
			return slots;
		}
	}
	internal static class Rules
	{
		private static readonly HashSet<string> Beasts = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{
			"Asksvin", "Bat", "Bjorn", "Boar", "BonemawSerpent", "Chicken", "Deer", "Hare", "Hen", "Lox", "Moose", "Neck",
			"Seal", "Serpent", "Volture", "Wolf", "Fox_TW", "FoxCub_TW", "GrizzlyBear_TW", "BlackBear_TW", "Razorback_TW",
			"Prowler_TW", "ArcticBat_TW", "ArcticBear_TW", "ArcticMammoth_TW", "ArcticSerpent_TW", "ArcticWolf_TW",
			"Darkhorn", "Darkhorn_TW", "Crocodile", "SA_Crocodile", "Shark_TW", "SA_Dolphin", "SA_Orca", "SA_HumboldtSquid",
			"SA_RightWhale", "SA_BlueShark", "SA_WhiteShark", "SA_HammerHeadShark", "SA_TigerShark", "SA_WhaleShark",
			"SA_BlueTurtle", "SA_GreenTurtle", "SA_RedTurtle", "SA_YellowTurtle", "SA_LeatherbackSeaTurtle"
		};
		internal static CompanionKind Classify(bool summon, string prefab, bool animalFaction, ISet<string> extraBeasts, ISet<string> extraEnemies)
		{
			if (summon) return CompanionKind.Summon;
			if (extraEnemies?.Contains(prefab) == true) return CompanionKind.Enemy;
			return animalFaction || Beasts.Contains(prefab) || extraBeasts?.Contains(prefab) == true ? CompanionKind.Beast : CompanionKind.Enemy;
		}
		internal static bool IsPersonal(CompanionState state, long actor) => actor != 0 && (state.Owner == actor || state.Controller == actor);
		internal static SummonGroup GroupSummon(CompanionState state, long actor)
		{
			if (state.Borrower != 0 && state.Borrower != actor) return SummonGroup.Loaned;
			if (state.Controller != actor) return SummonGroup.NotFollowing;
			return state.Lost ? SummonGroup.Lost : SummonGroup.Following;
		}
		internal static bool CanBecomeLost(CompanionState state, long actor)
			=> actor != 0 && state.Controller == actor && !state.Lost && !state.AwaitingSlot;
		internal static bool CanRecoverLost(CompanionState state, long actor, float distanceSquared, float range)
			=> state.Lost && actor != 0 && state.Controller == actor && distanceSquared <= range * range;
		internal static CompanionState SetLost(CompanionState state, bool lost)
		{
			state.Lost = lost;
			state.Revision++;
			return state;
		}
		internal static float LostDistance(float configured, float recoveryRange, float followDistance)
			=> Math.Max(Math.Max(150f, configured), Math.Max(2f * recoveryRange, followDistance + 10f));

		internal static float LeadershipRadius(float baseRadius, int minimumLevel, float metresPerLevel, int leadership)
			=> baseRadius + Math.Max(0f, (float)leadership - minimumLevel) * metresPerLevel;

		internal static float TacticalRange(float baseRange, float bonus, float reference, float maximum, float leadership, float creatureBonus)
		{
			if (!(maximum > 0f) || float.IsInfinity(maximum)) return 0f;
			var fraction = reference > 0f && !float.IsNaN(leadership) ? Math.Max(0f, leadership / reference) : 0f;
			float range = (baseRange + bonus * fraction) * (1f + Math.Max(0f, creatureBonus));
			return float.IsNaN(range) ? 0f : Math.Max(0f, Math.Min(maximum, range));
		}
		// A new guest ride requires the owner to be spending the points. Stopping Follow shifts the charge until dismount.
		internal static bool SharedMountSlot(long controller,long grantedBy,long eligibleOwner)
			=> controller!=0 && controller==grantedBy && controller==eligibleOwner;
		internal static bool CanStopSharedRide(long actor,long owner,long controller,long grant,long rider)
			=> actor!=0 && actor==owner && SharedMountSlot(controller,grant,owner) && rider!=0 && rider!=actor;
		internal static bool ChargeRider(long actor,long controller,long rider)
			=> controller==0 && actor!=0 && actor==rider;
		internal static bool ConfirmedRide(bool attached, bool ownsMountData, long riderPeer, long saddleUser)
			=> attached && ownsMountData && riderPeer != 0L && riderPeer == saddleUser;
		// Character.UpdateFlying multiplies the input vector by fly speed.
		// Slow near the anchor so a fast flyer does not oscillate across it.
		internal static float HoverCorrection(float distance, float speed)
		{
			if (!(distance > 0.12f) || !(speed > 0f)) return 0f;
			return Math.Min(1f, Math.Min(2f, distance * 2f) / speed);
		}
		internal static bool ParkedByOwner(long actor,long owner,long controller,long borrower)
			=> actor!=0 && actor==owner && controller==0 && borrower==0;
		internal static bool CanRestParked(long actor, CompanionState state) =>
			state.CountsClaim(actor) && !state.IsSummon && state.Controller == 0 && state.Borrower == 0 && state.CanControl(actor);
		internal static bool CanGiveTacticalOrder(long actor, CompanionState state, long stationedBy)
			=> state.CanControl(actor) && !state.AwaitingSlot && (!state.IsSummon || state.Owner != 0L)
				&& (state.Controller == actor || stationedBy == actor);
		internal static bool Full(int count, int limit) => limit >= 0 && count >= limit;
		internal static bool IsCombatOrder(Command command) => command is Command.Aggressive or Command.Passive or Command.Defensive
			or Command.Guard or Command.FollowPlayerCombat or Command.GuardFollowers;
		internal static bool PreferCombatTarget(TargetPriority priority, float hp, float distance, float bestHp, float bestDistance) =>
			hp == bestHp || priority == TargetPriority.Closest ? distance < bestDistance
				: priority == TargetPriority.Strong ? hp > bestHp : hp < bestHp;
		internal static bool SwitchCombatTarget(TargetPriority priority, bool prey, bool currentPrey,
			float health, float distanceSquared, float currentHealth, float currentDistanceSquared, bool keepCurrent)
		{
			if (priority != TargetPriority.Weak && prey != currentPrey) return !prey;
			if (!keepCurrent) return PreferCombatTarget(priority, health, distanceSquared, currentHealth, currentDistanceSquared);
			// Keep a sensed target until the alternative is substantially better. Distances are squared.
			if (priority == TargetPriority.Strong && health > currentHealth * 1.25f
				|| priority == TargetPriority.Weak && health < currentHealth * 0.8f) return true;
			bool similarHealth = health >= currentHealth * 0.8f && health <= currentHealth * 1.25f;
			return (priority == TargetPriority.Closest || similarHealth) && distanceSquared < currentDistanceSquared * 0.49f;
		}
		internal static bool IsFollowerOrder(Command command) => command == Command.Follow || command == Command.Wander || IsCombatOrder(command);
		internal static bool CanAutoFill(long actor, CompanionState state) =>
			actor != 0 && state.Owner == actor && state.Controller == 0 && state.Borrower == 0 && !state.Loanable && !state.AwaitingSlot && !state.Lost;
		internal static bool NeedsStaffFollow(Command command, long actor, CompanionState state, bool unclaimed)
		{
			if (state.AwaitingSlot || state.IsSummon && state.Owner == 0 || !state.CanControl(actor)) return false;
			if (command == Command.Wander) return state.Controller == actor;
			return command == Command.Follow && state.Controller == 0 && state.CanFollow(actor, unclaimed);
		}

		internal static bool NeedsFollowerOrder(Command command, long actor, CompanionState state)
		{
			if (state.Controller != actor || !state.CanControl(actor) || state.IsSummon && (state.AwaitingSlot || state.Owner == 0)) return false;
			switch (command)
			{
				case Command.Wander: return true;
				case Command.Aggressive: return state.Mode != CombatMode.Aggressive;
				case Command.Passive: return state.Mode != CombatMode.Passive;
				case Command.Defensive: return state.Mode != CombatMode.Defensive;
				case Command.GuardFollowers: return state.Mode != CombatMode.GuardFollowers;
				case Command.Guard: return state.Mode != CombatMode.Guard;
				case Command.FollowPlayerCombat: return state.Mode != CombatMode.FollowPlayer;
				default: return false;
			}
		}
		internal static float NeckHealingAmount(float health, float maximum, float percent) =>
			Math.Max(0f, Math.Min(maximum - health, maximum * percent / 100f));
		internal static float PassiveTameHealing(float maximum, float elapsed, float baseline, float warmth, float nativeFedSeconds)
		{
			float nativeFedRate = nativeFedSeconds > 0f ? 6000f / nativeFedSeconds : 0f;
			return maximum * (Math.Max(baseline, nativeFedRate) + warmth) * elapsed / 6000f;
		}
		internal static FollowMovement FollowSpacing(float distance, float desired)
		{
			const float tolerance = 0.5f;
			if (distance > desired + tolerance) return FollowMovement.Approach;
			return distance < desired - tolerance ? FollowMovement.BackOff : FollowMovement.Hold;
		}
		internal static float NeckCooldownFactor(float bloodMagic) => 1f - 0.5f * Math.Max(0f, Math.Min(100f, bloodMagic)) / 100f;
		internal static bool SameSummoner(long original, long actor, string savedName, string legacyName) =>
			actor != 0 && (original != 0 ? original == actor : !string.IsNullOrEmpty(legacyName) && savedName == legacyName);
		internal static int LeadershipClaimLimit(int limit, int level, int levelsPerBonus, int slotsPerBonus) =>
			limit < 0 ? limit : limit + System.Math.Min(500, System.Math.Max(0, level)) / levelsPerBonus * slotsPerBonus;

		internal static CompanionState AssignSummonSlot(CompanionState summon, int followers, int limit)
		{
			summon.Controller = Full(followers, limit) ? 0 : summon.Owner;
			summon.AwaitingSlot = false;
			summon.Lost = false;
			summon.Revision++;
			return summon;
		}
		internal static string Decide(Command action, long actor, CompanionState current, bool claiming, bool unclaimedFollow, int claims, int followers, int maxClaims, int maxFollowers, out CompanionState next, int distanceCm = 0, bool combatEnabled = true, bool distanceEnabled = true, int minDistanceCm = 200, int maxDistanceCm = 2000, string actorName = "", long recipient = 0L, string recipientName = "", float borrowerBond = 0f, bool staffRoom = false)
		{
			next = current;
			if (action == Command.RemoveLost)
			{
				if (!current.Lost || actor == 0 || current.Controller != actor) return "This creature is no longer one of your lost followers.";
				next = SetLost(current, false);
				next.StopFollowing();
				return null;
			}
			if (current.Lost) return "This follower is lost. Move within range to regain its attention.";
			bool owner = actor != 0 && current.Owner == actor;
			if (current.Community && action is Command.Release or Command.OfferLoan or Command.ReturnLoan or Command.RecallLoan or Command.Transfer)
				return "Make this community follower yours first.";
			if (action == Command.Release && owner && current.Borrower != 0) return "Recall the loan before releasing this claim.";
			bool allowed = action == Command.RecallLoan || action == Command.Transfer ? owner
				: action == Command.Follow ? current.CanFollow(actor, unclaimedFollow)
				: current.CanControl(actor);
			if (!allowed) return "This creature is unavailable to you.";
			if (current.IsSummon && (current.Owner == 0 || action == Command.Claim || action == Command.Release))
				return "Summon ownership comes from the summoning staff.";
			if (current.IsSummon && current.AwaitingSlot) return "This summon is waiting for its staff limit check.";
			switch (action)
			{
				case Command.Reassure:
					break;
				case Command.CommunityClaim:
					if (!claiming) return "Claiming is disabled by the host.";
					if (!current.CanShare(actor)) return "Only unclaimed or personally owned permanent companions can be shared.";
					next.Owner = actor;
					next.OwnerName = actorName;
					next.Community = next.Loanable = true;
					break;
				case Command.Claim:
					if (!claiming) return "Claiming is disabled by the host.";
					if (!current.CanTakeClaim(actor)) return current.Community ? "This community creature must follow you first." : "Already claimed.";
					next.Community = next.Loanable = false;
					next.Borrower = 0;
					next.BorrowerName = "";
					if (Full(claims, maxClaims)) return "Claim limit reached.";
					next.Owner = actor;
					next.OwnerName = actorName;
					break;
				case Command.Release:
					if (current.Owner != actor) return "Only the owner can release a claim.";
					if (!claiming) return "Claiming is disabled by the host.";
					next.Owner = 0;
					next.OwnerName = "";
					next.Borrower = 0;
					next.BorrowerName = "";
					next.Loanable = false;
					if (!unclaimedFollow) next.Controller = 0;
					break;
				case Command.Transfer:
					if (!claiming) return "Claiming is disabled by the host.";
					if (recipient == 0 || recipient == actor || current.Borrower != recipient ||
						current.Controller != 0 && current.Controller != recipient) return "The active loan changed.";
					if (Full(claims, maxClaims)) return "The borrower has no free claim slot.";
					if (current.IsSummon && !(borrowerBond >= 100f)) return "The borrower needs 100 Bond with this summon.";
					if (current.IsSummon && !staffRoom) return "The borrower has no free slot for this summon type.";
					next.Owner = recipient;
					next.OwnerName = recipientName;
					next.Borrower = 0;
					next.BorrowerName = "";
					next.Loanable = false;
					break;
				case Command.Follow:
					if (current.Controller == actor) return "Already following you.";
					if (Full(followers, maxFollowers)) return "Follower limit reached. Free a slot first.";
					next.Controller = actor;
					if (current.Owner != 0 && !owner)
					{
						next.Borrower = actor;
						next.BorrowerName = actorName;
					}
					else next.Loanable = current.Community;
					break;
				case Command.Aggressive:
				case Command.Passive:
				case Command.Defensive:
				case Command.Guard:
				case Command.GuardFollowers:
				case Command.FollowPlayerCombat:
					if (!combatEnabled) return "Combat mode changes are disabled by the host.";
					next.Combat = (long)(action switch
					{
						Command.Passive => CombatMode.Passive,
						Command.Defensive => CombatMode.Defensive,
						Command.GuardFollowers => CombatMode.GuardFollowers,
						Command.Guard => CombatMode.Guard,
						Command.FollowPlayerCombat => CombatMode.FollowPlayer,
						_ => CombatMode.Aggressive
					});
					break;
				case Command.PrioritizeClosest:
				case Command.PrioritizeWeak:
				case Command.PrioritizeStrong:
					if (!combatEnabled) return "Combat priority changes are disabled by the host.";
					next.Priority = (long)(action == Command.PrioritizeWeak ? TargetPriority.Weak
						: action == Command.PrioritizeStrong ? TargetPriority.Strong : TargetPriority.Closest);
					break;
				case Command.IgnoreDeer:
				case Command.TargetDeer:
					if (!combatEnabled) return "Combat targeting changes are disabled by the host.";
					next.IgnoreDeer = action == Command.IgnoreDeer;
					break;
				case Command.SetDistance:
					if (!distanceEnabled) return "Individual follow distance is disabled by the host.";
					if (distanceCm != 0 && (distanceCm < minDistanceCm || distanceCm > maxDistanceCm)) return $"Follow distance must be {minDistanceCm / 100f:0.##}–{maxDistanceCm / 100f:0.##} m, or use Default.";
					next.DistanceCm = distanceCm;
					break;
				case Command.Wander:
					if (current.Controller != actor) return "This creature is not following you.";
					next.StopFollowing();
					break;
				case Command.OfferLoan:
					if (!owner) return "Only the owner can make a companion loanable.";
					next.Loanable = true;
					next.Controller = 0;
					break;
				case Command.RecallLoan:
				case Command.ReturnLoan:
					if (action == Command.ReturnLoan && current.Borrower != actor) return "Only the borrower can return a loan.";
					if (current.Borrower != 0) next.Controller = 0;
					next.Borrower = 0;
					next.BorrowerName = "";
					next.Loanable = action == Command.ReturnLoan;
					break;
				default: return "Unknown command.";
			}
			if (next.Owner == actor && !string.IsNullOrEmpty(actorName)) next.OwnerName = actorName;
			if (action == Command.Follow || action == Command.OfferLoan) next.AwaitingSlot = false;
			next.Revision++;
			return null;
		}
	}
}
