using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;

namespace Kratyr.Taming
{
	internal static partial class RideBridge
	{
		private const string NewAdult="KT.RideNewAdult.v1";
		private static CustomRPC aptitude;
		private static int assigned,requests;
		internal static bool Blocked(ZDO d) => MountAccess.Fading(d) || d.GetBool(ZDOVars.s_dead);
		private static Cached Entry(ZDO d)
		{
			if (cache.TryGetValue(d,out var entry) && entry.Id==d.m_uid) return entry;
			cache.Remove(d);
			entry=new Cached { Id=d.m_uid };
			cache.Add(d,entry);
			return entry;
		}
		internal static void ClearSession()
		{
			cache=new ConditionalWeakTable<ZDO,Cached>();
			assigned=requests=0;
		}
		internal static void InstallAptitudes() => aptitude=NetworkManager.Instance.AddRPC("KT_RidingSeed1",ServerSeed,ClientSeed);
		internal static void MarkGrowth(ZDO young,ZDO adult)
		{
			if (adult.GetString(Key).Length!=0) return;
			string prior=young?.GetString(Key);
			if (!string.IsNullOrEmpty(prior)) adult.Set(Key,prior);
			else adult.Set(NewAdult,true);
		}

		// Identity is generated only by the host. A remote owner requests the seed once
		// during lifecycle handling. Repeated requests share the pending host receipt.
		private static string Authorize(ZDO d)
		{
			var entry=Entry(d);
			if (entry.Issued!=null) return entry.Issued;
			assigned++;
			return entry.Issued=Rules.Legacy=="Neutral" && !d.GetBool(NewAdult) ? "neutral" : Seed();
		}
		private static void Issue(ZDO d,bool fresh)
		{
			if (!ZNet.instance || Blocked(d)) return;
			if (fresh) d.Set(NewAdult,true);
			if (ZNet.instance.IsServer()) { d.Set(Key,Authorize(d)); return; }
			if (ZNet.instance.GetServerPeer() is not ZNetPeer peer) return;
			var entry=Entry(d);
			if (entry.Requested>Time.unscaledTime) return;
			entry.Requested=Time.unscaledTime+5;
			ZDOMan.instance.ForceSendZDO(d.m_uid);
			var packet=new ZPackage();
			packet.Write(d.m_uid);
			requests++;
			aptitude.SendPackage(peer.m_uid,packet);
		}
		private static IEnumerator ServerSeed(long sender,ZPackage packet)
		{
			if (!Plugin.Ready || !ZNet.instance || !ZNet.instance.IsServer() || packet.Size()!=12) yield break;
			var id=packet.ReadZDOID();
			// Give the creation or tame update time to arrive before checking its ZDO.
			for(int i=0;i<5 && Plugin.Ready && ZNet.instance && ZDOMan.instance!=null;i++)
			{
				var d=ZDOMan.instance.GetZDO(id);
				if (d!=null && d.IsOwner()) yield break;
				if (d!=null && d.GetOwner()==sender && (d.Persistent || MountIdentity.Managed(d)) && MountIdentity.Domesticated(d))
				{
					var prefab=ZNetScene.instance.GetPrefab(d.GetPrefab());
					if (!prefab || !prefab.TryGetComponent<Character>(out var body) || !MountIdentity.Safe(body,d) ||
						prefab.GetComponent<Growup>() || Blocked(d) || d.GetString(Key).Length>0 ||
						!(MountRuntime.Policy.Enabled && MountRuntime.Policy.Species.ContainsKey(MountIdentity.Species(prefab.name,d))) &&
						!prefab.GetComponent<Tameable>()?.m_saddle) yield break;
					var reply=new ZPackage();
					reply.Write(id); reply.Write(Authorize(d));
					aptitude.SendPackage(sender,reply);
					yield break;
				}
				yield return new WaitForSeconds(.5f);
			}
		}
		private static IEnumerator ClientSeed(long sender,ZPackage packet)
		{
			if (!Plugin.Ready || !ZNet.instance || ZNet.instance.GetServerPeer()?.m_uid!=sender || packet.Size()<13 || packet.Size()>64) yield break;
			var d=ZDOMan.instance.GetZDO(packet.ReadZDOID());
			if (d==null || !d.IsOwner() || !MountIdentity.Domesticated(d) || d.GetString(Key).Length!=0) yield break;
			string seed=packet.ReadString();
			if (packet.GetPos()==packet.Size() && (seed=="neutral" || Guid.TryParseExact(seed,"N",out _)))
			{
				d.Set(Key,seed);
				ZDOMan.instance.ForceSendZDO(d.m_uid);
			}
			yield break;
		}
		internal static string Export(IEnumerable<GroundMount> mounts)
		{
			if (!Plugin.Ready || !ZNet.instance || !ZNet.instance.IsServer()) return "Host only.";
			var csv=new StringBuilder("Species,Family,State,Owner,RawJog,RawRun,Reference,StartJog,EndJog,StartRun,EndRun,Skill,JogScale,RunScale,AccelScale,ResponseScale,Disposition\\n");
			var seen=new HashSet<string>();
			var player=Player.m_localPlayer;
			var rider=RiderProfile.Read(player);
			int count=0;
			void Line(string name,string posture,GroundMount m)
			{
				var b=RideStats.Resolve(MountRuntime.Policy,name,posture);
				var curve=new GroundCurve(name,b,Rules,rider,0);
				string state=m==null?"unloaded":m.Occupied?"occupied":m.Body.IsTamed()?"adult":"wild";
				string reason=m==null?"no active body":m.Occupied?"occupied":!m.Body.IsTamed()?"wild":
					!m.Profile(out _)?"disabled":m.TooSmall?"small":!m.Controller?"unfitted":"fitted";
				string Clean(string s)=>s.Replace(","," ").Replace("\\n"," ").Replace("\\r"," ");
				csv.AppendLine(FormattableString.Invariant($"{Clean(name)},{curve.Family},{state},{m?.Data?.IsOwner()},{m?.Body.m_speed},{m?.Body.m_runSpeed},{curve.Reference},{curve.JogStart},{curve.JogEnd},{curve.RunStart},{curve.RunEnd},{rider.Label},{rider.Jog},{rider.Run},{rider.Accel},{rider.Response},{reason}"));
				count++;
			}
			foreach(var m in mounts)
				if (m.Body && m.Data!=null && m.Profile(out var p)) { seen.Add(m.Species); Line(m.Species,p.Posture,m); }
			foreach(var pair in MountRuntime.Policy.Species)
				if (!seen.Contains(pair.Key)) Line(pair.Key,pair.Value.Posture,null);
			string path=Path.Combine(Plugin.DirectoryPath,"RidingProfiles.csv");
			Plugin.WriteFile(path,csv.ToString());
			return $"Exported {count} profiles using host preview. Aptitudes {assigned}, requests {requests}. "+path;
		}
	}
}
