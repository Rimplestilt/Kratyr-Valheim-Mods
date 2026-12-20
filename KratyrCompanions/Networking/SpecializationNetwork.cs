using System;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionNetwork
	{
		private const string SpecializationAwardRpc = "KC_SpecializationAward_v1";
		private const int LeadershipAward = SpecializationRules.LivingKindCount;
		private const int ArtificerAward = LeadershipAward + 1;
		private static SpecializationSettings remoteSpecializations = new SpecializationSettings();
		private static int remoteSpecializationsRevision;
		private static bool remoteSpecializationsEnabled;
		private static bool remoteHandlingEnabled;
		internal static bool SpecializationEnabled => IsHost ? Specializations.Config.Enabled.Value : remoteSpecializationsEnabled;
		internal static bool HandlingEnabled => SpecializationEnabled && (IsHost ? Specializations.Config.EnableGameplayBenefits.Value : remoteHandlingEnabled);
		internal static SpecializationSettings SpecializationRuleset => IsHost ? Specializations.Config.Settings : remoteSpecializations;

		private static void RegisterSpecializations(ZRoutedRpc rpc)
		{
			rpc.Register<long, int, float>(SpecializationAwardRpc, ReceiveSpecializationAward);
			rpc.Register<ZPackage>(SpecializationEncounterRpc, ReceiveSpecializationEncounter);
			rpc.Register<ZPackage>(SpecializationCareRpc, ReceiveSpecializationCare);
			rpc.Register<ZDOID,long,long>(ForageCreditRpc, ReceiveForage);
		}

		private static void WriteSpecializations(ZPackage packet, int known)
		{
			var config = Specializations.Config;
			packet.Write(config.Enabled.Value);
			packet.Write(config.EnableGameplayBenefits.Value);
			bool changed = known != config.Revision;
			packet.Write(changed);
			if (!changed) return;
			packet.Write(config.Revision);
			config.Settings.Write(packet);
		}

		private static void ReadSpecializations(ZPackage packet)
		{
			remoteSpecializationsEnabled = packet.ReadBool();
			remoteHandlingEnabled = packet.ReadBool();
			if (!packet.ReadBool()) return;
			int revision = packet.ReadInt();
			remoteSpecializations = SpecializationSettings.Read(packet);
			remoteSpecializationsRevision = revision;
		}

		private static void ClearSpecializations()
		{
			remoteSpecializations = new SpecializationSettings();
			remoteSpecializationsEnabled = false;
			remoteHandlingEnabled = false;
			Specializations.ResetLevels();
			remoteSpecializationsRevision = 0;
			seenSpecializationEncounters = new System.Runtime.CompilerServices.ConditionalWeakTable<ZDO, EncounterMarker>();
			pendingSpecializationEncounters.Clear();
			creditedSpecializationEncounters.Clear();
			recentSpecializationEncounters.Clear();
			careReceipts = new System.Runtime.CompilerServices.ConditionalWeakTable<ZDO, CareReceipt>();
			careAwards.Clear();
			finishedCare.Clear();
			ClearSpecializationTravel();
		}

		internal static long ActivityHandler(ZDO data, SpecializationActivity activity)
		{
			if (Construct.Valid(data))
			{
				var construct = Construct.State(data);
				return SpecializationRules.Handler(construct, 0L, 0L, activity);
			}
			if (!GameAccess.Tamed(data) || data.GetBool(ZDOVars.s_dead, false) || !GameAccess.Eligible(data)
				|| CompanionFading.Blocking(data) || Loyalty.BondBroken(data) || MoodRules.IsHostile(CompanionMood.Current(data))) return 0L;
			var state = ReadHandlingState(data);
			if (state.IsSummon && !TracksSummons || activity == SpecializationActivity.Combat && state.IsPassive) return 0L;
			if (activity == SpecializationActivity.Travel)
			{
				var mood = CompanionMood.Current(data);
				if (Loyalty.RefusesFollow(data) || MoodRules.IsMild(mood) || mood == CreatureMood.Destructive
					|| data.GetLong(ZDOVars.s_user, 0L) != 0L) return 0L;
			}
			long rider = activity == SpecializationActivity.MountedTravel ? SaddleActor(data.GetLong(ZDOVars.s_user, 0L)) : 0L;
			return SpecializationRules.Handler(state, data.GetLong(StationKey, 0L), rider, activity);
		}

		internal static long HandlingActor(ZDO data, bool rider, bool allowLost = false)
		{
			if (Construct.Valid(data)) return rider ? 0L : SpecializationRules.HandlingActor(Construct.State(data), 0L);
			if (!GameAccess.Tamed(data) || data.GetBool(ZDOVars.s_dead, false) || Loyalty.BondBroken(data)) return 0L;
			var state = ReadHandlingState(data);
			if (allowLost) state.Lost = false;
			if (state.IsSummon && !TracksSummons) return 0L;
			if (rider)
				return SpecializationRules.Handler(state, 0L, SaddleActor(data.GetLong(ZDOVars.s_user, 0L)), SpecializationActivity.MountedTravel);
			return SpecializationRules.HandlingActor(state, data.GetLong(StationKey, 0L));
		}

		internal static long FollowerTrainingActor(ZDO data)
		{
			if (Construct.Valid(data)) return SpecializationRules.Handler(Construct.State(data), 0L, 0L, SpecializationActivity.Travel);
			if (!GameAccess.Tamed(data) || Loyalty.BondBroken(data)) return 0L;
			var state = ReadHandlingState(data);
			return state.IsSummon && !TracksSummons ? 0L : SpecializationRules.Handler(state, 0L, 0L, SpecializationActivity.Travel);
		}

		internal static CompanionState ReadHandlingState(ZDO data)
		{
			var state = CompanionState.Read(data, readNames: false);
			if (state.Revision == 0L && state.Controller == 0L && state.Borrower == 0L)
				state.Controller = LegacyFollowerActor(GameAccess.SavedFollow(data));
			return state;
		}

		internal static long SaddleActor(long saddleUser)
		{
			if (saddleUser == 0L) return 0L;
			var local = Player.m_localPlayer;
			if (local && local.GetZDOID().UserID == saddleUser) return local.GetPlayerID();
			foreach (var peer in ZNet.instance.GetPeers())
				if (peer.m_characterID.UserID == saddleUser) return GameAccess.PlayerId(ZDOMan.instance.GetZDO(peer.m_characterID));
			return 0L;
		}

		private static long LegacyFollowerActor(string name)
		{
			if (string.IsNullOrEmpty(name) || !ZNet.instance) return 0L;
			var local = Player.m_localPlayer;
			long actor = local && local.GetPlayerName() == name ? local.GetPlayerID() : 0L;
			// A legacy follow name is usable only with one matching character in this session.
			foreach (var player in ZNet.instance.GetPlayerList())
			{
				if (player.m_name != name) continue;
				long match = GameAccess.PlayerId(ZDOMan.instance.GetZDO(player.m_characterID));
				if (match == 0L || actor != 0L && actor != match) return 0L;
				actor = match;
			}
			return actor;
		}

		internal static void GrantSpecialization(long actor, CompanionKind kind, SpecializationActivity activity, float units, int count)
		{
			if (!SpecializationEnabled) return;
			var rules = SpecializationRuleset;
			float xp = rules.Experience(kind, activity, units, count);
			if (xp > 0f && Specializations.Config.LogExperience.Value)
			{
				float multiplier = SpecializationRules.GroupMultiplier(count, rules.AdditionalFollowerBonus, rules.MaximumAdditionalBonus);
				Plugin.Log.LogInfo($"{Specializations.Name(kind)} {activity}: handler {actor}, {count} qualifying, {multiplier:0.##}x group, {xp:0.####} XP.");
			}
			var specialty = (kind, activity) switch
			{
				(CompanionKind.Beast, SpecializationActivity.Combat) => Subclass.Huntmaster,
				(CompanionKind.Beast, SpecializationActivity.Travel or SpecializationActivity.MountedTravel) => Subclass.Ranger,
				(CompanionKind.Beast, _) => Subclass.Trainer,
				(CompanionKind.Summon, SpecializationActivity.Combat) => Subclass.Conjurer,
				(CompanionKind.Enemy, SpecializationActivity.Combat or SpecializationActivity.Disobedience) => Subclass.Commander,
				(CompanionKind.Construct, SpecializationActivity.Combat or SpecializationActivity.Travel) => Subclass.Mechanist,
				_ => Subclass.None
			};
			AwardPlayerExperience(actor, kind == CompanionKind.Construct ? ArtificerAward : (int)kind, xp, specialty);
		}

		internal static void AwardAbilityExperience(long actor, CompanionKind kind, float experience = 1f, Subclass specialty = Subclass.None)
		{
			if (SpecializationEnabled)
				AwardPlayerExperience(actor, kind == CompanionKind.Construct ? ArtificerAward : (int)kind,
					experience * SpecializationRuleset.Rates[(int)kind], specialty);
		}

		private static void AwardPlayerExperience(long actor, int group, float experience, Subclass specialty = Subclass.None)
		{
			if (!IsHost || !IsReady || actor == 0L || !TamedStatRules.Finite(experience) || experience <= 0f) return;
			var local = Player.m_localPlayer;
			if (local && local.GetPlayerID() == actor)
			{
				if (!local.IsDead()) ApplyPlayerExperience(actor, group, experience, specialty);
				return;
			}
			foreach (var peer in ZNet.instance.GetPeers())
			{
				var player = ZDOMan.instance.GetZDO(peer.m_characterID);
				if (GameAccess.PlayerId(player) != actor || player.GetBool(ZDOVars.s_dead, false)) continue;
				registered.InvokeRoutedRPC(peer.m_uid, SpecializationAwardRpc, actor, group, experience);
				// Older clients receive normal class XP and ignore specialty-only activity messages.
				if (specialty != Subclass.None) registered.InvokeRoutedRPC(peer.m_uid, SpecializationAwardRpc, actor, ArtificerAward + (int)specialty, experience);
				break;
			}
		}

		private static void ReceiveSpecializationAward(long sender, long actor, int group, float experience)
		{
			if (IsHost || ZNet.instance.GetServerPeer()?.m_uid != sender || (uint)group > ArtificerAward + (int)Subclass.Runesmith
				|| !TamedStatRules.Finite(experience) || experience <= 0f) return;
			if (group <= ArtificerAward) ApplyPlayerExperience(actor, group, experience);
			else if (Player.m_localPlayer && Player.m_localPlayer.GetPlayerID() == actor)
			{
				var specialty = (Subclass)(group - ArtificerAward);
				SubclassProgress.Practice((CompanionKind)(((int)specialty - 1) / 3), specialty);
			}
		}

		private static void ApplyPlayerExperience(long actor, int group, float experience, Subclass specialty = Subclass.None)
		{
			if (group == LeadershipAward) Leadership.AwardCompanionKill(actor, experience);
			else
			{
				Specializations.Award(actor, group == ArtificerAward ? CompanionKind.Construct : (CompanionKind)group, experience, specialty);
				if (Player.m_localPlayer && Player.m_localPlayer.GetPlayerID() == actor) CompanionAbilities.Tick();
			}
		}
	}
}
