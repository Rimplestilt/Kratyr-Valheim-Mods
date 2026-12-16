using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class SummonActions
	{
		internal const string ReservationActor = "KratyrCompanions.DismissalActor";
		private const string FamilyKey = "KratyrCompanions.DismissalFamily", PrefabKey = "KratyrCompanions.DismissalPrefab",
			OriginalKey = "KratyrCompanions.DismissalOriginal", RemainingKey = "KratyrCompanions.DismissalRemaining";
		private const string DismissRpc = "KC_DismissSummon_v2";
		private static readonly Dictionary<ZDOID, Reservation> reservations = new Dictionary<ZDOID, Reservation>();
		private static readonly Dictionary<ZDOID, double> retiring = new Dictionary<ZDOID, double>();
		private static readonly List<ZDOID> finished = new List<ZDOID>();
		private static readonly List<Reservation> remote = new List<Reservation>();
		private static ZRoutedRpc rpc;
		private static int revision, remoteRevision;
		private static double nextTick;
		private static bool indexed, remoteAvailable, remoteSoul;
		private static SummonActionRules remoteRules;

		private sealed class Reservation
		{
			internal ZDOID Original;
			internal long Actor;
			internal int Prefab, Family;
			internal bool RecoverSacrifice, ActiveCast;
			internal long HealingGoal;
			internal SummonClock Clock;
		}

		private static bool Host => CompanionNetwork.IsHost;
		// Use the same simulation clock as summon lifetime, including snapshots during a solo pause.
		private static double Now => Time.timeAsDouble;
		internal static bool Available => Host ? indexed && CompanionNetwork.TracksSummons : remoteAvailable;
		internal static bool SoulEnabled => Available && (Host ? Specializations.Config.EnableSoulLink.Value : remoteSoul);
		internal static SummonActionRules Rules => Host ? Specializations.Config.Settings.SummonActions : remoteRules;
		internal static int RemoteRevision => remoteRevision;

		internal static void Register(ZRoutedRpc value)
		{
			rpc = value;
			rpc.Register<ZDOID>(DismissRpc, ReceiveDismiss);
			RegisterSoulLink();
		}
		internal static void Reset()
		{
			reservations.Clear(); retiring.Clear(); finished.Clear(); remote.Clear();
			indexed = remoteAvailable = remoteSoul = false;
			revision = 1; remoteRevision = 0; nextTick = 0d; remoteRules = SummonActionRules.Default;
			ResetSoulLink();
			SummonAuras.Reset();
		}

		internal static void Tick()
		{
			if (!Host || !CompanionNetwork.IsReady || ZDOMan.instance == null || Now < nextTick) return;
			nextTick = Now + 0.25d;
			if (!indexed && RecallContent.SummonLedgerReady && GameAccess.Objects != null && ZNetScene.instance)
			{
				foreach (var pair in GameAccess.Objects)
				{
					var ledger = pair.Value;
					if (ledger.GetPrefab() != SummonLifetime.LedgerHash) continue;
					long actor = ledger.GetLong(ReservationActor, 0L);
					if (actor == 0L) continue;
					ledger.SetOwner(ZNet.GetUID());
					reservations.Add(pair.Key, Read(ledger, actor));
					var original = ledger.GetZDOID(OriginalKey);
					if (ZDOMan.instance.GetZDO(original) is ZDO data && GameAccess.Tamed(data)
						&& !data.GetBool(ZDOVars.s_dead, false) && !CompanionFading.PermanentlyLost(data))
						retiring[original] = Now;
				}
				indexed = true;
				revision++;
			}
			if (!indexed) return;
			foreach (var pair in reservations)
			{
				if(pair.Value.ActiveCast) continue;
				if (pair.Value.RecoverSacrifice && ZDOMan.instance.GetZDO(pair.Key) is ZDO journal)
				{
					if (!SettleSacrifice(journal)) { retiring.Remove(pair.Value.Original); continue; }
					if (ZDOMan.instance.GetZDO(pair.Value.Original) is ZDO target && GameAccess.Tamed(target) && !target.GetBool(ZDOVars.s_dead))
					{
						if(!retiring.ContainsKey(pair.Value.Original)) retiring[pair.Value.Original]=Now;
						continue;
					}
					pair.Value.RecoverSacrifice=false;
				}
				if (pair.Value.Clock.At(Now) <= 0d) finished.Add(pair.Key);
			}
			foreach (var id in finished)
			{
				reservations.Remove(id);
				var ledger = ZDOMan.instance.GetZDO(id);
				if (ledger?.IsOwner() == true) ZDOMan.instance.DestroyZDO(ledger);
				revision++;
			}
			finished.Clear();
			foreach (var pair in retiring)
			{
				var data = ZDOMan.instance.GetZDO(pair.Key);
				if (data == null || !GameAccess.Tamed(data) || data.GetBool(ZDOVars.s_dead, false)) finished.Add(pair.Key);
				else if (Now >= pair.Value)
				{
					data.SetOwner(ZNet.GetUID());
					ZDOMan.instance.DestroyZDO(data);
					finished.Add(pair.Key);
				}
			}
			foreach (var id in finished) retiring.Remove(id);
			finished.Clear();
			TickSoulLink();
		}
		private static Reservation Read(ZDO ledger, long actor) => new Reservation
		{
			RecoverSacrifice=ledger.GetLong(SacrificeToken)!=0, HealingGoal=ledger.GetLong(SacrificeHealing),
			Actor = actor, Original = ledger.GetZDOID(OriginalKey), Family = ledger.GetInt(FamilyKey, 0), Prefab = ledger.GetInt(PrefabKey, 0),
			Clock = new SummonClock { Anchor = Now, Remaining = Math.Max(0L, ledger.GetLong(RemainingKey, 0L)) / 1000d, Running = true }
		};
		internal static void Checkpoint()
		{
			if (!Host || !indexed) return;
			double now = Now;
			foreach (var pair in reservations)
				if (ZDOMan.instance.GetZDO(pair.Key) is ZDO ledger && ledger.IsOwner())
					ledger.Set(RemainingKey, (long)Math.Ceiling(pair.Value.Clock.At(now) * 1000d));
		}

		internal static bool IsRetiring(ZDOID id) => Host && retiring.ContainsKey(id);
		internal static int ReservedSlots(long actor, int prefab, int family)
		{
			if (!Available) return 0;
			int count = 0;
			if (Host)
			{
				foreach (var reservation in reservations.Values)
					if (reservation.Actor == actor && Counts(reservation, prefab, family)) count++;
			}
			else if (Player.m_localPlayer && Player.m_localPlayer.GetPlayerID() == actor)
			{
				foreach (var reservation in remote)
					if (Counts(reservation, prefab, family)) count++;
			}
			return count;
		}
		private static bool Counts(Reservation reservation, int prefab, int family)
		{
			if (reservation.Clock.At(Now) <= 0d || !SummonActionRules.MatchesReservation(prefab, family, reservation.Prefab, reservation.Family))
				return false;
			var source = ZDOMan.instance.GetZDO(reservation.Original);
			return !GameAccess.Tamed(source) || source.GetBool(ZDOVars.s_dead, false) || CompanionFading.PermanentlyLost(source);
		}

		internal static bool CanDismiss(ZDO data, long actor)
			=> Available && actor != 0L && LiveSummon(data) && GameAccess.SummonerId(data) == actor;
		private static bool BusySummon(ZDOID id) => RecallNetwork.TargetBusy(id) || CompanionNetwork.HasPendingCommand(id) || SoulLinkPending(id);
		internal static bool ReadyToDismiss(ZDO data, long actor) => CanDismiss(data, actor) && data.GetOwner() != 0L && !BusySummon(data.m_uid);
		internal static bool LiveSummon(ZDO data)
			=> GameAccess.Tamed(data) && data.Persistent && !data.GetBool(ZDOVars.s_dead, false)
				&& !CompanionFading.Blocking(data) && !IsRetiring(data.m_uid)
				&& data.GetLong(CompanionState.AwaitingSlotKey, 0L) == 0L
				&& !Loyalty.BondBroken(data) && GameAccess.SummonerId(data) != 0L && SummonStaffCatalog.ForCreature(data) != null;
		internal static void RequestDismiss(ZDOID id) => ToHost(DismissRpc, id);
		private static void ReceiveDismiss(long sender, ZDOID id)
		{
			if (!Host || !Available) return;
			var player = PlayerData(sender);
			long actor = GameAccess.PlayerId(player);
			var data = ZDOMan.instance.GetZDO(id);
			if (actor == 0L || player.GetBool(ZDOVars.s_dead, false) || !ReadyToDismiss(data, actor)) return;
			Dismiss(data);
			ReportDismissal(sender, 1);
		}
		internal static void StaffDismiss(long sender, ZDO player, List<ZDOID> selection)
		{
			long actor = GameAccess.PlayerId(player);
			int dismissed = 0;
			foreach (var id in selection)
			{
				var data = ZDOMan.instance.GetZDO(id);
				if (!ReadyToDismiss(data, actor)) continue;
				Dismiss(data);
				dismissed++;
			}
			if (dismissed > 0) ReportDismissal(sender, dismissed);
			else Reply(sender, "No marked summon is ready to dismiss.");
		}
		private static void Dismiss(ZDO data)
		{
			ReserveDismissal(data);
			retiring[data.m_uid] = Now + 3d;
			rpc.InvokeRoutedRPC(ZNetView.Everybody, data.m_uid, "RPC_UnSummon");
		}
		private static void ReportDismissal(long sender, int count)
		{
			string message = $"Dismissed {count} {(count == 1 ? "summon" : "summons")}.";
			if (Rules.DismissalHold > 0f) message += $" Staff slots open in {(int)Math.Ceiling(Rules.DismissalHold)}s.";
			Reply(sender, message);
		}
		internal static void ReserveDismissal(ZDO data)
			=> ReserveStaffSlot(data.m_uid, GameAccess.SummonerId(data), SummonStaffCatalog.ForCreature(data));

		private static ZDO ReserveStaffSlot(ZDOID id, long actor, SummonStaffCatalog.Family family, bool sacrifice=false)
		{
			if (!Available || (!sacrifice && Rules.DismissalHold <= 0f) || family == null || actor == 0L) return null;
			foreach (var pair in reservations)
				if (pair.Value.Original == id) return ZDOMan.instance.GetZDO(pair.Key);
			var ledger = ZDOMan.instance.CreateNewZDO(Vector3.zero, SummonLifetime.LedgerHash);
			ledger.SetPrefab(SummonLifetime.LedgerHash);
			ledger.Persistent = true;
			ledger.Set(ReservationActor, actor);
			ledger.Set(OriginalKey, id);
			ledger.Set(PrefabKey, family.PrefabHash);
			ledger.Set(FamilyKey, family.Id);
			ledger.Set(RemainingKey, (long)Math.Ceiling(Rules.DismissalHold * 1000d));
			reservations.Add(ledger.m_uid, Read(ledger, actor));
			revision++;
			return ledger;
		}

		internal static void WriteSettings(ZPackage packet, long actor, int known)
		{
			packet.Write(Available); packet.Write(SoulEnabled);
			var rules = Rules;
			packet.Write(rules.Eitr); packet.Write(rules.HealFraction); packet.Write(rules.Range);
			packet.Write(rules.Cooldown); packet.Write(rules.DismissalHold);
			// Do not acknowledge a snapshot before the joining player's character has resolved.
			bool changed = actor != 0L && known != revision;
			packet.Write(changed);
			if (!changed) return;
			packet.Write(revision);
			int count = 0;
			foreach (var reservation in reservations.Values) if (reservation.Actor == actor) count++;
			packet.Write(count);
			foreach (var reservation in reservations.Values)
			{
				if (reservation.Actor != actor) continue;
				packet.Write(reservation.Original); packet.Write(reservation.Prefab); packet.Write(reservation.Family);
				packet.Write((float)reservation.Clock.At(Now));
			}
		}
		internal static void ReadSettings(ZPackage packet)
		{
			remoteAvailable = packet.ReadBool(); remoteSoul = packet.ReadBool();
			remoteRules = new SummonActionRules { Eitr = packet.ReadSingle(), HealFraction = packet.ReadSingle(), Range = packet.ReadSingle(),
				Cooldown = packet.ReadSingle(), DismissalHold = packet.ReadSingle() };
			if (!packet.ReadBool()) return;
			remoteRevision = packet.ReadInt();
			int count = packet.ReadInt();
			if (count < 0 || count > 10000) throw new FormatException("Invalid dismissal reservation count.");
			remote.Clear();
			for (int i = 0; i < count; i++)
				remote.Add(new Reservation { Original = packet.ReadZDOID(), Prefab = packet.ReadInt(), Family = packet.ReadInt(),
					Clock = new SummonClock { Remaining = packet.ReadSingle(), Anchor = Now, Running = true } });
		}
		private static ZDO PlayerData(long sender)
		{
			if (sender == ZNet.GetUID()) return GameAccess.Data(Player.m_localPlayer);
			var peer = ZNet.instance.GetPeer(sender);
			var data = peer == null ? null : ZDOMan.instance.GetZDO(peer.m_characterID);
			return data?.GetOwner() == sender && peer.IsReady() ? data : null;
		}
		private static bool FromHost(long sender) => Host ? sender == ZNet.GetUID() : ZNet.instance?.GetServerPeer()?.m_uid == sender;
		private static void ToHost(string method, params object[] args)
		{
			long peer = Host ? ZNet.GetUID() : ZNet.instance?.GetServerPeer()?.m_uid ?? 0L;
			if (peer != 0L) rpc?.InvokeRoutedRPC(peer, method, args);
		}
		private static void Reply(long peer, string text) => SummonLifetime.Notify(peer == ZNet.GetUID() ? 0L : peer, text);
	}
}
