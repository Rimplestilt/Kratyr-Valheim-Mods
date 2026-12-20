using System;
using System.Collections;
using BepInEx.Bootstrap;
using HarmonyLib;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;

namespace Kratyr.Taming
{
	// A ride is independent of the companion roster. Never turn a parked mount into a follower.
	internal static class MountedPortal
	{
		private const string Departure="KT.PortalDeparture.v1";
		private static CustomRPC rpc;
		[ThreadStatic] private static int scope;
		[ThreadStatic] private static string refusal;
		private static Trip pending,arriving;
        private static float nextCheck;
		internal sealed class Trip
		{
			internal ZDOID Mount, Cargo, Player;
            internal bool Automatic;
			internal long Stamp, Epoch, Gear;
			internal Vector3 Origin, Start, Target, Forward;
			internal float RiderTop, RetryLanding, LandingDeadline;
			internal float Radius, Height, Deadline;
		}

		internal static void Install(Harmony h)
		{
			rpc=NetworkManager.Instance.AddRPC("KT_MountedPortal1",Receive,Reply);
			h.PatchAll(typeof(Arrival));
            h.Patch(AccessTools.DeclaredMethod(typeof(Teleport),nameof(Teleport.Interact),new[]{typeof(Humanoid),typeof(bool),typeof(bool)}),
                prefix:new HarmonyMethod(typeof(MountedPortal),nameof(EnterDungeon)){priority=Priority.First},
                finalizer:new HarmonyMethod(typeof(MountedPortal),nameof(Leave)));
			h.Patch(AccessTools.DeclaredMethod(typeof(TeleportWorld),"Teleport",new[]{typeof(Player)}),
				prefix:new HarmonyMethod(typeof(MountedPortal),nameof(EnterNative)){priority=Priority.First},
				finalizer:new HarmonyMethod(typeof(MountedPortal),nameof(Leave)));
			if (!Chainloader.PluginInfos.TryGetValue("DeathMonger.TheGreatestPortal",out var mod)) return;
			var assembly=mod.Instance?.GetType().Assembly;
			var type=assembly?.GetType("TheGreatestPortal.Travel");
			var info=assembly?.GetType("TheGreatestPortal.PortalInfo");
			var go=type!=null && info!=null ? AccessTools.DeclaredMethod(type,"Go",new[]{info,typeof(bool),typeof(long)}) : null;
			if (go?.ReturnType==typeof(bool))
				h.Patch(go,prefix:new HarmonyMethod(typeof(MountedPortal),nameof(Enter)){priority=Priority.First},
					finalizer:new HarmonyMethod(typeof(MountedPortal),nameof(LeaveGreatest)));
		}
		private static void EnterNative(bool ___m_allowAllItems,out int __state) { __state=scope; scope=___m_allowAllItems ? 2 : 1; }
		private static void Enter(bool __1, out int __state) { __state=scope; scope=__1 ? 2 : 1; refusal=null; }
		// Travel.Go displays its generic item warning for any failed TeleportTo.
		private static void LeaveGreatest(int __state)
		{
			scope=__state;
			if (refusal != null) MountRuntime.Message(refusal);
			refusal=null;
		}
		private static void Leave(int __state) => scope=__state;
		private static void EnterDungeon(out int __state) { __state=scope; scope=2; }
        internal static void Clear() => pending=arriving=null;
        internal static void Remount()
        {
            var t=arriving;
            if (t==null || Time.unscaledTime<nextCheck) return;
            nextCheck=Time.unscaledTime+.2f;
            var p=Player.m_localPlayer;
            if (!p || p.IsDead() || p.IsTeleporting() || p.GetZDOID()!=t.Player || Time.unscaledTime>t.Deadline ||
                (p.transform.position-t.Target).sqrMagnitude>16) { arriving=null; return; }
            if (RideHandling.Current is GroundMount riding)
            {
                if (riding.Data?.m_uid==t.Mount && RideHandling.OwnsRide())
                {
                    riding.Data.Set(Departure+".arrived",0L);
                    if (t.Automatic && !RideHandling.Automatic) RideHandling.Toggle();
                }
                arriving=null;
                return;
            }
            if (!ZNetScene.instance || p.IsAttached() || p.GetDoodadController()!=null || MountRuntime.RequestPending) return;
            var obj=ZNetScene.instance.FindInstance(t.Mount);
            if (!obj || !obj.TryGetComponent<Character>(out var body)) return;
            var m=MountRuntime.Bind(body);
            var d=m?.Data;
            if (d==null || d.GetLong(GroundMount.Epoch)!=t.Epoch || d.GetLong(Departure)!=0 || d.GetLong(GroundMount.EquipmentRevision)!=t.Gear ||
                m.Occupied || !m.CanRide(p)) return;
            MountRuntime.ResumeAtExit(m);
        }
        internal static void KeeperTravel(Player player,Vector3 point)
        {
            if(!Plugin.Ready || !MountRuntime.Policy.Enabled || pending!=null || player!=Player.m_localPlayer || MountRuntime.Riding(player)==null)
            { MountRuntime.Message("Mount a Kratyr creature first.");return; }
            int previous=scope;
            try { scope=1; if(!player.TeleportTo(point,player.transform.rotation,true))MountRuntime.Message("Travel refused."); }
            finally { scope=previous; }
        }
		private static bool Refuse(string reason)
		{
			if (scope!=0) refusal=reason;
			Plugin.Log.LogInfo("Mounted portal refused: "+reason);
			MountRuntime.Message(reason);
			return false;
		}
		internal static bool AllowCargo(int portalScope, bool worldAllows) => portalScope==2 || worldAllows;
		internal static bool Depart(bool accepted, bool teleporting) => accepted && teleporting;

		internal static bool Begin(Player p,Vector3 destination,Quaternion rotation,out Trip trip)
		{
			trip=null;
			if (p!=Player.m_localPlayer || !(p.GetDoodadController() is Sadle saddle)) return true;
			var m=MountRuntime.Riding(p);
			if (scope==0 || !Plugin.Ready || !MountRuntime.Policy.Enabled)
			{
				if (m==null) return true;
				p.StopDoodadControl();
				return MountRuntime.Riding(p)==null;
			}
			if (p.IsTeleporting()) return false;
			m??=RideHandling.Current;
			if (m==null || m.Controller!=saddle || !RideHandling.OwnsRide() || !MountAccess.Allows(m.Data,p))
				return Refuse("Wait for control of your mount before travelling.");
			var d=m.Data;
			var size=m.Body.GetCollider().bounds.size;
			var t=new Trip { Automatic=RideHandling.Automatic,Mount=d.m_uid,Player=p.GetZDOID(),Start=p.transform.position,Origin=m.Body.transform.position,Target=destination,Forward=rotation*Vector3.forward,
				RiderTop=Mathf.Max(size.y,p.transform.position.y-m.Body.transform.position.y+1.7f),
				Stamp=ZNet.instance.GetTime().Ticks,Epoch=d.GetLong(GroundMount.Epoch),Gear=d.GetLong(GroundMount.EquipmentRevision),
				Radius=Mathf.Max(.35f,Mathf.Max(size.x,size.z)*.5f),Height=size.y,Deadline=Time.unscaledTime+45f };
			string token=d.GetString(MountCargo.Token);
			if (RidingItems.Bags(d.GetString(GroundMount.Bags)) && token.Length==0)
			{
				if (CreatureCargo.Busy(d)) return Refuse("Close the saddlebags first.");
				try
				{
					if (d.GetInt(CreatureCargo.Count)>0 && !CreatureCargo.Decode(CreatureCargo.Bytes(d),CreatureCargo.Rows(d)).IsTeleportable(AllowCargo(scope,ZoneSystem.instance && ZoneSystem.instance.GetGlobalKey(GlobalKeys.TeleportAll))))
						return Refuse("Your saddlebags contain items that cannot pass through this portal.");
				}
				catch { return Refuse("Check saddlebag contents before travelling."); }
			}
			if (RidingItems.Bags(d.GetString(GroundMount.Bags)) && token.Length!=0)
			{
				return Refuse("Open the saddlebags once to import their contents before travelling.");
            }
			// Stay seated until the game has accepted travel, including its cooldown check.
			trip=t;
			return true;
		}

		internal static void Accepted(Player p,Trip t,bool accepted)
		{
			if (t==null) return;
			if (!Depart(accepted,p.IsTeleporting())) { Refuse("Portal not ready. Wait a moment and retry."); return; }
			// Portal departure needs no standable spot beside the mount. Ordinary dismounts still do.
			var mount=MountRuntime.Riding(p);
			if (mount!=null && mount.Data?.m_uid==t.Mount) MountRuntime.ForceEnd(mount);
			else if (p.GetDoodadController() is Sadle saddle && RideHandling.Current?.Controller==saddle &&
				RideHandling.Current.Data?.m_uid==t.Mount) p.StopDoodadControl();
			if (p.GetDoodadController()!=null) { Refuse("Mount could not disengage for portal travel."); return; }
			var d=ZDOMan.instance.GetZDO(t.Mount);
			if (d==null || !d.IsOwner()) return;
			// A one-use stamp on the original, never a second copy of a creature or inventory.
			d.Set(Departure,t.Stamp);
			d.Set(Departure+".target",t.Target);
			d.Set(Departure+".rider",p.GetPlayerID());
			ZDOMan.instance.ForceSendZDO(t.Mount);
			pending=t;
		}

		internal static bool Arrived(float travelledSq,float errorSq) => travelledSq>=1 && errorSq<=256;
		internal static bool Current(long stamp,long actual,long age,long rider,long actor,long user,long epoch,long currentEpoch) =>
			stamp>0 && stamp==actual && age>=-TimeSpan.TicksPerSecond*3 && age<=TimeSpan.TicksPerSecond*60 &&
			actor!=0 && rider==actor && user==0 && currentEpoch==epoch;

		[HarmonyPatch(typeof(Player),"UpdateTeleport",typeof(float))]
		private static class Arrival
		{
			private static void Postfix(Player __instance)
			{
				var t=pending;
				if (t==null || __instance!=Player.m_localPlayer || __instance.IsTeleporting()) return;
				var here=__instance.transform.position;
				float now=Time.unscaledTime;
				if (!Plugin.Ready || __instance.IsDead() || __instance.GetZDOID()!=t.Player || now>t.Deadline ||
					!Arrived((here-t.Start).sqrMagnitude,(here-t.Target).sqrMagnitude)) { pending=null; return; }
				if (now<t.RetryLanding) return;
				if (t.LandingDeadline==0f) t.LandingDeadline=now+2f;
				if (!Landing(here,t,out var point))
				{
					if (now<t.LandingDeadline) { t.RetryLanding=now+.35f; return; }
					pending=null;
					Refuse("No clear ground for your mount at this portal."); return;
				}
				pending=null;
				t.Target=here;
                t.Deadline=Time.unscaledTime+10f;
                arriving=t;
                var packet=ArrivalPacket(t,point);
				if (ZNet.instance.IsServer()) Apply(ZNet.GetUID(),packet);
				else if (ZNet.instance.GetServerPeer() is ZNetPeer peer)
				{
					ZDOMan.instance.ForceSendZDO(t.Player);
					rpc.SendPackage(peer.m_uid,packet);
				}
			}
		}
		internal static ZPackage ArrivalPacket(Trip t,Vector3 point)
		{
			var packet=new ZPackage();
			packet.Write(t.Mount); packet.Write(t.Cargo); packet.Write(t.Stamp); packet.Write(t.Epoch);
			packet.Write(t.Gear); packet.Write(t.Origin); packet.Write(point);
			packet.SetPos(0);
			return packet;
		}
		internal static readonly float[] ExitAngles={0,22,-22,45,-45,68,-68,90,-90,120,-120,150,-150,180};
		internal static float ExitDistance(float radius,int ring)
		{
			float first=Math.Min(9f,radius+1.1f);
			return first+(Math.Min(9f,Math.Max(7.5f,first))-first)*ring/6f;
		}
		private static bool Landing(Vector3 here,Trip t,out Vector3 point)
		{
			int floor=LayerMask.GetMask("terrain","piece","Default","static_solid");
			int solid=floor|LayerMask.GetMask("Default_small","vehicle");
			int obstacles=solid|LayerMask.GetMask("character","character_net");
			float r=t.Radius,h=Mathf.Max(2*r,t.Height);
			var forward=Vector3.ProjectOnPlane(t.Forward,Vector3.up).normalized;
			if (forward.sqrMagnitude<.5f) forward=Vector3.forward;
			// Prefer the exit fan, then use side and rear lanes only if the front is blocked.
			for(int pass=0;pass<2;pass++)
			for(int ring=0;ring<=6;ring++)
			for(int lane=pass==0?0:7;lane<(pass==0?7:ExitAngles.Length);lane++)
			{
				var direction=Quaternion.AngleAxis(ExitAngles[lane],Vector3.up)*forward;
				var offset=direction*ExitDistance(r,ring);
				if (!Physics.Raycast(here+offset+Vector3.up*1.2f,Vector3.down,out var hit,3.7f,floor,QueryTriggerInteraction.Ignore) ||
					hit.normal.y<.72f) continue;
				point=hit.point+Vector3.up*.15f;
				if (Physics.Linecast(here+Vector3.up,point+Vector3.up,solid,QueryTriggerInteraction.Ignore) ||
					Physics.CheckCapsule(point+Vector3.up*r,point+Vector3.up*(h-r),r,obstacles,QueryTriggerInteraction.Ignore) ||
					Physics.CheckCapsule(point+Vector3.up*.35f,point+Vector3.up*(t.RiderTop-.35f),.35f,obstacles,QueryTriggerInteraction.Ignore)) continue;
				float width=Mathf.Min(r*.7f,1.5f);
				var side=Vector3.Cross(direction,Vector3.up)*width;
				if (Supported(point+side) && Supported(point-side) && Supported(point+direction*width) && Supported(point-direction*width)) return true;
			}
			point=default;
			return false;
			bool Supported(Vector3 sample) => Physics.Raycast(sample+Vector3.up*.45f,Vector3.down,out var support,1.2f,floor,
				QueryTriggerInteraction.Ignore) && support.normal.y>=.7f;
		}

		// Only the original rider can reach the just-delivered saddle, including the single
		// epoch increment while the ride request transfers control to that rider.
		internal static bool ExitWindow(long age,long expected,long epoch,bool granted,float riderSq,float mountSq) =>
			age>=0 && age<=TimeSpan.TicksPerSecond*10 && (epoch==expected || granted && epoch==expected+1) &&
			riderSq<=4f && mountSq<=4f;
		internal static bool ExitReach(GroundMount mount,Player p)
		{
			var d=mount.Data;
			if (!p || !mount.Body || d==null || !ZNet.instance || d.GetLong(Departure)!=0 ||
				d.GetLong(Departure+".rider")!=p.GetPlayerID() || p.GetPlayerID()==0) return false;
			long arrived=d.GetLong(Departure+".arrived");
			if (arrived<=0 || !ExitWindow(ZNet.instance.GetTime().Ticks-arrived,d.GetLong(Departure+".epoch"),d.GetLong(GroundMount.Epoch),
				d.GetLong(ZDOVars.s_user)==p.GetZDOID().UserID,(p.transform.position-d.GetVec3(Departure+".exit",Vector3.positiveInfinity)).sqrMagnitude,
				(mount.Body.transform.position-d.GetVec3(Departure+".landing",Vector3.positiveInfinity)).sqrMagnitude)) return false;
			return !Physics.Linecast(p.transform.position+Vector3.up,mount.Body.transform.position+Vector3.up,
				LayerMask.GetMask("terrain","piece","Default","static_solid","vehicle"),QueryTriggerInteraction.Ignore);
		}

		private static IEnumerator Receive(long sender,ZPackage packet)
		{
			if (packet.Size()!=72 || !ZNet.instance || !ZNet.instance.IsServer() || ZNet.instance.GetPeer(sender)?.IsReady()!=true) yield break;
			// The client may report arrival before its position update reaches the host.
			packet.SetPos(60);
			var point=packet.ReadVector3();
			for(int i=0;i<12 && Plugin.Ready && ZNet.instance;i++)
			{
				var p=PlayerData(sender);
				if (p==null || (p.GetPosition()-point).sqrMagnitude<=144f) break;
				yield return new WaitForSeconds(.25f);
			}
			if (Plugin.Ready && ZNet.instance) Apply(sender,packet);
		}
		private static IEnumerator Reply(long sender,ZPackage packet)
		{
			if (ZNet.instance && ZNet.instance.GetServerPeer()?.m_uid==sender && packet.Size()==4)
			{ arriving=null; Refuse("Your mount could not complete the portal trip."); }
			yield break;
		}
		private static ZDO PlayerData(long sender) => ZNet.instance.GetAllCharacterZDOS().Find(x=>x.m_uid.UserID==sender && x.GetOwner()==sender);
		private static void Apply(long sender,ZPackage packet)
		{
			packet.SetPos(0);
			if (Move(sender,packet)) return;
			if (sender==ZNet.GetUID()) { arriving=null; Refuse("Your mount could not complete the portal trip."); }
			else { var reply=new ZPackage(); reply.Write(0); rpc.SendPackage(sender,reply); }
		}
		private static bool Move(long sender,ZPackage packet)
		{
			var player=PlayerData(sender);
			Vector3 here=sender==ZNet.GetUID() && Player.m_localPlayer ? Player.m_localPlayer.transform.position : player?.GetPosition() ?? default;
			var d=ZDOMan.instance.GetZDO(packet.ReadZDOID());
			var cargo=packet.ReadZDOID();
			long stamp=packet.ReadLong(),epoch=packet.ReadLong(),gear=packet.ReadLong();
			var origin=packet.ReadVector3();
			var point=packet.ReadVector3();
			if (player==null || player.GetBool(ZDOVars.s_dead) || d==null || !MountRuntime.Policy.Enabled ||
				!((here-point).sqrMagnitude<=144f) || !((point-d.GetVec3(Departure+".target",Vector3.zero)).sqrMagnitude<=784f)) return false;
			long actor=player.GetLong(ZDOVars.s_playerID);
			if (!Current(stamp,d.GetLong(Departure),ZNet.instance.GetTime().Ticks-stamp,d.GetLong(Departure+".rider"),actor,
				d.GetLong(ZDOVars.s_user),epoch,d.GetLong(GroundMount.Epoch)) || !MountIdentity.Domesticated(d) ||
				!MountAccess.Allows(d,actor) || RideBridge.Blocked(d) || !d.GetBool(ZDOVars.s_haveSaddleHash) ||
				d.GetFloat(ZDOVars.s_health,1)<=0 || gear!=d.GetLong(GroundMount.EquipmentRevision)) return false;
			var prefab=ZNetScene.instance.GetPrefab(d.GetPrefab());
			if (!prefab || !prefab.TryGetComponent<Character>(out var body) || !MountIdentity.Safe(body,d)) return false;
			// Companions may already have transferred a normal follower to its own landing spot.
			bool delivered=(d.GetPosition()-here).sqrMagnitude<=144f && (origin-here).sqrMagnitude>144f;
			if (!delivered && !((d.GetPosition()-origin).sqrMagnitude<=32*32)) return false;
			var obj=ZNetScene.instance.FindInstance(d.m_uid);
			if (obj && (!obj.TryGetComponent<Character>(out var live) || live.IsDead())) return false;
			var token=d.GetString(MountCargo.Token);
			ZDO vault=null;
			if (cargo!=ZDOID.None)
			{
				vault=ZDOMan.instance.GetZDO(cargo);
				if (vault==null || vault.GetPrefab()!=MountCargo.Prefab.GetStableHashCode() ||
					!MountCargo.Valid(token) || vault.GetString(MountCargo.Token)!=token || !RidingItems.Bags(d.GetString(GroundMount.Bags)) ||
					!((vault.GetPosition()-origin).sqrMagnitude<=32*32 || (vault.GetPosition()-d.GetPosition()).sqrMagnitude<=144f)) return false;
				var chest=ZNetScene.instance.FindInstance(cargo);
				if (chest && chest.GetComponent<Container>()?.IsInUse()==true) return false;
			}
			else if (token.Length!=0 && RidingItems.Bags(d.GetString(GroundMount.Bags))) return false;
			if (!d.IsOwner()) d.SetOwner(ZNet.GetUID());
			d.Set(Departure,0L);
			d.Set(Departure+".arrived",ZNet.instance.GetTime().Ticks);
			d.Set(Departure+".epoch",epoch);
			d.Set(Departure+".exit",here);
			d.Set(Departure+".landing",point);
			Relocate(d,point);
			if (d.GetBool(ZDOVars.s_patrol))
			{
				d.Set(ZDOVars.s_patrolPoint,point);
				if (obj) obj.GetComponent<BaseAI>()?.SetPatrolPoint();
			}
			if (vault!=null) Relocate(vault,point+Vector3.up*.4f);
			ZDOMan.instance.ForceSendZDO(d.m_uid);
			return true;
		}
		private static void Relocate(ZDO d,Vector3 point)
		{
			if (!d.IsOwner()) d.SetOwner(ZNet.GetUID());
			var obj=ZNetScene.instance.FindInstance(d.m_uid);
			if (obj)
			{
				obj.transform.position=point;
				if (obj.TryGetComponent<Rigidbody>(out var rb))
				{
					rb.position=point;
					if (!rb.isKinematic) rb.linearVelocity=rb.angularVelocity=Vector3.zero;
				}
			}
			d.SetPosition(point);
			d.Set(ZDOVars.s_velHash,Vector3.zero);
			d.Set(ZDOVars.s_bodyVelHash,Vector3.zero);
			d.Set(ZDOVars.s_bodyAVelHash,Vector3.zero);
			d.SetConnection(ZDOExtraData.ConnectionType.SyncTransform,ZDOID.None);
			ZDOMan.instance.ForceSendZDO(d.m_uid);
		}
	}
}
