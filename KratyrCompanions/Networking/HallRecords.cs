using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class Chronicle
	{
		private const string HallKey="KC.Hall", HallRpc="KC_Hall_v1", HallAck="KC_HallAck_v1";
		private const string Outbox="KC.Hall.Queue.1", Sequence="KC.Hall.Sequence", Farewell="KC.Hall.Farewell";
		private static readonly Dictionary<long,(long Sequence,float Retry)> hallSent=new();
		private static readonly Dictionary<ZDOID,long> hallSeen=new();
		private static readonly Dictionary<(long,long,uint),WeakReference<Character>> hallBodies=new();
		internal static Character AvailableBody(HallSnapshot h,Player player)
		{
			if(!player || h.Status is not (HallStatus.LastKnown or HallStatus.Loaned) ||
				!hallBodies.TryGetValue(h.Key,out var weak) || !weak.TryGetTarget(out var body) || !body || body.IsDead()) return null;
			var data=GameAccess.Data(body);
			if(data==null || CompanionFading.Blocking(data) || !ZNet.instance) return null;
			var id=Identity(data);
			if(h.Key!=(World(data),id.UserID,id.ID)) return null;
			var state=CompanionNetwork.ReadHandlingState(data);
			return !state.Lost && !state.AwaitingSlot && state.Owner==player.GetPlayerID() && (GameAccess.Tamed(data) || Construct.Valid(data))?body:null;
		}
		private static readonly HallClock hallClock=new();
		private static readonly HashSet<ZDOID> changedHistories=new();

		// Batch already committed history changes. A quiet companion costs no ticks or packets.
		internal static void HistoryChanged(ZDO data)
		{
			PinOrigin(data);
			if(!Enabled || data==null || !ZNet.instance || changedHistories.Count>=256 || !changedHistories.Add(data.m_uid)) return;
			try
			{
				if(changedHistories.Count==1) ZNet.instance.StartCoroutine(FlushHistory());
			}
			catch(Exception e){changedHistories.Clear();Plugin.ReportFault("Hall scheduling",e);}
		}
		private static System.Collections.IEnumerator FlushHistory()
		{
			yield return new WaitForSecondsRealtime(10);
			var ids=new List<ZDOID>(changedHistories);
			changedHistories.Clear();
			foreach(var id in ids)
			{
				try
				{
					var data=ZDOMan.instance?.GetZDO(id);
					if(data==null || data.GetBool(ZDOVars.s_dead) || CompanionFading.Blocking(data)) continue;
					var state=Construct.IsPrefab(data)?Construct.State(data):CompanionState.Read(data,false);
					if(state.Owner==0 || state.Lost || state.AwaitingSlot) continue;
					var status=state.Borrower!=0?HallStatus.Loaned:HallStatus.LastKnown;
					if(CompanionNetwork.IsHost) HallUpdate(data,state.Owner,status,false);
					else if(Player.m_localPlayer && Player.m_localPlayer.GetPlayerID()==state.Owner)
						AcceptHall(Player.m_localPlayer,CaptureHall(data,state.Owner,status));
				}
				catch(Exception e){Plugin.ReportFault("Hall checkpoint",e);}
			}
		}

		internal static HallArchive Hall(Player player)
		{
			if(Record(player)==null) return null;
			var session=sessions.GetValue(player,Load);
			if(!session.HallLoaded)
			{
				session.HallLoaded=true;
				session.Archive=player.m_customData.TryGetValue(HallKey,out var raw)?HallArchive.Decode(raw):new HallArchive();
				if(session.Archive!=null && raw!=null) TryConfirmedLinks(player,session,raw);
				if(session.Archive!=null)
					session.Record.ImportHonors(session.Archive);
				if(session.Archive==null) Plugin.Log.LogWarning("Preserving unreadable or newer Hall archive without changes.");
			}
			return session.Archive;
		}
		private static void TryConfirmedLinks(Player player,Session session,string raw)
		{
			try
			{
				using var sha=System.Security.Cryptography.SHA256.Create();
				string hash=BitConverter.ToString(sha.ComputeHash(System.Text.Encoding.ASCII.GetBytes(raw))).Replace("-","");
				string path=Path.Combine(BepInEx.Paths.ConfigPath,"KratyrCompanions","Hall-"+hash+".links");
				if(!File.Exists(path) || new FileInfo(path).Length>50000) return;
				var repaired=HallArchive.RepairCopy(raw,File.ReadAllLines(path));
				if(repaired==null) return;
				int removed=session.Archive.Count-repaired.Count;
				string backup="KC.Hall.BeforeLinks.3";
				if(!player.m_customData.ContainsKey(backup)) player.m_customData.Add(backup,raw);
				player.m_customData["KC.Hall.BeforeLastLink.3"]=raw;
				StoreHall(player,session.Archive,repaired.Encode());
				repaired.Dirty=false;repaired.Legacy=false;repaired.Schema=4;
				session.Archive=repaired;
				Plugin.Log.LogInfo("Hall linked "+removed+" confirmed aliases. Original retained.");
			}
			catch(Exception){Plugin.Log.LogWarning("Could not apply local Hall links. Original archive preserved.");}
		}
		internal static string EditHall(Player player,HallSnapshot h,bool treasure,HallHonor title,string note)
		{
			var hall=Hall(player);
			return hall==null?"Hall unavailable.":hall.Edit(h,treasure,title,note,raw=>StoreHall(player,hall,raw));
		}
		internal static void ToggleLiveTreasure(ZDOID id)
		{
			var player=Player.m_localPlayer;
			var data=ZDOMan.instance?.GetZDO(id);
			if(!player || data==null || data.GetBool(ZDOVars.s_dead)) return;
			var state=CompanionNetwork.ReadHandlingState(data);
			long actor=player.GetPlayerID();
			if(actor==0 || state.Owner!=actor || state.Lost || state.AwaitingSlot) return;
			var h=CaptureHall(data,actor,CompanionFading.Blocking(data)?HallStatus.Fading:state.Borrower!=0?HallStatus.Loaned:HallStatus.LastKnown);
			if(h==null) return;
			var e=Hall(player)?.Find(h.Key);
			bool treasure=e?.Treasured!=true;
			string error=EditHall(player,h,treasure,e?.Title??0,e?.Tribute??"");
			player.Message(MessageHud.MessageType.Center,error??(treasure?"Treasured in your Hall":"Removed from Treasured"));
		}
		internal static HallArchive.Entry LiveEntry(Player player,ZDO data)
		{
			var id=Identity(data);
			return Hall(player)?.Find((World(data),id.UserID,id.ID));
		}
		private static void StoreHall(Player player,HallArchive hall,string raw)
		{
			string backup="KC.Hall.Backup."+hall.Schema;
			var data=player.m_customData;
			if(hall.Legacy && !data.ContainsKey(backup)) data.Add(backup,data[HallKey]);
			data[HallKey]=raw;
			hall.Legacy=false; hall.Schema=4;
		}
		internal static bool LinkHall(Player player,HallArchive.Entry a,HallArchive.Entry b)
		{
			var hall=Hall(player);
			if(hall==null || hall.Find(a.History.Key)!=a || hall.Find(b.History.Key)!=b) return false;
			if(AvailableBody(a.History,player) && AvailableBody(b.History,player)) return false;
			try
			{
				string original=hall.Encode();
				var copy=HallArchive.Decode(original);
				if(copy==null || !copy.Link(copy.Find(a.History.Key),copy.Find(b.History.Key))) return false;
				var data=player.m_customData;
				const string first="KC.Hall.BeforeLinks.3",last="KC.Hall.BeforeLastLink.3";
				if(!data.ContainsKey(first)) data.Add(first,original);
				data[last]=original;
				StoreHall(player,hall,copy.Encode());
				copy.Dirty=false;
				sessions.GetValue(player,Load).Archive=copy;
				Record(player)?.ImportHonors(copy);
				return true;
			}
			catch(Exception){ return false; }
		}
		private static void SaveHall(Player player)
		{
			if(!sessions.TryGetValue(player,out var session) || session.Archive?.Dirty!=true) return;
			try
			{
				StoreHall(player,session.Archive,session.Archive.Encode());
				session.Archive.Dirty=false;
			}
			catch(Exception e){ Plugin.ReportFault("Hall save",e); }
		}
		internal static HallSnapshot BorrowerMemorial(ZDO data,long owner,out long borrower)
		{
			borrower=0;
			if(!Enabled || !CompanionNetwork.IsHost || owner==0) return null;
			var state=CompanionNetwork.ReadHandlingState(data);
			if(state.Owner!=owner || state.Borrower==0 || state.Borrower==owner) return null;
			borrower=state.Borrower;
			return CaptureHall(data,borrower,HallStatus.Fallen);
		}
		internal static HallSnapshot CaptureHall(ZDO data,long actor,HallStatus status)
		{
			if(!Enabled || actor==0 || data==null || !ZNet.instance) return null;
			try
			{
				var id=Identity(data);
				long world=World(data);
				if(id==ZDOID.None || world==0) return null;
				bool kit=Construct.IsPrefab(data), summon=!kit && GameAccess.IsSummon(data);
				var prefab=GameAccess.Prefab(data);
				var h=new HallSnapshot {
					Key=(world,id.UserID,id.ID),Observed=hallClock.Stamp(DateTime.UtcNow.Ticks),Status=status,Summon=summon,
					Name=kit?Construct.DisplayName(data):CompanionNetwork.RosterName(data),
					Species=prefab?TamedProgression.PrefabName(prefab):"#"+data.GetPrefab(),
					Origin=kit?"Constructed":summon?"Summon":TamedProgression.Origin(data).ToString(),
					Branch=(int)(kit?CompanionKind.Construct:Specializations.Classify(data)),
					Stars=Math.Max(0,(kit?Construct.TrainedLevel(data):data.GetInt(ZDOVars.s_level,1))-1),
					Born=data.GetLong(CreatureHistory.Born),FirstKill=data.GetLong(CreatureHistory.FirstKill),
					FirstAssist=data.GetLong(CreatureHistory.FirstAssist),FirstBirth=data.GetLong(CreatureHistory.FirstBirth),
					Revivals=data.GetInt(CreatureHistory.Revivals,-1),Bond=CompanionBond.Value(data,actor),
					Trust=kit?Construct.Trust:Loyalty.StoredTrust(data),
					Reliability=kit?Construct.Reliability:Loyalty.DisplayReliability(data)??-1
				};
				if(hallBodies.Count<4096 && GameAccess.Instance(data.m_uid) is GameObject obj && obj && obj.TryGetComponent<Character>(out var body))
					hallBodies[h.Key]=new WeakReference<Character>(body);
				CreatureHistory.ReadHonors(data,h,actor);
				if(h.Name==null) h.Name="";
				if(h.Name.Length>120) h.Name=h.Name.Substring(0,120);
				if(h.Species.Length>160) h.Species=h.Species.Substring(0,160);
				h[HallStat.BossKills]=data.GetInt(CreatureHistory.BossKills,-1);
				h[HallStat.BossAssists]=data.GetInt(CreatureHistory.BossAssists,-1);
				h[HallStat.Offspring]=data.GetInt(CreatureHistory.Children,-1);
				if(CreatureTraining.HasHistory(data) && CreatureTraining.Read(data) is CreatureTrainingRecord r)
				{
					h[HallStat.Kills]=r.Kills; h.Assists=r.Assists; h.Encounters=r.Bosses;
					h[HallStat.Level]=r.Level; h[HallStat.TrainingXP]=r.TotalTrainingXP(CreatureTraining.Settings.LevelCurve);
					h[HallStat.Metres]=r.Travel;
				}
				if(CompanionNetwork.IsHost)
				{
					journeys.TryGetValue(actor,out var journal);
					if(journal==null && SoulEssence.Wallet(actor,false) is ZDO wallet) journal=new Journal{Wallet=wallet};
					var service=journal?.Entry(data,false);
					if(service!=null && service.Tag=="KC.Travel.1."+world+"."+id.UserID+"."+id.ID)
						h[HallStat.Seconds]=service.Seconds;
				}
				if(status==HallStatus.Fallen)
				{
					h.DeathEvent=h.Observed;
					SealDetails(data,h,actor,null);
				}
				return h;
			}
			catch(Exception e){Plugin.ReportFault("Hall history",e);return null;}
		}
		private const string StagedFacts="KC.Hall.BeforeFade.1",StagedTime="KC.Hall.BeforeFade.Time";
		internal static void StageFading(ZDO ledger,ZDO data)
		{
			if(!Enabled || ledger==null) return;
			try
			{
				var obj=GameAccess.Instance(data.m_uid);
				// Exclude viewer-specific bonuses from the shared candidate.
				var prior=HallFacts.Read(data,obj?obj.GetComponent<Character>():null,0);
				ledger.Set(StagedFacts,prior.Pack());ledger.Set(StagedTime,DateTime.UtcNow.Ticks);
			}
			catch(Exception){Plugin.Log.LogWarning("Hall fading details unavailable.");}
		}
		internal static void ClearFading(ZDO ledger)
		{
			if(ledger!=null){ledger.Set(StagedFacts,"");ledger.Set(StagedTime,0L);}
		}
		internal static void SealDetails(ZDO data,HallSnapshot h,long actor,ZDO ledger,string outcome=null)
		{
			if(h==null) return;
			try
			{
				var obj=GameAccess.Instance(data.m_uid);
				var final=HallFacts.Read(data,obj?obj.GetComponent<Character>():null,actor);
				MemorialLoss.Seal(final,data,outcome);
				if(ledger!=null) final.IncludeEarlier(HallFacts.Restore(ledger.GetString(StagedFacts,"")),ledger.GetLong(StagedTime));
				var packed=final.Pack();
				if(packed.Length>0){h.Details=packed;h.Sampled=h.Observed;}
			}
			catch(Exception){ Plugin.Log.LogWarning("Detailed Hall profile unavailable. Keeping verified summary."); }
		}
		// Called only from a roster enumeration already needed by the host.
		internal static void HallBaseline(ZDO data,long owner,long borrower)
		{
			if(!Enabled || !CompanionNetwork.IsHost || owner==0 || hallSeen.Count>=4096 ||
				hallSeen.TryGetValue(data.m_uid,out long known) && known==owner) return;
			if(data.GetBool(ZDOVars.s_dead) || CompanionFading.Blocking(data)) return;
			PinOrigin(data);
			hallSeen[data.m_uid]=owner;
			ShareBeloved(data);
			HallUpdate(data,owner,borrower!=0?HallStatus.Loaned:HallStatus.LastKnown,false);
		}
		internal static void HallUpdate(ZDO data,long actor,HallStatus status,bool durable=true)
		{
			if(Enabled && CompanionNetwork.IsHost) PublishHall(actor,CaptureHall(data,actor,status),durable);
		}
		private static string PackHall(HallSnapshot h)
		{
			using var buffer=new MemoryStream();
			using(var w=new BinaryWriter(buffer)){h.Write(w); h.WriteProfile(w); if(h.BelovedReceipt) w.Write(true);}
			return Convert.ToBase64String(buffer.ToArray());
		}
		private static HallSnapshot UnpackHall(string text)
		{
			using var r=new BinaryReader(new MemoryStream(Convert.FromBase64String(text)));
			var h=HallSnapshot.Read(r);
			if(r.BaseStream.Position<r.BaseStream.Length) h.ReadProfile(r);
			if(r.BaseStream.Position<r.BaseStream.Length) h.BelovedReceipt=r.ReadBoolean();
			return h;
		}
		internal static void StageFarewell(ZDO ledger,ZDO data,long actor,bool recall)
		{
			try
			{
				var h=CaptureHall(data,actor,recall?HallStatus.Recalled:HallStatus.Subsumed);
				if(h?.Significant==true) ledger.Set(Farewell,PackHall(h));
			}
			catch(Exception e){Plugin.ReportFault("Hall farewell",e);}
		}
		internal static void CommitFarewell(ZDO ledger,long actor)
		{
			try
			{
				string raw=ledger.GetString(Farewell,"");
				if(raw.Length>0) PublishHall(actor,UnpackHall(raw));
			}
			catch(Exception e){Plugin.ReportFault("Hall farewell commit",e);}
		}
		internal static void AcceptHall(Player player,HallSnapshot h)
		{
			try
			{
				if(h==null) return;
				var archive=Hall(player);
				if(archive==null) return;
				bool full=archive.Full;
				if(archive.Apply(h)) Record(player)?.CreditHonors(archive.Find(h.Key));
				if(!full && archive.Full)
				{
					Plugin.Log.LogWarning("Hall archive full. Additional entries cannot be saved.");
					player.Message(MessageHud.MessageType.Center,"Hall archive full. New companions cannot be archived.");
				}
			}
			catch(Exception e){Plugin.ReportFault("Hall update",e);}
		}
		// Only committed lifecycle events require a durable outbox. Ordinary samples are replaceable.
		// Deliver just the shared honor. A borrower should not inherit the owner's other awards.
		private static void ShareBeloved(ZDO data)
		{
			var pair=CreatureHistory.DevotedPair(data);
			if(pair.Second==0 || !CompanionNetwork.IsHost) return;
			PinOrigin(data);
			var id=Identity(data);
			long world=World(data);
			if(id==ZDOID.None || world==0) return;
			var key=$"KC.Beloved.{world}.{id.UserID}.{id.ID}";
			foreach(long actor in new[]{pair.First,pair.Second})
			{
				var wallet=SoulEssence.CargoJournal(actor);
				if(wallet==null || wallet.GetBool(key)) continue;
				var h=CaptureHall(data,actor,HallStatus.LastKnown);
				if(h==null || !h.Beloved) continue;
				var receipt=new HallSnapshot { Key=h.Key, Name=h.Name, Species=h.Species, Branch=h.Branch,
					Stars=h.Stars, Origin=h.Origin, Summon=h.Summon, Observed=h.Observed, Beloved=true, BelovedReceipt=true };
				long before=wallet.GetLong(Sequence);
				PublishHall(actor,receipt);
				if(wallet.GetLong(Sequence)>before) wallet.Set(key,true);
			}
		}
		internal static void PublishHall(long actor,HallSnapshot h,bool durable=true)
		{
			if(!Enabled || !CompanionNetwork.IsHost || actor==0 || h==null || !h.Significant) return;
			try
			{
				var local=Player.m_localPlayer;
				bool self=local && local.GetPlayerID()==actor;
				if(self && !h.BelovedReceipt && h.Status!=HallStatus.Fallen){AcceptHall(local,h);return;}
				var player=Specializations.PlayerRecord(actor);
				var peer=player!=null && GameAccess.PlayerId(player)==actor?ZNet.instance.GetPeer(player.GetOwner()):null;
				bool ready=peer!=null && peer.IsReady() && peer.m_characterID==player.m_uid;
				if(!durable)
				{
					if(ready) SendHall(actor,peer.m_uid,0,PackHall(h));

					return;
				}
				var wallet=SoulEssence.CargoJournal(actor);
				if(wallet==null){if(self) AcceptHall(local,h);Plugin.Log.LogWarning("Hall delivery ledger unavailable.");return;}
				string raw=wallet.GetString(Outbox,"");
				string payload=PackHall(h);
				if(raw.Length+payload.Length*4/3+32>64000)
				{
					if(self){AcceptHall(local,h);local.Message(MessageHud.MessageType.Center,"Hall queue full. Check your archive.");}
					Plugin.Log.LogWarning("Hall delivery queue full."); return;
				}
				long next=wallet.GetLong(Sequence)+1;
				var q=raw.Length==0?new ZPackage():new ZPackage(raw);
				q.SetPos(q.Size()); q.Write(next); q.Write(payload);
				wallet.Set(Sequence,next);wallet.Set(Outbox,q.GetBase64());
				if(self) AcceptHall(local,h);
				else if(ready) DeliverHall(actor,peer.m_uid);
			}
			catch(Exception e){Plugin.ReportFault("Hall publish",e);}
		}
		private static void SendHall(long actor,long peer,long sequence,string text)
		{
			var packet=new ZPackage();
			packet.Write(ZNet.instance.GetWorldUID());packet.Write(actor);packet.Write(sequence);packet.Write(text);
			if(peer==ZNet.GetUID()){packet.SetPos(0);ReceiveHall(peer,packet);}
			else ZRoutedRpc.instance.InvokeRoutedRPC(peer,HallRpc,packet);
		}
		internal static void DeliverHall(long actor,long peer)
		{
			if(!Enabled || actor==0 || !CompanionNetwork.IsHost ||
				hallSent.TryGetValue(actor,out var sent) && sent.Retry>Time.unscaledTime) return;
			try
			{
				string raw=SoulEssence.Wallet(actor,false)?.GetString(Outbox,"");
				if(string.IsNullOrEmpty(raw)) return;
				var q=new ZPackage(raw);
				long seq=q.ReadLong();
				hallSent[actor]=(seq,Time.unscaledTime+4);
				SendHall(actor,peer,seq,q.ReadString());
			}
			catch(Exception e){Plugin.ReportFault("Hall delivery",e);}
		}
		private static void ReceiveHall(long sender,ZPackage p)
		{
			if(!Enabled || sender!=(CompanionNetwork.IsHost?ZNet.GetUID():ZNet.instance.GetServerPeer()?.m_uid) || p.Size()>24000) return;
			try
			{
				var player=Player.m_localPlayer;
				if(!player || p.ReadLong()!=ZNet.instance.GetWorldUID() || p.ReadLong()!=player.GetPlayerID() || Hall(player)==null) return;
				long seq=p.ReadLong();
				var h=UnpackHall(p.ReadString());
				AcceptHall(player,h);
				if(seq==0) return;
				var archive=Hall(player);
				var accepted=archive?.Find(h.Key)?.History;
				if(h.Status==HallStatus.Fallen && accepted?.Status!=HallStatus.Fallen) return;
				if(accepted==null && archive.Count>=HallArchive.Capacity-4) return;
				SaveHall(player);
				if(archive.Dirty) return;
				var profile=Game.instance?.GetPlayerProfile();
				if(profile==null || profile.GetPlayerID()!=player.GetPlayerID()) return;
				profile.SavePlayerData(player);
				if(!profile.Save()) return;
				if(CompanionNetwork.IsHost) AcknowledgeHall(sender,seq);
				else ZRoutedRpc.instance.InvokeRoutedRPC(sender,HallAck,seq);
			}
			catch(Exception e){Plugin.ReportFault("Hall receipt",e);}
		}
		private static void AcknowledgeHall(long peer,long seq)
		{
			if(!CompanionNetwork.IsHost) return;
			try
			{
				long actor=peer==ZNet.GetUID()?Player.m_localPlayer?.GetPlayerID()??0:
					ZNet.instance.GetPeer(peer) is ZNetPeer client?GameAccess.PlayerId(ZDOMan.instance.GetZDO(client.m_characterID)):0;
				if(actor==0 || !hallSent.TryGetValue(actor,out var pending) || seq!=pending.Sequence) return;
				var wallet=SoulEssence.Wallet(actor,false);
				if(wallet==null) return;
				var q=new ZPackage(wallet.GetString(Outbox));
				if(q.ReadLong()!=seq) return;
				q.ReadString();
				var tail=new ZPackage();
				while(q.GetPos()<q.Size()){tail.Write(q.ReadLong());tail.Write(q.ReadString());}
				wallet.Set(Outbox,tail.GetBase64());
				hallSent.Remove(actor);
			}
			catch(Exception e){Plugin.ReportFault("Hall acknowledgement",e);}
		}
	}
}
