using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionFading
	{
		internal const string LedgerPrefab = "Kratyr_FadingLedger";
		internal static readonly int LedgerHash = LedgerPrefab.GetStableHashCode();
		internal const string PendingKey = "KratyrCompanions.PendingFatal", AppliedKey = "KratyrCompanions.AppliedRevival";
		internal const string MarkerKey = "KratyrCompanions.FadingMarker";
		internal static readonly int MarkerHash = MarkerKey.GetStableHashCode(), PendingHash = PendingKey.GetStableHashCode();
		private static readonly int TerminalHash = TerminalKey.GetStableHashCode();
		private const string RewardPendingKey = "KratyrCompanions.FadingRewardPending";
		private const string SavedLinkKey = "KratyrCompanions.FadingSavedLink";
		internal const string DeathReceiptKey = "KratyrCompanions.FinalizedFading";
		private const string TerminalKey = "KratyrCompanions.TerminalFading", TerminalRpc = "KC_FadingTerminal_v1";
		internal const float FadingHealth = 0.001f;
		private const string ActorKey = "KratyrCompanions.RevivalActor",
			SkillKey = "KratyrCompanions.RevivalSkills", StageKey = "KratyrCompanions.FadingStage",
			TokenKey = "KratyrCompanions.FadingToken", TimeKey = "KratyrCompanions.FadingRemaining",
			WindowsKey = "KratyrCompanions.FadingWindows", HealthKey = "KratyrCompanions.FadingHealth",
			SettingsKey = "KratyrCompanions.FadingInteraction", FlagsKey = "KratyrCompanions.FadingFlags",
			RestoreKey = "KratyrCompanions.FadingRestore", LifeKey = "KratyrCompanions.FadingLifetime",
			SnapshotKey = "KratyrCompanions.FadingOwnerSnapshot";
		private const string FatalRpc = "KC_FadingFatal_v1", RejectRpc = "KC_FadingReject_v1", StateRpc = "KC_FadingState_v3";
		private static readonly Dictionary<ZDOID, Entry> entries = new Dictionary<ZDOID, Entry>();
		private static readonly Dictionary<long, ZDOID> actors = new Dictionary<long, ZDOID>();
		private static readonly Dictionary<ZDOID, (long Peer, long Token, double Until)> fatalRequests = new Dictionary<ZDOID, (long, long, double)>();
		private static readonly Dictionary<ZDOID, (long Token, double Until)> localFatal = new Dictionary<ZDOID, (long, double)>();
		private static readonly Dictionary<ZDOID, View> remote = new Dictionary<ZDOID, View>();
		private static readonly List<ZDOID> done = new List<ZDOID>();
		private static bool indexed, remoteEnabled, receivedSnapshot;
		private static int revision, remoteRevision, lastUpdate;
		private static double nextTick, nextSkills, syncUntil;
		private static ZRoutedRpc rpc;

		private sealed class Entry
		{
			internal ZDOID Id, Ledger;
			internal FadingStage Stage;
			internal long Token, MarkerStarted;
			internal FadingParameters Parameters;
			internal SummonClock Clock;
			internal float RestoredHealth, OwnerLevel, OwnerBond, RestoredLife = -1f;
			internal bool Unsummon;
			internal double CleanupAfter;
			internal float RetryAfter;
			internal bool RewardPending;
			internal long Owner, Borrower;
		}

		internal readonly struct View
		{
			internal readonly FadingStage Stage;
			internal readonly long Token, Owner, Borrower, MarkerStarted;
			internal readonly FadingParameters Parameters;
			internal readonly float RestoredHealth, Maximum;
			internal readonly Vector3 Position;
			internal readonly string Name;
			internal readonly bool Unsummon;
			private readonly SummonClock clock;
			internal View(FadingStage stage, long token, FadingParameters parameters, double remaining, bool running, float restored,
				float maximum, long owner, long borrower, Vector3 position, string name, bool unsummon = false, long markerStarted = 0, float rate = 1f)
			{
				Stage = stage; Token = token; Parameters = parameters; RestoredHealth = restored; Maximum = maximum;
				Owner = owner; Borrower = borrower; Position = position; Name = name; Unsummon = unsummon; MarkerStarted = markerStarted;
				clock = new SummonClock { Remaining = remaining };
				clock.Change(Now, running, rate);
			}
			internal double Remaining => clock.At(Now);
			internal bool Blocked => BlocksMovement(Stage);
			internal float PotentialHealth => Maximum * Parameters.HealthAt(Remaining);
			internal string Label
			{
				get
				{
					if (Stage == FadingStage.Lost) return "Permanently lost";
					if (Stage == FadingStage.Restoring) return "Reviving";
					if (Stage != FadingStage.Fading && Stage != FadingStage.Cooldown) return null;
					int seconds = (int)Math.Ceiling(Remaining);
					string time = $"{seconds / 60}:{seconds % 60:00}";
					return (Stage == FadingStage.Fading ? "Fading" : "Revival cooldown") + " · " + time + (clock.Running ? clock.Rate < 1f ? " · Soul anchored" : "" : " paused");
				}
			}
			internal string ShortLabel
			{
				get
				{
					if (Stage != FadingStage.Cooldown) return Label;
					int seconds = (int)Math.Ceiling(Remaining);
					return $"Revival {seconds / 60}:{seconds % 60:00}";
				}
			}
			internal void Write(ZPackage p)
			{
				p.Write((int)Stage); p.Write(Token); p.Write((float)Remaining); p.Write(clock.Running);
				WriteParameters(p, Parameters);
				p.Write(RestoredHealth); p.Write(Maximum); p.Write(Owner); p.Write(Borrower); p.Write(Position); p.Write(Name ?? ""); p.Write(Unsummon); p.Write(MarkerStarted); p.Write(clock.Rate);
			}
			internal static View Read(ZPackage p)
			{
				var stage = (FadingStage)p.ReadInt(); long token = p.ReadLong(); float left = p.ReadSingle(); bool running = p.ReadBool();
				var profile = ReadParameters(p);
				return new View(stage, token, profile, left, running, p.ReadSingle(), p.ReadSingle(), p.ReadLong(), p.ReadLong(), p.ReadVector3(), p.ReadString(), p.ReadBool(), p.ReadLong(), p.ReadSingle());
			}
		}

		// Use the same simulation clock as summon lifetime, including snapshots during a solo pause.
		private static double Now => Time.timeAsDouble;
		private static bool Host => CompanionNetwork.IsHost;
		internal static bool Enabled => Host ? indexed && RecallContent.FadingLedgerReady && FadingPatches.Available
			&& Specializations.Config.EnableFading.Value : remoteEnabled && FadingPatches.Available;
		private static FadingRules Rules => Specializations.Config.Settings.Fading;

		internal static void Register(ZRoutedRpc value)
		{
			rpc = value;
			rpc.Register<ZDOID, long>(FatalRpc, ReceiveFatal);
			rpc.Register<ZDOID, long>(TerminalRpc, ReceiveCooldownDeath);
			rpc.Register<ZDOID, long>(RejectRpc, ReceiveRejectedFatal);
			rpc.Register<ZPackage>(StateRpc, ReceiveState);
			RegisterRevival();
		}

		internal static void Reset()
		{
			entries.Clear(); actors.Clear(); fatalRequests.Clear(); localFatal.Clear(); remote.Clear(); done.Clear();
			indexed = remoteEnabled = receivedSnapshot = false; nextTick = nextSkills = 0d;
			revision = 1; remoteRevision = lastUpdate = 0;
			syncUntil = Now + 8d;
			ResetRevival();
		}
		internal static bool Blocking(ZDO data)
		{
			if (!Plugin.Active || data == null) return false;
			bool host = Host;
			return Blocking(data, Stage(data.m_uid, host), host);
		}
		private static bool Blocking(ZDO data, FadingStage current, bool host)
		{
			if (data == null) return false;
			if (BlocksMovement(current)) return true;
			if (HasTerminalRecord(data)) return true;
			if (localFatal.Count != 0 && localFatal.TryGetValue(data.m_uid, out var pending)) return pending.Until > Now;
			if (current == FadingStage.Cooldown) return false;
			return !(host ? indexed : receivedSnapshot) && (rpc == null || Now < syncUntil)
				&& data.GetLong(MarkerHash, 0L) != 0L;
		}
		internal static bool Blocking(Component creature) => Blocking(GameAccess.Data(creature));
		internal static bool CanBeCalled(ZDO data)
			=> data != null && Stage(data.m_uid) == FadingStage.Fading && !HasTerminalRecord(data)
				&& Inspect(data.m_uid).Remaining > 0d;

		internal static void Called(ZDOID id)
		{
			// The next roster snapshot must include the new position, even if the clock rate stayed constant.
			if (Host && Stage(id) == FadingStage.Fading) revision++;
		}
		internal static bool PermanentlyLost(ZDO data) => data != null && Stage(data.m_uid) == FadingStage.Lost;
		private static FadingStage Stage(ZDOID id) => Stage(id, Host);
		private static FadingStage Stage(ZDOID id, bool host)
			=> host ? entries.Count != 0 && entries.TryGetValue(id, out var entry) ? entry.Stage : FadingStage.None
				: remote.Count != 0 && remote.TryGetValue(id, out var view) ? view.Stage : FadingStage.None;

		// Read the live ledger once. Physics needs no clock, owner, position or health snapshot.
		internal static (FadingStage Stage, long Token, bool Unsummon, float RestoredHealth, bool Blocked)
			PhysicsState(ZDO data, out bool blocking)
		{
			bool host = Host;
			FadingStage stage = FadingStage.None;
			long token = 0;
			bool unsummon = false;
			float restored = 0f;
			if (host)
			{
				if (entries.Count != 0 && entries.TryGetValue(data.m_uid, out var entry))
					(stage, token, unsummon, restored) = (entry.Stage, entry.Token, entry.Unsummon, entry.RestoredHealth);
			}
			else if (remote.Count != 0 && remote.TryGetValue(data.m_uid, out var view))
				(stage, token, unsummon, restored) = (view.Stage, view.Token, view.Unsummon, view.RestoredHealth);

			blocking = Blocking(data, stage, host);
			return (stage, token, unsummon, restored, BlocksMovement(stage));
		}
		private static bool BlocksMovement(FadingStage stage) =>
			stage == FadingStage.Fading || stage == FadingStage.Restoring || stage == FadingStage.Lost;
		internal static View Inspect(ZDOID id)
		{
			if (Host) return entries.TryGetValue(id, out var entry) ? Describe(entry) : default;
			return remote.TryGetValue(id, out var state) ? state : default;
		}
		internal static bool HasTerminalRecord(ZDO data) => data.GetLong(TerminalHash, 0L) != 0L;
		internal static bool NativeDeathAllowed(ZDO data) => data == null || !Blocking(data);
		private static long Owner(ZDO data) => GameAccess.SummonerId(data) is long original && original != 0L
			? original : data.GetLong(CompanionState.OwnerKey, 0L);
		private static bool Eligible(ZDO data)
		{
			if (!GameAccess.Tamed(data) || data.GetBool(ZDOVars.s_dead, false)
				|| Loyalty.BondBroken(data) || data.GetLong(CompanionState.AwaitingSlotKey, 0L) != 0L) return false;
			// A verified domestic offspring remains a tame even if its provider supplies summon-like prefab settings.
			if (TamedProgression.Origin(data) == DomesticOrigin.Unknown && GameAccess.IsSummon(data))
				return data.Persistent && Owner(data) != 0L && GameAccess.Eligible(data) && SummonStaffCatalog.ForCreature(data) != null;
			var instance = GameAccess.Instance(data.m_uid);
			var prefab = instance ? instance : GameAccess.Prefab(data);
			var creature = prefab ? prefab.GetComponent<Character>() : null;
			if (!creature || creature.IsPlayer() || creature.IsBoss() || Plugin.Settings.ExcludedPrefabs.Contains(Utils.GetPrefabName(prefab)))
				return false;
			return !prefab.GetComponent<CharacterTimedDestruction>() && !prefab.GetComponent<TimedDestruction>()
				&& !data.GetBool("ecr_clone", false) && data.GetZDOID("ecr_clone_of") == ZDOID.None;
		}

		internal static bool Fatal(ZDO data)
		{
			if (!Enabled || !Eligible(data)) return false;
			var view = Inspect(data.m_uid);
			if (view.Blocked || view.Stage == FadingStage.Cooldown && view.Remaining > 0d || localFatal.ContainsKey(data.m_uid)) return false;
			if (!data.Persistent) data.Persistent = true;
			if (Host) return Begin(data, -1f);
			long token = NewToken();
			localFatal[data.m_uid] = (token, Now + 8d);
			data.Set(PendingKey, token);
			ZDOMan.instance.ForceSendZDO(data.m_uid);
			ToHost(FatalRpc, data.m_uid, token);
			return true;
		}

		internal static bool RecordCooldownDeath(ZDO data)
		{
			if (data?.IsOwner() != true) return false;
			var view = Inspect(data.m_uid);
			if (view.Stage != FadingStage.Cooldown || view.Remaining <= 0d) return false;
			if (data.GetLong(TerminalKey, 0L) == view.Token) return true;
			data.Set(TerminalKey, view.Token);
			if (Host) AcceptCooldownDeath(data, view.Token);
			else
			{
				ZDOMan.instance.ForceSendZDO(data.m_uid);
				ToHost(TerminalRpc, data.m_uid, view.Token);
			}
			return true;
		}

		private static void ReceiveCooldownDeath(long sender, ZDOID id, long token)
		{
			if (Host && ZDOMan.instance.GetZDO(id) is ZDO data && data.GetOwner() == sender) AcceptCooldownDeath(data, token);
		}

		private static void AcceptCooldownDeath(ZDO data, long token)
		{
			if (token == 0L || !entries.TryGetValue(data.m_uid, out var entry) || entry.Token != token || entry.Stage != FadingStage.Cooldown) return;
			data.Set(TerminalKey, token);
			Finalize(entry, data);
		}
		internal static bool ExpiredSummon(ZDO data, float restoredLife)
		{
			if (!Enabled || !Eligible(data)) return false;
			if (Blocking(data)) return true;
			return Begin(data, Math.Max(1f, restoredLife));
		}
		private static void ReceiveFatal(long sender, ZDOID id, long token)
		{
			if (!Host || token <= 0L) return;
			var data = ZDOMan.instance.GetZDO(id);
			if (data == null || data.GetOwner() != sender || !Enabled)
			{
				rpc.InvokeRoutedRPC(sender, RejectRpc, id, token);
				return;
			}
			if (!fatalRequests.TryGetValue(id, out var current) || current.Peer != sender || current.Until <= Now || token > current.Token)
				fatalRequests[id] = (sender, token, Now + 5d);
		}
		private static void ReceiveRejectedFatal(long sender, ZDOID id, long token)
		{
			if (!FromHost(sender) || !localFatal.TryGetValue(id, out var pending) || pending.Token != token) return;
			localFatal[id] = (token, 0d);
		}
		// Called only on the owner, including after ownership transfer and reconnect.
		internal static bool FailedFatalOnOwner(ZDO data)
		{
			if (data.GetLong(PendingHash, 0L) == 0L) return false;
			if (localFatal.TryGetValue(data.m_uid, out var pending))
			{
				if (pending.Until > Now) return false;
				localFatal.Remove(data.m_uid);
			}
			else if (!(Host ? indexed : receivedSnapshot)) return false;
			else if (Fatal(data)) return false;
			data.Set(PendingKey, 0L);
			return true;
		}
		private static bool Begin(ZDO data, float restoredLife)
		{
			if (entries.TryGetValue(data.m_uid, out var previous))
			{
				if (previous.Stage != FadingStage.Cooldown || previous.Clock.At(Now) > 0d) return false;
				Remove(previous);
			}
			if (restoredLife < 0f) restoredLife = SummonLifetime.ExpiredRevivalLifetime(data);
			long owner = Owner(data);
			var kind = Specializations.Classify(data);
			var actor = ActorLedger(owner, create: false);
			float level = Specializations.TryRawLevels(owner, out var levels) ? levels[(int)kind]
				: actor == null ? 0f : actor.GetVec3(SkillKey, Vector3.zero)[(int)kind];
			float bond = owner == 0L ? 0f : CompanionBond.Value(data, owner);
			var parameters = Rules.Resolve(level, bond, kind);
			long borrower = data.GetLong(CompanionState.BorrowerKey, 0L);
			var ledger = NewLedger();
			var entry = new Entry
			{
				Id = data.m_uid, Ledger = ledger.m_uid, Token = NewToken(), Stage = FadingStage.Fading, MarkerStarted = DateTime.UtcNow.Ticks, Parameters = parameters,
				Clock = new SummonClock { Remaining = parameters.Duration, Anchor = Now, Running = parameters.FadeOffline || HandlerOnline(data, owner, borrower) },
				OwnerLevel = level, OwnerBond = bond, RestoredLife = restoredLife, Owner = owner,
				Borrower = borrower
			};
			entries.Add(entry.Id, entry);
			Chronicle.StageFading(ledger,data);
			if (data.IsOwner())
			{
				data.Set(MarkerKey, entry.Token);
				data.Set(SavedLinkKey, entry.Token);
			}
			Save(entry);
			Publish(entry.Id, Describe(entry));
			Plugin.Log.LogInfo($"{CompanionNetwork.SummonRosterName(data)} ({data.m_uid}) entered Fading.");
			Chronicle.HallUpdate(data,owner,HallStatus.Fading);
			NotifyKeepers(data, CompanionNetwork.SummonRosterName(data) + " is Fading.");
			return true;
		}
		internal static void Tick()
		{
			if (Time.timeScale == 0f || !CompanionNetwork.IsReady || rpc == null || ZDOMan.instance == null) return;
			using (PerformanceTrace.Measure("CompanionFading.TickRevival")) TickRevival();
			if (Now < nextTick || !Host || !ZNetScene.instance || GameAccess.Objects == null) return;
			nextTick = Now + 0.25d;
			if (!indexed && RecallContent.FadingLedgerReady) Index();
			if (!indexed) return;
			if (Now >= nextSkills && Enabled) SnapshotSkills();
			if (entries.Count == 0 && fatalRequests.Count == 0) return;
			done.Clear();
			foreach (var pair in fatalRequests)
			{
				var request = pair.Value;
				var data = ZDOMan.instance.GetZDO(pair.Key);
				if (data != null && data.GetOwner() == request.Peer && data.GetLong(PendingKey, 0L) == request.Token
					&& data.GetFloat(ZDOVars.s_health, 1f) <= FadingHealth)
				{
					if (!Enabled || !Eligible(data) || !Begin(data, -1f))
					{
						Plugin.Log.LogDebug($"Fading rejected for {data.m_uid}: this creature is ineligible or its revival cooldown is active.");
						rpc.InvokeRoutedRPC(request.Peer, RejectRpc, pair.Key, request.Token);
					}
					done.Add(pair.Key);
				}
				else if (Now >= request.Until || data == null)
				{
					Plugin.Log.LogDebug($"Fading request for {pair.Key} expired before the host saw its fatal state from the simulation owner.");
					rpc.InvokeRoutedRPC(request.Peer, RejectRpc, pair.Key, request.Token);
					done.Add(pair.Key);
				}
			}
			foreach (var id in done) fatalRequests.Remove(id);
			done.Clear();
			foreach (var entry in entries.Values)
			{
				if (Time.unscaledTime < entry.RetryAfter) continue;
				try { TickEntry(entry); }
				catch (Exception ex)
				{
					entry.RetryAfter = Time.unscaledTime + 2f;
					Plugin.ReportFault("Fading creature", ex, entry.Id.ToString());
				}
			}
			foreach (var id in done)
				if (entries.TryGetValue(id, out var completed)) Remove(completed);
			done.Clear();
		}

		private static void TickEntry(Entry entry)
		{
			var data = ZDOMan.instance.GetZDO(entry.Id);
			if (data == null || data.GetBool(ZDOVars.s_dead, false)) { done.Add(entry.Id); return; }
			if (entry.RewardPending)
			{
				Finalize(entry, data);
				return;
			}
			long owner = Owner(data), borrower = data.GetLong(CompanionState.BorrowerKey, 0L);
			bool keepersChanged = entry.Owner != owner || entry.Borrower != borrower;
			entry.Owner = owner; entry.Borrower = borrower;
			if (entry.Stage == FadingStage.Fading || entry.Stage == FadingStage.Cooldown)
			{
				if (entry.Stage == FadingStage.Cooldown && CooldownDeathSaved(data, entry.Token))
				{
					AcceptCooldownDeath(data, entry.Token);
					return;
				}
				bool running = (entry.Stage == FadingStage.Fading ? entry.Parameters.FadeOffline : entry.Parameters.CooldownOffline) || HandlerOnline(data, owner, borrower);
				float rate = running && entry.Stage == FadingStage.Fading ? SummonLifetime.FadingRateAt(data) : 1f;
				if (running != entry.Clock.Running || entry.Clock.Rate != rate)
				{
					entry.Clock.Change(Now, running, rate);
					Save(entry);
					Publish(entry.Id, Describe(entry));
				}
				else if (keepersChanged) Publish(entry.Id, Describe(entry));
				if (entry.Clock.At(Now) > 0d || Reserved(entry.Id)) return;
				if (entry.Stage == FadingStage.Fading) Finalize(entry, data);
				else done.Add(entry.Id);
			}
			else if (entry.Stage == FadingStage.Restoring && data.GetLong(AppliedKey, 0L) == entry.Token)
			{
				if (!SummonLifetime.RestoreFromFading(entry.Id, entry.RestoredLife, entry.Token, entry.OwnerLevel)) return;
				entry.Stage = FadingStage.Cooldown;
				Chronicle.ClearFading(ZDOMan.instance.GetZDO(entry.Ledger));
				Chronicle.HallUpdate(data,entry.Owner,entry.Borrower!=0?HallStatus.Loaned:HallStatus.LastKnown);
				Chronicle.HostActivity(ZDOMan.instance.GetZDO(entry.Ledger)?.GetLong("KC.Chronicle.Reviver") ?? 0, "lifecycle.revivals");
				entry.Clock = new SummonClock { Remaining = entry.Parameters.Cooldown, Anchor = Now,
					Running = entry.Parameters.CooldownOffline || HandlerOnline(data, owner, borrower) };
				Save(entry);
				Publish(entry.Id, Describe(entry));
				NotifyKeepers(data, CompanionNetwork.SummonRosterName(data) + " was revived.");
			}
			else if (entry.Stage == FadingStage.Lost)
			{
				if (entry.Unsummon) SummonLifetime.FinalizeFadedSummon(data);
				else if (data.GetLong(DeathReceiptKey, 0L) == entry.Token)
				{
					if (entry.CleanupAfter == 0d) entry.CleanupAfter = Now + 3d;
					else if (Now >= entry.CleanupAfter)
					{
						data.SetOwner(ZNet.GetUID());
						ZDOMan.instance.DestroyZDO(data);
						entry.CleanupAfter = Now + 3d;
					}
				}
			}
		}

		private static bool HandlerOnline(ZDO data, long owner, long borrower)
		{
			// Owner(data) already supplies the original summoner when there is one.
			long handler = borrower;
			if (handler == 0L) handler = data.GetLong(CompanionState.OwnerKey, 0L);
			if (handler == 0L) handler = owner;
			if (handler == 0L) handler = data.GetLong(CompanionState.ControllerKey, 0L);
			return Player.m_localPlayer && Player.m_localPlayer.GetPlayerID() == handler || GameAccess.PlayerOnline(handler, "");
		}
		private static void Finalize(Entry entry, ZDO data, bool abandoned = false)
		{
			bool cooldownDeath = entry.Stage == FadingStage.Cooldown;
			entry.Unsummon = !cooldownDeath && (entry.RestoredLife >= 0f || abandoned && GameAccess.IsSummon(data));
			// Expiry still removes the summon through its native unsummon path.
			// Settle training before cleanup, including retries after a reload.
			if (entry.RewardPending || !abandoned)
			{
				if (!entry.RewardPending)
				{
					entry.RewardPending = true;
					Save(entry);
				}
				if (!SoulEssence.FinalizedDeath(data, entry.Token)) return;
				entry.RewardPending = false;
			}
			entry.Stage = FadingStage.Lost;
			entry.Clock = default;
			if (!entry.Unsummon) data.Set(TerminalKey, entry.Token);
			Save(entry);
			Publish(entry.Id, Describe(entry));
			if (!abandoned) Chronicle.Terminal(CompanionLoss.Recipient(data), data.m_uid, entry.Unsummon ? ChronicleFact.Expired : ChronicleFact.Death);
			if(!entry.Unsummon && !abandoned)
			{
				long recipient=CompanionLoss.Recipient(data);
				var ledger=ZDOMan.instance.GetZDO(entry.Ledger);
				var ownerHistory=Chronicle.CaptureHall(data,recipient,HallStatus.Fallen);
				var memorial=Chronicle.BorrowerMemorial(data,recipient,out long borrower);
				if(ownerHistory!=null) ownerHistory.DeathEvent=entry.Token;
				if(memorial!=null) memorial.DeathEvent=entry.Token;
				string outcome=cooldownDeath?"Fell during revival cooldown":"Faded before revival";
				Chronicle.SealDetails(data,ownerHistory,recipient,ledger,outcome);
				Chronicle.SealDetails(data,memorial,borrower,ledger,outcome);
				Chronicle.PublishHall(recipient,ownerHistory);
				Chronicle.PublishHall(borrower,memorial);
			}
			else Chronicle.HallUpdate(data,CompanionLoss.Recipient(data),entry.Unsummon?HallStatus.Expired:HallStatus.Former);
			CompanionLoss.Report(data);
			NotifyKeepers(data, CompanionNetwork.SummonRosterName(data) + " was permanently lost.", borrowerOnly: true);
			Plugin.Log.LogInfo($"Finalized companion loss for {CompanionNetwork.SummonRosterName(data)} ({data.m_uid}). " +
				$"Reason={(abandoned ? "abandoned" : entry.Unsummon ? "expired" : "death")}.");
		}
		private static bool CooldownDeathSaved(ZDO data, long token)
			=> FadingRules.CooldownDeathSaved(token, data.GetLong(TerminalKey, 0L), data.GetFloat(ZDOVars.s_health, 1f));
		private static void Remove(Entry entry)
		{
			var ledger = ZDOMan.instance.GetZDO(entry.Ledger);
			entries.Remove(entry.Id);
			if (EnsureHostLedger(ledger, LedgerHash)) ZDOMan.instance.DestroyZDO(ledger);
			Publish(entry.Id, default);
		}
		// The world can release ownership of persistent records outside active zones.
		// Only reclaim our host bookkeeping, never the creature or the reviver.
		internal static bool EnsureHostLedger(ZDO ledger, int prefab)
		{
			if (!Host || ledger == null || ledger.GetPrefab() != prefab ||
				(prefab != LedgerHash && prefab != SummonLifetime.LedgerHash)) return false;
			if (!ledger.IsOwner()) ledger.SetOwner(ZNet.GetUID());
			return ledger.IsOwner();
		}

		private static ZDO NewLedger()
		{
			var data = ZDOMan.instance.CreateNewZDO(Vector3.zero, LedgerHash);
			data.SetPrefab(LedgerHash);
			data.Persistent = true;
			return data;
		}
		private static ZDO ActorLedger(long actor, bool create)
		{
			if (actors.TryGetValue(actor, out var id)) return ZDOMan.instance.GetZDO(id);
			if (!create || actor == 0L) return null;
			var ledger = NewLedger();
			ledger.Set(ActorKey, actor);
			actors.Add(actor, ledger.m_uid);
			return ledger;
		}
		internal static ZDO PlayerReviveLedger(long actor, bool create) => Host && indexed ? ActorLedger(actor, create) : null;
		private static void SnapshotSkills()
		{
			nextSkills = Now + 2d;
			long local = Player.m_localPlayer ? Player.m_localPlayer.GetPlayerID() : 0L;
			foreach (var player in ZNet.instance.GetPlayerList())
			{
				long id = GameAccess.PlayerId(ZDOMan.instance.GetZDO(player.m_characterID));
				if (id != 0L && id != local) Snapshot(id);
			}
			if (local != 0L) Snapshot(local);

			void Snapshot(long id)
			{
				if (!Specializations.TryRawLevels(id, out var levels)) return;
				var ledger = ActorLedger(id, create: levels != Vector3.zero);
				if (ledger != null && ledger.GetVec3(SkillKey, Vector3.zero) != levels) ledger.Set(SkillKey, levels);
			}
		}
		private static void Index()
		{
			// The world loader assigns fresh ZDO IDs. The token on both saved records survives that remapping.
			var creatures = new Dictionary<long, ZDOID>();
			var terminal = new List<ZDO>();
			var ledgers = new List<ZDO>();
			foreach (var data in GameAccess.Objects.Values)
			{
				if (data.GetPrefab() == LedgerHash) ledgers.Add(data);
				long fatal = data.GetLong(TerminalKey, 0L);
				if (fatal > 0L) terminal.Add(data);
				long token = FadingRules.SavedRecordToken(fatal, data.GetLong(MarkerKey, 0L),
					data.GetLong(SavedLinkKey, 0L), data.GetLong(AppliedKey, 0L));
				if (token != 0L) creatures[token] = creatures.ContainsKey(token) ? ZDOID.None : data.m_uid;
			}
			int unlinked = 0;
			foreach (var ledger in ledgers)
			{
				ledger.SetOwner(ZNet.GetUID());
				long actor = ledger.GetLong(ActorKey, 0L);
				if (actor != 0L)
				{
					if (!actors.ContainsKey(actor)) actors.Add(actor, ledger.m_uid);
					continue;
				}
				var stage = (FadingStage)ledger.GetInt(StageKey, 0);
				long token = ledger.GetLong(TokenKey, 0L);
				if (stage == FadingStage.None) continue;
				if (!creatures.TryGetValue(token, out var id) || id == ZDOID.None || entries.ContainsKey(id))
				{
					unlinked++;
					continue;
				}
				var windows = ledger.GetVec3(WindowsKey, Vector3.zero);
				var health = ledger.GetVec3(HealthKey, Vector3.zero);
				var settings = ledger.GetVec3(SettingsKey, Vector3.zero);
				var snapshot = ledger.GetVec3(SnapshotKey, Vector3.zero);
				int flags = ledger.GetInt(FlagsKey, 0);
				var entry = new Entry
				{
					Id = id, Ledger = ledger.m_uid, Token = token, Stage = stage, MarkerStarted = ledger.GetLong("KC.Loss.MarkerStarted", DateTime.UtcNow.Ticks),
					Parameters = new FadingParameters { Base = windows.x, Skill = windows.y, Bond = windows.z, HealthStart = health.x,
						HealthEnd = health.y, Cost = health.z, Hold = settings.x, Range = settings.y, Cooldown = settings.z,
						FadeOffline = (flags & 1) != 0, CooldownOffline = (flags & 2) != 0 },
					Clock = new SummonClock { Remaining = Math.Max(0L, ledger.GetLong(TimeKey, 0L)) / 1000d },
					RestoredLife = ledger.GetFloat(LifeKey, -1f), RestoredHealth = ledger.GetFloat(RestoreKey, 0f),
					OwnerLevel = snapshot.x, OwnerBond = snapshot.y, Unsummon = (flags & 4) != 0, RewardPending = ledger.GetBool(RewardPendingKey, false)
				};
				entries.Add(id, entry);
				var creature = ZDOMan.instance.GetZDO(id);
				if (!entry.RewardPending && stage != FadingStage.Lost && creature != null && FadingRules.RestoreAsLost(stage, token,
					creature.GetLong(TerminalKey, 0L), creature.GetFloat(ZDOVars.s_health, 1f)))
				{
					entry.Stage = FadingStage.Lost;
					entry.Clock = default;
					entry.Unsummon = false;
					creature.Set(TerminalKey, token);
					Save(entry);
					Plugin.Log.LogInfo($"Recovered saved companion death for {CompanionNetwork.SummonRosterName(creature)} ({id}).");
				}
			}
			foreach (var data in terminal)
			{
				if (entries.ContainsKey(data.m_uid) || !GameAccess.Tamed(data) || data.GetBool(ZDOVars.s_dead, false)) continue;
				var entry = new Entry { Id = data.m_uid, Ledger = NewLedger().m_uid, Token = data.GetLong(TerminalKey, 0L),
					Stage = FadingStage.Lost, Owner = Owner(data), Borrower = data.GetLong(CompanionState.BorrowerKey, 0L) };
				entries.Add(data.m_uid, entry);
				Save(entry);
				Plugin.Log.LogInfo($"Recovered saved companion death for {CompanionNetwork.SummonRosterName(data)} ({data.m_uid}).");
			}
			if (unlinked != 0) Plugin.Log.LogInfo($"Skipped {unlinked} Fading records without a matching saved companion.");
			indexed = true;
			revision++;
		}
		private static void Save(Entry entry)
		{
			var data = ZDOMan.instance.GetZDO(entry.Ledger);
			if (!EnsureHostLedger(data, LedgerHash)) return;
			var p = entry.Parameters;
			data.Set("KC.Loss.MarkerStarted", entry.MarkerStarted);
			data.Set(StageKey, (int)entry.Stage); data.Set(TokenKey, entry.Token);
			data.Set(RewardPendingKey, entry.RewardPending);
			data.Set(TimeKey, (long)Math.Ceiling(entry.Clock.At(Now) * 1000d));
			data.Set(WindowsKey, new Vector3(p.Base, p.Skill, p.Bond));
			data.Set(HealthKey, new Vector3(p.HealthStart, p.HealthEnd, p.Cost));
			data.Set(SettingsKey, new Vector3(p.Hold, p.Range, p.Cooldown));
			data.Set(FlagsKey, (p.FadeOffline ? 1 : 0) | (p.CooldownOffline ? 2 : 0) | (entry.Unsummon ? 4 : 0));
			data.Set(RestoreKey, entry.RestoredHealth); data.Set(LifeKey, entry.RestoredLife);
			data.Set(SnapshotKey, new Vector3(entry.OwnerLevel, entry.OwnerBond, 0f));
		}
		internal static void Checkpoint()
		{
			if (!Host || !indexed) return;
			foreach (var entry in entries.Values)
			{
				// The host is taking the world snapshot, including companions simulated by remote peers.
				var creature = ZDOMan.instance.GetZDO(entry.Id);
				if (creature == null) { Save(entry); continue; }
				if (entry.Stage == FadingStage.Cooldown && CooldownDeathSaved(creature, entry.Token)) AcceptCooldownDeath(creature, entry.Token);
				Save(entry);
				creature.Set(SavedLinkKey, entry.Token);
				if (entry.Stage != FadingStage.Cooldown) creature.Set(MarkerKey, entry.Token);
			}
		}
		private static View Describe(Entry entry)
		{
			var data = ZDOMan.instance?.GetZDO(entry.Id);
			return new View(entry.Stage, entry.Token, entry.Parameters, entry.Clock.At(Now), entry.Clock.Running, entry.RestoredHealth,
				data?.GetFloat(ZDOVars.s_maxHealth, 0f) ?? 0f, data == null ? 0L : Owner(data),
				data?.GetLong(CompanionState.BorrowerKey, 0L) ?? 0L, data?.GetPosition() ?? default, "", entry.Unsummon, entry.MarkerStarted, entry.Clock.Rate);
		}
		internal static int RemoteRevision => remoteRevision;
		internal static void WriteSnapshot(ZPackage packet, long actor, int known)
		{
			packet.Write(Enabled);
			bool changed = actor != 0L && revision != known;
			packet.Write(changed);
			if (!changed) return;
			packet.Write(revision);
			packet.Write(entries.Count);
			foreach (var entry in entries.Values)
			{
				packet.Write(entry.Id);
				var view = Describe(entry);
				var data = ZDOMan.instance.GetZDO(entry.Id);
				if (data != null && (actor == view.Owner || actor == view.Borrower) && actor != 0L)
					view = new View(view.Stage, view.Token, view.Parameters, view.Remaining, entry.Clock.Running, view.RestoredHealth,
						view.Maximum, view.Owner, view.Borrower, view.Position, CompanionNetwork.SummonRosterName(data), view.Unsummon, view.MarkerStarted, entry.Clock.Rate);
				view.Write(packet);
			}
		}
		internal static void ReadSnapshot(ZPackage packet)
		{
			remoteEnabled = packet.ReadBool();
			receivedSnapshot = true;
			if (!packet.ReadBool()) return;
			int incoming = packet.ReadInt();
			int count = packet.ReadInt();
			if (count < 0 || count > 10000) throw new FormatException("Invalid Fading snapshot.");
			bool current = incoming >= lastUpdate;
			if (current) remote.Clear();
			for (int i = 0; i < count; i++)
			{
				var id = packet.ReadZDOID();
				var view = View.Read(packet);
				if (!current) continue;
				remote[id] = view;
				if (view.Blocked) localFatal.Remove(id);
			}
			if (current) remoteRevision = lastUpdate = incoming;
		}
		private static void Publish(ZDOID id, View view)
		{
			var packet = new ZPackage();
			packet.Write(++revision); packet.Write(id); view.Write(packet);
			try { rpc.InvokeRoutedRPC(ZNetView.Everybody, StateRpc, packet); }
			catch (Exception ex) { Plugin.ReportFault("Fading state broadcast", ex, id.ToString()); }
		}
		private static void ReceiveState(long sender, ZPackage packet)
		{
			if (Host || !FromHost(sender)) return;
			int incoming = packet.ReadInt();
			if (incoming < lastUpdate) return;
			var id = packet.ReadZDOID(); var view = View.Read(packet);
			lastUpdate = incoming;
			if (view.Stage == FadingStage.None) remote.Remove(id); else remote[id] = view;
			if (view.Blocked) localFatal.Remove(id);
		}
		private static void WriteParameters(ZPackage p, FadingParameters rules)
		{
			p.Write(rules.Base); p.Write(rules.Skill); p.Write(rules.Bond); p.Write(rules.HealthStart); p.Write(rules.HealthEnd);
			p.Write(rules.Cost); p.Write(rules.Hold); p.Write(rules.Range); p.Write(rules.Cooldown);
		}
		private static FadingParameters ReadParameters(ZPackage p) => new FadingParameters
		{
			Base = p.ReadSingle(), Skill = p.ReadSingle(), Bond = p.ReadSingle(), HealthStart = p.ReadSingle(), HealthEnd = p.ReadSingle(),
			Cost = p.ReadSingle(), Hold = p.ReadSingle(), Range = p.ReadSingle(), Cooldown = p.ReadSingle()
		};
		private static long NewToken() => (BitConverter.ToInt64(Guid.NewGuid().ToByteArray(), 0) & long.MaxValue) | 1L;
		private static bool FromHost(long sender) => Host ? sender == ZNet.GetUID() : ZNet.instance?.GetServerPeer()?.m_uid == sender;
		private static void ToHost(string method, params object[] parameters)
		{
			long peer = Host ? ZNet.GetUID() : ZNet.instance?.GetServerPeer()?.m_uid ?? 0L;
			if (peer != 0L) rpc?.InvokeRoutedRPC(peer, method, parameters);
		}
	}
}
