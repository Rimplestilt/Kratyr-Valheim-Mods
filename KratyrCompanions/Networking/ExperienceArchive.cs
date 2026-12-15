using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Kratyr.Companions
{
	// The ZDO holds an opaque snapshot reference. Only the host archive, the simulation
	// owner and an authorized open inspection receive the actual experiences.
	internal static class ExperienceArchive
	{
		private static readonly int Key=TemperamentStorage.HistoryKey;
		private const string StoreRpc="KC_ExperienceStore1", FetchRpc="KC_ExperienceFetch1", ReplyRpc="KC_ExperienceReply1", AckRpc="KC_ExperienceStored1";
		private const int MaxSnapshots=ExperienceFile.Limit;
		internal static ImmersionPolicy Policy => CompanionNetwork.LoyaltyRules?.Immersion ?? default;
		internal static bool Enabled => TamedProgression.ShadowEnabled && CompanionNetwork.LoyaltyRules is { Enabled:true } rules && rules.Immersion.Enabled;
		private sealed class Local
		{
			internal ushort Epoch;
			internal long Token, PendingToken;
			internal bool Ready;
			internal float Retry;
			internal ExperienceRing Ring=new(), Pending=new();
			internal byte[] Bytes, View, ViewSource;
			internal int ViewCapacity;
			internal long Expires, ViewedAt;
			internal float StoreRetry;
		}
		private sealed class Requests
		{
			internal float NextFetch, Window;
			internal int Writes;
			internal long LastAck, Replaced;
		}
		private static ConditionalWeakTable<ZDO,Requests> requests=new();
		private static ConditionalWeakTable<ZDO,Local> owners=new();
		private static Dictionary<long,byte[]> snapshots=new();
		private static readonly List<long> expired=new();
		private static string file;
		private static bool dirty,readOnly;
		private static float nextSave, nextPrune;
		private static Task writer;
		private readonly struct Publication
		{
			internal readonly ZDOID Id;
			internal readonly long Peer, Token, Previous;
			internal readonly ushort Epoch;
			internal readonly byte[] Bytes;
			internal Publication(ZDO data, long peer, long token, byte[] bytes)
			{
				Id=data.m_uid; Peer=peer; Token=token; Bytes=bytes;
				Previous=data.GetLong(Key); Epoch=data.OwnerRevision;
			}
		}
		private static readonly Dictionary<ZDOID,Publication> pending=new();
		private static List<Publication> writing;
		private static Dictionary<long,byte[]> writingImage;
		private static float nextCapacityWarning;
		// A previous save may still contain its old references. Compact only records
		// created since that save and confirmed superseded, checking inherited references too.
		private static readonly HashSet<long> sinceSave=new(), superseded=new();
		internal static void PreparingWorldSave()
		{
			if(!CompanionNetwork.IsHost || file==null) return;
			FinishWrite();
			StartWrite();
			FinishWrite();
			sinceSave.Clear(); superseded.Clear();
		}
		private static void ReclaimUnreferenced(Dictionary<long,byte[]> image)
		{
			if (!SummonLifetimePatches.SaveHookActive || superseded.Count==0 || ZDOMan.instance==null) return;
			IEnumerable<long> LiveReferences()
			{
				foreach(var id in ZDOExtraData.GetAllZDOIDsWithHash(ZDOExtraData.Type.Long,Key))
					yield return ZDOExtraData.GetLong(id,Key,0L);
			}
			ExperienceFile.Reclaim(image,superseded,LiveReferences());
		}
		internal static void Register(ZRoutedRpc router)
		{
			router.Register<ZDOID,ZDOID>(DefenseRpc, ReceiveDefense);
			router.Register<ZDOID,long,ZPackage>(StoreRpc,Store);
			router.Register<ZDOID,long>(FetchRpc,Fetch);
			router.Register<ZDOID,long,ZPackage>(ReplyRpc,Reply);
			router.Register<ZDOID,long>(AckRpc,Acknowledge);
		}
		private const string DefenseRpc = "KC_ExperienceDefense1";
		internal static void Defense(ZDO defender, ZDO threat)
		{
			if (!Enabled || !GameAccess.Tamed(defender)) return;
			if (defender.IsOwner()) Record(defender, Experience.Defense, 2, Loyalty.Now);
			else if (defender.GetOwner() != 0)
				ZRoutedRpc.instance.InvokeRoutedRPC(defender.GetOwner(), DefenseRpc, defender.m_uid, threat.m_uid);
		}

		private static void ReceiveDefense(long sender, ZDOID id, ZDOID threatId)
		{
			if (!Enabled || sender == 0 || id == threatId || ZDOMan.instance == null) return;
			var threat = ZDOMan.instance.GetZDO(threatId);
			var defender = ZDOMan.instance.GetZDO(id);
			if (threat?.GetOwner() != sender || defender?.IsOwner() != true || !GameAccess.Tamed(defender)
				|| GameAccess.IsCompanion(threat) || !BehaviorPatches.DefendedHandler(defender, threatId)) return;
			Record(defender, Experience.Defense, 2, Loyalty.Now);
		}

		private static void Open()
		{
			if(file!=null) return;
			file=Path.Combine(BepInEx.Paths.ConfigPath,"KratyrCompanions","experiences-"+ZNet.instance.GetWorldUID()+".bin");
			if(!File.Exists(file)) return;
			try
			{
				ExperienceFile.Read(file,snapshots);
			}
			catch(Exception e) { snapshots.Clear(); readOnly=true; Plugin.Log.LogWarning("Experience archive could not be loaded and will be preserved: "+e.Message); }
		}
		private static bool Retain(byte[] bytes,long now)
		{
			for(int i=1;i<bytes.Length;i+=6)
			{
				uint stamp=BitConverter.ToUInt32(bytes,i+2);
				if(now<stamp || now-stamp<ExperienceRing.Lifetime((Experience)bytes[i])) return true;
			}
			return false;
		}
		private static void Prune(long now)
		{
			expired.Clear();
			foreach(var pair in snapshots) if(!Retain(pair.Value,now)) expired.Add(pair.Key);
			foreach(long key in expired) { snapshots.Remove(key); sinceSave.Remove(key); superseded.Remove(key); }
		}
		internal static void Tick()
		{
			if(writer!=null && writer.IsCompleted) FinishWrite();
			if(writer==null && file!=null && snapshots.Count>0 && Time.unscaledTime>=nextPrune)
			{
				nextPrune=Time.unscaledTime+60;
				int before=snapshots.Count;
				Prune(Loyalty.Now);
				if(snapshots.Count!=before) dirty=true;
			}
			if((!dirty && pending.Count==0) || writer!=null || Time.unscaledTime<nextSave) return;
			nextSave=Time.unscaledTime+30;
			StartWrite();
		}
		private static void FinishWrite()
		{
			if(writer==null) return;
			try
			{
				writer.GetAwaiter().GetResult();
				foreach(var notice in writing)
					if(!snapshots.ContainsKey(notice.Token)) sinceSave.Add(notice.Token);
				snapshots=writingImage;
				sinceSave.RemoveWhere(token=>!snapshots.ContainsKey(token));
				superseded.IntersectWith(sinceSave);
				foreach(var notice in writing) Publish(notice);
			}
			catch(Exception e) { dirty=true; Plugin.Log.LogWarning("Experience archive save delayed: "+e.Message); }
			finally { writer=null; writingImage=null; writing=null; }
		}
		private static void StartWrite()
		{
			if((!dirty && pending.Count==0) || readOnly || file==null) return;
			var path=file;
			var copy=new Dictionary<long,byte[]>(snapshots);
			if(copy.Count+pending.Count>MaxSnapshots) ReclaimUnreferenced(copy);
			writing=new List<Publication>(pending.Count);
			foreach(var notice in pending.Values)
			{
				if(copy.TryGetValue(notice.Token,out var existing))
				{
					if(!ShadowTemperament.Same(existing,notice.Bytes)) continue;
				}
				else if(copy.Count<MaxSnapshots) copy.Add(notice.Token,notice.Bytes);
				else
				{
					if(Time.unscaledTime>=nextCapacityWarning)
					{
						nextCapacityWarning=Time.unscaledTime+60;
						Plugin.Log.LogWarning("Experience archive full; updates queued until history slots are available.");
					}
					continue;
				}
				writing.Add(notice);
			}
			if(!dirty && writing.Count==0) return;
			writingImage=copy; dirty=false;
			writer=Task.Run(()=>ExperienceFile.Write(path,copy));
		}
		internal static void Reset()
		{
			FinishWrite(); StartWrite(); FinishWrite(); snapshots.Clear(); expired.Clear(); pending.Clear(); sinceSave.Clear(); superseded.Clear(); nextCapacityWarning=0; owners=new(); requests=new(); file=null; readOnly=dirty=false; nextSave=nextPrune=0;
		}
		private static bool Allowed(long peer,ZDO data) => Enabled && data!=null && data.GetOwner()==peer && GameAccess.Tamed(data)
			&& TemperamentStorage.Read(data)!=null;
		private static byte[] ReadBytes(ZPackage packet)
		{
			if(packet.Size()<1 || packet.Size()>49) return null;
			return packet.GetArray();
		}
		private static void Store(long peer,ZDOID id,long token,ZPackage packet)
		{
			if(!CompanionNetwork.IsHost || token==0) return;
			var data=ZDOMan.instance.GetZDO(id);
			if(!Allowed(peer,data)) return;
			var budget=requests.GetOrCreateValue(data);
			float now=Time.unscaledTime;
			if(now>=budget.Window) { budget.Window=now+30; budget.Writes=0; }
			if(++budget.Writes>16) return;
			var bytes=ReadBytes(packet);
			if(!ExperienceRing.TryRead(bytes,out var ring) || ring.Count==0 || !ring[0].Live(Loyalty.Now)) return;
			Queue(data,peer,token,bytes);
		}
		private static void Queue(ZDO data,long peer,long token,byte[] bytes)
		{
			Open();
			if(readOnly) return;
			var notice=new Publication(data,peer,token,bytes);
			if(!data.IsOwner() && requests.TryGetValue(data,out var ack) && ack.LastAck==notice.Previous && sinceSave.Contains(ack.Replaced))
				superseded.Add(ack.Replaced);
			if(snapshots.TryGetValue(token,out var stored) && (writer==null || writingImage.ContainsKey(token)))
			{
				if(ShadowTemperament.Same(stored,bytes)) Publish(notice);
				return;
			}
			pending[data.m_uid]=notice;
		}
		private static void Publish(Publication notice)
		{
			if(pending.TryGetValue(notice.Id,out var latest))
			{
				if(latest.Token==notice.Token) pending.Remove(notice.Id);
			}
			var data=ZDOMan.instance?.GetZDO(notice.Id);
			if(data==null || data.OwnerRevision!=notice.Epoch || data.GetOwner()!=notice.Peer
				|| data.GetLong(Key)!=notice.Previous) return;
			if(!data.IsOwner())
			{
				var ack=requests.GetOrCreateValue(data);
				if(ack.LastAck!=notice.Token) { ack.LastAck=notice.Token; ack.Replaced=notice.Previous; }
				ZRoutedRpc.instance.InvokeRoutedRPC(notice.Peer,AckRpc,notice.Id,notice.Token);
				return;
			}
			if(!owners.TryGetValue(data,out var state) || state.Epoch!=notice.Epoch) return;
			if(state.PendingToken==notice.Token) state.PendingToken=0;
			state.Token=notice.Token;
			data.Set(Key,notice.Token);
			if(sinceSave.Contains(notice.Previous)) superseded.Add(notice.Previous);
			if(pending.TryGetValue(notice.Id,out latest) && latest.Epoch==notice.Epoch)
				pending[notice.Id]=new Publication(data,latest.Peer,latest.Token,latest.Bytes);
		}
		private static void Acknowledge(long peer,ZDOID id,long token)
		{
			if(!Enabled || CompanionNetwork.IsHost || ZNet.instance.GetServerPeer()?.m_uid!=peer) return;
			var data=ZDOMan.instance?.GetZDO(id);
			if(data?.IsOwner()!=true || !owners.TryGetValue(data,out var state) || state.Epoch!=data.OwnerRevision
				|| token==0 || token!=state.PendingToken || state.Token!=data.GetLong(Key)) return;
			state.PendingToken=0; state.Token=token; data.Set(Key,token);
		}
		private static void SendPending(ZDO data,Local state)
		{
			if(state.PendingToken!=0 && Time.unscaledTime>=state.StoreRetry && ZNet.instance.GetServerPeer() is ZNetPeer server)
			{
				state.StoreRetry=Time.unscaledTime+5;
				ZRoutedRpc.instance.InvokeRoutedRPC(server.m_uid,StoreRpc,data.m_uid,state.PendingToken,new ZPackage(state.Bytes));
			}
		}
		private static void Fetch(long peer,ZDOID id,long token)
		{
			var data=ZDOMan.instance?.GetZDO(id);
			if(!CompanionNetwork.IsHost || !Allowed(peer,data) || token==0 || data.GetLong(Key)!=token) return;
			var budget=requests.GetOrCreateValue(data);
			if(Time.unscaledTime<budget.NextFetch) return;
			budget.NextFetch=Time.unscaledTime+1;
			Open();
			snapshots.TryGetValue(token,out var bytes);
			ZRoutedRpc.instance.InvokeRoutedRPC(peer,ReplyRpc,id,token,bytes==null ? new ZPackage() : new ZPackage(bytes));
		}
		private static void Reply(long peer,ZDOID id,long token,ZPackage packet)
		{
			if(!Enabled || CompanionNetwork.IsHost || ZNet.instance.GetServerPeer()?.m_uid!=peer) return;
			var data=ZDOMan.instance?.GetZDO(id);
			if(data?.IsOwner()!=true || data.GetLong(Key)!=token || !owners.TryGetValue(data,out var state) || state.Epoch!=data.OwnerRevision || state.Ready) return;
			if(packet.Size()!=0)
			{
				if(!ExperienceRing.TryRead(ReadBytes(packet),out var ring)) return;
				state.Ring=ring;
			}
			Restore(data,state);
		}
		private static void Restore(ZDO data,Local state)
		{
			state.Ready=true;
			state.Bytes=state.Ring.Count==0 ? null : state.Ring.Pack();
			for(int i=state.Pending.Count-1;i>=0;i--)
			{
				var e=state.Pending[i];
				if(e.Live(Loyalty.Now)) Record(data,e.Kind,e.Strength,e.At);
			}
			state.Pending=new ExperienceRing();
		}
		private static Local Get(ZDO data)
		{
			if(!Enabled || data?.IsOwner()!=true || !GameAccess.Tamed(data) || TemperamentStorage.Read(data)==null) return null;
			var state=owners.GetOrCreateValue(data);
			if(state.Epoch!=data.OwnerRevision || state.Token!=data.GetLong(Key))
			{
				state=new Local {Epoch=data.OwnerRevision,Token=data.GetLong(Key)};
				owners.Remove(data); owners.Add(data,state);
			}
			if(!state.Ready)
			{
				if(state.Token==0) state.Ready=true;
				else if(CompanionNetwork.IsHost)
				{
					Open();
					if(snapshots.TryGetValue(state.Token,out var bytes)) ExperienceRing.TryRead(bytes,out state.Ring);
					Restore(data,state);
				}
				else if(Time.unscaledTime>=state.Retry && ZNet.instance.GetServerPeer() is ZNetPeer server)
				{
					state.Retry=Time.unscaledTime+5;
					ZRoutedRpc.instance.InvokeRoutedRPC(server.m_uid,FetchRpc,data.m_uid,state.Token);
				}
			}
			if(state.PendingToken!=0 && !CompanionNetwork.IsHost) SendPending(data,state);
			return state;
		}
		internal static byte[] Detail(ZDO data)
		{
			var state=Get(data);
			if(state?.Bytes==null || !state.Ready) return null;
			long now=Loyalty.Now;
			int cap=Policy.Capacity;
			if(!ReferenceEquals(state.ViewSource,state.Bytes) || state.ViewCapacity!=cap || now>=state.Expires || now<state.ViewedAt)
			{
				state.View=state.Ring.Visible(now,cap,out state.Expires);
				state.ViewSource=state.Bytes; state.ViewCapacity=cap;
			}
			state.ViewedAt=now;
			return state.View;
		}
		internal static int Sample(ZDO data,long now,out double influence)
		{
			influence=0;
			var state=Get(data);
			return state?.Ready==true ? state.Ring.Active(now,Policy.Capacity,out influence) : 0;
		}
		internal static void Record(ZDO data,Experience kind,int strength,long now)
		{
			var state=Get(data); if(state==null) return;
			if(!state.Ready) { state.Pending.Record(kind,strength,now,Policy.Capacity); return; }
			if(!state.Ring.Record(kind,strength,now,Policy.Capacity)) return;
			var bytes=state.Ring.Pack();
			long token=BitConverter.ToInt64(Guid.NewGuid().ToByteArray(),0)|1;
			state.Bytes=bytes;
			if(CompanionNetwork.IsHost)
			{
				state.PendingToken=token; Queue(data,data.GetOwner(),token,bytes);
			}
			else
			{
				state.PendingToken=token; state.StoreRetry=0;
				SendPending(data,state);
			}
		}
	}
}
