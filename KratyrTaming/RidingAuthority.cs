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
		internal static void InstallAptitudes() => aptitude=NetworkManager.Instance.AddRPC("KT_RidingSeed2",ServerSeed,ClientSeed);
		internal static void MarkGrowth(ZDO young,ZDO adult)
		{
			if (adult.GetString(Key).Length!=0) return;
			string prior=young?.GetString(Key);
			if (!string.IsNullOrEmpty(prior)) StoreSeed(adult,prior,young.GetBool(Generation),young.GetInt(AirVersion)==1);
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
		private static bool Modern(ZDO d)
		{
			var prefab=ZNetScene.instance?.GetPrefab(d.GetPrefab());
			return prefab && Rules.Reviewed(MountIdentity.Species(prefab.name,d))!=null;
		}
		private static void Issue(ZDO d,bool fresh)
		{
			if (!ZNet.instance || Blocked(d)) return;
			if (fresh) d.Set(NewAdult,true);
			if (ZNet.instance.IsServer()) { StoreSeed(d,Authorize(d),Modern(d)); return; }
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
						!Landings.Enabled && !(MountRuntime.Policy.Enabled && MountRuntime.Policy.Species.ContainsKey(MountIdentity.Species(prefab.name,d))) &&
						!prefab.GetComponent<Tameable>()?.m_saddle) yield break;
					var reply=new ZPackage();
					reply.Write(id); reply.Write(Authorize(d)); reply.Write(Modern(d));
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
			bool modern=packet.ReadBool();
			if (packet.GetPos()==packet.Size() && (seed=="neutral" || Guid.TryParseExact(seed,"N",out _)))
			{
				StoreSeed(d,seed,modern);
				ZDOMan.instance.ForceSendZDO(d.m_uid);
			}
			yield break;
		}
		internal static string Export(IEnumerable<GroundMount> mounts)
		{
			if (!Plugin.Ready || !ZNet.instance || !ZNet.instance.IsServer()) return "Host only.";
			var csv=new StringBuilder("Species,Family,State,Owner,RawJog,RawRun,Reference,StartJog,EndJog,StartRun,EndRun,Skill,JogScale,RunScale,AccelScale,ResponseScale,Disposition,Posture,Prefab,Controller,ApprovedJog,ApprovedRun,NeutralJump,NeutralJumpPct,NeutralSwim,NeutralSeconds,NeutralDrownPct,NeutralCoverPct,MaxHP,MaxSP,NativeCanSwim,NativeSwim,ControllerRunDrain,ControllerSwimDrain,FedRegen,HungryRegen,DrownTimerThreshold,Revision,Seat,Accessory,EffectiveJog,EffectiveSprint,EffectiveJump,EffectiveJumpPct,EffectiveSwim,EffectiveHPPerTick,EffectiveCoverPct,EffectiveSwimSeconds,Preview,InnateFall,EffectiveFall,InnateCarry,EffectiveCarry,SizeFactor,CargoFactor,Weight,Rating,WeightRevision,ReviewedFamily,BeforeJogPenalties,BeforeSprintPenalties,HorizontalSpeed,JogBreakdown,SprintBreakdown\n");
			var seen=new HashSet<string>();
			var player=Player.m_localPlayer;
			var rider=RiderProfile.Read(player);
			int count=0;
			var unmatched=new HashSet<string>();
			void Line(string name,string posture,GroundMount m)
			{
				bool domesticated=m!=null && MountIdentity.Domesticated(m.Data);
				string state=m==null?"unloaded":m.Occupied?"occupied":domesticated?"adult":"wild";
				string reason=m==null?"no active body":m.Occupied?"occupied":!domesticated?"wild":m.Native?"native":
					!m.Profile(out _)?"disabled":m.TooSmall?"small":!m.Controller?"unfitted":"fitted";
				string Clean(string s)=>(s??"").Replace(","," ").Replace("\n"," ").Replace("\r"," ");
				var neutral=Resolve(name,posture,null,"",RiderProfile.Neutral);
				var curve=neutral.Curve;
				var v=neutral.V3;
				if (!Rules.References.TryGetValue(name,out var approved)) Rules.References.TryGetValue(Standalone.StatFamily(name),out approved);
				var c=m?.Body;
				var d=m?.Data;
				var saddle=m?.Controller;
				bool live=saddle && saddle.isActiveAndEnabled;
				if (!live) saddle=null;
				string seat=d?.GetString(GroundMount.Gear), accessory=d?.GetString(GroundMount.Bags);
				string controller=m?.Native==true ? "native" : live ? "Kratyr" : "";
				var prefab=d!=null ? ZNetScene.instance.GetPrefab(d.GetPrefab()) : null;
				string original=prefab ? Clean(prefab.name) : "";
				string effects="";
				string detail=",,,,";
				if (v==null) unmatched.Add(name);
				if (c)
				{
					var value=Resolve(name,posture,d,seat,rider,new List<string>());
					var velocity=c.GetVelocity(); velocity.y=0;
					detail=FormattableString.Invariant($"{value.BeforeJog},{value.BeforeSprint},{velocity.magnitude},{Clean(value.Rows[0][4])},{Clean(value.Rows[1][4])}");
					float load=m.Fit?.Capacity(c) ?? (m.Native ? m.LoadFactor : v?.Family=="Neck" ? RidingV3.NeckLoad(1) : 1);
					var mass=Impact(original.StartsWith("KC_Construct_",StringComparison.Ordinal)?original:name,d,seat,accessory,load,c.GetBaseAI() && c.GetBaseAI().m_randomFly);
					load=mass.Speed;
					var jump=RideMobility.JumpInfo(d,player ? player.GetPlayerID() : 0);
					float height=value.Motion.Height(jump.Bonus,jump.Bond,jump.Cap)*mass.Jump(v?.Family=="Neck");
					float discount=live ? RideMobility.Cost(saddle,1) : 1;
					float water=RideMobility.SwimmingInfo(value.Motion,c.m_swimSpeed,d,value.WaterAcceleration).Speed*mass.Swim(v?.Family=="Neck");
					float tick=RideMobility.DrowningReady ? value.Tick(c.GetMaxHealth()) : Mathf.Ceil(c.GetMaxHealth()/20);
					float? seconds=null;
					if (live)
					{
						float drain=RideTraining.Basis(saddle,value).Swim*value.Swim*discount*RiderProfile.TravelFactor(player ? player.GetSkillFactor(Skills.SkillType.Ride) : 0);
						if (drain>0) seconds=saddle.GetMaxStamina()/drain;
					}
					effects=FormattableString.Invariant($"{value.Ground.Jog*load},{value.Ground.Sprint*load},{height},{100*value.JumpSpend(discount)},{water},{tick},{100*value.Protection.Value},{seconds},host,{mass.Fall},{mass.Effective},{mass.Carry},{mass.Strength},{mass.Size},{mass.Bag},{mass.Weight},{mass.Rating},{d.GetInt(CargoMass.Revision)}");
				}
				else effects=",,,,,,,,,,,,,,,,,";
				float? Rate(float value) => live ? value : (float?)null;
				csv.AppendLine(FormattableString.Invariant($"{Clean(name)},{curve.Family},{state},{m?.Data?.IsOwner()},{m?.Body.m_speed},{m?.Body.m_runSpeed},{curve.Reference},{curve.JogStart},{curve.JogEnd},{curve.RunStart},{curve.RunEnd},{Clean(rider.Label)},{rider.Jog},{rider.Run},{rider.Accel},{rider.Response},{reason},{posture},{original},{controller},{approved?.Jog},{approved?.Run},{neutral.Motion.JumpHeight},{100*neutral.JumpBase},{neutral.Motion.SwimSpeed},{v?.SwimSeconds},{v?.Drown*100},{neutral.Protection.Base*100},{c?.GetMaxHealth()},{(live?saddle.GetMaxStamina():(float?)null)},{c?.m_canSwim},{c?.m_swimSpeed},{Rate(saddle?.m_runStaminaDrain??0)},{Rate(saddle?.m_swimStaminaDrain??0)},{Rate(saddle?.m_staminaRegen??0)},{Rate(saddle?.m_staminaRegenHungry??0)},{(live && RideMobility.DrowningReady?"1":"")},{d?.GetLong(GroundMount.EquipmentRevision)},{Clean(seat)},{Clean(accessory)},{effects},{v?.Family??"fallback"},{detail}"));
				count++;
			}
			foreach(var m in mounts)
				if (m.Body && m.Data!=null && m.Profile(out var p)) { seen.Add(m.Species); Line(m.Species,p.Posture,m); }
			foreach (var c in Character.GetAllCharacters())
			{
				if (!c || !c.TryGetComponent<Tameable>(out var tame) || !tame.m_saddle || MountRuntime.Controllers.ContainsKey(tame.m_saddle) ||
					!c.TryGetComponent<ZNetView>(out var view) || !view.IsValid() || !c.TryGetComponent<MonsterAI>(out var ai)) continue;
				var native=new GroundMount(tame.m_saddle,c,ai,view);
				if (native.Species is not ("Lox" or "Asksvin")) continue;
				seen.Add(native.Species);
				Line(native.Species,"Horizontal",native);
			}
			foreach(var pair in MountRuntime.Policy.Species)
				if (!seen.Contains(pair.Key)) Line(pair.Key,pair.Value.Posture,null);
			string path=Path.Combine(Plugin.DirectoryPath,"RidingProfiles.csv");
			Plugin.WriteFile(path,csv.ToString());
			return $"Exported {count} profiles using host preview. {unmatched.Count} distinct fallback species. Aptitudes {assigned}, requests {requests}. "+path;
		}
	}
}
