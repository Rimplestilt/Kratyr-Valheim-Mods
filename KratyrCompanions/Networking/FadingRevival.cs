using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionFading
	{
		private const string HoldRpc = "KC_RevivalHold_v1", PayRpc = "KC_RevivalPay_v1", PaidRpc = "KC_RevivalPaid_v1",
			ReconcileRpc = "KC_RevivalReconcile_v1", ResultRpc = "KC_RevivalResult_v1", AbandonRpc = "KC_FadingAbandon_v1";
		private const string DamageKey = "KratyrCompanions.RevivalDamage", PaidKey = "KratyrCompanions.RevivalPayment",
			CommitKey = "KratyrCompanions.RevivalCommit", PlayerReceipt = "KratyrCompanions.RevivalReceipt";
		private const string HostRangeFailure = "The host sees you outside revival range.";
		private const float RemoteRangeAllowance = 0.75f;
		private static readonly Dictionary<long, Hold> holds = new Dictionary<long, Hold>();
		private static readonly Dictionary<ZDOID, Payment> payments = new Dictionary<ZDOID, Payment>();
		private static readonly List<long> interrupted = new List<long>();
		private static readonly List<ZDOID> settled = new List<ZDOID>();
		private static Hold localHold;
		private static double nextRequest, nextRecovery;
		private const string RefreshPositionRpc = "KC_RevivalSyncPosition_v1";
		private static readonly Dictionary<long, float> nextPositionRefresh = new Dictionary<long, float>();
		private static readonly Dictionary<long, float> rangeLogs = new Dictionary<long, float>();
		private static bool spending;
		private static int lastLocalAttempt = -1;

		private sealed class Hold
		{
			internal ZDOID Id;
			internal long Token, Generation, Damage;
			internal double Started;
			internal double VerifyRangeUntil;
			internal FadingParameters Parameters;
			internal Character LocalTarget;
			internal bool SentCompletion;
		}
		private sealed class Payment
		{
			internal long Peer, Actor, Token;
			internal double Until;
			internal bool Acknowledged;
		}

		private static void RegisterRevival()
		{
			rpc.Register<ZPackage>(HoldRpc, ReceiveHold);
			rpc.Register<ZDOID>(RefreshPositionRpc, ReceivePositionRefresh);
			rpc.Register<ZPackage>(PayRpc, ReceivePay);
			rpc.Register<long, bool>(PaidRpc, ReceivePaid);
			rpc.Register<long>(ReconcileRpc, ReceiveReconcile);
			rpc.Register<ZPackage>(ResultRpc, ReceiveResult);
			rpc.Register<ZDOID, long>(AbandonRpc, ReceiveAbandon);
		}
		private static void ResetRevival()
		{
			holds.Clear(); payments.Clear(); interrupted.Clear(); settled.Clear();
			rangeLogs.Clear();
			nextPositionRefresh.Clear();
			localHold = null; nextRequest = nextRecovery = 0d; spending = false; lastLocalAttempt = -1;
		}
		internal static void PlayerHealthChanging(Player player, ZDO data, float next)
		{
			// SetMaxHealth writes the new cap before it clamps current HP, such as when food wears off.
			if (!spending && (Enabled || localHold != null || PlayerResurrection.CanOfferAlly) && player == Player.m_localPlayer && data?.IsOwner() == true
				&& next < player.GetHealth() && next != player.GetMaxHealth())
			{
				data.Set(DamageKey, data.GetLong(DamageKey, 0L) + 1L);
				PlayerResurrection.InterruptAlly(player);
				if (localHold != null)
				{
					ZDOMan.instance.ForceSendZDO(data.m_uid);
					CancelLocal("Revival interrupted by damage.");
				}
			}
		}
		internal static long PlayerDamageStamp(ZDO data) => data?.GetLong(DamageKey, 0L) ?? 0L;
		internal static bool Interact(Tameable tame, Player player, bool repeat)
		{
			var data = GameAccess.Data(tame);
			if (data == null || !Blocking(data)) return false;
			if (player != Player.m_localPlayer || repeat || lastLocalAttempt == Time.frameCount) return true;
			lastLocalAttempt = Time.frameCount;
			var view = Inspect(data.m_uid);
			if (view.Stage != FadingStage.Fading || view.Remaining <= 0d || player.IsDead() || player.IsTeleporting()
				|| PlayerResurrection.Downed(player) || PlayerResurrection.IsRescuing(player) || RevivalInputBlocked()) return true;
			long actor = player.GetPlayerID();
			if (!FadingRules.CanRevive(actor, view.Owner, view.Borrower, allowUnclaimed: true))
			{ RevivalFailure(player, "Only the owner or active borrower can revive this companion."); return true; }
			var creature = tame.GetComponent<Character>();
			if (!creature || !InRevivalReach(player.transform.position, creature.transform.position, view.Parameters.Range, creature))
			{ RevivalFailure(player, "Move closer to revive this companion."); return true; }
			if (localHold != null || ReadReceipt(player, out _, out _)) return true;
			if (!FadingRules.CanPay(player.GetHealth(), player.GetMaxHealth(), view.Parameters.Cost))
			{
				RevivalFailure(player, "You need enough health to survive revival.");
				return true;
			}
			localHold = new Hold { Id = data.m_uid, Token = NewToken(), Generation = view.Token, Started = Now,
				Damage = PlayerDamageStamp(GameAccess.Data(player)), Parameters = view.Parameters, LocalTarget = creature };
			SyncRevivalPosition(player);
			SyncRevivalPosition(creature);
			SendHold(0, localHold);
			nextRequest = Now + view.Parameters.Hold;
			return true;
		}
		internal static string Hover(ZDO data, Player player)
		{
			if (data == null) return null;
			var view = Inspect(data.m_uid);
			if (view.Stage != FadingStage.Fading) return Blocking(data) ? view.Label ?? "Fading" : null;
			string text = view.Label;
			if (!player || !FadingRules.CanRevive(player.GetPlayerID(), view.Owner, view.Borrower, allowUnclaimed: true)) return text;
			if (localHold?.Id == data.m_uid)
			{
				if (ReadReceipt(player, out _, out _)) return text + "\nReviving…";
				double elapsed = Now - localHold.Started;
				if (elapsed >= localHold.Parameters.Hold) return text + "\nFinishing revival…";
				int progress = (int)(100d * elapsed / localHold.Parameters.Hold);
				return text + $"\nReviving {progress}%";
			}
			float cost = player.GetMaxHealth() * view.Parameters.Cost;
			string prompt = FadingRules.CanPay(player.GetHealth(), player.GetMaxHealth(), view.Parameters.Cost)
				? $"Hold [<color=yellow><b>$KEY_Use</b></color>] to revive ({cost:0.#} HP)"
				: $"Need more than {cost:0.#} HP to revive";
			return text + "\n" + prompt + $"\nRestores {view.PotentialHealth:0.#} HP now";
		}
		private static void TickRevival()
		{
			var player = Player.m_localPlayer;
			if (localHold == null && holds.Count == 0 && payments.Count == 0 && Now < nextRecovery
				&& entries.Count == 0 && remote.Count == 0) return;
			if (localHold == null && player && lastLocalAttempt != Time.frameCount
				&& (entries.Count != 0 || remote.Count != 0) && (ZInput.GetButtonDown("Use") || ZInput.GetButtonDown("JoyUse"))
				&& Enabled && !RevivalInputBlocked() && GameAccess.Target(player) is Character aimed && aimed
				&& aimed.GetComponent<Tameable>() is Tameable tame && tame)
				Interact(tame, player, repeat: false);
			if (Now >= nextRecovery && player && !player.IsDead())
			{
				nextRecovery = Now + 2d;
				if (ReadReceipt(player, out long token, out _)) ToHost(ReconcileRpc, token);
			}
			if (localHold != null && !ReadReceipt(player, out _, out _))
			{
				var attempt = localHold;
				if (!LocalValid(player, attempt, out string reason)) CancelLocal(reason);
				else if (Now - attempt.Started > attempt.Parameters.Hold + 10d) CancelLocal("The host did not finish revival in time.");
				else if (Now >= nextRequest)
				{
					if (!attempt.SentCompletion && Now - attempt.Started >= attempt.Parameters.Hold)
					{
						attempt.SentCompletion = true;
						SyncRevivalPosition(player);
						SyncRevivalPosition(attempt.LocalTarget);
					}
					nextRequest = Now + 0.2d;
					SendHold(1, attempt);
				}
			}
			if ((holds.Count == 0 && payments.Count == 0) || !Host || !indexed) return;
			foreach (var pair in holds)
			{
				var playerData = PlayerData(pair.Key);
				var hold = pair.Value;
				string reason = Now - hold.Started > hold.Parameters.Hold + 5d ? "The revival hold timed out."
					: Validate(playerData, hold, out _, out _);
				if (reason == HostRangeFailure && Now < hold.VerifyRangeUntil) continue;
				if (reason != null)
				{
					interrupted.Add(pair.Key);
					if (!Reserved(hold.Id)) RejectHold(pair.Key, playerData, hold, reason);
				}
			}
			foreach (long peer in interrupted) holds.Remove(peer);
			interrupted.Clear();
			foreach (var pair in payments)
			{
				var payment = pair.Value;
				var data = PlayerData(payment.Peer);
				double remaining = entries.TryGetValue(pair.Key, out var entry) && entry.Stage == FadingStage.Fading ? entry.Clock.At(Now) : 0d;
				bool paid = payment.Acknowledged && data != null && GameAccess.PlayerId(data) == payment.Actor
					&& data.GetLong(PaidKey, 0L) == payment.Token;
				var receipt = remaining > 0d && paid ? ActorLedger(payment.Actor, create: true) : null;
				bool ready = receipt != null && receipt.GetLong(ActorKey) == payment.Actor && EnsureHostLedger(receipt, LedgerHash);
				if (ready && RestoreCompanion(entry, remaining, payment.Actor, () => receipt.Set(CommitKey, payment.Token)))
				{
					settled.Add(pair.Key);
					Result(payment.Peer, payment.Token, true, "");
				}
				else if (remaining <= 0d || Now >= payment.Until)
				{
					settled.Add(pair.Key);
					string failure = remaining <= 0d ? "The revival window has closed."
						: !payment.Acknowledged ? "Revival health payment was not confirmed."
						: !paid ? "Revival health payment did not sync with the host."
						: !ready ? "The host could not save the revival payment."
						: "The host could not restore the companion or its summon timer.";
					Plugin.Log.LogWarning($"Revival failed for {pair.Key}: {failure} Fading left={remaining:0.0}s, saved life={entry?.RestoredLife}.");
					Result(payment.Peer, payment.Token, false, failure);
				}
			}
			foreach (var id in settled) payments.Remove(id);
			settled.Clear();
		}
		private static bool Reserved(ZDOID id) => payments.ContainsKey(id);

		private static bool RestoreCompanion(Entry entry, double remaining, long actor, Action commit, float healing = 1f)
		{
			var ledger = ZDOMan.instance.GetZDO(entry.Ledger);
			if (!EnsureHostLedger(ledger, LedgerHash) || ledger.GetLong(TokenKey) != entry.Token) return false;
			if (!SummonLifetime.RestoreFromFading(entry.Id, entry.RestoredLife, entry.Token, entry.OwnerLevel)) return false;
			entry.RestoredHealth = Math.Min(1f, entry.Parameters.HealthAt(remaining) * healing);
			entry.Stage = FadingStage.Restoring;
			ledger.Set("KC.Chronicle.Reviver", actor);
			entry.Clock = default;
			commit();
			Save(entry);
			Publish(entry.Id, Describe(entry));
			Plugin.Log.LogInfo($"Companion revival accepted for {entry.Id} ({entry.Token}).");
			return true;
		}

		private const string DutyReceiptKey = "KratyrCompanions.DutyFadingReceipt";
		internal static bool DutyLedgerReady => indexed;
		internal static IEnumerable<ZDO> DutyPatients()
		{
			foreach (var entry in entries.Values)
				if (entry.Stage == FadingStage.Fading) yield return ZDOMan.instance.GetZDO(entry.Id);
		}
		internal static ZDO DutyTarget(ZDOID id, long generation)
		{
			if (entries.TryGetValue(id, out var current) && current.Token == generation) return ZDOMan.instance.GetZDO(id);
			foreach (var entry in entries.Values)
				if (entry.Token == generation) return ZDOMan.instance.GetZDO(entry.Id);
			return null;
		}
		internal static bool DutyApplied(ZDOID id, long generation, long ticket)
			=> entries.TryGetValue(id, out var entry) && entry.Token == generation
				&& ZDOMan.instance.GetZDO(entry.Ledger)?.GetLong(DutyReceiptKey, 0L) == ticket;

		internal static bool TryDutyRevive(ZDO data, long actor, long generation, long ticket, bool allowOtherCompanions)
		{
			if (!Host || !Enabled || data == null || !entries.TryGetValue(data.m_uid, out var entry) || entry.Token != generation) return false;
			if (DutyApplied(data.m_uid, generation, ticket)) return true;
			if (entry.Stage != FadingStage.Fading || Reserved(data.m_uid) || data.GetBool(ZDOVars.s_dead, false)
				|| !allowOtherCompanions && !FadingRules.CanRevive(actor, Owner(data), data.GetLong(CompanionState.BorrowerKey, 0L), allowUnclaimed: true)
				|| ZDOMan.instance.GetZDO(entry.Ledger) is not ZDO ledger) return false;
			double remaining = entry.Clock.At(Now);
			return remaining > 0d && RestoreCompanion(entry, remaining, actor, () => ledger.Set(DutyReceiptKey, ticket), Warden.Support(actor));
		}
		private static bool RevivalInputBlocked() => CompanionMenu.BlockInput || CompanionMenu.NativeUiOpen();
		private static bool LocalValid(Player player, Hold hold, out string reason)
		{
			reason = null;
			if (!player || player.IsDead()) reason = "Revival stopped because you died.";
			else if (PlayerResurrection.Downed(player)) reason = "Revival stopped because you were downed.";
			else if (player.IsTeleporting()) reason = "Revival stopped because you started teleporting.";
			else if (RevivalInputBlocked()) reason = "Revival stopped because a menu opened.";
			else if (!(ZInput.GetButton("Use") || ZInput.GetButton("JoyUse"))) return false;
			else if (!hold.LocalTarget) reason = "The companion is no longer nearby.";
			else if (!InRevivalReach(player.transform.position, hold.LocalTarget.transform.position, hold.Parameters.Range, hold.LocalTarget))
				reason = "You moved out of revival range.";
			else if (GameAccess.Data(player)?.GetLong(DamageKey, 0L) != hold.Damage) reason = "Revival interrupted by damage.";
			else
			{
				var state = Inspect(hold.Id);
				if (state.Stage != FadingStage.Fading || state.Token != hold.Generation || state.Remaining <= 0d)
					reason = "This companion’s Fading window ended.";
			}
			return reason == null;
		}
		private static void CancelLocal(string text)
		{
			if (localHold == null) return;
			var cancelled = localHold;
			localHold = null;
			SendHold(2, cancelled);
			if (text != null) RevivalFailure(Player.m_localPlayer, text);
			else Plugin.Log.LogInfo("Revival cancelled when Interact was released.");
		}
		private static void RevivalFailure(Player player, string text)
		{
			Plugin.Log.LogInfo(text);
			if (player) player.Message(MessageHud.MessageType.Center, text);
		}
		private static void SendHold(int action, Hold hold)
		{
			var packet = new ZPackage();
			packet.Write(action); packet.Write(hold.Id); packet.Write(hold.Token); packet.Write(hold.Generation); packet.Write(hold.Damage);
			ToHost(HoldRpc, packet);
		}
		private static void ReceiveHold(long sender, ZPackage packet)
		{
			if (!Host || !indexed || packet.Size() != 4 + 12 + 24) return;
			int action = packet.ReadInt();
			var id = packet.ReadZDOID();
			long token = packet.ReadLong(), generation = packet.ReadLong(), damage = packet.ReadLong();
			if (token <= 0L) return;
			var player = PlayerData(sender);
			long actor = GameAccess.PlayerId(player);
			if (action == 2)
			{
				if (holds.TryGetValue(sender, out var cancelled) && cancelled.Token == token) holds.Remove(sender);
				return;
			}
			if (action == 0)
			{
				if (holds.TryGetValue(sender, out var existing) && existing.Token == token) return;
				var hold = new Hold { Id = id, Token = token, Generation = generation, Damage = damage, Started = Now,
					VerifyRangeUntil = sender == ZNet.GetUID() ? Now : Now + 1d };
				string reason = Validate(player, hold, out var patient, out var fading);
				if (reason == HostRangeFailure && patient != null && patient.GetOwner() != sender
					&& ZNet.instance.GetPeer(patient.GetOwner()) is ZNetPeer simulator && simulator.IsReady() && TamedProgression.SupportsPeer(simulator)
					&& (!nextPositionRefresh.TryGetValue(sender, out float next) || Time.unscaledTime >= next))
				{
					nextPositionRefresh[sender] = Time.unscaledTime + 2f;
					rpc.InvokeRoutedRPC(simulator.m_uid, RefreshPositionRpc, id);
				}
				if ((reason == null || reason == HostRangeFailure) && Reserved(id)) reason = "Someone is already reviving this companion.";
				if (reason != null && (reason != HostRangeFailure || Now >= hold.VerifyRangeUntil)) RejectHold(sender, player, hold, reason);
				else
				{
					hold.Parameters = fading.Parameters;
					holds[sender] = hold;
				}
				return;
			}
			if (action != 1 || !holds.TryGetValue(sender, out var attempt) || attempt.Token != token || attempt.Id != id || Reserved(id)) return;
			string failure = Validate(player, attempt, out var target, out var entry);
			if (failure == HostRangeFailure && Now < attempt.VerifyRangeUntil) return;
			if (failure != null)
			{
				holds.Remove(sender);
				RejectHold(sender, player, attempt, failure);
				return;
			}
			double remaining = entry.Clock.At(Now);
			if (!FadingRules.CanComplete(remaining, Now - attempt.Started, entry.Parameters.Hold)) return;
			if (!FadingRules.CanPay(player.GetFloat(ZDOVars.s_health, 0f), player.GetFloat(ZDOVars.s_maxHealth, 0f), entry.Parameters.Cost))
			{
				holds.Remove(sender);
				Result(sender, token, false, "You need enough health to survive revival.");
				return;
			}
			foreach (var payment in payments.Values)
				if (payment.Actor == actor) return;
			holds.Remove(sender);
			payments.Add(id, new Payment { Peer = sender, Actor = actor, Token = token, Until = Now + 5d });
			var pay = new ZPackage();
			pay.Write(token); pay.Write(actor); pay.Write(target.m_uid); pay.Write(entry.Parameters.Cost);
			rpc.InvokeRoutedRPC(sender, PayRpc, pay);
		}
		private static void RejectHold(long peer, ZDO player, Hold hold, string reason)
		{
			if (reason == HostRangeFailure && player != null && entries.TryGetValue(hold.Id, out var entry)
				&& ZDOMan.instance.GetZDO(hold.Id) is ZDO target
				&& (!rangeLogs.TryGetValue(peer, out float last) || Time.unscaledTime - last >= 5f))
			{
				rangeLogs[peer] = Time.unscaledTime;
				var reviver = GameAccess.Instance(player.m_uid);
				var companion = GameAccess.Instance(hold.Id);
				float radius = companion && companion.TryGetComponent<Character>(out var body) ? body.GetRadius() : UnloadedRadius(target);
				var from = player.GetPosition();
				var to = target.GetPosition();
				Plugin.Log.LogWarning($"Revival range rejected: actor={GameAccess.PlayerId(player)} player={player.m_uid} peer={peer} playerOwner={player.GetOwner()} "
					+ $"target={hold.Id} targetOwner={target.GetOwner()} stage={entry.Stage} token={entry.Token} "
					+ $"playerZdo={from} creatureZdo={to} playerLive={reviver?.transform.position} creatureLive={companion?.transform.position} "
					+ $"centerDistance={Vector3.Distance(from, to):0.00}m bodyAllowance={Mathf.Clamp(radius, 0f, 1.5f):0.00}m "
					+ $"range={entry.Parameters.Range:0.00}m networkAllowance={(peer == ZNet.GetUID() ? 0f : RemoteRangeAllowance):0.00}m "
					+ $"interior={Character.InInterior(from)}/{Character.InInterior(to)}.");
			}
			Result(peer, hold.Token, false, reason);
		}

		private static float UnloadedRadius(ZDO target)
		{
			var prefab = GameAccess.Prefab(target);
			return prefab && prefab.TryGetComponent<CapsuleCollider>(out var capsule) ? capsule.radius : 0f;
		}

		private static string Validate(ZDO player, Hold hold, out ZDO target, out Entry entry)
		{
			target = ZDOMan.instance.GetZDO(hold.Id);
			entry = null;
			long actor = GameAccess.PlayerId(player);
			if (actor == 0L) return "The host could not read your character for revival.";
			if (player.GetBool(ZDOVars.s_dead, false) || PlayerResurrection.IsDownedRecord(player) || player.GetFloat(ZDOVars.s_health, 0f) <= 0f)
				return "The host sees your character as downed.";
			if (PlayerDamageStamp(player) > hold.Damage) return "Revival interrupted by damage.";
			if (target == null || !entries.TryGetValue(hold.Id, out entry) || entry.Stage != FadingStage.Fading
				|| entry.Token != hold.Generation || entry.Clock.At(Now) <= 0d) return "This companion’s Fading window ended.";
			if (!FadingRules.CanRevive(actor, Owner(target), target.GetLong(CompanionState.BorrowerKey, 0L), allowUnclaimed: true))
				return "Only the owner or active borrower can revive this companion.";
			var local = Player.m_localPlayer;
			bool localReviver = local && actor == local.GetPlayerID();
			var instance = GameAccess.Instance(hold.Id);
			var creature = instance ? instance.GetComponent<Character>() : null;
			Vector3 from = localReviver ? local.transform.position : player.GetPosition();
			Vector3 to = creature && target.IsOwner() ? creature.transform.position : target.GetPosition();
			if (localReviver) return InRevivalReach(from, creature ? creature.transform.position : to, entry.Parameters.Range, creature) ? null : HostRangeFailure;
			// The host may not have this zone loaded. Use the prefab collider for the same bounded body allowance.
			float unloadedRadius = creature ? 0f : UnloadedRadius(target);
			if (InRevivalReach(from, to, entry.Parameters.Range + RemoteRangeAllowance, creature, unloadedRadius)) return null;
			var reviver = GameAccess.Instance(player.m_uid);
			return creature && reviver && InRevivalReach(reviver.transform.position, creature.transform.position, entry.Parameters.Range, creature)
				? null : HostRangeFailure;
		}
		private static bool InRevivalReach(Vector3 from, Vector3 target, float metres, Character creature, float unloadedRadius = 0f)
		{
			if (Character.InInterior(from) != Character.InInterior(target)) return false;
			float body = Mathf.Clamp(creature ? creature.GetRadius() : unloadedRadius, 0f, 1.5f);
			var delta = from - target;
			float horizontal = Mathf.Max(0f, new Vector2(delta.x, delta.z).magnitude - body);
			return horizontal * horizontal + delta.y * delta.y <= metres * metres;
		}
		private static void ReceivePositionRefresh(long sender, ZDOID id)
		{
			if (Host || !FromHost(sender) || ZDOMan.instance?.GetZDO(id)?.IsOwner() != true) return;
			var instance = GameAccess.Instance(id);
			if (instance && instance.TryGetComponent<Character>(out var creature)) SyncRevivalPosition(creature);
		}

		internal static void SyncRevivalPosition(Character character)
		{
			var data = GameAccess.Data(character);
			if (Host || data?.IsOwner() != true) return;
			if (ZNet.instance?.GetServerPeer() is not ZNetPeer peer || !peer.IsReady()) return;
			character.GetComponent<ZSyncTransform>()?.SyncNow();
			ZDOMan.instance.ForceSendZDO(peer.m_uid, data.m_uid);
		}
		private static ZDO PlayerData(long peer)
		{
			if (peer == ZNet.GetUID()) return GameAccess.Data(Player.m_localPlayer);
			var link = ZNet.instance.GetPeer(peer);
			var data = link == null ? null : ZDOMan.instance.GetZDO(link.m_characterID);
			return data?.GetOwner() == peer && link.IsReady() ? data : null;
		}
		private static void ReceivePay(long sender, ZPackage packet)
		{
			if (!FromHost(sender)) return;
			long token = packet.ReadLong(), actor = packet.ReadLong();
			var id = packet.ReadZDOID(); float fraction = packet.ReadSingle();
			var player = Player.m_localPlayer;
			bool existing = ReadReceipt(player, out long prior, out _);
			bool paid = existing && prior == token;
			if (!existing && localHold?.Token == token && localHold.Id == id && player && player.GetPlayerID() == actor)
			{
				if (!LocalValid(player, localHold, out string reason)) CancelLocal(reason);
				else if (!FadingRules.CanPay(player.GetHealth(), player.GetMaxHealth(), fraction))
					CancelLocal("You need enough health to survive revival.");
				else if (GameAccess.Data(player) is ZDO data && data.IsOwner())
				{
					float cost = player.GetMaxHealth() * fraction;
					player.m_customData[ReceiptKey()] = string.Format(CultureInfo.InvariantCulture, "{0}:{1:R}", token, cost);
					spending = true;
					try { player.UseHealth(cost); }
					finally { spending = false; }
					data.Set(PaidKey, token);
					ZDOMan.instance.ForceSendZDO(data.m_uid);
					paid = true;
				}
			}
			ToHost(PaidRpc, token, paid);
		}
		private static void ReceivePaid(long sender, long token, bool paid)
		{
			if (!Host) return;
			foreach (var pair in payments)
			{
				var payment = pair.Value;
				if (payment.Token != token || payment.Peer != sender) continue;
				if (paid) payment.Acknowledged = true;
				else payment.Until = Now;
				return;
			}
		}
		private static bool ReadReceipt(Player player, out long token, out float cost)
		{
			token = 0L; cost = 0f;
			if (!player || ZNet.instance == null || !player.m_customData.TryGetValue(ReceiptKey(), out string value)) return false;
			var parts = value.Split(':');
			return parts.Length == 2 && long.TryParse(parts[0], out token)
				&& float.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out cost) && TamedStatRules.Finite(cost) && cost >= 0f;
		}
		private static string receiptKey;
		private static long? receiptWorld;
		private static string ReceiptKey()
		{
			long? world = ZNet.instance.GetWorld()?.m_uid;
			if (receiptKey == null || world != receiptWorld)
			{
				receiptWorld = world;
				receiptKey = PlayerReceipt + "." + world?.ToString(CultureInfo.InvariantCulture);
			}
			return receiptKey;
		}
		private static void ReceiveReconcile(long sender, long token)
		{
			if (!Host || !indexed) return;
			long actor = GameAccess.PlayerId(PlayerData(sender));
			if (actor == 0L) return;
			foreach (var payment in payments.Values)
				if (payment.Token == token && payment.Actor == actor) return;
			bool committed = ActorLedger(actor, create: false)?.GetLong(CommitKey, 0L) == token;
			Result(sender, token, committed, committed ? "" : "Revival payment returned.");
		}
		private static void Result(long peer, long token, bool success, string text)
		{
			var packet = new ZPackage();
			packet.Write(token); packet.Write(success); packet.Write(text);
			rpc.InvokeRoutedRPC(peer, ResultRpc, packet);
		}
		private static void ReceiveResult(long sender, ZPackage packet)
		{
			if (!FromHost(sender)) return;
			long token = packet.ReadLong(); bool success = packet.ReadBool(); string text = packet.ReadString();
			var player = Player.m_localPlayer;
			if (token != 0L)
			{
				if (ReadReceipt(player, out long prior, out float cost) && prior == token)
				{
					if (!success && player.IsDead()) return;
					player.m_customData.Remove(ReceiptKey());
					if (!success && cost > 0f) player.SetHealth(Mathf.Min(player.GetMaxHealth(), player.GetHealth() + cost));
				}
				else if (localHold?.Token != token) return;
				if (localHold?.Token == token) localHold = null;
			}
			if (text.Length == 0) return;
			if (success) { if (player) player.Message(MessageHud.MessageType.Center, text); }
			else RevivalFailure(player, text);
		}
		private static void NotifyKeepers(ZDO data, string text, bool borrowerOnly = false)
		{
			long owner = Owner(data), borrower = data.GetLong(CompanionState.BorrowerKey, 0L);
			if (owner == 0L && borrower == 0L) owner = CompanionLoss.Recipient(data);
			bool Recipient(long actor) => actor != 0 && (borrowerOnly ? actor == borrower && actor != owner : FadingRules.CanRevive(actor, owner, borrower));
			if (Player.m_localPlayer && Recipient(Player.m_localPlayer.GetPlayerID()))
				Player.m_localPlayer.Message(MessageHud.MessageType.Center, text);
			foreach (var peer in ZNet.instance.GetPeers())
				if (peer.IsReady() && Recipient(GameAccess.PlayerId(ZDOMan.instance.GetZDO(peer.m_characterID))))
				{
					try { Result(peer.m_uid, 0L, true, text); }
					catch (Exception ex) { Plugin.ReportFault("Fading keeper notification", ex, data.m_uid.ToString()); }
				}
		}
		internal static void Abandon(ZDOID id, long generation) => ToHost(AbandonRpc, id, generation);
		private static void ReceiveAbandon(long sender, ZDOID id, long generation)
		{
			if (!Host || !entries.TryGetValue(id, out var entry) || entry.Stage != FadingStage.Fading || entry.Token != generation || Reserved(id)) return;
			var data = ZDOMan.instance.GetZDO(id);
			long actor = GameAccess.PlayerId(PlayerData(sender));
			if (data == null || actor == 0L || Owner(data) != actor) return;
			if (GameAccess.IsSummon(data)) SummonActions.ReserveDismissal(data);
			Finalize(entry, data, abandoned: true);
		}
		internal static void CollectOwnerFading(long actor)
		{
			if (Host)
			{
				foreach (var entry in entries.Values)
				{
					if (entry.Stage != FadingStage.Fading) continue;
					var view = Describe(entry);
					if (ShowMarker(entry.Id, view)) CompanionLossPins.Fading(entry.Id, view);
				}
			}
			else foreach (var pair in remote)
				if (pair.Value.Stage == FadingStage.Fading && ShowMarker(pair.Key, pair.Value)) CompanionLossPins.Fading(pair.Key, pair.Value);

			bool ShowMarker(ZDOID id, View view)
			{
				if (view.Owner != 0) return view.Owner == actor;
				if (view.Borrower != 0) return false;
				var data = ZDOMan.instance.GetZDO(id);
				return data != null ? CompanionLoss.Recipient(data) == actor : !Host && CompanionNetwork.RemoteFollowerForMarker(id);
			}
		}
	}
}
