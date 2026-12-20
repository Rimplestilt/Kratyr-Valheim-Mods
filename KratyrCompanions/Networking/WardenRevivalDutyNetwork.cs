using System;
using System.Collections.Generic;

namespace Kratyr.Companions
{
	internal static partial class WardenRevivalDuty
	{
		private const string SettingsRpc = "KC_DutySettings_v1", SettingsApplyRpc = "KC_DutySettingsOwner_v1",
			AssignRpc = "KC_DutyAssign_v1", AutoRpc = "KC_DutyAuto_v1", PaidRpc = "KC_DutyPaid_v1", SettleRpc = "KC_DutySettle_v1";
		private static readonly Dictionary<ZDOID, Grant> workers = new Dictionary<ZDOID, Grant>();
		private static readonly Dictionary<ZDOID, Grant> patients = new Dictionary<ZDOID, Grant>();
		private static readonly Dictionary<long, Grant> tickets = new Dictionary<long, Grant>();

		private sealed class Plan
		{
			internal ZDOID Worker, Target;
			internal long Actor, Patient, Generation, Ticket, Until;
			internal int Rank;
			internal bool Walking => Until > Loyalty.Now && Until - Loyalty.Now <= RevivalDutyRules.OrderSeconds;
			internal ZPackage Write()
			{
				var packet = new ZPackage();
				packet.Write(Worker); packet.Write(Target); packet.Write(Actor); packet.Write(Patient);
				packet.Write(Generation); packet.Write(Ticket); packet.Write(Until); packet.Write(Rank);
				return packet;
			}
			internal static Plan Read(ZPackage packet)
			{
				if (packet == null || packet.Size() != 68) return null;
				var plan = new Plan
				{
					Worker = packet.ReadZDOID(), Target = packet.ReadZDOID(), Actor = packet.ReadLong(), Patient = packet.ReadLong(),
					Generation = packet.ReadLong(), Ticket = packet.ReadLong(), Until = packet.ReadLong(), Rank = packet.ReadInt()
				};
				return plan.Worker != ZDOID.None && plan.Target != ZDOID.None && plan.Worker != plan.Target
					&& plan.Actor != 0L && plan.Generation > 0L && plan.Ticket > 0L && plan.Rank is > 0 and <= RevivalDutyRules.MaxRank ? plan : null;
			}
		}

		private sealed class Grant
		{
			internal Plan Plan;
			internal long PatientPeer, Ready;
			internal bool? Success;
			internal bool Recovered;
		}

		internal static void Register(ZRoutedRpc rpc)
		{
			workers.Clear(); patients.Clear(); tickets.Clear();
			rpc.Register<ZDOID, int>(SettingsRpc, ReceiveSettings);
			rpc.Register<ZDOID, long, int>(SettingsApplyRpc, ApplySettings);
			rpc.Register<ZPackage>(AssignRpc, Assign);
			rpc.Register<ZDOID, ZDOID>(AutoRpc, ReceiveAuto);
			rpc.Register<ZDOID, long>(PaidRpc, ReceivePaid);
			rpc.Register<ZDOID, long, bool, long>(SettleRpc, Settle);
		}

		private static long HostPeer => CompanionNetwork.IsHost ? ZNet.GetUID() : ZNet.instance?.GetServerPeer()?.m_uid ?? 0L;
		private static bool FromHost(long sender) => sender != 0L && sender == HostPeer;
		private static void SendHost(string rpc, params object[] args)
		{
			long host = HostPeer;
			if (host != 0L) ZRoutedRpc.instance.InvokeRoutedRPC(host, rpc, args);
		}

		internal static void SetOptions(ZDOID id, RevivalTargets mode, bool automatic)
			=> SendHost(SettingsRpc, id, RevivalDutyRules.VersionedBit | (int)mode | (automatic ? RevivalDutyRules.AutomaticBit : 0));

		private static ZDO AtPeer(long sender)
		{
			if (sender == ZNet.GetUID()) return GameAccess.Data(Player.m_localPlayer);
			if (ZNet.instance.GetPeer(sender) is not ZNetPeer peer || !peer.IsReady()) return null;
			var player = ZDOMan.instance.GetZDO(peer.m_characterID);
			return player?.GetOwner() == sender ? player : null;
		}

		private static ZDO Online(long actor)
		{
			var player = Specializations.PlayerRecord(actor);
			return player != null && actor != 0L && AtPeer(player.GetOwner()) == player ? player : null;
		}

		private static void ReceiveSettings(long sender, ZDOID id, int flags)
		{
			if (!CompanionNetwork.IsHost || !CompanionNetwork.CanUseAbilities || flags is < 32 or > 63) return;
			var player = AtPeer(sender);
			long actor = GameAccess.PlayerId(player);
			var worker = ZDOMan.instance.GetZDO(id);
			if (actor == 0L || player.GetBool(ZDOVars.s_dead, false) || worker == null || worker.GetOwner() == 0L
				|| worker.GetLong(CompanionState.OwnerKey, 0L) != actor || !WardenCargo.CanView(worker, actor)
				|| CompanionFading.Blocking(worker) || CompanionAbilities.Rank(player, CompanionAbility.RevivalDuty) == 0
				|| !Within(player, worker, CompanionNetwork.CommandRangeFor(Leadership.Level(player), worker, actor) * Warden.Support(actor))) return;
			ZRoutedRpc.instance.InvokeRoutedRPC(worker.GetOwner(), SettingsApplyRpc, id, actor, flags);
		}

		private static void ApplySettings(long sender, ZDOID id, long actor, int flags)
		{
			if (!FromHost(sender)) return;
			var worker = ZDOMan.instance.GetZDO(id);
			if (worker?.IsOwner() != true || worker.GetLong(CompanionState.OwnerKey, 0L) != actor || !GameAccess.Tamed(worker)) return;
			worker.Set(SettingsKey, flags);
			ZDOMan.instance.ForceSendZDO(id);
		}

		internal static string Dispatch(ZDO player, ZDOID aimed, ZDOID worker, ZDOID[] selected)
		{
			long actor = GameAccess.PlayerId(player);
			if (actor == 0L || GameAccess.Objects is not { } world) return "No eligible Warden follower";
			var target = ZDOMan.instance.GetZDO(aimed);
			if (aimed != ZDOID.None && target == null) return "The downed target is unavailable";
			ZDO bestWorker = null, bestPatient = null;
			float best = float.PositiveInfinity;
			foreach (var data in RosterIndex.Entries(world))
			{
				if (worker != ZDOID.None && data.m_uid != worker || selected is { Length: > 0 } && Array.IndexOf(selected, data.m_uid) < 0
					|| !Ready(player, data, actor)) continue;
				var patient = FindPatient(data, actor, target, reserve: true);
				if (patient == null) continue;
				float distance = (data.GetPosition() - patient.GetPosition()).sqrMagnitude;
				if (distance >= best) continue;
				bestWorker = data; bestPatient = patient; best = distance;
			}
			if (bestWorker == null || !Start(bestWorker, bestPatient, actor, CompanionAbilities.Rank(player, CompanionAbility.RevivalDuty)))
				return "Revival Duty needs a ready follower with a health mead and a downed target";
			return null;
		}

		private static bool Ready(ZDO player, ZDO worker, long actor)
			=> player != null && !player.GetBool(ZDOVars.s_dead, false) && CanWork(worker, actor) && worker.GetOwner() != 0L
				&& !Active(worker) && Remaining(worker) == 0L && !RecallNetwork.TargetBusy(worker.m_uid)
				&& (!workers.TryGetValue(worker.m_uid, out var grant) || grant.Success != null || !grant.Plan.Walking)
				&& Within(player, worker, CompanionNetwork.CommandRangeFor(Leadership.Level(player), worker, actor) * Warden.Support(actor)) && HasPotion(worker);

		private static bool Reserved(ZDO patient) => patients.TryGetValue(patient.m_uid, out var grant)
			&& grant.Success == null && (grant.Plan.Walking || grant.PatientPeer != 0L);

		private static bool Start(ZDO worker, ZDO target, long actor, int rank)
		{
			long generation = PatientToken(target, worker, actor, Mode(worker));
			if (generation == 0L || Reserved(target)) return false;
			var plan = new Plan
			{
				Worker = worker.m_uid, Target = target.m_uid, Actor = actor, Patient = GameAccess.PlayerId(target),
				Generation = generation, Ticket = (BitConverter.ToInt64(Guid.NewGuid().ToByteArray(), 0) & long.MaxValue) | 1L,
				Until = Loyalty.Now + RevivalDutyRules.OrderSeconds, Rank = rank
			};
			Track(plan, recovered: false);
			ZRoutedRpc.instance.InvokeRoutedRPC(worker.GetOwner(), AssignRpc, plan.Write());
			return true;
		}

		private static Grant Track(Plan plan, bool recovered)
		{
			if (workers.TryGetValue(plan.Worker, out var prior))
			{
				tickets.Remove(prior.Plan.Ticket);
				RemoveReservation(prior);
			}
			var grant = new Grant { Plan = plan, Recovered = recovered };
			tickets[plan.Ticket] = workers[plan.Worker] = patients[plan.Target] = grant;
			return grant;
		}

		private static void RemoveReservation(Grant grant)
		{
			if (patients.TryGetValue(grant.Plan.Target, out var current) && ReferenceEquals(grant, current))
				patients.Remove(grant.Plan.Target);
		}

		private static void Assign(long sender, ZPackage packet)
		{
			if (!FromHost(sender) || !CompanionNetwork.CanUseAbilities || Plan.Read(packet) is not Plan plan || !plan.Walking) return;
			var worker = ZDOMan.instance.GetZDO(plan.Worker);
			if (worker?.IsOwner() != true || !CanWork(worker, plan.Actor) || Active(worker) || Remaining(worker) > 0L) return;
			worker.Set(OrderKey, plan.Write().GetBase64());
			ZDOMan.instance.ForceSendZDO(worker.m_uid);
		}

		private static void ReceiveAuto(long sender, ZDOID workerId, ZDOID targetId)
		{
			if (!CompanionNetwork.IsHost || !CompanionNetwork.CanUseAbilities) return;
			var worker = ZDOMan.instance.GetZDO(workerId);
			if (worker == null || worker.GetOwner() != sender || !Automatic(worker) || CompanionNetwork.HasActiveAbilityOrder(worker)) return;
			long actor = Handler(worker);
			var player = Online(actor);
			var target = ZDOMan.instance.GetZDO(targetId);
			int rank = CompanionAbilities.Rank(player, CompanionAbility.RevivalDuty);
			if (rank > 0 && Within(worker, target, RevivalDutyRules.SearchRange * Warden.Support(actor))
				&& Ready(player, worker, actor)) Start(worker, target, actor, rank);
		}

		private static void ReceivePaid(long sender, ZDOID id, long ticket)
		{
			if (!CompanionNetwork.IsHost) return;
			var worker = ZDOMan.instance.GetZDO(id);
			if (worker == null || worker.GetOwner() != sender || !Paid(worker) || ReadOrder(worker) is not Plan plan
				|| plan.Ticket != ticket || plan.Patient == 0L && !CompanionFading.DutyLedgerReady) return;
			if (!tickets.TryGetValue(ticket, out var grant))
			{
				// The replicated potion and plan travel with the worker through ownership changes and saves.
				if (workers.TryGetValue(id, out var existing) && existing.Success == null) return;
				plan.Worker = id;
				grant = Track(plan, recovered: true);
			}
			if (grant.Plan.Worker != id || grant.Plan.Generation != plan.Generation || grant.Plan.Actor != plan.Actor
				|| grant.Plan.Patient != plan.Patient || grant.Plan.Target != plan.Target) return;
			if (grant.Success != null) { SendResult(worker, grant); return; }
			var player = Online(plan.Actor);
			int rank = CompanionAbilities.Rank(player, CompanionAbility.RevivalDuty);
			var patient = plan.Patient == 0L ? CompanionFading.DutyTarget(plan.Target, plan.Generation) : Online(plan.Patient);
			bool allowed = rank >= grant.Plan.Rank && CompanionNetwork.CanUseAbilities && !player.GetBool(ZDOVars.s_dead, false)
				&& CanWork(worker, plan.Actor) && Within(worker, patient, RevivalDutyRules.Reach * Warden.Support(plan.Actor) + 0.5f)
				&& PatientToken(patient, worker, plan.Actor, Mode(worker)) == plan.Generation;
			if (plan.Patient == 0L)
			{
				bool applied = patient != null && CompanionFading.DutyApplied(patient.m_uid, plan.Generation, ticket);
				Finish(worker, grant, applied || allowed && CompanionFading.TryDutyRevive(patient, plan.Actor, plan.Generation, ticket,
					(Mode(worker) & RevivalTargets.OtherCompanions) != 0));
				return;
			}
			if (PlayerResurrection.DutyApplied(patient, plan.Actor, ticket)) { Finish(worker, grant, true); return; }
			if (patient == null)
			{
				if (!grant.Recovered && grant.PatientPeer == 0L) Finish(worker, grant, false);
				return;
			}
			if (!allowed && !grant.Recovered && grant.PatientPeer == 0L) { Finish(worker, grant, false); return; }
			grant.PatientPeer = patient.GetOwner();
			PlayerResurrection.ApplyDuty(patient, plan.Generation, plan.Actor, ticket, allowed);
		}

		internal static bool PlayerApplied(long sender, long actor, long patient, long ticket, bool success)
		{
			if (!tickets.TryGetValue(ticket, out var grant) || grant.Plan.Patient == 0L) return false;
			if (sender == grant.PatientPeer && actor == grant.Plan.Actor && patient == grant.Plan.Patient && grant.Success == null
				&& ZDOMan.instance.GetZDO(grant.Plan.Worker) is ZDO worker)
				Finish(worker, grant, success);
			return true;
		}

		private static void Finish(ZDO worker, Grant grant, bool success)
		{
			grant.Success = success;
			if (success && !grant.Recovered)
			{
				Chronicle.HostActivity(grant.Plan.Actor, "warden.revivals");
				if (grant.Plan.Patient != 0L) Chronicle.HostActivity(grant.Plan.Actor, "combat.player_revivals");
			}
			grant.Ready = success ? Loyalty.Now + UnityEngine.Mathf.RoundToInt(RevivalDutyRules.Cooldown(grant.Plan.Rank) * Warden.SupportCooldown(grant.Plan.Actor) * (1f - CreatureTraining.Focus(worker))) : 0L;
			RemoveReservation(grant);
			if (success) CompanionNetwork.AwardAbilityExperience(grant.Plan.Actor, CompanionKind.Enemy, specialty: Subclass.Quartermaster);
			SendResult(worker, grant);
		}

		private static void SendResult(ZDO worker, Grant grant)
		{
			if (worker.GetOwner() != 0L)
				ZRoutedRpc.instance.InvokeRoutedRPC(worker.GetOwner(), SettleRpc, worker.m_uid, grant.Plan.Ticket, grant.Success == true, grant.Ready);
		}

		private static void Settle(long sender, ZDOID id, long ticket, bool success, long ready)
		{
			if (!FromHost(sender)) return;
			var worker = ZDOMan.instance.GetZDO(id);
			if (worker?.IsOwner() != true || worker.GetLong(ReceiptKey, 0L) == ticket
				|| ReadOrder(worker) is not Plan plan || plan.Ticket != ticket || !Paid(worker)) return;
			if (success) { if(plan.Patient==0) CreatureHistory.Add(worker,CreatureHistory.Angels,1); worker.Set(ReadyKey, ready); CreatureTraining.PracticeCooldown(worker); }
			else if (WardenCargo.DecodeItem(worker.GetString(EscrowKey, "")) is not ItemDrop.ItemData item || !RefundPotion(worker, item)) return;
			worker.Set(ReceiptKey, ticket);
			worker.Set(EscrowKey, "");
			worker.Set(OrderKey, "");
			ZDOMan.instance.ForceSendZDO(id);
		}
	}
}
