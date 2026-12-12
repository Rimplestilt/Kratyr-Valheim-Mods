using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class PlayerResurrection
	{
		private const string RequestRpc = "KC_RevivePlayer_v1", ApplyRpc = "KC_RevivePlayerApply_v1",
			AppliedRpc = "KC_RevivePlayerApplied_v1", ResultRpc = "KC_RevivePlayerResult_v1";
		private const string CheckRpc = "KC_RevivePlayerCheck_v1", ChargeRpc = "KC_RevivePlayerCharge_v1";
		private const string BeginRpc = "KC_RevivePlayerBegin_v1";
		private const string PaymentSave = "Kratyr.PlayerRevivePayment", ResultKey = "KratyrCompanions.PlayerReviveResult";
		private sealed class Attempt
		{
			internal ZDOID Target;
			internal long Patient, Downed, Ticket;
			internal string Potion;

			internal ZPackage Pack()
			{
				var packet = new ZPackage();
				packet.Write(Target); packet.Write(Patient); packet.Write(Downed); packet.Write(Ticket); packet.Write(Potion);
				return packet;
			}

			internal static Attempt Read(ZPackage packet)
			{
				if (packet == null || packet.Size() < 37 || packet.Size() > 430) return null;
				var result = new Attempt
				{
					Target = packet.ReadZDOID(), Patient = packet.ReadLong(), Downed = packet.ReadLong(), Ticket = packet.ReadLong(),
					Potion = packet.ReadString()
				};
				return result.Target != ZDOID.None && result.Patient != 0L && result.Downed > 0L && result.Ticket > 0L
					&& result.Potion.Length <= 96 && packet.GetPos() == packet.Size() ? result : null;
			}
		}
		private sealed class Grant
		{
			internal long Ticket, Patient, Peer, TargetOwner, Downed;
			internal double Until;
			internal double Started;
			internal long Damage;
			internal bool? Success;
			internal bool Dispatched, Authorized;
		}
		private static readonly Dictionary<long, Grant> grants = new Dictionary<long, Grant>();
		private static readonly Dictionary<long, Grant> reservations = new Dictionary<long, Grant>();
		private static Player payer;
		private static Attempt pending, draft;
		private static float nextAttempt, nextInteract, draftUntil, draftStarted, nextCheck, nextAim;
		private static long draftDamage;
		private static bool syncedCompletion;
		private static Player aimedPatient;

		internal static void Register(ZRoutedRpc rpc)
		{
			rpc.Register<ZPackage>(RequestRpc, ReceiveRequest);
			rpc.Register<ZPackage>(CheckRpc, ReceiveCheck);
			rpc.Register<ZPackage, long>(BeginRpc, ReceiveBegin);
			rpc.Register<long>(ChargeRpc, ReceiveCharge);
			rpc.Register<ZPackage>(ApplyRpc, ReceiveApply);
			rpc.Register<long, long, long, bool>(AppliedRpc, ReceiveApplied);
			rpc.Register<long, bool>(ResultRpc, ReceiveResult);
		}

		private static void ResetAttempts()
		{
			grants.Clear();
			reservations.Clear();
			payer = null;
			pending = draft = null;
			nextAttempt = nextInteract = draftUntil = nextAim = 0f;
			aimedPatient = null;
		}

		private static long Server => Host ? ZNet.GetUID() : ZNet.instance?.GetServerPeer()?.m_uid ?? 0L;
		private static bool InRange(Vector3 actor, Vector3 target, float range) =>
			(actor - target).sqrMagnitude <= range * range && Character.InInterior(actor) == Character.InInterior(target);
		internal static bool IsRescuing(Player player) => player && payer == player && draft != null;
		internal static void InterruptAlly(Player player)
		{
			if (IsRescuing(player)) CancelAlly(player, "Revival interrupted by damage.");
		}

		private static void CancelAlly(Player player, string reason)
		{
			draft = null;
			Message(player, reason);
		}

		internal static void TryAlly(Player player, Player patient)
		{
			if (!CanOfferAlly || !player || !patient || patient == player || InputBlocked || player.IsDead() || player.IsTeleporting()
				|| Downed(player) || Time.unscaledTime < nextInteract || Server == 0L || !CompanionNetwork.IsReady) return;
			nextInteract = Time.unscaledTime + 0.45f;
			UpdateAllyAttempt(player);
			if (pending != null || draft != null) return;
			var target = GameAccess.Data(patient);
			if (!InWindow(target)) return;
			var policy = Current;
			if (!InRange(player.transform.position, patient.transform.position, policy.Range))
			{ Message(player, "Move closer to revive this player."); return; }
			if (policy.AllyPotion && FindPotion(player.GetInventory(), policy) == null)
			{ Message(player, "You need an eligible health mead to revive this player."); return; }
			draft = new Attempt { Target = target.m_uid, Patient = patient.GetPlayerID(), Downed = DownedToken(target), Ticket = Ticket(), Potion = "" };
			draftDamage = CompanionFading.PlayerDamageStamp(GameAccess.Data(player));
			draftStarted = Time.unscaledTime;
			nextCheck = draftStarted + policy.AllyHold;
			draftUntil = nextCheck + 6f;
			syncedCompletion = false;
			CompanionFading.SyncRevivalPosition(player);
			ZRoutedRpc.instance.InvokeRoutedRPC(Server, BeginRpc, draft.Pack(), draftDamage);
		}

		private static void UpdateAllyAttempt(Player player)
		{
			if (payer != player)
			{
				payer = player;
				pending = draft = null;
				nextAttempt = 0f;
				if (player.m_customData.TryGetValue(WorldKey(PaymentSave), out string value))
				{
					try { pending = Attempt.Read(new ZPackage(value)); }
					catch (Exception ex) { Plugin.Log.LogDebug("Could not restore player revival payment: " + ex.Message); }
				}
			}
			if (draft != null)
			{
				string problem = AllyHoldProblem(player, draft);
				if (problem != null) CancelAlly(player, problem);
				else if (Time.unscaledTime >= nextCheck)
				{
					if (!syncedCompletion)
					{
						syncedCompletion = true;
						CompanionFading.SyncRevivalPosition(player);
					}
					nextCheck = Time.unscaledTime + 0.4f;
					ZRoutedRpc.instance.InvokeRoutedRPC(Server, CheckRpc, draft.Pack());
				}
			}
			if (pending == null || Time.unscaledTime < nextAttempt || Server == 0L || !CompanionNetwork.IsReady) return;
			nextAttempt = Time.unscaledTime + 1.5f;
			ZRoutedRpc.instance.InvokeRoutedRPC(Server, RequestRpc, pending.Pack());
		}

		private static string AllyHoldProblem(Player player, Attempt attempt)
		{
			if (!player || player.IsDead() || Downed(player) || player.IsTeleporting() || !CanOfferAlly || Server == 0L)
				return "Revival interrupted.";
			if (InputBlocked || !HoldingUse()) return "Revival interrupted. Hold Interact to try again.";
			if (CompanionFading.PlayerDamageStamp(GameAccess.Data(player)) != draftDamage) return "Revival interrupted by damage.";
			var patient = GameAccess.FindPlayer(attempt.Patient);
			var data = GameAccess.Data(patient);
			if (!patient || patient.IsDead() || patient.IsTeleporting() || !InWindow(data) || DownedToken(data) != attempt.Downed)
				return "That player is no longer available to revive.";
			if (!InRange(player.transform.position, patient.transform.position, Current.Range)) return "You moved out of revival range.";
			return Time.unscaledTime >= draftUntil ? "The host did not finish revival in time." : null;
		}

		private static void ReceiveBegin(long sender, ZPackage packet, long damage)
		{
			if (!Host || !Plugin.Active) return;
			var player = PlayerAtPeer(sender);
			long actor = GameAccess.PlayerId(player);
			if (actor == 0L) return;
			try
			{
				var attempt = Attempt.Read(packet);
				if (attempt == null || attempt.Patient == actor || attempt.Potion.Length != 0
					|| grants.TryGetValue(actor, out var previous) && (previous.Ticket >= attempt.Ticket || previous.Dispatched && !previous.Success.HasValue)) return;
				var policy = HostPolicy();
				if (!AllowsAlly(player, PatientData(attempt), attempt, policy) || CompanionFading.PlayerDamageStamp(player) > damage)
				{ SendResult(sender, attempt.Ticket, false); return; }
				double now = Time.unscaledTimeAsDouble;
				grants[actor] = new Grant { Ticket = attempt.Ticket, Patient = attempt.Patient, Downed = attempt.Downed, Peer = sender,
					Started = now, Until = now + policy.AllyHold + 8d, Damage = damage };
			}
			catch (Exception ex) { Plugin.Log.LogDebug("Player revival start rejected: " + ex.Message); }
		}

		private static void ReceiveCheck(long sender, ZPackage packet)
		{
			if (!Host || !Plugin.Active) return;
			var player = PlayerAtPeer(sender);
			long actor = GameAccess.PlayerId(player);
			if (actor == 0L) return;
			try
			{
				var attempt = Attempt.Read(packet);
				if (attempt == null || !grants.TryGetValue(actor, out var grant) || grant.Ticket != attempt.Ticket || grant.Peer != sender
					|| grant.Patient != attempt.Patient || grant.Downed != attempt.Downed || grant.Dispatched) return;
				var target = PatientData(attempt);
				var policy = HostPolicy();
				double now = Time.unscaledTimeAsDouble;
				if (now > grant.Until || !AllowsAlly(player, target, attempt, policy) || CompanionFading.PlayerDamageStamp(player) > grant.Damage)
				{ SendResult(sender, attempt.Ticket, false); return; }
				if (!PlayerResurrectionRules.CompletedHold(now - grant.Started, policy.AllyHold)) return;
				grant.Authorized = true;
				ZRoutedRpc.instance.InvokeRoutedRPC(sender, ChargeRpc, attempt.Ticket);
			}
			catch (Exception ex) { Plugin.Log.LogDebug("Player revival authorization rejected: " + ex.Message); }
		}

		private static void ReceiveCharge(long sender, long ticket)
		{
			if (sender == 0L || sender != Server || draft?.Ticket != ticket || Time.unscaledTime >= draftUntil) return;
			var attempt = draft;
			var player = Player.m_localPlayer;
			string problem = AllyHoldProblem(player, attempt);
			if (problem != null) { CancelAlly(player, problem); return; }
			draft = null;
			var policy = Current;
			if (!PayPotion(player, policy, policy.AllyPotion, out attempt.Potion)) return;
			pending = attempt;
			player.m_customData[WorldKey(PaymentSave)] = pending.Pack().GetBase64();
			nextAttempt = 0f;
			UpdateAllyAttempt(player);
		}

		private static ZDO PlayerAtPeer(long sender)
		{
			if (sender == ZNet.GetUID()) return GameAccess.Data(Player.m_localPlayer);
			if (ZNet.instance.GetPeer(sender) is not ZNetPeer peer || !peer.IsReady()) return null;
			var data = ZDOMan.instance.GetZDO(peer.m_characterID);
			return data?.GetOwner() == sender ? data : null;
		}

		private static ZDO PatientData(Attempt attempt)
		{
			var data = ZDOMan.instance.GetZDO(attempt.Target);
			if (GameAccess.PlayerId(data) == attempt.Patient && PlayerAtPeer(data.GetOwner()) == data) return data;
			// A reconnect can replace the player's ZDO. Fall back to the authenticated character ID.
			foreach (var player in ZNet.instance.GetPlayerList())
			{
				data = ZDOMan.instance.GetZDO(player.m_characterID);
				if (GameAccess.PlayerId(data) == attempt.Patient && PlayerAtPeer(data.GetOwner()) == data) return data;
			}
			var local = GameAccess.Data(Player.m_localPlayer);
			return GameAccess.PlayerId(local) == attempt.Patient ? local : null;
		}

		private static bool AllowsAlly(ZDO player, ZDO target, Attempt attempt, Policy policy)
			=> policy.Enabled && policy.Ally && target != null && !target.GetBool(ZDOVars.s_dead, false)
				&& !player.GetBool(ZDOVars.s_dead, false) && DownedToken(player) == 0L
				&& InWindow(target) && DownedToken(target) == attempt.Downed
				&& InRange(player.GetPosition(), target.GetPosition(), policy.Range);

		private static void ReceiveRequest(long sender, ZPackage packet)
		{
			if (!Host || !Plugin.Active) return;
			var requesting = PlayerAtPeer(sender);
			long actor = GameAccess.PlayerId(requesting);
			if (actor == 0L) return;
			try
			{
				var attempt = Attempt.Read(packet);
				if (attempt == null || attempt.Patient == actor) return;
				grants.TryGetValue(actor, out var grant);
				if (grant != null && grant.Ticket > attempt.Ticket) return;
				bool repeat = grant?.Ticket == attempt.Ticket;
				if (repeat && (grant.Patient != attempt.Patient || grant.Downed != attempt.Downed)) return;
				if (repeat && grant.Success is bool cached) { SendResult(sender, attempt.Ticket, cached); return; }
				if (ReadPair(CompanionFading.PlayerReviveLedger(actor, false)?.GetString(ResultKey, ""), out long prior, out long result) && prior == attempt.Ticket)
				{ SendResult(sender, prior, result == 1L); return; }
				var target = PatientData(attempt);
				if (target == null)
				{
					if (repeat && !grant.Dispatched) Finish(actor, sender, attempt.Ticket, false);
					return;
				}
				if (ReadPair(target.GetString(AppliedKey, ""), out long reviver, out long applied) && reviver == actor && applied == attempt.Ticket)
				{ Finish(actor, sender, attempt.Ticket, true); return; }
				var policy = HostPolicy();
				bool canApply = AllowsAlly(requesting, target, attempt, policy)
					&& (policy.AllyPotion ? Array.IndexOf(policy.Potions, attempt.Potion) >= 0 : attempt.Potion.Length == 0);
				if ((!repeat || !grant.Dispatched) && (!canApply || repeat && (!grant.Authorized || CompanionFading.PlayerDamageStamp(requesting) > grant.Damage)
					|| reservations.TryGetValue(attempt.Patient, out var other) && other.Until > Time.unscaledTimeAsDouble))
				{ Finish(actor, sender, attempt.Ticket, false); return; }
				grant = repeat ? grant : new Grant { Ticket = attempt.Ticket, Patient = attempt.Patient, Downed = attempt.Downed };
				grant.Peer = sender;
				grant.TargetOwner = target.GetOwner();
				grant.Until = Time.unscaledTimeAsDouble + 4d;
				grant.Dispatched = true;
				grants[actor] = grant;
				reservations[attempt.Patient] = grant;
				var apply = new ZPackage();
				apply.Write(target.m_uid); apply.Write(attempt.Downed); apply.Write(attempt.Ticket); apply.Write(actor);
				apply.Write(canApply ? policy.Health : 0f); apply.Write(policy.Cooldown);
				ZRoutedRpc.instance.InvokeRoutedRPC(grant.TargetOwner, ApplyRpc, apply);
			}
			catch (Exception ex) { Plugin.Log.LogDebug("Player revival request rejected: " + ex.Message); }
		}

		private static void ReceiveApply(long sender, ZPackage packet)
		{
			if (sender == 0L || sender != Server || packet == null || packet.Size() != 44) return;
			var player = Player.m_localPlayer;
			var data = GameAccess.Data(player);
			var target = packet.ReadZDOID();
			long downed = packet.ReadLong(), ticket = packet.ReadLong(), actor = packet.ReadLong();
			float health = packet.ReadSingle();
			int cooldown = packet.ReadInt();
			if (!player || data?.IsOwner() != true || data.m_uid != target) return;
			bool applied = ReadPair(data.GetString(AppliedKey, ""), out long paidBy, out long previous) && paidBy == actor && previous == ticket;
			if (!applied && KnownPolicy && Current.Enabled && PlayerResurrectionPatches.Available && !player.IsDead() && !player.IsTeleporting()
				&& InWindow(data) && DownedToken(data) == downed && health is > 0f and <= 1f && cooldown is >= 0 and <= 86400)
			{
				var policy = Current;
				policy.Health = health;
				policy.Cooldown = cooldown;
				Revive(player, data, policy, actor, ticket);
				applied = true;
			}
			ZRoutedRpc.instance.InvokeRoutedRPC(sender, AppliedRpc, actor, player.GetPlayerID(), ticket, applied);
		}

		private static void ReceiveApplied(long sender, long actor, long patient, long ticket, bool success)
		{
			if (!Host || WardenRevivalDuty.PlayerApplied(sender, actor, patient, ticket, success)
				|| !grants.TryGetValue(actor, out var grant) || grant.TargetOwner != sender
				|| grant.Patient != patient || grant.Ticket != ticket || grant.Success.HasValue) return;
			grant.Success = success;
			if (reservations.TryGetValue(patient, out var reservation) && ReferenceEquals(reservation, grant)) reservations.Remove(patient);
			Finish(actor, grant.Peer, ticket, success);
		}

		private static readonly string[] DutyDefaultPotions = PlayerResurrectionRules.PotionOrder(PlayerResurrectionRules.DefaultPotions);
		internal static string[] DutyPotions => Current.Potions is { Length: > 0 } list ? list : DutyDefaultPotions;
		internal static long DutyPatient(ZDO data) => CanOfferAlly && GameAccess.PlayerId(data) != 0L && InWindow(data)
			&& !data.GetBool(ZDOVars.s_dead, false) ? DownedToken(data) : 0L;
		internal static bool DutyApplied(ZDO data, long actor, long ticket)
			=> ReadPair(data?.GetString(AppliedKey, ""), out long paidBy, out long previous) && paidBy == actor && previous == ticket;
		internal static void ApplyDuty(ZDO patient, long generation, long actor, long ticket, bool allowed)
		{
			var policy = HostPolicy();
			var packet = new ZPackage();
			packet.Write(patient.m_uid); packet.Write(generation); packet.Write(ticket); packet.Write(actor);
			packet.Write(allowed && policy.Enabled && policy.Ally ? Mathf.Min(1f, policy.Health * Warden.Support(actor)) : 0f); packet.Write(policy.Cooldown);
			ZRoutedRpc.instance.InvokeRoutedRPC(patient.GetOwner(), ApplyRpc, packet);
		}

		private static void Finish(long actor, long peer, long ticket, bool success)
		{
			if (grants.TryGetValue(actor, out var grant) && grant.Ticket == ticket) grant.Success = success;
			var ledger = CompanionFading.PlayerReviveLedger(actor, true);
			if (ledger != null) ledger.Set(ResultKey, FormattableString.Invariant($"{ticket}:{(success ? 1 : 0)}"));
			if (success) Plugin.Log.LogInfo($"Player revival {ticket} completed.");
			SendResult(peer, ticket, success);
		}

		private static void SendResult(long peer, long ticket, bool success) => ZRoutedRpc.instance.InvokeRoutedRPC(peer, ResultRpc, ticket, success);

		private static void ReceiveResult(long sender, long ticket, bool success)
		{
			var player = Player.m_localPlayer;
			if (sender == 0L || sender != Server || !player || payer != player || player.IsDead() || player.IsTeleporting()) return;
			if (draft?.Ticket == ticket)
			{
				draft = null;
				Message(player, "That player is no longer available to revive.");
				return;
			}
			if (pending?.Ticket != ticket) return;
			if (!success && pending.Potion.Length > 0)
			{
				var prefab = ObjectDB.instance?.GetItemPrefab(pending.Potion);
				if (!prefab) return;
				var inventory = player.GetInventory();
				if (!inventory.AddItem(prefab, 1))
				{
					var drop = prefab.GetComponent<ItemDrop>();
					if (!drop || !ItemDrop.DropItem(drop.m_itemData, 1, player.transform.position + Vector3.up * 0.6f, Quaternion.identity)) return;
					Message(player, "Inventory full. Your mead was returned at your feet.");
				}
				else Message(player, "Revival could not be completed. Your mead was returned.");
			}
			else Message(player, success ? "Player revived." : "Revival could not be completed.");
			pending = null;
			player.m_customData.Remove(WorldKey(PaymentSave));
		}
	}
}
