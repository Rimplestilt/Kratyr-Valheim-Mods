using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class SummonLifetime
	{
		internal const string Ledger = "Kratyr_SummonLifetime";
		internal static readonly int LedgerHash = Ledger.GetStableHashCode();
		private const string SustainRpc = "KC_SustainSummons_v2", TimeRpc = "KC_SummonTime_v1";
		private const string CreatureKey = "KratyrCompanions.LifetimeCreature", SecondsKey = "KratyrCompanions.LifetimeLeft",
			LevelKey = "KratyrCompanions.LifetimeSkill", WarningKey = "KratyrCompanions.LifetimeWarnings";
		private const string SavedLinkKey = "KratyrCompanions.LifetimeSavedLink";
		private const string CastKey = "KratyrCompanions.SustainCast", QualityKey = "KratyrCompanions.SustainQuality";
		private const string RevivalKey = "KratyrCompanions.LifetimeRevival";
		private const string FireLinkKey = "KC.HeldSustain.FireLink";
		private static readonly Dictionary<long, (ZDOID Ledger, ZDOID Fire)> pendingTimers = new();
		private static readonly Dictionary<ZDOID, Record> records = new Dictionary<ZDOID, Record>();
		private static readonly HashSet<ZDOID> candidates = new HashSet<ZDOID>();
		private static readonly List<ZDOID> removed = new List<ZDOID>();
		private static readonly Dictionary<long, long> knownPeers = new Dictionary<long, long>();
		private static readonly Dictionary<long, long> online = new Dictionary<long, long>();
		private static readonly Dictionary<long, (long Sequence, double Time)> receipts = new Dictionary<long, (long, double)>();
		private static readonly Dictionary<(long Peer, int Threshold), (int Count, string Name)> warnings
			= new Dictionary<(long, int), (int, string)>();
		private static readonly Dictionary<ZDOID, Display> remoteTimes = new Dictionary<ZDOID, Display>();
		private static readonly Dictionary<long, Vector3> timingOrigins = new Dictionary<long, Vector3>();
		private static readonly List<ZDOID> visibleTimes = new List<ZDOID>();
		private const float PublicTimingRange = 96f, TimingRefreshDistance = 8f;
		private static int revision, remoteRevision;
		private static ZDOID remoteInspection;
		private static double nextTick;
		private const string AnchorCasterKey = "KratyrCompanions.SoulAnchorCaster";
		private static readonly List<(Vector3 Position, float RadiusSquared)> anchors = new();
		private static long sequence;
		private static bool indexed, active, remoteEnabled, loggedUnavailable;

		private sealed class Record
		{
			internal ZDOID LedgerId;
			internal long Token;
			internal SummonClock Clock;
			internal SummonPractice Practice;
			internal float LastLevel, LastSoulweaver;
			internal long LastCaster;
			internal double ExactMaximum;
			internal int Warnings;
			internal long AnchorCaster;
			internal int Maximum;
			internal double CleanupAfter;
			internal long Borrower;
			internal SustainState Sustain;
			internal SummonRestMark RestMark, OwnerRestMark;
			internal HeldSummonRest HeldRest;
			internal bool WasOnline, AwaitingFire;
			internal double NextSoulweaverPulse;
		}


		internal readonly struct Display
		{
			private readonly double untilOrRemaining;
			private readonly SustainState sustain;
			internal readonly bool Managed, Running;
			internal readonly int Maximum;
			internal Display(double seconds, bool running, SustainState sustain, int maximum)
			{
				Managed = seconds >= 0d; Running = running; this.sustain = sustain;
				untilOrRemaining = running ? Now + seconds / (sustain == SustainState.SoulAnchor ? 2d : 1d) : seconds;
				Maximum = maximum;
			}
			internal bool Anchored => sustain == SustainState.SoulAnchor;
			internal bool Sustained => SummonLifetimeRules.Sustained(sustain);
			internal bool ActivelySustained => sustain == SustainState.Active;
			internal bool OfflinePaused => SummonLifetimeRules.OfflinePaused(sustain);
			internal int Seconds => !Managed ? -1 : WholeSeconds(Running ? (untilOrRemaining - Now) * (Anchored ? 2d : 1d) : untilOrRemaining);
			internal bool IsLow => Seconds is >= 0 and <= 120;
			internal bool RedTimer => SummonLifetimeRules.RedTimer(Seconds);
			internal string Countdown => Managed ? FormatTime(Seconds) : null;
			internal string PauseSuffix => OfflinePaused ? " paused (handler offline)" : Running || Sustained ? "" : " paused";
			internal string MaximumLabel => Maximum > 0 ? FormatTime(Maximum) : null;
			internal string Label
			{
				get
				{
					if (!Managed) return null;
					int seconds = Seconds;
					if (seconds == 0) return "Expired";
					string time = FormatTime(seconds);
					return time + PauseSuffix;
				}
			}
			private static string FormatTime(int seconds) => seconds >= 3600
				? $"{seconds / 3600}h {seconds / 60 % 60:D2}m" : $"{seconds / 60}:{seconds % 60:D2}";
			// The original boolean occupies one byte. Older clients read either sustain reason as true.
			internal void Write(ZPackage packet) { packet.Write(Seconds); packet.Write(Running); packet.Write((byte)sustain); packet.Write(Maximum); }
			internal static Display Read(ZPackage packet) => new Display(packet.ReadInt(), packet.ReadBool(), (SustainState)packet.ReadByte(), packet.ReadInt());
		}
		private static int WholeSeconds(double seconds) => (int)Math.Ceiling(Math.Min(int.MaxValue, Math.Max(0d, seconds)));

		private static double Now => Time.timeAsDouble;
		private static SpecializationSettings Rules => Specializations.Config.Settings;
		internal static bool Enabled => CompanionNetwork.IsHost ? active : remoteEnabled;

		internal static void Register(ZRoutedRpc rpc)
		{
			rpc.Register<ZDOID, bool>(RechargeRpc, QueueRecharge);
			rpc.Register<ZDOID, float>(ChargeStatusRpc, ReceiveChargeStatus);
			rpc.Register<ZPackage>(SustainRpc, ReceiveSustain);
			rpc.Register<ZPackage>(TimeRpc, ReceiveNotice);
		}
		internal static void Reset()
		{
			anchors.Clear(); remoteCharges.Clear(); charges.Clear(); completedCharges.Clear(); records.Clear(); pendingTimers.Clear(); candidates.Clear(); removed.Clear(); knownPeers.Clear(); online.Clear(); receipts.Clear(); warnings.Clear(); remoteTimes.Clear();
			timingOrigins.Clear(); visibleTimes.Clear();
			revision = 1; remoteRevision = 0; remoteInspection = ZDOID.None;
			indexed = active = remoteEnabled = loggedUnavailable = false; sequence = 0; nextTick = 0d;
			restReports.Clear();
			restingCasters.Clear();
			sustainPractice.Clear();
			localCast = 0L;
			caster = null;
			SummonStaffCatalog.Reset();
		}
		internal static bool ManagesNativeTimer(ZDO data) => Enabled && IsCandidate(data) && SummonStaffCatalog.ForCreature(data) != null;
		private static bool IsCandidate(ZDO data) => data != null && data.Persistent && GameAccess.Tamed(data)
			&& !data.GetBool(ZDOVars.s_dead, false) && GameAccess.SummonerId(data) != 0L
			&& !Loyalty.BondBroken(data) && !Loyalty.RogueSummon(data);

		internal static void Admitted(ZDO data)
		{
			if (active && IsCandidate(data)) candidates.Add(data.m_uid);
		}

		private static void TrainFocus(Record record, ZDO data, double now, double restored = 0d)
		{
			float xp = record.Practice.Collect(record.Clock, now, restored);
			if (xp > 0f) CompanionNetwork.QueueFocusPractice(data, xp);
		}

		internal static bool CanTransfer(ZDOID id, long recipient) =>
			active && records.TryGetValue(id, out var record) && record.Clock.At(Now) > 0d &&
			record.ExactMaximum > 0d && Specializations.TrySummonerLevel(recipient, out _);

		internal static bool SyncCaster(ZDO data)
			=> !records.TryGetValue(data.m_uid, out var record) || SyncCaster(data, record, Now);

		private static bool SyncCaster(ZDO data, Record record, double now)
		{
			long caster = GameAccess.SummonerId(data);
			if (record.LastCaster == 0L) record.LastCaster = caster;
			if (record.LastCaster == caster) return true;
			var family = SummonStaffCatalog.ForCreature(data);
			if (family == null || !Specializations.TrySummonerLevel(caster, out float level)) return false;
			record.LastLevel = level;
			record.LastSoulweaver = Beastmaster.Strength(caster, Subclass.Soulweaver);
			double maximum = LifetimeProfile(family, data).Full(level, LifetimeBond(data));
			record.Clock.Remaining = SummonLifetimeRules.TransferSeconds(record.Clock.At(now), record.ExactMaximum, maximum);
			record.Clock.Anchor = now;
			record.Maximum = WholeSeconds(maximum);
			record.ExactMaximum = maximum;
			record.LastCaster = caster;
			record.Warnings &= SummonLifetimeRules.WarningMask(record.Clock.Remaining);
			Save(record, now);
			revision++;
			return true;
		}

		internal static void Tick()
		{
			if (!CompanionNetwork.IsHost || !CompanionNetwork.IsReady || Now < nextTick || GameAccess.Objects == null || !ZNetScene.instance
				|| !ObjectDB.instance || !ZoneSystem.instance) return;
			using var timing = PerformanceTrace.Measure("Summon lifetime update");
			double now = Now;
			nextTick = now + 0.5d;
			anchors.Clear();
			bool requested = CompanionNetwork.TracksSummons && Specializations.Config.EnableSummonLifetime.Value;
			bool fadingReady = !Specializations.Config.EnableFading.Value || RecallContent.FadingLedgerReady && FadingPatches.Available;
			bool enable = requested && fadingReady && RecallContent.SummonLedgerReady && StaffCastingPatches.SustainAvailable && SummonLifetimePatches.Available;
			if (!enable)
			{
				if (requested && !loggedUnavailable)
				{
					loggedUnavailable = true;
					Plugin.Log.LogWarning($"Summon sustain unavailable. Summon ledger {RecallContent.SummonLedgerReady}, "
						+ $"cast hook {StaffCastingPatches.SustainAvailable}, logout hook {SummonLifetimePatches.Available}, Fading ready {fadingReady}.");
				}
				if (active)
				{
					charges.Clear();
					foreach (var record in records.Values) { record.Sustain = SustainState.None; record.HeldRest = default; record.Clock.Change(now, false); Save(record, now); }
					revision++;
				}
				active = false;
				return;
			}
			if (!active || !indexed)
			{
				Index();
				revision++;
				loggedUnavailable = false;
				Plugin.Log.LogInfo("Summon sustain active.");
			}
			active = true;
			FinishCharges();
			UpdateOnline();
			foreach (var id in candidates)
				if (Enroll(id, now)) removed.Add(id);
			foreach (var id in removed) candidates.Remove(id);
			removed.Clear();
			foreach (var pair in records)
			{
				var data = ZDOMan.instance.GetZDO(pair.Key);
				var record = pair.Value;
				if (!IsCandidate(data))
				{
					removed.Add(pair.Key);
					continue;
				}
				long original = GameAccess.SummonerId(data);
				if (!SyncCaster(data, record, now)) continue;
				if (Specializations.TrySummonerLevel(original, out float level))
				{
					float strength = Beastmaster.Strength(original, Subclass.Soulweaver);
					if (level != record.LastLevel || strength != record.LastSoulweaver)
					{
						record.LastLevel = level;
						record.LastSoulweaver = strength;
						Save(record, now);
					}
				}
				var state = CompanionState.Read(data, readNames: false);
				if (record.Borrower != state.Borrower)
				{
					record.Borrower = state.Borrower;
					if (record.AnchorCaster != 0L && !FadingRules.CanRevive(record.AnchorCaster, original, state.Borrower))
					{ record.AnchorCaster = 0L; Save(record, now); }
					revision++;
				}
				var family = SummonStaffCatalog.ForCreature(data);
				long peer = 0L;
				bool fading = CompanionFading.Blocking(data) || SummonActions.IsRetiring(data.m_uid);
				long handler = SummonLifetimeRules.Handler(state, original);
				long claimant = SummonLifetimeRules.Claimant(state, original);
				long sustainingActor = handler;
				bool hasLifetime = !fading && family != null && record.Clock.At(now) > 0d;
				bool handlerOnline = online.TryGetValue(handler, out peer);
				long previousCast = record.HeldRest.Cast;
				if (fading || !CompanionNetwork.CanUseAbilities || previousCast != 0L &&
					(!LeadershipAbilities.Holding(data, handler) || !record.RestMark.Matches(handler, previousCast, data.GetLong(RestDamageKey))))
					record.HeldRest = default;
				if (handlerOnline && !record.WasOnline && record.HeldRest.Cast != 0L)
				{
					record.HeldRest.Reconnect(now);
					Plugin.Log.LogInfo($"Held Sustain rejoined {pair.Key}, awaiting fire={record.AwaitingFire}.");
				}
				record.WasOnline = handlerOnline;
				var sustain = SustainState.None;
				if (hasLifetime)
				{
					int anchorRank = record.AnchorCaster != 0L && handlerOnline && online.ContainsKey(record.AnchorCaster)
						&& CompanionNetwork.CanUseAbilities && CompanionFading.Enabled
						&& FadingRules.CanRevive(record.AnchorCaster, original, state.Borrower)
						? CompanionAbilities.Rank(Specializations.PlayerRecord(record.AnchorCaster), CompanionAbility.SoulAnchor) : 0;
					// A loan keeps its handler's ordinary clock and fire grant. An owner can
					// also pause it nearby without taking control or resetting the borrower's damage mark.
					bool nearby = handlerOnline
						? anchorRank == 0 && RestingNear(record, handler, data, now)
						: OfflineHeldRest(record, data, now);
					if (!nearby && handlerOnline && anchorRank==0 && claimant!=0 && claimant!=handler &&
						restingCasters.TryGetValue(claimant,out var ownerCast) &&
						(data.GetPosition()-ownerCast.Position).sqrMagnitude<=RestSustainRange*RestSustainRange &&
						record.OwnerRestMark.Sustains(claimant,ownerCast.Epoch,data.GetLong(RestDamageKey,0L)))
					{
						sustainingActor=claimant;
						nearby=true;
					}
					sustain = SummonLifetimeRules.PauseReason(handler, handlerOnline, anchorRank > 0,nearby);
					if (anchorRank > 0)
					{
						float radius = AnchorRadius(anchorRank);
						anchors.Add((data.GetPosition(), radius * radius));
					}
				}
				if (record.HeldRest.Cast != previousCast)
				{
					if (record.HeldRest.Cast == 0L)
					{
						string reason = fading ? "fading" : !CompanionNetwork.CanUseAbilities ? "abilities disabled"
							: handler != record.RestMark.Handler ? "handler changed" : !LeadershipAbilities.Holding(data, handler) ? "Hold ended"
							: data.GetLong(RestDamageKey) != record.RestMark.Damage ? "damage" : "no valid fire";
						Plugin.Log.LogInfo($"Held Sustain ended for {pair.Key}: {reason}, online={handlerOnline}.");
					}
					else Plugin.Log.LogInfo($"Held Sustain secured for {pair.Key}.");
					Save(record, now);
				}
				if (record.Sustain != sustain)
				{
					record.Sustain = sustain;
					revision++;
					if (sustain == SustainState.Active) AwardSustainPractice(sustainingActor, now);
				}
				bool anchored = sustain == SustainState.SoulAnchor;
				bool canRun = hasLifetime && SummonLifetimeRules.TimerRuns(handlerOnline, sustain);
				float rate = anchored ? 2f : 1f;
				if (record.Clock.Running && !fading) TrainFocus(record, data, now);
				if (canRun != record.Clock.Running || rate != record.Clock.Rate)
				{
					record.Clock.Change(now, canRun, rate);
					Save(record, now);
					revision++;
				}
				if (family == null || fading) continue;
				double time = record.Clock.At(now);
				double maximum = LifetimeProfile(family, data).Full(record.LastLevel, LifetimeBond(data));
				if (sustain != SustainState.Active || record.LastSoulweaver <= 0f)
					record.NextSoulweaverPulse = 0d;
				else if (record.NextSoulweaverPulse == 0d) record.NextSoulweaverPulse = now + 10d;
				else if (now >= record.NextSoulweaverPulse)
				{
					record.NextSoulweaverPulse = now + 10d;
					if (time < maximum)
					{
						double restored = Math.Min(maximum - time, record.LastSoulweaver);
						TrainFocus(record, data, now, restored);
						time += restored;
						record.Clock.Remaining = time;
						record.Clock.Anchor = now;
						Save(record, now);
						revision++;
					}
				}
				record.ExactMaximum = maximum;
				int shownMaximum = WholeSeconds(maximum);
				if (record.Maximum != shownMaximum) { record.Maximum = shownMaximum; revision++; }
				if (time > maximum)
				{
					record.Clock.Remaining = time = maximum;
					record.Clock.Anchor = now;
					Save(record, now);
					revision++;
				}
				if (time <= 0d)
				{
					// Without a revival window, settle the reward before sending RPC_UnSummon.
					if (record.CleanupAfter != 0d || (!CompanionFading.ExpiredSummon(data, ExpiredRevivalLifetime(data))
						&& SoulEssence.FinalizedDeath(data)))
						Expire(data, record, now);
					continue;
				}
				int mask = SummonLifetimeRules.WarningMask(time / record.Clock.Rate);
				int unseen = mask & ~record.Warnings;
				if (!canRun || unseen == 0) continue;
				record.Warnings |= mask;
				Save(record, now);
				var key = (peer, SummonLifetimeRules.WarningSeconds(unseen));
				if (warnings.TryGetValue(key, out var warning)) warnings[key] = (warning.Count + 1, warning.Name);
				else warnings[key] = (1, CompanionNetwork.SummonRosterName(data));
			}
			foreach (var id in removed) Remove(id);
			removed.Clear();
			foreach (var pair in warnings)
				Notify(pair.Key.Peer, pair.Value.Count == 1
					? $"{pair.Value.Name} expires in {pair.Key.Threshold}s."
					: $"{pair.Value.Count} summons expire in {pair.Key.Threshold}s.");
			warnings.Clear();
		}

		internal static float AnchorRadius(int rank) => 7f + 1.5f * (Math.Max(1, rank) - 1);

		// Targets have passed the host's rank, ownership, lifetime and command-range checks.
		internal static bool ToggleAnchors(List<ZDOID> targets, long caster)
		{
			bool enable = targets.Exists(id => records[id].AnchorCaster == 0L || !online.ContainsKey(records[id].AnchorCaster));
			foreach (var id in targets)
			{
				var record = records[id];
				record.AnchorCaster = enable ? caster : 0L;
				Save(record, Now);
			}
			nextTick = 0d;
			return enable;
		}

		internal static float FadingRateAt(ZDO data)
		{
			if (anchors.Count == 0) return 1f;
			return AnchorRate(data.GetPosition());
		}

		private static float AnchorRate(Vector3 position)
		{
			float rate = 1f;
			foreach (var anchor in anchors)
				if ((position - anchor.Position).sqrMagnitude <= anchor.RadiusSquared) rate *= .5f;
			return Math.Max(float.Epsilon, rate);
		}

		private static void Index()
		{
			var objects = GameAccess.Objects;
			// The loader assigns fresh ZDO IDs. Resolve the saved pair before enrolling unmatched summons.
			var savedCreatures = new Dictionary<long, ZDOID>();
			var fires = new Dictionary<long, ZDOID>();
			foreach (var pair in objects)
			{
				if (!indexed && pair.Value.GetPrefab() != LedgerHash)
				{
					long fire = pair.Value.GetLong(FireLinkKey);
					if (fire != 0L) fires[fire] = fires.ContainsKey(fire) ? ZDOID.None : pair.Key;
				}
				if (!IsCandidate(pair.Value)) continue;
				candidates.Add(pair.Key);
				if (indexed) continue;
				long token = pair.Value.GetLong(SavedLinkKey, 0L);
				if (token != 0L) savedCreatures[token] = savedCreatures.ContainsKey(token) ? ZDOID.None : pair.Key;
			}
			if (indexed) return;
			int unlinked = 0;
			foreach (var pair in objects)
			{
				var ledger = pair.Value;
				if (ledger.GetPrefab() != LedgerHash || ledger.GetLong(SummonActions.ReservationActor, 0L) != 0L) continue;
				long token = ledger.GetLong(SavedLinkKey, 0L);
				var id = token == 0L ? ledger.GetZDOID(CreatureKey)
					: savedCreatures.TryGetValue(token, out var linked) ? linked : ZDOID.None;
				fires.TryGetValue(ledger.GetLong(FireLinkKey), out var fireId);
				if (id == ZDOID.None || !candidates.Contains(id) || records.ContainsKey(id))
				{
					if (token != 0 && !savedCreatures.ContainsKey(token))
						pendingTimers[token] = pendingTimers.ContainsKey(token) ? default : (pair.Key, fireId);
					unlinked++;
					continue;
				}
				RestoreTimer(id, ledger, token, fireId);
			}
			if (unlinked > 0) Plugin.Log.LogInfo($"{unlinked} summon timers unmatched at load, retrying unique saved links on join.");
			indexed = true;
		}

		private static void RestoreTimer(ZDOID id, ZDO ledger, long token, ZDOID fireId)
		{
			ledger.SetOwner(ZNet.GetUID());
			var record = new Record
			{
				LedgerId = ledger.m_uid, Token = token != 0L ? token : NewLink(),
				Clock = SummonClock.FromSnapshot(ledger.GetLong(SecondsKey, 0L)),
				AnchorCaster = ledger.GetLong(AnchorCasterKey),
				LastCaster = ledger.GetLong(CasterKey), ExactMaximum = ledger.GetFloat(MaximumKey, 0f),
				LastSoulweaver = ledger.GetFloat(SoulweaverKey, 0f), LastLevel = ledger.GetFloat(LevelKey, 0f), Warnings = ledger.GetInt(WarningKey, 0) & 7
			};
			ledger.Set(SavedLinkKey, record.Token);
			long grant = ledger.GetLong(HeldCastKey);
			if (grant != 0L)
			{
				record.RestMark.Sustains(ledger.GetLong(HeldHandlerKey), grant, ledger.GetLong(RestDamageKey));
				record.HeldRest.Restore(grant);
				record.HeldRest.Reconnect(Now);
				var summon = ZDOMan.instance.GetZDO(id);
				// World loading remaps object IDs. Never trust the old fireplace ID.
				summon.Set(RestFireKey, fireId);
				record.AwaitingFire = fireId == ZDOID.None && ledger.GetLong(FireLinkKey) == 0L;
				Plugin.Log.LogInfo($"Restored held Sustain for {id}, fire linked={fireId != ZDOID.None}.");
			}
			records.Add(id, record);
		}

		private static void RetrySavedTimers()
		{
			if (pendingTimers.Count == 0) return;
			var matches = new Dictionary<long, ZDOID>();
			foreach (var data in RosterIndex.Entries(GameAccess.Objects))
			{
				long token = data.GetLong(SavedLinkKey);
				if (token == 0L || !pendingTimers.ContainsKey(token) || !IsCandidate(data)) continue;
				matches[token] = matches.ContainsKey(token) ? ZDOID.None : data.m_uid;
			}
			foreach (var match in matches)
			{
				var pending = pendingTimers[match.Key];
				if (match.Value == ZDOID.None || records.ContainsKey(match.Value) || pending.Ledger == ZDOID.None
					|| ZDOMan.instance.GetZDO(pending.Ledger) is not ZDO ledger || ledger.GetLong(SavedLinkKey) != match.Key) continue;
				RestoreTimer(match.Value, ledger, match.Key, pending.Fire);
				pendingTimers.Remove(match.Key);
				revision++;
			}
		}
		private static long NewLink() => (BitConverter.ToInt64(Guid.NewGuid().ToByteArray(), 0) & long.MaxValue) | 1L;

		private static bool Enroll(ZDOID id, double now, float? savedLevel = null)
		{
			var data = ZDOMan.instance.GetZDO(id);
			if (!IsCandidate(data) || records.ContainsKey(id)) return true;
			if (data.GetLong(CompanionState.AwaitingSlotKey, 0L) == 1L) return false;
			var family = SummonStaffCatalog.ForCreature(data);
			if (family == null)
			{
				SummonStaffCatalog.LogUnsupported(data.GetPrefab(), GameAccess.Prefab(data)?.name ?? "prefab " + data.GetPrefab());
				return true;
			}
			if (!Specializations.TrySummonerLevel(GameAccess.SummonerId(data), out float level))
			{
				if (!savedLevel.HasValue) return false;
				level = savedLevel.Value;
			}
			var ledger = ZDOMan.instance.CreateNewZDO(Vector3.zero, LedgerHash);
			ledger.SetPrefab(LedgerHash);
			ledger.Persistent = true;
			ledger.Set(CreatureKey, id);
			long token = NewLink();
			ledger.Set(SavedLinkKey, token);
			if (data.IsOwner()) data.Set(SavedLinkKey, token);
			float power = Beastmaster.Strength(GameAccess.SummonerId(data), Subclass.Soulweaver);
			var profile = Rules.LifetimeFor(family.Provider, family.Prefab).WithBonuses(power, CreatureTraining.SummonDuration(data));
			double maximum = profile.Full(level, LifetimeBond(data));
			var record = new Record { LedgerId = ledger.m_uid, Token = token, LastLevel = level, LastSoulweaver = power, Maximum = WholeSeconds(maximum), LastCaster = GameAccess.SummonerId(data), ExactMaximum = maximum,
				Clock = new SummonClock { Remaining = maximum } };
			records.Add(id, record);
			Save(record, now);
			revision++;
			return true;
		}

		private static void UpdateOnline()
		{
			online.Clear();
			restingCasters.Clear();
			bool allowSustain = CompanionNetwork.CanUseAbilities;
			var local = Player.m_localPlayer;
			long localActor = local ? local.GetPlayerID() : 0L;
			if (localActor != 0L)
			{
				online[localActor] = 0L;
				if (allowSustain && localCast != 0L) restingCasters[localActor] = (localCast, castPosition);
			}
			foreach (var peer in ZNet.instance.GetPeers())
			{
				if (!peer.IsReady()) continue;
				var player = ZDOMan.instance.GetZDO(peer.m_characterID);
				long actor = GameAccess.PlayerId(player);
				if (actor != 0L)
				{
					if (!knownPeers.ContainsKey(peer.m_uid)) RetrySavedTimers();
					knownPeers[peer.m_uid] = actor;
				}
				else knownPeers.TryGetValue(peer.m_uid, out actor);
				if (actor != 0L) online[actor] = peer.m_uid;
				if (allowSustain) UpdateRemoteResting(peer, player, actor);
			}
		}

		internal static void PeerDisconnected(long peer)
		{
			timingOrigins.Remove(peer);
			restReports.Remove(peer);
			if (knownPeers.TryGetValue(peer, out long actor))
			{
				knownPeers.Remove(peer);
				if (online.TryGetValue(actor, out long current) && current == peer)
				{
					online.Remove(actor);
					restingCasters.Remove(actor);
					double now = Now;
					foreach (var pair in records)
					{
						var record = pair.Value;
						if (ZDOMan.instance?.GetZDO(pair.Key) is not ZDO data
							|| SummonLifetimeRules.Handler(CompanionState.Read(data, readNames: false), GameAccess.SummonerId(data)) != actor) continue;
						record.WasOnline = false;
						if (!record.Clock.Running) continue;
						record.Clock.Change(now, false);
						Save(record, now);
						revision++;
					}
				}
			}
			receipts.Remove(peer);
			nextTick = 0d;
		}

		private const string CasterKey = "KC.TimerCaster", MaximumKey = "KC.TimerMaximum";
		private const string SoulweaverKey = "KC.Lifetime.Soulweaver";
		private const string HeldCastKey = "KC.HeldSustain.Cast", HeldHandlerKey = "KC.HeldSustain.Handler";
		private static void Save(Record record, double now)
		{
			var ledger = ZDOMan.instance.GetZDO(record.LedgerId);
			if (ledger == null) return;
			if (!ledger.IsOwner()) ledger.SetOwner(ZNet.GetUID());
			ledger.Set(SecondsKey, record.Clock.Snapshot(now));
			if (ledger.GetLong(HeldCastKey) != record.HeldRest.Cast)
			{
				ledger.Set(HeldCastKey, record.HeldRest.Cast);
				ledger.Set(HeldHandlerKey, record.HeldRest.Cast == 0L ? 0L : record.RestMark.Handler);
				ledger.Set(RestDamageKey, record.RestMark.Damage);
			}
			ledger.Set(LevelKey, record.LastLevel);
			ledger.Set(SoulweaverKey, record.LastSoulweaver);
			ledger.Set(CasterKey, record.LastCaster);
			ledger.Set(MaximumKey, (float)record.ExactMaximum);
			ledger.Set(WarningKey, record.Warnings);
			if (ledger.GetLong(AnchorCasterKey) != record.AnchorCaster) ledger.Set(AnchorCasterKey, record.AnchorCaster);
		}

		internal static void Checkpoint()
		{
			if (!CompanionNetwork.IsHost || !indexed) return;
			double now = Now;
			foreach (var pair in records)
			{
				Save(pair.Value, now);
				// The host writes the saved link even when another peer is simulating this creature.
				var creature = ZDOMan.instance.GetZDO(pair.Key);
				if (creature == null) continue;
				if (creature.GetLong(SavedLinkKey, 0L) != pair.Value.Token) creature.Set(SavedLinkKey, pair.Value.Token);
				if (pair.Value.HeldRest.Cast == 0L || ZDOMan.instance.GetZDO(pair.Value.LedgerId) is not ZDO ledger) continue;
				// Share a single stable token among all summons using this exact fireplace.
				if (ZDOMan.instance.GetZDO(creature.GetZDOID(RestFireKey)) is ZDO fire)
				{
					long link = fire.GetLong(FireLinkKey);
					if (link == 0L) fire.Set(FireLinkKey, link = NewLink());
					if (ledger.GetLong(FireLinkKey) != link) ledger.Set(FireLinkKey, link);
				}
			}
		}

		private static void Expire(ZDO data, Record record, double now)
		{
			if (record.CleanupAfter == 0d)
			{
				Chronicle.HallUpdate(data,GameAccess.SummonerId(data),HallStatus.Expired);
				Chronicle.Terminal(GameAccess.SummonerId(data), data.m_uid, ChronicleFact.Expired);
				record.Clock.Change(now, false);
				Save(record, now);
				record.CleanupAfter = now + 3d;
				ZRoutedRpc.instance.InvokeRoutedRPC(ZNetView.Everybody, data.m_uid, "RPC_UnSummon");
				return;
			}
			if (now < record.CleanupAfter) return;
			// The normal RPC has no receiver for an unloaded creature. Finish through native world deletion.
			data.SetOwner(ZNet.GetUID());
			ZDOMan.instance.DestroyZDO(data);
			record.CleanupAfter = now + 3d;
		}

		private static void Remove(ZDOID id)
		{
			var record = records[id];
			var ledger = ZDOMan.instance.GetZDO(record.LedgerId);
			records.Remove(id);
			revision++;
			if (ledger != null && ledger.IsOwner()) ZDOMan.instance.DestroyZDO(ledger);
		}
		internal static void FinalizeFadedSummon(ZDO data)
		{
			if (records.TryGetValue(data.m_uid, out var record))
			{
				record.Clock.Change(Now, false);
				record.Clock.Remaining = 0d;
				Expire(data, record, Now);
			}
			else
			{
				ZRoutedRpc.instance.InvokeRoutedRPC(ZNetView.Everybody, data.m_uid, "RPC_UnSummon");
				data.SetOwner(ZNet.GetUID());
				ZDOMan.instance.DestroyZDO(data);
			}
		}
		internal static bool RestoreFromFading(ZDOID id, float seconds, long revival, float savedLevel)
		{
			if (seconds < 0f) return true;
			var data = ZDOMan.instance.GetZDO(id);
			if (!IsCandidate(data)) return true;
			var family = SummonStaffCatalog.ForCreature(data);
			if (family == null) return true;
			records.TryGetValue(id, out var record);
			var ledger = record == null ? null : ZDOMan.instance.GetZDO(record.LedgerId);
			if (ledger == null)
			{
				if (!Specializations.Config.EnableSummonLifetime.Value) return true;
				if (!indexed) return false;
				records.Remove(id);
				if (!Enroll(id, Now, record?.LastLevel ?? savedLevel) || !records.TryGetValue(id, out record)) return false;
				ledger = ZDOMan.instance.GetZDO(record.LedgerId);
			}
			if (ledger == null || ledger.GetLong(SavedLinkKey) != record.Token ||
				ledger.GetLong(SummonActions.ReservationActor) != 0L) return false;
			bool reclaim = !ledger.IsOwner();
			if (!CompanionFading.EnsureHostLedger(ledger, LedgerHash)) return false;
			if (reclaim) Plugin.Log.LogInfo($"Reacquired summon timer for {id} during revival.");
			if (ledger.GetLong(RevivalKey, 0L) == revival) return true;
			if (Specializations.TrySummonerLevel(GameAccess.SummonerId(data), out float level)) record.LastLevel = level;
			var profile = LifetimeProfile(family, data);
			float bond = LifetimeBond(data);
			record.Maximum = WholeSeconds(profile.Full(record.LastLevel, bond));
			record.Clock = new SummonClock { Remaining = profile.Revived(record.LastLevel, bond) };
			record.Warnings = 0;
			record.AnchorCaster = 0L;
			record.CleanupAfter = 0d;
			Save(record, Now);
			ledger.Set(RevivalKey, revival);
			revision++;
			return true;
		}
		internal static float ExpiredRevivalLifetime(ZDO data)
		{
			if (!active || !records.TryGetValue(data.m_uid, out var record) || record.Clock.At(Now) > 0d || record.CleanupAfter != 0d) return -1f;
			var family = SummonStaffCatalog.ForCreature(data);
			if (family == null) return -1f;
			var profile = LifetimeProfile(family, data);
			return (float)profile.Revived(record.LastLevel, LifetimeBond(data));
		}

		private static float SoulweaverPower(ZDO data)
			=> records.TryGetValue(data.m_uid, out var record) ? record.LastSoulweaver
				: Beastmaster.Strength(GameAccess.SummonerId(data), Subclass.Soulweaver);

		private static SummonLifetimeProfile LifetimeProfile(SummonStaffCatalog.Family family, ZDO data)
			=> Rules.LifetimeFor(family.Provider, family.Prefab).WithBonuses(SoulweaverPower(data), CreatureTraining.SummonDuration(data));

		private static float LifetimeBond(ZDO data)
		{
			long original = GameAccess.SummonerId(data);
			long borrower = data.GetLong(CompanionState.BorrowerKey, 0L);
			return SummonLifetimeProfile.LifetimeBond(CompanionBond.Value(data, original),
				borrower != 0L && borrower != original ? CompanionBond.Value(data, borrower) : 0f);
		}

		internal static Display View(ZDOID id) => !Enabled ? default
			: CompanionNetwork.IsHost ? records.TryGetValue(id, out var record) ? TimingFor(record) : default
			: remoteTimes.TryGetValue(id, out var time) ? time : default;

		private static Display TimingFor(Record record) => new Display(record.Clock.At(Now), record.Clock.Running, record.Sustain, record.Maximum);

		internal static int KnownTiming(ZDOID inspection) => remoteInspection == inspection ? remoteRevision : 0;
		internal static void WriteTiming(ZPackage packet, long peer, ZDO player, ZDOID inspection, int known, bool nearby)
		{
			packet.Write(active);
			long actor = GameAccess.PlayerId(player);
			Vector3 position = actor == 0L ? default : player.GetPosition();
			bool moved = !timingOrigins.TryGetValue(peer, out var origin) || (position - origin).sqrMagnitude >= TimingRefreshDistance * TimingRefreshDistance;
			bool changed = active && actor != 0L && (known != revision || nearby || moved);
			packet.Write(changed);
			if (!changed) return;
			using var timing = PerformanceTrace.Measure("Summon timing snapshot");
			timingOrigins[peer] = position;
			packet.Write(revision); packet.Write(inspection);
			int leadership = nearby ? Leadership.Level(player) : 0;
			visibleTimes.Clear();
			foreach (var pair in records)
			{
				var id = pair.Key;
				var data = ZDOMan.instance.GetZDO(id);
				if (data == null) continue;
				if (GameAccess.SummonerId(data) == actor || pair.Value.Borrower == actor)
				{
					visibleTimes.Add(id);
					continue;
				}
				float distance = (data.GetPosition() - position).sqrMagnitude;
				if (distance <= PublicTimingRange * PublicTimingRange)
				{
					visibleTimes.Add(id);
					continue;
				}
				float range = nearby ? Math.Max(RestSustainRange, CompanionNetwork.CommandRangeFor(leadership, data, actor)) : 0f;
				if (id == inspection) range = Math.Max(range, 120f);
				if (range > 0f && distance <= range * range) visibleTimes.Add(id);
			}
			packet.Write(visibleTimes.Count);
			foreach (var id in visibleTimes) { packet.Write(id); TimingFor(records[id]).Write(packet); }
		}
		internal static void ReadTiming(ZPackage packet)
		{
			remoteEnabled = packet.ReadBool();
			if (!remoteEnabled) { remoteTimes.Clear(); remoteRevision = 0; }
			if (!packet.ReadBool()) return;
			remoteRevision = packet.ReadInt(); remoteInspection = packet.ReadZDOID();
			int count = packet.ReadInt();
			if (count < 0 || count > 10000) throw new FormatException("Invalid summon timing count.");
			remoteTimes.Clear();
			for (int i = 0; i < count; i++) { var id = packet.ReadZDOID(); remoteTimes[id] = Display.Read(packet); }
		}

		internal static long NextCastId() => ++sequence;
		internal static void StampCast(ZDO data, long cast, int quality)
		{
			data.Set(CastKey, cast);
			data.Set(QualityKey, quality);
		}

		internal static bool SustainRejectedCast(long peer, ZDO player, ZDO summon, int limit)
		{
			if (!active || summon.GetInt(SummonStaffCatalog.FamilyKey, 0) == 0) return false;
			var family = SummonStaffCatalog.ForCreature(summon);
			long cast = summon.GetLong(CastKey, 0L);
			int quality = summon.GetInt(QualityKey, 0);
			if (family == null || !family.AcceptsLimit(quality, limit) || !AcceptCast(peer, cast)) return false;
			Apply(peer, player, family, quality, limit);
			return true;
		}

		internal static void Request(Player player, SummonStaffCatalog.Family family, int quality, int limit, long cast, bool refillOnly = false)
		{
			if (CompanionNetwork.IsHost)
			{
				if (!AcceptCast(0L, cast)) return;
				Apply(0L, GameAccess.Data(player), family, quality, limit, refillOnly);
				return;
			}
			var server = ZNet.instance.GetServerPeer();
			if (server == null) return;
			var packet = new ZPackage();
			packet.Write(cast); packet.Write(family.Id); packet.Write(quality); packet.Write(limit); packet.Write(refillOnly);
			ZRoutedRpc.instance.InvokeRoutedRPC(server.m_uid, SustainRpc, packet);
		}

		private static void ReceiveSustain(long sender, ZPackage packet)
		{
			if (!active || !CompanionNetwork.IsHost || packet.Size() != sizeof(long) + 3 * sizeof(int) + sizeof(bool)) return;
			var peer = ZNet.instance.GetPeer(sender);
			if (peer == null || !peer.IsReady()) return;
			long cast = packet.ReadLong();
			if (!AcceptCast(sender, cast)) return;
			Apply(sender, ZDOMan.instance.GetZDO(peer.m_characterID), SummonStaffCatalog.Find(packet.ReadInt()), packet.ReadInt(), packet.ReadInt(), packet.ReadBool());
		}

		private static bool AcceptCast(long sender, long cast)
		{
			double now = Now;
			if (cast <= 0L || receipts.TryGetValue(sender, out var old) && (cast <= old.Sequence || now - old.Time < 0.25d)) return false;
			receipts[sender] = (cast, now);
			return true;
		}

		private static void Apply(long peer, ZDO player, SummonStaffCatalog.Family family, int quality, int limit, bool refillOnly = false)
		{
			long actor = GameAccess.PlayerId(player);
			if (!active || actor == 0L || player.GetBool(ZDOVars.s_dead, false) || family == null || !family.AcceptsLimit(quality, limit)) return;
			double now = Now;
			int reserved = SummonActions.ReservedSlots(actor, family.PrefabHash, family.Id);
			if (!refillOnly)
			{
				int count = reserved;
				foreach (var data in RosterIndex.Entries(GameAccess.Objects))
					if (CountsForStaff(data, family, actor)) count++;
				if (count < limit)
				{
					Notify(peer, "Your summon roster changed during the cast.");
					return;
				}
			}
			int refreshed = 0;
			float range = Rules.SummonRefreshRange;
			var position = player.GetPosition();
			foreach (var pair in records)
			{
				var data = ZDOMan.instance.GetZDO(pair.Key);
				if (!Matches(data, family, actor) || (data.GetPosition() - position).sqrMagnitude > range * range || !SyncCaster(data)) continue;
				var record = pair.Value;
				if (Specializations.TrySummonerLevel(actor, out float level)) record.LastLevel = level;
				double remaining = record.Clock.At(now);
				double extended = LifetimeProfile(family, data).Refresh(remaining, record.LastLevel, LifetimeBond(data), SubclassProgress.Factor(player, Subclass.Soulweaver, .1f));
				if (extended <= remaining) continue;
				TrainFocus(record, data, now, extended - remaining);
				record.Clock.Remaining = extended; record.Clock.Anchor = now;
				record.Warnings &= SummonLifetimeRules.WarningMask(extended);
				Save(record, now);
				refreshed++;
			}
			if (refreshed > 0)
			{
				revision++;
				CompanionNetwork.AwardAbilityExperience(actor, CompanionKind.Summon, 0.1f, Subclass.Soulweaver);
			}
			Notify(peer, refreshed == 0 ? reserved > 0 ? "A dismissed summon is still reserving a staff slot." : "No matching summons in range can be sustained."
				: $"Sustained {refreshed} matching summon{(refreshed == 1 ? "" : "s")}.");
		}

		private static bool Matches(ZDO data, SummonStaffCatalog.Family family, long actor)
			=> IsCandidate(data) && !CompanionFading.Blocking(data) && !SummonActions.IsRetiring(data.m_uid) && CountsForStaff(data, family, actor);
		internal static bool HasNearbyMatch(Player caster, SummonStaffCatalog.Family family, bool requireRoom = false)
		{
			long actor = caster.GetPlayerID();
			float range = Rules.SummonRefreshRange;
			var position = caster.transform.position;
			foreach (var creature in Character.GetAllCharacters())
				if (creature && !creature.IsPlayer() && (creature.transform.position - position).sqrMagnitude <= range * range
					&& Matches(GameAccess.Data(creature), family, actor))
				{
					if (!requireRoom) return true;
					var timer = View(creature.GetZDOID());
					if (!timer.Managed || StaffRefreshGate.CanExtend(timer.Seconds, timer.Maximum)) return true;
				}
			return false;
		}
		private static bool CountsForStaff(ZDO data, SummonStaffCatalog.Family family, long actor)
			=> data != null && data.GetPrefab() == family.PrefabHash && GameAccess.SummonerId(data) == actor
				&& !data.GetBool(ZDOVars.s_dead, false) && !CompanionFading.PermanentlyLost(data)
				&& (GameAccess.Tamed(data) || Loyalty.RogueSummon(data))
				&& !CompanionState.Read(data, readNames: false).AwaitingSlot && SummonStaffCatalog.ForCreature(data)?.Id == family.Id;

		internal static bool CanBind(ZDO data, long actor)
		{
			if (!Enabled || actor == 0L || !SummonActions.LiveSummon(data) || CompanionNetwork.IsHost && !SyncCaster(data)
				|| !FadingRules.CanRevive(actor, GameAccess.SummonerId(data), data.GetLong(CompanionState.BorrowerKey, 0L))) return false;
			var time = View(data.m_uid);
			if (time.Seconds <= 0) return false;
			var family = SummonStaffCatalog.ForCreature(data);
			if (!Specializations.TrySummonerLevel(GameAccess.SummonerId(data), out float level))
			{
				if (!records.TryGetValue(data.m_uid, out var saved)) return time.Seconds < time.Maximum;
				level = saved.LastLevel;
			}
			return time.Seconds < LifetimeProfile(family, data).Full(level, LifetimeBond(data));
		}

		internal static bool BindCircle(ZDO player, int rank, bool apply, float range)
		{
			if (!active || player == null) return false;
			long actor = GameAccess.PlayerId(player);
			double now = Now;
			int sustained = 0;
			foreach (var entry in records)
			{
				var data = ZDOMan.instance.GetZDO(entry.Key);
				if (data == null || (data.GetPosition() - player.GetPosition()).sqrMagnitude > range * range || !CanBind(data, actor)) continue;
				var family = SummonStaffCatalog.ForCreature(data);
				var record = entry.Value;
				var profile = LifetimeProfile(family, data);
				double remaining = record.Clock.At(now);
				double extended = profile.Refresh(remaining, record.LastLevel, LifetimeBond(data), AbilityProgression.BindMultiplier(rank) * (1f + .1f * record.LastSoulweaver));
				if (remaining <= 0d || extended <= remaining) continue;
				if (!apply) return true;
				TrainFocus(record, data, now, extended - remaining);
				record.Clock.Remaining = extended; record.Clock.Anchor = now;
				record.Warnings &= SummonLifetimeRules.WarningMask(extended);
				Save(record, now);
				sustained++;
			}
			if (sustained > 0)
			{
				revision++;
				Chronicle.Cast(actor, CompanionAbility.BindCircle, sustained);
			}
			return sustained > 0;
		}

		internal static void Notify(long peer, string message)
		{
			if (peer == 0L) Player.m_localPlayer?.Message(MessageHud.MessageType.Center, message);
			else
			{
				var packet = new ZPackage();
				packet.Write(message);
				ZRoutedRpc.instance.InvokeRoutedRPC(peer, TimeRpc, packet);
			}
		}
		private static void ReceiveNotice(long sender, ZPackage packet)
		{
			if (!CompanionNetwork.IsHost && ZNet.instance.GetServerPeer()?.m_uid == sender)
				Player.m_localPlayer?.Message(MessageHud.MessageType.Center, packet.ReadString());
		}
	}
}

