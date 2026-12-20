using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class Chronicle
	{
		private const string SaveKey = "KC.Chronicle", IdentityKey = "KC.Chronicle.Origin", WorldKey = "KC.Chronicle.World";
		private const string ReceiptRpc = "KC_ChronicleReceipt_v1", EvidenceRpc = "KC_ChronicleEvidence_v1";
		private static readonly ConditionalWeakTable<Player, Session> sessions = new();
		private static readonly List<(ZDOID Id, long Actor, ChronicleFact Fact, float Until)> evidence = new();
		private sealed class Session
		{
			internal ChronicleRecord Record;
			internal HallArchive Archive;
			internal bool HallLoaded;
			internal ChronicleCollection Collection;
			internal ChronicleSources Sources;
		}
		internal static bool Enabled => Plugin.Settings?.ChronicleEnabled.Value == true;
		internal static ChronicleRecord Record(Player player)
		{
			if (!Enabled || !player || player != Player.m_localPlayer || player.GetPlayerID() == 0) return null;
			return sessions.GetValue(player, Load).Record;
		}
		private static Session Load(Player player)
		{
			var record = player.m_customData.TryGetValue(SaveKey, out var raw)
				? ChronicleRecord.Decode(raw) : new ChronicleRecord(DateTime.UtcNow.Ticks);
			if (record != null)
				for (int branch = 0; branch < ChronicleRecord.Classes; branch++)
					record.Progress(branch, 0, 0, SoulEssence.Purchased(player, branch));
			if (record == null) Plugin.Log.LogWarning("Chronicle data is unreadable or uses a newer schema. Preserving the character's original field.");
			return new Session { Record = record };
		}
		internal static ChronicleSnapshot Snapshot(Player player) => player && sessions.TryGetValue(player, out var session) ? session.Record?.Snapshot : null;
		internal static ChronicleCollection Collection(Player player)
		{
			if (!player || !sessions.TryGetValue(player, out var session) || session.Record == null) return null;
			var snapshot = session.Record.Snapshot;
			var sources = CurrentSources();
			if (session.Collection == null || session.Collection.Revision != snapshot.Revision || session.Sources != sources)
			{
				session.Collection = session.Record.Milestones.View(snapshot, t => ChronicleMetrics.Available(t.Metric, sources));
				session.Sources = sources;
			}
			return session.Collection;
		}
		internal static ChronicleUnlock[] DrainUnlocks(Player player, bool show = true)
		{
			if (!player || !sessions.TryGetValue(player, out var session) || session.Record == null) return Array.Empty<ChronicleUnlock>();
			var newTiers = session.Record.Milestones.Drain();
			return show ? newTiers : Array.Empty<ChronicleUnlock>();
		}

		internal static bool EliteProvider => (OriginRuntime.Installed & OriginSources.Elites) != 0;
		internal static bool RemoteRecording, RemoteElite;
		internal static ChronicleSources CurrentSources()
		{
			if (!Enabled || !CompanionNetwork.IsReady) return 0;
			var flags = ChronicleSources.Recording;
			if(!CompanionNetwork.IsHost || ZNet.instance!=null && ZNet.instance.GetPeers().Count>0) flags|=ChronicleSources.Multiplayer;
			if (CompanionNetwork.IsHost || RemoteRecording) flags |= ChronicleSources.Host;
			if (CompanionNetwork.IsHost ? EliteProvider : RemoteElite) flags |= ChronicleSources.Elites;
			if (CompanionNetwork.ClaimingAllowed) flags |= ChronicleSources.Claims;
			if (CompanionNetwork.TracksSummons) flags |= ChronicleSources.Summons;
			if (CompanionNetwork.SpecializationEnabled) flags |= ChronicleSources.Classes;
			if (ConstructFeature.Enabled && ConstructFeature.Available) flags |= ChronicleSources.Constructs;
			if (CompanionNetwork.CanUseAbilities) flags |= ChronicleSources.Abilities;
			if (CompanionNetwork.LoyaltyRules?.Enabled == true) flags |= ChronicleSources.Care;
			if (CompanionFading.Enabled) flags |= ChronicleSources.Revival;
			var training=CreatureTraining.Settings;
			if(training.Enabled && training.Levels) flags|=ChronicleSources.Training;
			if(training.Enabled && training.Natural) flags|=ChronicleSources.Natural;
			if(training.NaturalCap>=100) flags|=ChronicleSources.Cap100;
			if(CompanionCare.Enabled) flags|=ChronicleSources.Episodes;
			if (SoulEssence.ChronicleRecovery) flags |= ChronicleSources.Recovery;
			return flags;
		}
		internal static void Install(Harmony harmony)
		{
			foreach (string id in ChronicleCatalog.Errors) Plugin.Log.LogWarning("Invalid Chronicle track: " + id);
			var save = AccessTools.DeclaredMethod(typeof(Player), nameof(Player.Save), new[] { typeof(ZPackage) });
			harmony.Patch(save, prefix: new HarmonyMethod(typeof(Chronicle), nameof(BeforeSave)));
			harmony.Patch(AccessTools.DeclaredMethod(typeof(Player), nameof(Player.Load), new[] { typeof(ZPackage) }),
				postfix: new HarmonyMethod(typeof(Chronicle), nameof(AfterLoad)));
			var loaded=AccessTools.DeclaredMethod(typeof(ZDO),"Load");
			if(loaded!=null) harmony.Patch(loaded,postfix:new HarmonyMethod(typeof(Chronicle),nameof(PinLoadedOrigin)));
			CompanionBond.ReachedMaximum = (data, actor) => { CreatureHistory.PartnerReached(data,actor); Witness(data, actor, ChronicleFact.MaxBond); };
		}
		private static void AfterLoad(Player __instance) => sessions.Remove(__instance);
		internal static bool SaveWithdrawal(Player player,ChronicleRecord record,long world,bool dust,int amount,long expectedSpent)
		{
			var profile=Game.instance?.GetPlayerProfile();
			if(profile==null || profile.GetPlayerID()!=player.GetPlayerID() || Record(player)!=record) return false;
			string previous=record.Encode();
			if(!record.Reserve(world,dust,amount,expectedSpent)) return false;
			try
			{
				player.m_customData[SaveKey]=record.Encode();
				record.Saved();
				profile.SavePlayerData(player);
				if(profile.Save()) return true;
			}
			catch(Exception error) { Plugin.ReportFault("Medal bank profile save",error); }
			player.m_customData[SaveKey]=previous;
			var session=sessions.GetValue(player,Load);
			session.Record=ChronicleRecord.Decode(previous);
			session.Collection=null;
			profile.SavePlayerData(player);
			return false;
		}
		private static void BeforeSave(Player __instance)
		{
			SaveHall(__instance);
			if (!sessions.TryGetValue(__instance, out var session) || session.Record?.Dirty != true) return;
			try
			{
				__instance.m_customData[SaveKey] = session.Record.Encode();
				session.Record.Saved();
			}
			catch (Exception error) { Plugin.ReportFault("Chronicle save", error); }
		}
		internal static void Experience(Player player, int branch, float amount) => Record(player)?.Experience(branch, amount);
		internal static void Progress(Player player, int branch, int best, int practice, bool quiet = false) => Record(player)?.Progress(branch, best, practice, quiet: quiet);
		internal static void Purchases(Player player, int branch, int count) => Record(player)?.Progress(branch, 0, 0, count);

		// The modern world reader assigns a transient ID from ZDOID.m_loadID.
		// Persist the origin before the object is distributed to simulation peers.
		private static long loadedNamespace=BitConverter.ToInt64(Guid.NewGuid().ToByteArray(),0);
		private static void PinLoadedOrigin(ZDO __instance)
		{
			if(!Enabled || (__instance.GetLong(CompanionState.OwnerKey)==0 && __instance.GetLong(Construct.CreatorKey)==0) || __instance.GetZDOID(IdentityKey)!=ZDOID.None) return;
			__instance.Set(IdentityKey,new ZDOID(loadedNamespace,__instance.m_uid.ID));
		}
		internal static void PinOrigin(ZDO data)
		{
			if (Enabled) PinBodyIdentity(data);
		}
		internal static void PinBodyIdentity(ZDO data)
		{
			if(data==null || data.m_uid==ZDOID.None || data.GetZDOID(IdentityKey)!=ZDOID.None) return;
			if(data.IsOwner() || CompanionNetwork.IsHost && data.GetOwner()==0) data.Set(IdentityKey,Unpinned(data));
		}
		// A previously wild creature may be claimed after the disk load hook.
		// Use the same session namespace on every peer until the owner replicates the pin.
		private static ZDOID Unpinned(ZDO data)
		{
			if(data.m_uid.UserID!=1 || !ZNet.instance) return data.m_uid;
			long host=CompanionNetwork.IsHost?ZNet.GetUID():ZNet.instance.GetServerPeer()?.m_uid??0;
			return new ZDOID(host==0?loadedNamespace:~host,data.m_uid.ID);
		}
		internal static ZDOID Identity(ZDO data)
		{
			var original = data.GetZDOID(IdentityKey);
			return original == ZDOID.None ? Unpinned(data) : original;
		}
		private static long World(ZDO data) => data.GetLong(WorldKey, ZNet.instance.GetWorldUID());
		internal static void Grow(ZDO source, ZDO adult)
		{
			if (source == null || adult?.IsOwner() != true || ZNet.instance == null) return;
			adult.Set(IdentityKey, Identity(source));
			adult.Set(WorldKey, World(source));
		}
		internal static void KeepKitIdentity(ZDO data, ItemDrop.ItemData kit)
		{
			var id = Identity(data);
			kit.m_customData[IdentityKey] = FormattableString.Invariant($"{World(data)}/{id.UserID}/{id.ID}");
		}
		internal static void Animated(long actor, ZDO data, ItemDrop.ItemData kit)
		{
			if (kit.m_customData.TryGetValue(IdentityKey, out var saved))
			{
				var parts = saved.Split('/');
				if (parts.Length == 3 && long.TryParse(parts[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out long world)
					&& long.TryParse(parts[1], NumberStyles.Integer, CultureInfo.InvariantCulture, out long user)
					&& uint.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out uint serial) && world != 0 && (user != 0 || serial != 0))
				{
					data.Set(IdentityKey, new ZDOID(user, serial)); data.Set(WorldKey, world);
					Credit(actor, data, ChronicleFact.Owned);
					HallUpdate(data,actor,HallStatus.LastKnown);
				}
				return;
			}
			// Recovered kits in older saves already carry this key, even without training.
			if (!kit.m_customData.ContainsKey(Construct.PaidTrainingKey)) Credit(actor, data, ChronicleFact.Animated);
		}
		internal static void Confirm(ZDO data, CompanionState before, CompanionState after)
		{
			if (!Enabled) return;
			if(after.Owner!=0) PinOrigin(data);
			if (before.IsSummon && after.IsSummon && before.Owner != 0 && before.Owner != after.Owner
				&& before.Borrower == after.Owner && after.Owner != 0 && after.Borrower == 0)
				HostActivity(before.Owner, "deed.summon_transfer");
			if(before.Owner!=after.Owner || before.Borrower!=after.Borrower)
			{
				if(before.Owner!=0 && before.Owner!=after.Owner) HallUpdate(data,before.Owner,HallStatus.Former);
				if(after.Owner!=0)
				{
					var h=CaptureHall(data,after.Owner,after.Borrower!=0?HallStatus.Loaned:HallStatus.LastKnown);
					if(h!=null && before.Owner!=after.Owner)
					{
						h.Acquired=h.Observed;
						h.Transferred=before.Owner!=0;
					}
					PublishHall(after.Owner,h);
				}
			}
			if(before.Owner!=0 && before.Borrower!=0 && before.Owner!=before.Borrower && after.Borrower!=before.Borrower)
				EndLoan(data,before.Owner,before.Borrower,after.Owner);
			if (after.IsSummon && before.AwaitingSlot && !after.AwaitingSlot) Credit(after.Owner, data, ChronicleFact.Summoned);
			else if (after.Owner != 0 && after.Owner != before.Owner)
				Credit(after.Owner, data, before.Owner == 0 ? ChronicleFact.Claimed : ChronicleFact.Owned);
			if (after.Borrower != 0 && after.Borrower != before.Borrower) Credit(after.Borrower, data, ChronicleFact.Borrowed);
		}
		internal static void Register(ZRoutedRpc rpc)
		{
			Discoveries.Register(rpc);
			rpc.Register<ZPackage>(HallRpc,ReceiveHall);
			rpc.Register<long>(HallAck,AcknowledgeHall);
			rpc.Register<ZPackage>(ReceiptRpc, Receive);
			rpc.Register<ZPackage>(TotalsRpc, ReceiveTotals);
			rpc.Register<long, long>(AckRpc, ReceiveAck);
			rpc.Register<ZDOID, long, int>(EvidenceRpc, ReceiveEvidence);
		}
		// A simulation owner reports a transition. The host checks the replicated state
		// itself before it identifies the recipient and issues the typed receipt.
		internal static void Witness(ZDO data, long actor, ChronicleFact fact)
		{
			if (!Enabled || actor == 0 || data?.IsOwner() != true || ZRoutedRpc.instance == null) return;
			try
			{
				if (CompanionNetwork.IsHost) CheckEvidence(data, actor, fact);
				else if (ZNet.instance.GetServerPeer() is ZNetPeer host)
				{
					ZDOMan.instance.ForceSendZDO(data.m_uid);
					ZRoutedRpc.instance.InvokeRoutedRPC(host.m_uid, EvidenceRpc, data.m_uid, actor, (int)fact);
				}
			}
			catch (Exception error) { Plugin.ReportFault("Chronicle witness", error); }
		}
		private static void ReceiveEvidence(long sender, ZDOID id, long actor, int raw)
		{
			if (!Enabled || !CompanionNetwork.IsHost || actor == 0 || raw != (int)ChronicleFact.Tamed && raw != (int)ChronicleFact.MaxBond && raw != (int)ChronicleFact.Owned && raw != (int)ChronicleFact.MaxTrust) return;
			var data = ZDOMan.instance?.GetZDO(id);
			if (data == null || data.GetOwner() != sender || ZNet.instance.GetPeer(sender) == null) return;
			CheckEvidence(data, actor, (ChronicleFact)raw);
		}
		private static void CheckEvidence(ZDO data, long actor, ChronicleFact fact)
		{
			var id = data.m_uid;
			if (Verify(data, actor, fact) || evidence.Count >= 128) return;
			foreach (var pending in evidence) if (pending.Id == id && pending.Actor == actor && pending.Fact == fact) return;
			evidence.Add((id, actor, fact, Time.unscaledTime + 5f));
		}
		internal static void RetryEvidence()
		{
			FlushTotals();
			for (int i = evidence.Count - 1; i >= 0; i--)
			{
				var item = evidence[i];
				if (!Enabled || Time.unscaledTime >= item.Until || Verify(ZDOMan.instance.GetZDO(item.Id), item.Actor, item.Fact)) evidence.RemoveAt(i);
			}
		}
		internal static void Reset() { loadedNamespace=BitConverter.ToInt64(Guid.NewGuid().ToByteArray(),0); changedHistories.Clear(); hallBodies.Clear(); hallSeen.Clear(); hallSent.Clear(); journeys.Clear(); evidence.Clear(); pendingActors.Clear(); removeActors.Clear(); sent = new(); nextFlush = 0; RemoteRecording = RemoteElite = false; }
		private static bool Verify(ZDO data, long actor, ChronicleFact fact)
		{
			if (data == null || !GameAccess.Tamed(data)) return false;
			if (fact == ChronicleFact.MaxBond)
			{
				var state=CompanionState.Read(data,false);
				if (!CompanionBond.IsPartner(state, actor) || CompanionBond.Value(data, actor) < 100f) return false;
				RememberMaximum(data,actor,state);
				ShareBeloved(data);
			}
			else if (fact == ChronicleFact.MaxTrust)
			{
				if (data.GetLong(CompanionState.OwnerKey) != actor || Loyalty.ProgressionValue(data) < 100f) return false;
			}
			else if (fact == ChronicleFact.Owned)
			{
				if (TamedProgression.Origin(data) != DomesticOrigin.Offspring || data.GetLong(CompanionState.OwnerKey) != actor) return false;
			}
			else if (fact != ChronicleFact.Tamed || TamedProgression.Origin(data) != DomesticOrigin.Tamed || TamingExperience.Feeder(data) != actor) return false;
			Credit(actor, data, fact);
			return true;
		}
		internal static void TrainingFact(ZDO data,long actor,ChronicleFact fact)
		{
			if(!Enabled || data==null || actor==0) return;
			if(CompanionNetwork.IsHost) Credit(actor,data,fact);
			else if(Player.m_localPlayer is Player player && player.GetPlayerID()==actor)
			{
				var id=Identity(data);
				Record(player)?.Observe(World(data),id.UserID,id.ID,0,fact);
			}
		}
		internal static void Credit(long actor, ZDO data, ChronicleFact fact)
		{
			if (!Enabled || actor == 0 || data == null || !CompanionNetwork.IsHost) return;
			var prefab = GameAccess.Prefab(data);
			var growth = prefab ? prefab.GetComponent<Growup>() : null;
			int species = growth && growth.m_grownPrefab ? TamedProgression.PrefabName(growth.m_grownPrefab).GetStableHashCode() : data.GetPrefab();
			Send(actor, World(data), Identity(data), species, fact);
		}
		internal static void Terminal(long actor, ZDOID id, ChronicleFact fact)
		{
			if (Enabled && CompanionNetwork.IsHost && actor != 0 && id != ZDOID.None)
				Send(actor, ZNet.instance.GetWorldUID(), id, 0, fact);
		}
		private static void Send(long actor, long world, ZDOID id, int species, ChronicleFact fact)
		{
			// A disconnected recipient or transport failure must not interrupt the gameplay commit.
			try { Deliver(actor, world, id, species, fact); }
			catch (Exception error) { Plugin.ReportFault("Chronicle receipt", error); }
		}
		private static void Deliver(long actor, long world, ZDOID id, int species, ChronicleFact fact)
		{
			var local = Player.m_localPlayer;
			if (local && local.GetPlayerID() == actor) Record(local)?.Observe(world, id.UserID, id.ID, species, fact);
			else
			{
				var player = Specializations.PlayerRecord(actor);
				if (player == null || GameAccess.PlayerId(player) != actor || ZNet.instance.GetPeer(player.GetOwner()) is not ZNetPeer peer
					|| !peer.IsReady() || peer.m_characterID != player.m_uid) return;
				var packet = new ZPackage();
				packet.Write(ZNet.instance.GetWorldUID()); packet.Write(actor); packet.Write(world); packet.Write(id); packet.Write(species); packet.Write((int)fact);
				ZRoutedRpc.instance.InvokeRoutedRPC(peer.m_uid, ReceiptRpc, packet);
			}
		}
		private static void Receive(long sender, ZPackage packet)
		{
			if (!Enabled || CompanionNetwork.IsHost || ZNet.instance.GetServerPeer()?.m_uid != sender || packet.Size() != 44) return;
			var player = Player.m_localPlayer;
			if (!player || packet.ReadLong() != ZNet.instance.GetWorldUID() || packet.ReadLong() != player.GetPlayerID()) return;
			long world = packet.ReadLong();
			var id = packet.ReadZDOID();
			int species = packet.ReadInt(), fact = packet.ReadInt();
			if ((uint)fact <= (int)ChronicleFact.BondedStudent) Record(player)?.Observe(world, id.UserID, id.ID, species, (ChronicleFact)fact);
		}
		internal static void Loss(Player player, CompanionLoss.Notice loss)
		{
			var record = Record(player);
			if (record != null && loss.When >= record.Since)
				record.Observe(ZNet.instance.GetWorldUID(), loss.Id.UserID, loss.Id.ID, 0, ChronicleFact.Loss);
		}
		internal static void Reclaimed(Player player, ZDO data)
		{
			if (!Enabled || data?.IsOwner() != true || Construct.State(data).Owner != player.GetPlayerID()) return;
			var id = Identity(data);
			AcceptHall(player,CaptureHall(data,player.GetPlayerID(),HallStatus.Reclaimed));
			Record(player)?.Observe(World(data), id.UserID, id.ID, 0, ChronicleFact.Reclaimed);
		}
	}
}
