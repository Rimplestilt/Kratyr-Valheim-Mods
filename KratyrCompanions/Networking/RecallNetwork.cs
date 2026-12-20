using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class RecallNetwork
	{
		private enum Request { List, Deposit, Monument, Staff, Travel, Call }
		private const string RequestRpc = "KC_RecallRequest_v1", RosterRpc = "KC_RecallRoster_v1", PayRpc = "KC_RecallPay_v1";
		private const string PaidRpc = "KC_RecallPaid_v1", MoveRpc = "KC_RecallMove_v2", MovedRpc = "KC_RecallMoved_v1", FinishRpc = "KC_RecallFinish_v1";
		private static readonly int BalanceKey = "KratyrCompanions.StoredCores".GetStableHashCode();
		private static readonly int MoveKey = "KratyrCompanions.LastRecall".GetStableHashCode();
		private const string MonumentKey = "KratyrCompanions.BankMonument";
		private static readonly Dictionary<long, Recall> active = new Dictionary<long, Recall>();
		private static readonly Dictionary<long, long> cooldowns = new Dictionary<long, long>();
		private static readonly Dictionary<ZDOID, ZDOID> banks = new Dictionary<ZDOID, ZDOID>();
		private static readonly HashSet<ZDOID> orphanedBanks = new HashSet<ZDOID>();
		private static readonly List<Recall> due = new List<Recall>();
		private static ZRoutedRpc rpc;
		private static bool bankIndexReady;
		private static long nextId;
		private static float nextLocalCast, nextEffectCheck;
		private static Payment localPayment;
		private static bool Host => ZNet.instance && ZNet.instance.IsServer();
		private static long LocalPeer => ZDOMan.GetSessionID();
		private static bool NetworkReady => rpc != null && ReferenceEquals(ZRoutedRpc.instance, rpc);
		private static bool Ready => RecallContent.Registered && NetworkReady;

		internal sealed class Entry
		{
			internal ZDOID Id;
			internal string Name;
			internal string Label, SelectedLabel;
			internal bool Following, Summon;
			internal float Distance;
		}
		private sealed class Recall
		{
			internal Request Action;
			internal long Id, Peer, Actor;
			internal ZDOID Player, Monument;
			internal int Quality, Deposit, ReservedCores;
			internal float Health, Eitr, Deadline;
			internal bool Moving;
			internal TravelState Travel;
			internal readonly List<Arrival> Arrivals = new List<Arrival>();
		}
		private sealed class Arrival
		{
			internal ZDOID Id;
			internal long Revision, Peer;
			internal Vector3 Point;
			internal int CallCooldown;
			internal float NextRetry;
			internal bool Done, Moved;
		}
		private sealed class Payment
		{
			internal long Id, Actor;
			internal float Health, Eitr;
			internal int Cores;
		}

		internal static void Register(ZRoutedRpc routed)
		{
			Reset();
			rpc = routed;
			nextId = DateTime.UtcNow.Ticks;
			routed.Register<ZPackage>(RequestRpc, ReceiveRequest);
			routed.Register<ZPackage>(RosterRpc, ReceiveRoster);
			routed.Register<ZPackage>(PayRpc, ReceivePay);
			routed.Register<long, bool>(PaidRpc, ReceivePaid);
			routed.Register<ZPackage>(MoveRpc, ReceiveMove);
			routed.Register<long, ZDOID, bool>(MovedRpc, ReceiveMoved);
			routed.Register<ZPackage>(FinishRpc, ReceiveFinish);
			routed.Register<ZPackage>(TravelBeginRpc, ReceiveTravelBegin);
			routed.Register<ZPackage>(TravelArrivalRpc, ReceiveTravelArrival);
			routed.Register<ZPackage>(TravelResultRpc, ReceiveTravelResult);
			routed.Register<ZPackage>(CallRpc, ReceiveCall);
		}
		internal static void Reset()
		{
			if (rpc == null) return;
			rpc = null;
			bankIndexReady = false;
			banks.Clear();
			orphanedBanks.Clear();
			active.Clear();
			healthChecks.Clear();
			cooldowns.Clear();
			localPayment = null;
			localTravel = null;
			lastTravelRejection.Clear();
			pendingTravelNotice = null;
			travelScope = 0;
			nextLocalCast = nextEffectCheck = 0f;
		}
		private static bool FromHost(long sender) =>
			NetworkReady && (Host ? sender == LocalPeer : ZNet.instance.GetServerPeer()?.m_uid == sender);
		private static void ToHost(string method, params object[] args)
		{
			long peer = Host ? LocalPeer : ZNet.instance.GetServerPeer()?.m_uid ?? 0L;
			if (peer != 0) rpc.InvokeRoutedRPC(peer, method, args);
		}

		internal static void CastStaff(Player player)
		{
			if (!Ready || Time.unscaledTime < nextLocalCast) return;
			nextLocalCast = Time.unscaledTime + 0.75f;
			if (localPayment != null) { Plugin.Notify("A recall is in progress."); return; }
			long seconds = RecallContent.CooldownUntil(player) - RecallContent.Now;
			if (seconds > 0) { Plugin.Notify($"Staff of Recall ready in {seconds / 60}:{seconds % 60:00}."); return; }
			var packet = new ZPackage();
			packet.Write((int)Request.Staff);
			packet.Write(player.GetSkillFactor(Skills.SkillType.BloodMagic));
			WriteGround(packet, player.transform.position);
			ToHost(RequestRpc, packet);
		}
		internal static void ListMonument(ZDOID monument) => MonumentRequest(Request.List, monument, null);
		internal static void DepositCore(ZDOID monument, int amount) => MonumentRequest(Request.Deposit, monument, null, amount);
		internal static void CallMonument(ZDOID monument, ICollection<ZDOID> selected) => MonumentRequest(Request.Monument, monument, selected);
		private static void MonumentRequest(Request action, ZDOID monument, ICollection<ZDOID> selected, int amount = 0)
		{
			if (!Ready) { Plugin.Notify("The recall monument is unavailable."); return; }
			var obj = GameAccess.Instance(monument);
			if (!obj || !PrivateArea.CheckAccess(obj.transform.position, 0f, true, false)) return;
			var packet = new ZPackage();
			packet.Write((int)action); packet.Write(monument);
			if (action == Request.Deposit) packet.Write(amount);
			if (action == Request.Monument)
			{
				if (selected == null || selected.Count == 0 || selected.Count > RecallRules.MaxBatch) return;
				packet.Write(selected.Count);
				foreach (var id in selected) packet.Write(id);
				WriteGround(packet, obj.transform.position);
			}
			ToHost(RequestRpc, packet);
		}

		private static void ReceiveRequest(long sender, ZPackage packet)
		{
			try
			{
				if (!Ready || !Host) return;
				var actorData = PlayerData(sender);
				long actor = GameAccess.PlayerId(actorData);
				if (actor == 0 || !(actorData.GetFloat(ZDOVars.s_health, 25f) > 0f)) return;
				var action = (Request)packet.ReadInt();
				if (action < Request.List || action > Request.Staff) return;
				if (action == Request.Staff && CompanionNetwork.BlockOrderFor(actorData,sender)) return;
				var monument = action == Request.Staff ? null : ZDOMan.instance.GetZDO(packet.ReadZDOID());
				var origin = actorData.GetPosition();
				if (action != Request.Staff && !AtMonument(monument, origin))
				{
					Result(sender, 0L, actor, false, 0, 0, "Move within reach of the recall monument.");
					return;
				}
				if (action == Request.List)
				{
					SendRoster(sender, actor, monument);
					return;
				}
				if (active.ContainsKey(actor) || monument != null && MonumentBusy(monument.m_uid))
				{
					Result(sender, 0L, actor, false, 0, 0, "A recall transaction is in progress.");
					return;
				}
				var recall = new Recall
				{
					Action = action, Id = ++nextId, Peer = sender, Actor = actor, Player = actorData.m_uid,
					Monument = monument?.m_uid ?? ZDOID.None, Deadline = Time.unscaledTime + 8f
				};
				string error = Prepare(recall, actorData, monument, packet);
				if (error != null) { Result(sender, 0L, actor, false, 0, 0, error); return; }
				active.Add(actor, recall);
				if (action == Request.Monument) StartMoves(recall);
				else
				{
					var pay = new ZPackage();
					pay.Write(recall.Id); pay.Write(actor); pay.Write(recall.Health); pay.Write(recall.Eitr); pay.Write(recall.Deposit);
					rpc.InvokeRoutedRPC(sender, PayRpc, pay);
				}
			}
			catch (Exception ex) { Plugin.Log.LogWarning("Recall request: " + ex); }
		}
		private static ZDO PlayerData(long sender)
		{
			if (sender == LocalPeer) return GameAccess.Data(Player.m_localPlayer);
			var peer = ZNet.instance.GetPeer(sender);
			var data = peer == null ? null : ZDOMan.instance.GetZDO(peer.m_characterID);
			return data != null && data.GetOwner() == sender ? data : null;
		}
		private static bool AtMonument(ZDO monument, Vector3 player) => monument != null
			&& monument.GetPrefab() == RecallContent.MonumentHash && (monument.GetPosition() - player).sqrMagnitude <= 6f * 6f;
		private static bool MonumentBusy(ZDOID monument)
		{
			foreach (var operation in active.Values)
				if (operation.Monument == monument) return true;
			return false;
		}
		private static string Prepare(Recall recall, ZDO player, ZDO monument, ZPackage packet)
		{
			if (recall.Action == Request.Deposit)
			{
				int amount = packet.ReadInt();
				if (amount != 1 && amount != 5) return "Choose one or five Surtling Cores.";
				var bank = GetBank(monument, false);
				if (bank != null && bank.GetInt(BalanceKey) > int.MaxValue - amount) return "The monument's storage is full.";
				recall.Deposit = amount;
				return null;
			}
			var position = player.GetPosition();
			HashSet<ZDOID> requested = null;
			bool staff = recall.Action == Request.Staff;
			if (staff)
			{
				var equipped = recall.Peer == LocalPeer ? Player.m_localPlayer?.GetCurrentWeapon() : null;
				if (equipped == null ? player.GetInt(ZDOVars.s_rightItem) != RecallContent.StaffHash : !RecallContent.IsStaff(equipped))
					return "Equip the Staff of Recall first.";
				recall.Quality = RecallRules.Quality(equipped?.m_quality ?? player.GetInt(ZDOVars.s_rightItemQuality, 1));
				if (cooldowns.TryGetValue(recall.Actor, out long until) && until > RecallContent.Now)
					return "Your Staff of Recall is still on cooldown.";
				float skill = packet.ReadSingle();
				if (float.IsNaN(skill) || float.IsInfinity(skill)) return "Invalid Blood Magic value.";
				float factor = RecallRules.CostFactor(skill);
				recall.Health = Plugin.Settings.RecallHealthCost.Value * factor;
				recall.Eitr = Plugin.Settings.RecallEitrCost.Value * factor;
				if (player.GetFloat(ZDOVars.s_health, 25f) <= recall.Health) return "You need more health to cast recall.";
			}
			else
			{
				int count = packet.ReadInt();
				if (count < 1 || count > RecallRules.MaxBatch) return "Choose 1–32 companions.";
				requested = new HashSet<ZDOID>();
				for (int i = 0; i < count; i++) requested.Add(packet.ReadZDOID());
			}
			var spots = ReadGround(packet, staff ? position : monument.GetPosition());
			if (spots.Count == 0) return "Recall needs clear ground nearby.";
			var entries = EligibleEntries(recall.Actor, staff, position, requested,
				recall.Peer == LocalPeer ? Leadership.Level(Player.m_localPlayer) : Leadership.Level(player));
			if (entries.Count == 0) return staff ? "You have no distant followers to recall." : "None of the selected companions can be recalled.";
			if (!staff && spots.Count < entries.Count) return "There is not enough clear ground for that selection.";
			for (int i = 0; i < entries.Count && i < spots.Count; i++)
			{
				var data = ZDOMan.instance.GetZDO(entries[i].Id);
				recall.Arrivals.Add(new Arrival { Id = data.m_uid, Revision = data.GetLong(CompanionState.RevisionKey, 0L), Point = spots[i] });
			}
			if (!staff)
			{
				int cost = RecallRules.Cores(recall.Arrivals.Count);
				var bank = GetBank(monument, false);
				if (bank == null || bank.GetInt(BalanceKey) < cost) return $"The monument needs {cost} Surtling Core{(cost == 1 ? "" : "s")}.";
				bank.Set(BalanceKey, bank.GetInt(BalanceKey) - cost);
				recall.ReservedCores = cost;
			}
			return null;
		}

		private static List<Entry> EligibleEntries(long actor, bool staff, Vector3 origin, HashSet<ZDOID> selected = null, int leadership = 0)
		{
			var result = new List<Entry>();
			var objects = GameAccess.Objects;
			if (objects == null) return result;
			string name = GameAccess.PlayerName(actor, "");
			foreach (var data in selected == null ? RosterIndex.Entries(objects) : SelectedEntries())
			{
				if (!GameAccess.Tamed(data)) continue;
				var state = RecallState(data, actor, name);
				if (!RecallRules.CanRecall(state, actor, staff) || Loyalty.BondBroken(data) || CompanionFading.Blocking(data) || LeadershipAbilities.Holding(data)) continue;
				float distance = (data.GetPosition() - origin).magnitude;
				if (staff && distance <= CompanionNetwork.CommandRangeFor(leadership, data, actor)
					|| !GameAccess.Eligible(data) || TargetBusy(data.m_uid) || CompanionNetwork.HasPendingCommand(data.m_uid)) continue;
				var obj = GameAccess.Instance(data.m_uid);
				var creature = obj ? obj.GetComponent<Character>() : null;
				var tame = obj ? obj.GetComponent<Tameable>() : null;
				if (creature && creature.IsDead() || tame && tame.HaveRider()) continue;
				var prefab = GameAccess.Prefab(data);
				var baseCharacter = prefab ? prefab.GetComponent<Character>() : null;
				string label = creature ? creature.GetHoverName() : data.GetString(ZDOVars.s_tamedName, "");
				if (string.IsNullOrWhiteSpace(label)) label = baseCharacter ? baseCharacter.m_name : prefab ? prefab.name : "Companion";
				if (label.Length > 120) label = label.Substring(0, 120);
				result.Add(new Entry
				{
					Id = data.m_uid, Name = label, Following = state.Controller == actor,
					Summon = state.IsSummon || GameAccess.IsSummon(data), Distance = distance
				});
			}
			result.Sort((a, b) => a.Distance.CompareTo(b.Distance));
			return result;

			IEnumerable<ZDO> SelectedEntries()
			{
				foreach (var id in selected)
					if (objects.TryGetValue(id, out var data)) yield return data;
			}
		}
		private static CompanionState RecallState(ZDO data, long actor, string name)
		{
			if (Construct.Valid(data)) return Construct.State(data);
			var state = CompanionState.Read(data, readNames: false);
			if (state.Revision != 0 || state.Handler != 0 || GameAccess.SavedFollow(data) != name) return state;
			return GameAccess.ControlState(state, GameAccess.IsSummon(data), name, actor, name);
		}
		internal static bool TargetBusy(ZDOID id)
		{
			foreach (var operation in active.Values)
				foreach (var arrival in operation.Arrivals)
					if (arrival.Id == id) return true;
			return false;
		}

		private static void SendRoster(long peer, long actor, ZDO monument)
		{
			var entries = EligibleEntries(actor, false, monument.GetPosition());
			var packet = new ZPackage();
			packet.Write(monument.m_uid);
			packet.Write(GetBank(monument, false)?.GetInt(BalanceKey) ?? 0);
			packet.Write(entries.Count);
			foreach (var entry in entries)
			{
				packet.Write(entry.Id); packet.Write(entry.Name);
				packet.Write(entry.Following); packet.Write(entry.Summon); packet.Write(entry.Distance);
			}
			rpc.InvokeRoutedRPC(peer, RosterRpc, packet);
		}
		private static void ReceiveRoster(long sender, ZPackage packet)
		{
			if (!FromHost(sender)) return;
			try
			{
				var monument = packet.ReadZDOID();
				int cores = packet.ReadInt(), count = packet.ReadInt();
				var rows = new List<Entry>(count);
				for (int i = 0; i < count; i++)
					rows.Add(new Entry { Id = packet.ReadZDOID(), Name = packet.ReadString(), Following = packet.ReadBool(), Summon = packet.ReadBool(), Distance = packet.ReadSingle() });
				CompanionMenu.SetMonument(monument, cores, rows);
			}
			catch (Exception ex) { Plugin.Log.LogWarning("Recall roster: " + ex); }
		}

		private static void ReceivePay(long sender, ZPackage packet)
		{
			if (!FromHost(sender)) return;
			long id = packet.ReadLong(), actor = packet.ReadLong();
			float health = packet.ReadSingle(), eitr = packet.ReadSingle();
			int cores = packet.ReadInt();
			var player = Player.m_localPlayer;
			bool paid = localPayment != null && localPayment.Id == id;
			if (!paid && localPayment == null && player && player.GetPlayerID() == actor && !player.IsDead())
			{
				var inventory = player.GetInventory();
				if (cores > 0 && inventory.CountItems(RecallContent.CoreName) >= cores)
				{
					inventory.RemoveItem(RecallContent.CoreName, cores);
					localPayment = new Payment { Id = id, Actor = actor, Cores = cores };
					paid = true;
				}
				else if (cores == 0 && RecallContent.IsStaff(player.GetCurrentWeapon()) && !player.IsTeleporting()
					&& RecallContent.CooldownUntil(player) <= RecallContent.Now && player.GetHealth() > health
					&& player.GetEitr() >= eitr * Game.m_eitrRate)
				{
					float before = player.GetEitr();
					player.UseHealth(health);
					player.UseEitr(eitr);
					localPayment = new Payment { Id = id, Actor = actor, Health = health, Eitr = before - player.GetEitr() };
					paid = true;
				}
			}
			ToHost(PaidRpc, id, paid);
		}
		private static void ReceivePaid(long sender, long id, bool paid)
		{
			if (!Host || !Ready || !FindOperation(sender, id, out var recall) || recall.Moving) return;
			if (!paid)
			{
				Finish(recall, 0, recall.Action == Request.Deposit ? $"Carry {recall.Deposit} Surtling Core{(recall.Deposit == 1 ? "" : "s")} to charge the monument."
					: "You need enough health and Eitr to cast recall.");
				return;
			}
			var player = ZDOMan.instance.GetZDO(recall.Player);
			if (player == null || player.GetOwner() != sender || player.GetFloat(ZDOVars.s_health, 25f) <= 0f)
			{
				Finish(recall, 0, "The recall caster is unavailable.");
				return;
			}
			if (recall.Action == Request.Deposit)
			{
				var monument = ZDOMan.instance.GetZDO(recall.Monument);
				var bank = AtMonument(monument, player.GetPosition()) ? GetBank(monument, true) : null;
				if (bank != null)
				{
					bank.Set(BalanceKey, bank.GetInt(BalanceKey) + recall.Deposit);
					Finish(recall, recall.Deposit, $"Stored {recall.Deposit} Surtling Core{(recall.Deposit == 1 ? "" : "s")}.");
				}
				else Finish(recall, 0, "The recall monument is unavailable.");
				return;
			}
			if (recall.Arrivals.Exists(arrival => (arrival.Point - player.GetPosition()).sqrMagnitude > 25f * 25f))
				Finish(recall, 0, "You moved too far from the recall destination.");
			else StartMoves(recall);
		}
		private static bool FindOperation(long sender, long id, out Recall operation)
		{
			foreach (var candidate in active.Values)
				if (candidate.Id == id && candidate.Peer == sender) { operation = candidate; return true; }
			operation = null;
			return false;
		}

		private static void StartMoves(Recall recall)
		{
			recall.Moving = true;
			recall.Deadline = Time.unscaledTime + (recall.Action == Request.Travel ? 15f : 10f);
			foreach (var arrival in recall.Arrivals)
				if (!arrival.Done) Dispatch(recall, arrival);
		}
		private static void Dispatch(Recall recall, Arrival arrival)
		{
			var data = ZDOMan.instance.GetZDO(arrival.Id);
			if (data == null) { arrival.Done = true; return; }
			if (data.GetLong(MoveKey, 0L) == recall.Id) { arrival.Done = arrival.Moved = true; return; }
			if (recall.Action == Request.Call)
			{
				var player = PlayerData(recall.Peer);
				if (player?.m_uid != recall.Player || !CheckCallRange(recall.Peer, player, recall.Actor, data, arrival.Point))
				{
					arrival.Done = true;
					return;
				}
			}
			if (recall.Action == Request.Travel && !ReadyForTravelMove(recall, arrival, data)) return;
			if (recall.Action == Request.Travel && (data.GetPosition() - recall.Travel.Destination).sqrMagnitude <= 64f
				&& (data.GetPosition() - recall.Travel.Origin).sqrMagnitude > 64f)
			{
				// A travel integration may already have placed this follower at the exit.
				if (!CompanionNetwork.TravelingToMark(data)) { arrival.Done = arrival.Moved = true; return; }
				arrival.Point = data.GetPosition();
			}
			long owner = data.GetOwner();
			if (owner == 0)
			{
				owner = LocalPeer;
				data.SetOwner(owner);
			}
			arrival.Peer = owner;
			arrival.NextRetry = Time.unscaledTime + 1.25f;
			if (owner == LocalPeer)
			{
				arrival.Moved = Move(data, recall.Id, arrival.Revision, recall.Actor, recall.Action, arrival.Point, arrival.CallCooldown);
				arrival.Done = true;
				return;
			}
			var packet = new ZPackage();
			packet.Write(recall.Id); packet.Write(arrival.Id); packet.Write(arrival.Revision);
			packet.Write(recall.Actor); packet.Write((int)recall.Action); packet.Write(arrival.Point);
			if (recall.Action == Request.Call) packet.Write(arrival.CallCooldown);
			rpc.InvokeRoutedRPC(owner, MoveRpc, packet);
		}
		private static void ReceiveMove(long sender, ZPackage packet)
		{
			if (!FromHost(sender)) return;
			try
			{
				long id = packet.ReadLong();
				var target = packet.ReadZDOID();
				long revision = packet.ReadLong(), actor = packet.ReadLong();
				var action = (Request)packet.ReadInt();
				if (action != Request.Staff && action != Request.Monument && action != Request.Travel && action != Request.Call) return;
				var point = packet.ReadVector3();
				int callCooldown = action == Request.Call ? packet.ReadInt() : 0;
				int outcome = -1;
				var data = ZDOMan.instance.GetZDO(target);
				if (data != null && data.IsOwner())
					outcome = Move(data, id, revision, actor, action, point, callCooldown) ? 1 : 0;
				if (outcome >= 0) ToHost(MovedRpc, id, target, outcome == 1);
			}
			catch (Exception ex) { Plugin.Log.LogWarning("Recall teleport: " + ex); }
		}
		private static bool Move(ZDO data, long id, long revision, long actor, Request action, Vector3 point, int callCooldown)
		{
			bool construct = (action is Request.Travel or Request.Call) && Construct.Valid(data);
			if (!data.IsOwner() || !construct && !GameAccess.Tamed(data) || data.GetLong(CompanionState.RevisionKey, 0L) != revision
				|| (action != Request.Call && CompanionFading.Blocking(data)) || Loyalty.BondBroken(data) || LeadershipAbilities.Holding(data)
				|| action == Request.Travel && (HeldForTravel(data) || !construct && Loyalty.RefusesFollow(data) && LeadershipAbilities.EnrageRank(data) == 0)) return false;
			var state = construct ? Construct.State(data) : action == Request.Travel ? CompanionState.Read(data, readNames: false)
				: RecallState(data, actor, GameAccess.PlayerName(actor, ""));
			if (!(action == Request.Call ? CanCallFollower(data, state, actor) : RecallRules.CanRecall(state, actor, action != Request.Monument))) return false;
			if (data.GetLong(MoveKey, 0L) == id) return true;
			var obj = GameAccess.Instance(data.m_uid);
			if (action == Request.Call && (callCooldown < RecallRules.MinCallCooldown || callCooldown > RecallRules.BaseCallCooldown || CallRemaining(data) > 0
				|| !VerifyCallLanding(obj, actor, point))) return false;
			if (obj)
			{
				var creature = obj.GetComponent<Character>();
				var tame = obj.GetComponent<Tameable>();
				if (!creature || creature.IsDead() || tame && tame.HaveRider()) return false;
				var body = obj.GetComponent<Rigidbody>();
				obj.transform.position = point;
				if (body)
				{
					body.position = point;
					if (!body.isKinematic) body.linearVelocity = Vector3.zero;
				}
				var ai = obj.GetComponent<MonsterAI>();
				if (ai) BehaviorPatches.ClearTargets(ai);
			}
			else if (data.GetFloat(ZDOVars.s_health, 1f) <= 0f) return false;
			CompanionActivity.Interrupt(data);
			data.SetPosition(point);
			if (action == Request.Travel)
			{
				CompanionNetwork.ClearStaffGroundOrder(data);
				// Publish a landing snapshot with no pre-portal extrapolation or relative attachment.
				data.Set(ZDOVars.s_velHash, Vector3.zero);
				data.Set(ZDOVars.s_bodyVelHash, Vector3.zero);
				data.Set(ZDOVars.s_bodyAVelHash, Vector3.zero);
				data.SetConnection(ZDOExtraData.ConnectionType.SyncTransform, ZDOID.None);
			}
			if (action != Request.Call && data.GetBool(ZDOVars.s_patrol, false))
			{
				data.Set(ZDOVars.s_patrolPoint, point);
				if (obj) obj.GetComponent<BaseAI>()?.SetPatrolPoint();
			}
			if (action == Request.Call) data.Set(CallReadyKey, RecallContent.Now + CreatureTraining.StartCooldown(data, callCooldown, RecallRules.MinCallCooldown));
			data.Set(MoveKey, id);
			if (obj && (action == Request.Travel || action == Request.Call && CompanionFading.Blocking(data))) obj.GetComponent<ZSyncTransform>()?.SyncNow();
			ZDOMan.instance.ForceSendZDO(data.m_uid);
			return true;
		}
		private static void ReceiveMoved(long sender, long id, ZDOID target, bool moved)
		{
			if (!Host || !NetworkReady) return;
			foreach (var recall in active.Values)
			{
				if (recall.Id != id || !recall.Moving) continue;
				foreach (var arrival in recall.Arrivals)
				{
					if (arrival.Id != target || arrival.Peer != sender || arrival.Done) continue;
					if (moved && recall.Action == Request.Travel)
					{
						// Wait for the owner's position and move receipt to reach the host before forwarding the result.
						var data = ZDOMan.instance.GetZDO(target);
						if (data == null || data.GetLong(MoveKey, 0L) != id) return;
					}
					arrival.Moved = moved;
					arrival.Done = true;
					return;
				}
			}
		}

		internal static void Tick()
		{
			if (!NetworkReady) return;
			CheckTravelNotice();
			if (healthChecks.Count>0) CheckTravelHealth();
			if (Ready && Time.unscaledTime >= nextEffectCheck)
			{
				nextEffectCheck = Time.unscaledTime + 1f;
				RecallContent.RestoreSickness(Player.m_localPlayer);
			}
			if (!Host) return;
			foreach (var id in orphanedBanks)
			{
				var ledger = ZDOMan.instance.GetZDO(id);
				if (ledger != null && ledger.IsOwner()) ZDOMan.instance.DestroyZDO(ledger);
			}
			orphanedBanks.Clear();
			if (active.Count == 0) return;
			due.Clear();
			foreach (var recall in active.Values)
			{
				if (recall.Action == Request.Travel && !recall.Moving)
				{
					if (AdvanceTravel(recall) || Time.unscaledTime >= recall.Deadline && !recall.Moving) due.Add(recall);
					continue;
				}
				bool done = recall.Moving;
				if (recall.Moving)
					foreach (var arrival in recall.Arrivals)
					{
						if (arrival.Done) continue;
						var data = ZDOMan.instance.GetZDO(arrival.Id);
						if (data == null) arrival.Done = true;
						else if (data.GetLong(MoveKey, 0L) == recall.Id) arrival.Done = arrival.Moved = true;
						else if (data.GetOwner() != arrival.Peer || Time.unscaledTime >= arrival.NextRetry) Dispatch(recall, arrival);
						done &= arrival.Done;
					}
				if (done || Time.unscaledTime >= recall.Deadline) due.Add(recall);
			}
			foreach (var recall in due)
			{
				int moved = 0;
				foreach (var arrival in recall.Arrivals)
					if (arrival.Moved) moved++;
				Finish(recall, moved, moved == 0 ? "No companions could be recalled." : $"Recalled {moved} companion{(moved == 1 ? "" : "s")}.");
			}
			due.Clear();
		}
		private static void Finish(Recall recall, int moved, string text)
		{
			if (recall.Action == Request.Call && moved > 0) Chronicle.Cast(recall.Actor, CompanionAbility.CallFollower, moved);
			active.Remove(recall.Actor);
			if (recall.Action == Request.Travel)
			{
				LogTravelResult(recall, moved);
				MarkMissedFollowers(recall);
				if (recall.Travel.Arrived)
					SendTravelResult(recall, moved);
				return;
			}
			if (recall.Action == Request.Call)
			{
				foreach (var arrival in recall.Arrivals)
					if (arrival.Moved) CompanionFading.Called(arrival.Id);
				Result(recall.Peer, recall.Id, recall.Actor, moved > 0, 0, 0,
					moved == 1 ? "Follower called to you." : moved > 1 ? $"Called {moved} followers to you."
						: "Could not call any follower. Check their range and the space beside you.");
				return;
			}
			int cooldown = 0, sickness = 0;
			if (recall.Action == Request.Staff && moved > 0)
			{
				float reduction = 0f;
				foreach (var arrival in recall.Arrivals)
				{
					if (!arrival.Moved) continue;
					var data = ZDOMan.instance.GetZDO(arrival.Id);
					if (GameAccess.Tamed(data) && Specializations.Classify(data) == CompanionKind.Summon)
						reduction = Math.Max(reduction, Specializations.BenefitsFor(data, recall.Actor)[HandlingEffect.RecallCooldownReduction]);
				}
				cooldown = RecallRules.Cooldown(recall.Quality, reduction);
				sickness = RecallRules.Sickness(recall.Quality);
				cooldowns[recall.Actor] = RecallContent.Now + cooldown;
			}
			if (recall.ReservedCores > 0 && banks.TryGetValue(recall.Monument, out var ledger))
			{
				int charged = RecallRules.Cores(moved);
				var bank = ZDOMan.instance.GetZDO(ledger);
				if (bank != null) bank.Set(BalanceKey, bank.GetInt(BalanceKey) + recall.ReservedCores - charged);
				if (moved > 0) text += $" Used {charged} Surtling Core{(charged == 1 ? "" : "s")}.";
			}
			Result(recall.Peer, recall.Id, recall.Actor, moved > 0, cooldown, sickness, text,
				recall.Action == Request.Monument ? recall.Monument : ZDOID.None);
			var monument = ZDOMan.instance.GetZDO(recall.Monument);
			if (monument != null) SendRoster(recall.Peer, recall.Actor, monument);
		}
		private static void Result(long peer, long id, long actor, bool success, int cooldown, int sickness, string text, ZDOID monument = default)
		{
			var packet = new ZPackage();
			packet.Write(id); packet.Write(actor); packet.Write(success);
			packet.Write(cooldown); packet.Write(sickness); packet.Write(text); packet.Write(monument);
			rpc.InvokeRoutedRPC(peer, FinishRpc, packet);
		}
		private static void ReceiveFinish(long sender, ZPackage packet)
		{
			if (!FromHost(sender)) return;
			long id = packet.ReadLong(), actor = packet.ReadLong();
			bool success = packet.ReadBool();
			int cooldown = packet.ReadInt(), sickness = packet.ReadInt();
			string text = packet.ReadString();
			var monument = packet.ReadZDOID();
			var player = Player.m_localPlayer;
			if (!player || player.GetPlayerID() != actor) return;
			if (localPayment != null && localPayment.Id == id && localPayment.Actor == actor)
			{
				if (!success)
				{
					if (localPayment.Health > 0f) player.Heal(localPayment.Health, false);
					if (localPayment.Eitr > 0f) player.AddEitr(localPayment.Eitr);
					if (localPayment.Cores > 0)
					{
						var prefab = ObjectDB.instance.GetItemPrefab(RecallContent.CoreItem);
						if (prefab)
						{
							var inventory = player.GetInventory();
							for (int i = 0; i < localPayment.Cores; i++)
								if (!inventory.AddItem(prefab, 1))
									ItemDrop.DropItem(prefab.GetComponent<ItemDrop>().m_itemData, 1, player.transform.position, Quaternion.identity);
						}
					}
				}
				else if (cooldown > 0) RecallContent.FinishCast(player, cooldown, sickness);
				localPayment = null;
			}
			if (success && monument != ZDOID.None) CompanionMenu.ClearMonumentSelection(monument);
			Plugin.Notify(text);
		}

		private static ZDO GetBank(ZDO monument, bool create)
		{
			IndexBanks();
			if (banks.TryGetValue(monument.m_uid, out var id)) return ZDOMan.instance.GetZDO(id);
			if (!create) return null;
			var bank = ZDOMan.instance.CreateNewZDO(monument.GetPosition(), RecallContent.BankHash);
			bank.SetPrefab(RecallContent.BankHash);
			bank.Persistent = true;
			bank.Set(MonumentKey, monument.m_uid);
			banks.Add(monument.m_uid, bank.m_uid);
			return bank;
		}
		private static void IndexBanks()
		{
			if (bankIndexReady) return;
			var objects = GameAccess.Objects;
			if (objects == null) return;
			foreach (var data in objects.Values)
			{
				if (data.GetPrefab() != RecallContent.BankHash) continue;
				var monument = data.GetZDOID(MonumentKey);
				data.SetOwner(LocalPeer);
				if (objects.TryGetValue(monument, out var piece) && piece.GetPrefab() == RecallContent.MonumentHash)
					banks[monument] = data.m_uid;
				else orphanedBanks.Add(data.m_uid);
			}
			bankIndexReady = true;
		}
		internal static void MonumentDestroyed(ZDOID id)
		{
			if (!Host || !banks.TryGetValue(id, out var ledger)) return;
			banks.Remove(id);
			orphanedBanks.Add(ledger);
		}

		private static void WriteGround(ZPackage packet, Vector3 origin, bool travel = false, bool dungeon = false)
		{
			var points = new List<Vector3>(RecallRules.MaxBatch);
			int ground = LayerMask.GetMask("terrain", "piece", "static_solid", "Default", "Default_small");
			int obstacles = ground | LayerMask.GetMask("character", "character_net", "vehicle");
			for (int ring = 1; ring <= 4 && points.Count < RecallRules.MaxBatch; ring++)
			{
				float radius = (dungeon ? 1.45f : 3.5f) * ring;
				for (int i = 0; i < 6 * ring && points.Count < RecallRules.MaxBatch; i++)
				{
					float angle = (i + (ring % 2) * 0.5f) * (2f * Mathf.PI / (6 * ring));
					var above = origin + new Vector3(Mathf.Cos(angle) * radius, 1.8f, Mathf.Sin(angle) * radius);
					if (!TryGroundPoint(origin, above, ground, dungeon, travel, out var point)) continue;
					float clearance = dungeon ? 0.55f : 1f;
					if (Physics.CheckCapsule(point + Vector3.up * (clearance + 0.1f), point + Vector3.up * (dungeon ? 1.4f : 2.7f),
						clearance, obstacles, QueryTriggerInteraction.Ignore)) continue;
					points.Add(point);
				}
			}
			packet.Write(points.Count);
			foreach (var point in points) packet.Write(point);
		}
		private static bool TryGroundPoint(Vector3 origin, Vector3 above, int ground, bool dungeon, bool lineOfSight, out Vector3 point)
		{
			point = default;
			if (!Physics.Raycast(above, Vector3.down, out var hit, 3.6f, ground, QueryTriggerInteraction.Ignore) || hit.normal.y < 0.65f)
				return false;
			point = hit.point + Vector3.up * 0.15f;
			return (dungeon || !ZoneSystem.instance || point.y > ZoneSystem.instance.m_waterLevel)
				&& (!lineOfSight || !Physics.Linecast(origin + Vector3.up, point + Vector3.up, ground, QueryTriggerInteraction.Ignore));
		}
		private static List<Vector3> ReadGround(ZPackage packet, Vector3 origin, bool dungeon = false)
		{
			int count = packet.ReadInt();
			var points = new List<Vector3>(RecallRules.MaxBatch);
			if (count < 0 || count > RecallRules.MaxBatch) return points;
			for (int i = 0; i < count; i++)
			{
				var point = packet.ReadVector3();
				float distance = (point - origin).sqrMagnitude;
				float radius = dungeon ? 6.5f : RecallRules.MaxArrivalRadius, spacing = dungeon ? 1.2f : 2.8f;
				if (!(distance <= radius * radius) ||
					!(Mathf.Abs(point.y - origin.y) <= 3f) || points.Exists(other => (point - other).sqrMagnitude < spacing * spacing)) continue;
				points.Add(point);
			}
			return points;
		}
	}
}
