using System;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Taming
{
	internal sealed class GroundMount
	{
		internal const string EquipmentRevision = "KT.EquipmentRevision.v1";
		internal const string Gear = "KT.Saddle.v1", Bags = "KT.Bags.v1", Override = "KT.Placement.v1", Session = "KT.Ride.v1", Epoch = "KT.RideEpoch.v1";
		internal readonly Character Body;
		internal readonly MonsterAI Brain;
		internal float NextEdit;
		internal readonly Tameable Tame;
		internal readonly ZNetView View;
		internal readonly string Species;
		internal readonly string prefabName;
		internal string FitId => MountIdentity.FitKey(prefabName,Species,MountRuntime.Policy);
		internal ZDO Data => View ? View.GetZDO() : null;
		internal Sadle Controller;
		internal MountFit Fit;
		private GameObject handle;
		// Lox already registers the saddle RPCs. Reuse that controller, with Kratyr gear and seat.
		private readonly Sadle loxSaddle;
		private readonly ItemDrop loxItem;
		private readonly Transform loxSeat;
		private readonly string loxPose,loxLabel;
		private readonly float loxRange;
		private readonly System.Collections.Generic.List<Renderer> loxArt;
		private BoxCollider target;
		private long priorEquipment=-1;
		private string priorGear, priorBags, priorOverride;
		private MountPlacement priorProfile;
		private bool priorAllowsOverrides;
		private float missingSince, retryFit;
		private string lastFailure;
		internal string LocalRide;
		internal readonly bool Native;
		// Native gear retains its own synchronization, attachment and removal.
		internal GroundMount(Sadle saddle,Character body,MonsterAI ai,ZNetView view)
		{
			Native=true;
			LoadFactor=NativeLoad(body);
			Controller=saddle;
			Body=body;
			Brain=ai;
			View=view;
			Tame=saddle.GetTameable();
			Species=ZNetScene.instance.GetPrefab(view.GetZDO().GetPrefab())?.name ?? body.name;
		}
		private string indexedCargo;
		internal void TrackCargo()
		{
			var d = Data;
			string id = d != null && RidingItems.Bags(d.GetString(Bags)) ? d.GetString(MountCargo.Token) : "";
			if (indexedCargo == id) return;
			MountCargo.Track(this,indexedCargo,false);
			indexedCargo = id;
			MountCargo.Track(this,id,true);
		}
		internal bool Occupied => Data?.GetLong(ZDOVars.s_user) != 0 && Data != null;
		internal GroundMount(Character c, Tameable tame, ZNetView view, string species,bool lox=false,string prefab=null)
		{
			Body = c;
			Brain = c.GetComponent<MonsterAI>();
			Tame = tame;
			View = view;
			Species = species;
			prefabName=prefab;
			if (lox)
			{
				loxSaddle=Controller=tame.m_saddle;
				loxItem=tame.m_saddleItem;
				loxSeat=Controller.m_attachPoint;
				loxPose=Controller.m_attachAnimation;
				loxLabel=Controller.m_hoverText;
				loxRange=Controller.m_maxUseRange;
				handle=Controller.gameObject;
				handle.SetActive(false);
				loxArt=new();
				foreach(var r in handle.GetComponentsInChildren<Renderer>(true))
					if (r.enabled) { loxArt.Add(r); r.enabled=false; }
				MountRuntime.Controllers.Add(Controller,this);
			}
			View.Register<long,bool>("KT_GuestRide1", ChangeGuestRiding);
			View.Register<long,int>("KT_Response1", ChangeResponse);
			View.Register<string, long>("KT_Ride1", RequestRide);
			View.Register<string>("KT_Release1", Release);
			View.Register<string>("KT_ResumeRide1", ResumeRide);
			View.Register("KT_EquipmentOwner1", EquipmentOwner);
			View.Register("KT_CargoOwner2", CargoOwner);
		}
		internal bool Profile(out MountPlacement p)
		{
			p = null;
			return MountRuntime.Policy?.Enabled == true && MountRuntime.Policy.Species.TryGetValue(FitId, out p);
		}
		internal MountPlacement Effective(MountPlacement basic)
		{
			var raw=Data.GetString(Override);
			if (raw.Length==0 || !MountRuntime.Policy.IndividualOverrides) return basic;
			var individual=MountDocument.Decode(raw);
			// Keep a previous individual fit dormant until its gear style returns.
			return individual.Posture==basic.Posture?individual:basic;
		}
		internal bool Near(Player player)
		{
			if (!player || !Body || !Body.GetCollider())
				return false;
			Vector3 pos = player.transform.position + Vector3.up;
			return Vector3.Distance(Body.GetCollider().bounds.ClosestPoint(pos), pos) <= 3f ||
				Fit?.Seat && Vector3.Distance(Fit.Seat.position,player.transform.position)<=3f;
		}
		internal bool Allowed(Player p) => Near(p) && Authorized(p);
		internal bool CargoAllowed(Player p) => p && Body && Data!=null &&
			MountCargo.InRange((p.transform.position-Body.transform.position).sqrMagnitude,Data.GetLong(ZDOVars.s_user),p.GetZDOID().UserID) &&
			RidingItems.Bags(Data.GetString(Bags)) && Authorized(p);
		internal const string ResponseKey = "KT.Response.v1";
		internal static int Response(Character body,int value)
		{
			var m=MountRuntime.Known(body);
			var player=Player.m_localPlayer;
			if (!Plugin.Ready || m==null || m.Native || !player || m.Data is not ZDO d || !m.Profile(out _)) return -1;
			int current=d.GetInt(ResponseKey,0);
			if (value>=0 && value<=3 && value!=current && MountRuntime.ReadyForBook(m,player,d.GetLong(EquipmentRevision)))
				m.View.InvokeRPC("KT_Response1",d.GetLong(Epoch),value);
			return current;
		}
		private void ChangeResponse(long sender,long expected,int value)
		{
			var d=Data;
			if (!Plugin.Ready || d==null || !d.IsOwner() || CreatureCargo.Busy(d) || value<0 || value>3
				|| d.GetLong(Epoch)!=expected || expected==long.MaxValue || d.GetLong(ZDOVars.s_user)!=0
				|| !MountRuntime.ReadyForBook(this,MountAccess.Sender(sender),d.GetLong(EquipmentRevision))) return;
			d.Set(ResponseKey,value);
			d.Set(Epoch,expected+1);
			ZDOMan.instance.ForceSendZDO(d.m_uid);
		}

		private const string SharedBy = "KT.GuestRiding.Owner.v1";
		private bool EligibleBody(ZDO d) => !Body.IsDead() && (Body.IsTamed() || MountIdentity.Managed(d)) &&
			MountIdentity.Safe(Body,d) && !Body.GetComponent<Growup>();
		private bool Authorized(Player p) => Data != null && MountAccess.Allows(Data,p) && EligibleBody(Data);

		// Riding is a separate permission. Never use this for equipment, cargo or portal transport.
		private float resizeUntil=-1;
		internal void RefreshSeat()
		{
			Fit?.SyncSeatScale();
			// A large shrink can move the seat beyond Near before Player.UpdateAttach runs.
			if (Occupied && Controller && Player.m_localPlayer && Player.m_localPlayer.GetDoodadController() as Sadle==Controller)
				resizeUntil=Time.fixedTime+2*Time.fixedDeltaTime;
		}
		internal bool RideNear(Player p) => Near(p) || MountedPortal.ExitReach(this,p) ||
			(Time.fixedTime<=resizeUntil && p && p==Player.m_localPlayer && p.IsAttached() && Controller &&
				p.GetDoodadController() as Sadle==Controller && Data?.GetLong(ZDOVars.s_user)==p.GetZDOID().UserID);
		internal bool RideAllowed(Player p)
		{
			if (!RideNear(p) || p.IsDead() || p.IsTeleporting() || Data is not ZDO d) return false;
			if (MountAccess.Allows(d,p)) return EligibleBody(d);
			long granted=d.GetLong(SharedBy);
			return !Native && granted!=0 && p.GetPlayerID()!=0 && MountAccess.SharingOwner?.Invoke(d)==granted && EligibleBody(d);
		}

		internal static bool? GuestRiding(Character body,bool? enable)
		{
			var m=MountRuntime.Known(body);
			var player=Player.m_localPlayer;
			if (!Plugin.Ready || m==null || m.Native || !player || m.Data is not ZDO d || !m.Profile(out _)) return null;
			long owner=MountAccess.SharingOwner?.Invoke(d) ?? 0;
			if (owner==0 || owner!=player.GetPlayerID()) return null;
			bool shared=d.GetLong(SharedBy)==owner;
			if (enable.HasValue && enable.Value!=shared && MountRuntime.ReadyForBook(m,player,d.GetLong(EquipmentRevision)))
				m.View.InvokeRPC("KT_GuestRide1",d.GetLong(Epoch),enable.Value);
			return shared;
		}

		internal static bool MayShare(long actor,long owner,long occupant,long expected,long epoch) =>
			actor!=0 && actor==owner && occupant==0 && expected==epoch && epoch<long.MaxValue;

		private void ChangeGuestRiding(long sender,long expected,bool enable)
		{
			var d=Data;
			if (!Plugin.Ready || Native || d==null || !d.IsOwner() || CreatureCargo.Busy(d)) return;
			var player=MountAccess.Sender(sender);
			long owner=MountAccess.SharingOwner?.Invoke(d) ?? 0;
			if (!player || !MayShare(player.GetPlayerID(),owner,d.GetLong(ZDOVars.s_user),expected,d.GetLong(Epoch)) ||
				!MountRuntime.ReadyForBook(this,player,d.GetLong(EquipmentRevision))) return;
			d.Set(SharedBy,enable ? owner : 0L);
			d.Set(Epoch,expected+1);
			ZDOMan.instance.ForceSendZDO(d.m_uid);
		}
		internal static float NativeLoad(Character body) => body && body.GetCollider() ? MountFit.CarryFactor(body.GetCollider().bounds.size.y,.55f) : 0f;
		internal bool TooSmall => Fit!=null && Fit.Capacity(Body)<=0;
		internal float LoadFactor {get;private set;}=1f;
		internal bool CanRide(Player p) => RideProblem(p)==null;
		internal string RideProblem(Player p)
		{
			if (!RideAllowed(p) || !Profile(out _)) return "Move closer and check mount permissions.";
			if (!MountAccess.Admitted(Data,p.GetPlayerID())) return "This mount must follow its handler first. Shared mounts use the owner's command points.";
			if (Fit==null || !Controller || !Controller.gameObject.activeSelf) return "Fit a compatible saddle or back carrier.";
			if (TooSmall) return MountRuntime.Small;
			Fit.SyncSeatScale();
			if (Fit.SeatProblem(Body) is string problem) return problem;
			if (Body.IsFlying() && !RideFlight.Hoverer(Species) || Brain.m_randomFly && !RideFlight.Supported(Species)) return "Wait for the creature to land.";
			if (Brain.IsSleeping()) return "Wait for the creature to wake up.";
			if (Body.InAttack()) return "Wait for the creature to finish its attack.";
			if (Body.InLiquid() && !Body.InWater() || Body.InLava() || Body.InWater() && Fit.Seat.position.y<Body.GetLiquidLevel()-1f) return "Move to clear water with the seat near the surface.";
			if (!Fit.ClearSeat(p)) return "The seat is obstructed. Move away from walls and ceilings.";
			return Fit.Exit(p,out _) ? null : "No room to dismount here. Move into the open.";
		}
		internal void Refresh()
		{
			var d = Data;
			if (d == null)
				return;
			TrackCargo();
			string gear = d.GetString(Gear), bags = d.GetString(Bags), individual = d.GetString(Override);
			Profile(out var basic);
			Fit?.SyncSeatScale();
			if (Occupied && Fit != null && gear == priorGear)
				return; // Freeze a committed placement for the current rider.
			long revision=d.GetLong(EquipmentRevision);
			if (revision==priorEquipment && gear == priorGear && bags == priorBags && basic == priorProfile && individual == priorOverride && priorAllowsOverrides == MountRuntime.Policy.IndividualOverrides && (Fit == null ? retryFit == 0 || Time.unscaledTime < retryFit : Fit.HasBone))
				return;
			priorEquipment=revision;
			priorGear = gear;
			priorBags = bags;
			priorProfile = basic;
			priorOverride = individual;
			priorAllowsOverrides = MountRuntime.Policy.IndividualOverrides;
			if (gear.Length == 0 || basic == null || !MountEquipment.Item(gear))
			{
				Hide();
				return;
			}
			try
			{
				var p = Effective(basic);
				if (!MountEquipment.Fits(gear, p.Posture))
				{
					Hide();
					return;
				}
				if (Fit == null || !Fit.HasBone || Fit.Path != p.Bone)
				{
					Hide();
					Fit = new MountFit(Body, p);
				}
				Fit.Apply(p);
				Fit.Show(gear, bags, TackArt.Dyeable(gear) ? RideBridge.ReadItem(d,Gear)?.m_variant ?? 0 : 0);
				if (!handle)
				{
					handle = new GameObject("KT Saddle Control");
					handle.SetActive(false);
					handle.transform.SetParent(Body.transform, false);
					var native = MountEquipment.NativeSaddle;
					handle.layer = native ? native.gameObject.layer : Body.gameObject.layer;
					target = handle.AddComponent<BoxCollider>();
					target.isTrigger = native?.GetComponent<Collider>()?.isTrigger ?? true;
					Controller = handle.AddComponent<Sadle>();
					MountRuntime.Controllers.Add(Controller, this);
				}
				if (!loxSaddle)
				{
					handle.transform.localPosition = Fit.Interaction.localPosition;
					target.size = Fit.InteractionSize;
				}
				Controller.m_attachPoint = Fit.Seat;
				Controller.m_attachAnimation = p.Pose == "native" ? MountEquipment.NativePose : p.Pose;
				Controller.m_hoverText = MountEquipment.Item(gear).m_itemData.m_shared.m_name;
				Controller.m_maxUseRange = Mathf.Max(4f, Mathf.Max(p.MaxHeight,Body.GetCollider().bounds.size.y) + 2f);
				if (Tame)
				{
					Tame.m_saddleItem = MountEquipment.Item(gear);
					Tame.m_saddle = Controller;
				}
				handle.SetActive(true);
				retryFit = 0;
				lastFailure = null;
			}
			catch (Exception ex)
			{
				Hide();
				retryFit = Time.unscaledTime + 30;
				string reason = ex.GetBaseException().Message;
				if (lastFailure != reason)
					Plugin.Log.LogWarning(Species + " mount unavailable: " + reason);
				lastFailure = reason;
			}
		}
		private void Hide()
		{
			MountRuntime.ForceEnd(this);
			if (handle)
				handle.SetActive(false);
			if (Tame && Tame.m_saddle == Controller)
			{
				Tame.m_saddle = null;
				Tame.m_saddleItem = null;
			}
			Fit?.Dispose();
			Fit = null;
		}
		internal void Dispose()
		{
			Observe(0);
			if (CreatureCargo.Busy(Data)) CreatureCargo.Close();
			MountCargo.Track(this,indexedCargo,false);
			MountedControls.EndRide(this);
			MountRuntime.ForceEnd(this);
			if (Controller)
				MountRuntime.Controllers.Remove(Controller);
			Hide();
			if (loxSaddle && Tame)
			{
				Tame.m_saddle=loxSaddle;
				Tame.m_saddleItem=loxItem;
				loxSaddle.m_attachPoint=loxSeat;
				loxSaddle.m_attachAnimation=loxPose;
				loxSaddle.m_hoverText=loxLabel;
				loxSaddle.m_maxUseRange=loxRange;
				foreach(var r in loxArt) if (r) r.enabled=true;
			}
			else if (handle && loxArt==null) UnityEngine.Object.Destroy(handle);
		}
		private void CargoOwner(long sender)
		{
			if (Data?.IsOwner()==true && !Occupied && !CreatureCargo.Busy(Data) && CargoAllowed(MountAccess.Sender(sender)))
				Data.SetOwner(sender);
		}
		internal void EquipmentOwner(long sender)
		{
			if (Data?.IsOwner() == true && !Occupied && !CreatureCargo.Busy(Data) && Allowed(MountAccess.Sender(sender)))
				Data.SetOwner(sender);
		}
		internal static bool ValidRequest(string token, long expected, long actual, long user) =>
			Guid.TryParseExact(token, "N", out _) && expected == actual && actual < long.MaxValue && user == 0;

		internal void RequestRide(long sender, string token, long expected)
		{
			var d = Data;
			if (d == null || !d.IsOwner() || CreatureCargo.Busy(d) || !ValidRequest(token, expected, d.GetLong(Epoch), d.GetLong(ZDOVars.s_user)))
				return;
			var actor = MountAccess.Sender(sender);
			Refresh();
			if (!CanRide(actor) || actor.IsAttached() || actor.GetDoodadController() != null)
				return;
			MountAccess.Wake(d);
			d.Set(Epoch, expected + 1);
			d.Set(Session, token);
			d.Set(MountRuntime.LastRide, token);
			d.Set(ZDOVars.s_user, sender);
			MountRuntime.ResetControls(Controller);
			d.SetOwner(sender);
			ZDOMan.instance.ForceSendZDO(d.m_uid);
		}
		internal static bool MayRelease(long sender, long user, string expected, string actual) =>
			sender != 0 && sender == user && !string.IsNullOrEmpty(expected) && actual == expected;
		internal void Release(long sender, string token)
		{
			var d = Data;
			if (d?.IsOwner() != true || !MayRelease(sender, d.GetLong(ZDOVars.s_user), token, d.GetString(Session)))
				return;
			ClearSession();
		}
		private void ClearSession()
		{
			var d = Data;
			if (d?.IsOwner() != true)
				return;
			d.Set(ZDOVars.s_user, 0L);
			if (RideFlight.Hoverer(Species) && d.GetLong(LandedRider)!=0) d.Set(LandedRider,0L);
			d.Set(Session, "");
			missingSince = 0;
			if (Controller)
				MountRuntime.ResetControls(Controller);
		}
		// Monstrum's StartDoodadControl postfix claims these prefabs even with a Kratyr seat.
		// Release its input flag before its UpdateDoodadControls reads the boarding press as an exit.
		private void PreferKratyrControls(Player player)
		{
			if (!MountSettings.MonstrumMount(Species) || player!=Player.m_localPlayer ||
				player.GetDoodadController() as Sadle!=Controller || !MountRuntime.Controllers.ContainsKey(Controller)) return;
			var type=HarmonyLib.AccessTools.TypeByName("Monstrum.StartRidingMountPatch_Monstrum");
			if (type==null) return;
			var rider=HarmonyLib.AccessTools.DeclaredField(type,"RidingHumanoid");
			var active=HarmonyLib.AccessTools.DeclaredField(type,"RidingMountMonstrum");
			if (active?.IsStatic==true && active.FieldType==typeof(bool) && rider?.IsStatic==true &&
				rider.GetValue(null) as Character==Body && active.GetValue(null) is true)
			{
				active.SetValue(null,false);
				rider.SetValue(null,null);
				Plugin.Log.LogInfo("Kratyr saddle controls active on "+Species+".");
			}
		}

		internal bool Attach(Player p, string token)
		{
			if (!Data.IsOwner() || Data.GetLong(ZDOVars.s_user) != p.GetZDOID().UserID || Data.GetString(Session) != token)
				return false;
			Refresh();
			if (!Controller || Fit == null || !CanRide(p) || p.GetDoodadController() != null || p.IsAttached())
			{
				ClearSession();
				return false;
			}
			if (!Fit.Exit(p, out var exit))
			{
				ClearSession();
				return false;
			}
			Recovered();
			LocalRide = token;
			p.StartDoodadControl(Controller);
			PreferKratyrControls(p);
			p.AttachStart(Fit.Seat, Body.gameObject, false, false, false, Controller.m_attachAnimation, Fit.Seat.InverseTransformPoint(exit), null);
			LoadFactor=Fit.Capacity(Body);
			MountedControls.StartRide(this);
			if (LoadFactor<1f) MountRuntime.Message("You are too heavy for "+Localization.instance.Localize(Body.GetHoverName())+". Movement speed reduced by "+(1f-LoadFactor).ToString("P0")+".");
			return true;
		}
		private float ownershipDeadline, nextRequest;
		internal bool AwaitingControl(Player p)
		{
			var d=Data;
			return !Native && p && d!=null && !d.IsOwner() && MountRuntime.Riding(p)==this &&
				MayRelease(p.GetZDOID().UserID,d.GetLong(ZDOVars.s_user),LocalRide,d.GetString(Session));
		}
		internal static bool Recoverable(float deadline,float now,bool sameSession) =>
			sameSession && (deadline==0 || now<deadline);
		internal bool RecoverControl(Player p)
		{
			float now=Time.unscaledTime;
			if (!Recoverable(ownershipDeadline,now,AwaitingControl(p)) || !RideAllowed(p) || !Profile(out _)) return false;
			if (ownershipDeadline==0)
			{
				ownershipDeadline=now+3f;
				if (RideMobility.RiderSlimeJump(this))
					Plugin.Log.LogInfo($"Recovering shared slime ride during jump {Data.m_uid}");
			}
			if (now>=nextRequest)
			{
				nextRequest=now+.6f;
				View.InvokeRPC("KT_ResumeRide1",LocalRide);
			}
			return true;
		}
		internal void Recovered() => ownershipDeadline=nextRequest=0;
		private void ResumeRide(long sender,string token)
		{
			var d=Data;
			if (d==null || !d.IsOwner() || sender==d.GetOwner() || !Profile(out _) ||
				!MayRelease(sender,d.GetLong(ZDOVars.s_user),token,d.GetString(Session)) ||
				!RideAllowed(MountAccess.Sender(sender))) return;
			// Return simulation only to the rider of the existing session. No new grant or equipment change.
			missingSince=0;
			d.SetOwner(sender);
			ZDOMan.instance.ForceSendZDO(d.m_uid);
		}
		private const string LandedRider="KT.DrakeLanded.v1";
		private bool remoteLanded;
		internal static bool ShowLanded(long occupant,long owner,long landed) =>
			occupant!=0 && occupant==owner && occupant==landed;

		// Character.Land/TakeOff trigger the owner's Animator directly. Mirror only
		// the pose, without running flight physics or spawning takeoff effects.
		internal void SyncAppearance()
		{
			var d=Data;
			if (d==null || !Body || Native) return;
			long occupant=d.GetLong(ZDOVars.s_user);
			if (observer!=null || (occupant!=0 && RideView.StabilizeRider))
				Observe(RideView.StabilizeRider && Fit!=null ? occupant : 0);
			if (!RideFlight.Hoverer(Species) || Body.IsDead()) return;
			long landed=d.GetLong(LandedRider);
			if (d.IsOwner())
			{
				remoteLanded=false;
				long next=occupant!=0 && occupant==d.GetOwner() && !Body.IsFlying() ? occupant : 0;
				if (next!=landed) d.Set(LandedRider,next);
				return;
			}
			bool ground=ShowLanded(occupant,d.GetOwner(),landed);
			if (ground==remoteLanded) return;
			var animator=Body.GetComponentInChildren<Animator>();
			if (!animator) return;
			animator.ResetTrigger(ground ? "fly_takeoff" : "fly_land");
			animator.SetBool("flying",!ground);
			animator.SetTrigger(ground ? "fly_land" : "fly_takeoff");
			remoteLanded=ground;
		}

		private RideView.RiderVisual observer;
		private void Observe(long peer)
		{
			if (observer!=null)
			{
				if (observer.Tracks(peer)) return;
				observer.Stop();
				observer=null;
			}
			var local=Player.m_localPlayer;
			if (peer==0 || !local || local.GetZDOID().UserID==peer || Fit==null) return;
			observer=RideView.RiderVisual.Start(MountAccess.Sender(peer),this,peer);
		}
		// Boarding still requires minimum height. Never drop a seated rider during a size ability.
		internal static float SeatedLoad(float capacity,bool resized) => capacity==0 && resized ? .35f : capacity;

		internal void CheckSession()
		{
			var d = Data;
			long occupant=d?.GetLong(ZDOVars.s_user) ?? 0;
			if (d == null || occupant==0)
			{
				missingSince = 0;
				return;
			}
			var local = Player.m_localPlayer;
			if (local && local.GetDoodadController() as Sadle == Controller && Controller)
			{
				if (!d.IsOwner() && RecoverControl(local)) return;
				string issue=!d.IsOwner() ? "ownership changed" : d.GetString(Session)!=LocalRide ? "ride session changed" :
					Fit==null || !Fit.HasBone ? "seat missing" : !Profile(out _) ? "profile disabled" :
					!RideAllowed(local) ? "access or proximity changed" : null;
				if (issue!=null) MountRuntime.ForceEnd(this,issue);
				else
				{
					// Clearance is a boarding and exit constraint. A moving saddle passing a
					// wall, branch or terrain must not eject the attached rider.
					Fit.SyncSeatScale();
					LoadFactor=SeatedLoad(Fit.Capacity(Body),d.GetBool("KratyrCompanions.NormalSize"));
					if (LoadFactor<=0) MountRuntime.ForceEnd(this,"below minimum ride height");
				}
				missingSince = 0;
				return;
			}
			if (!d.IsOwner())
				return;
			if (missingSince == 0)
				missingSince = Time.unscaledTime;
			if (Time.unscaledTime - missingSince > 10)
				ClearSession();
		}

		internal static string EquipmentSlot(string id, string gear, string bags)
		{
			if (RidingGear.Accessory(id))
				return gear.Length != 0 && bags.Length == 0 ? Bags : null;
			return gear.Length == 0 && (RidingGear.Geometry(id) is MountEquipment.Carrier or MountEquipment.Makeshift or MountEquipment.Riding) ? Gear : null;
		}
		internal bool Equip(Player player, ItemDrop.ItemData item, string id, out string message)
		{
			message = "Equipment could not be fitted.";
			if (!Allowed(player) || !Data.IsOwner() || Occupied || !Profile(out var basic) || !MountEquipment.Fits(id, basic.Posture))
				return false;
			if (RidingGear.RequiresV3(id) && MountRuntime.Policy.Riding.BalanceVersion!=3)
			{ message="Requires riding balance v3 on the host."; return false; }
			if (RidingGear.IsGuard(id) && Data.GetString(MountCargo.Token).Length!=0)
			{ message="Recover the existing cargo before fitting a guard."; return false; }
			bool bag = RidingItems.Bags(id);
			string slot = EquipmentSlot(id, Data.GetString(Gear), Data.GetString(Bags));
			if (slot == null)
			{
				message = "Remove the current equipment or fit a saddle first.";
				return false;
			}
			var inventory = player.GetInventory();
			if (item?.m_dropPrefab != MountEquipment.Item(id).gameObject || item.m_stack != 1 || !inventory.ContainsItem(item))
				return false;
			MountFit probe = null;
			try
			{
				probe = new MountFit(Body, Effective(basic), true);
				if (!probe.HasBone)
				{
					message = "The attachment bone is unavailable.";
					return false;
				}
			}
			finally { probe?.Dispose(); }
			string cargoId = "";
			if (bag)
			{
				if (basic.CargoRows == 0) { message = "This species cannot carry saddlebags."; return false; }
				if (item.m_customData.TryGetValue(MountCargo.Token,out cargoId))
				{
					if (!MountCargo.Valid(cargoId) || !item.m_customData.TryGetValue("KT.CargoWorld.v1",out string world) ||
						world != ZNet.instance.GetWorldUID().ToString() || MountCargo.Attached(cargoId)) { message = "Return these bags to their original world."; return false; }
				}
			}
			Inventory recovered=null;
			if (bag && item.m_customData.TryGetValue(CreatureCargo.Packed,out var backup))
			{
				try { recovered=CreatureCargo.Decode(Convert.FromBase64String(backup),RidingItems.Rows(id)); }
				catch { message="Restore missing item mods before refitting these bags."; return false; }
			}
			var stored=item.Clone();
			stored.m_customData.Remove(CreatureCargo.Packed);
			string saved = EncodeEquipment(stored);
			if (saved.Length > 16384 || !inventory.RemoveOneItem(item))
				return false;
			if (bag) Data.Set(MountCargo.Token, cargoId ?? "");
			Data.Set(slot + ".item", saved);
			Data.Set(slot, id);
			if (recovered!=null) CreatureCargo.Save(Data,recovered);
			Data.Set(EquipmentRevision, Data.GetLong(EquipmentRevision) + 1);
			if (slot==Gear)
				Data.Set(ZDOVars.s_haveSaddleHash, true);
			Refresh();
			message = "Equipment fitted.";
			return true;
		}

		internal static string EncodeEquipment(ItemDrop.ItemData item)
		{
			var pack = new ZPackage();
			item.Save(pack);
			return pack.GetBase64();
		}

		internal static void DecodeEquipment(string bytes, ItemDrop.ItemData item)
		{
			if (string.IsNullOrEmpty(bytes) || bytes.Length > 16384) throw new FormatException("Invalid saved equipment size.");
			var pack = new ZPackage(bytes);
			ItemDrop.ItemData.Load(pack, item, global::Version.Item.NewCheats);
			if (pack.GetPos() != pack.Size() || item.m_stack != 1) throw new FormatException("Invalid saved equipment record.");
		}

		internal bool Remove(Player player, string slot, out string message)
		{
			message = "Equipment could not be removed.";
			if (slot==Gear && Data?.GetString(Bags).Length>0) { message="Remove the accessory first."; return false; }
			if (!Allowed(player) || Occupied || !Transfer(Data,player,slot,default,false,out message)) return false;
			Refresh();
			return true;
		}

		// A mount can die before its controller is rebuilt, or while a profile is disabled.
		// Only the saved slot and item bytes are needed for a real world drop.
		internal static bool DropSaved(ZDO data,string slot,Vector3 position) =>
			Transfer(data,null,slot,position,true,out _);

		private static bool Transfer(ZDO data,Player player,string slot,Vector3 position,bool drop,out string message)
		{
			message = "Equipment could not be removed.";
			if (data?.IsOwner()!=true) return false;
			string id = data.GetString(slot);
			var prefab = MountEquipment.Item(id);
			if (!prefab)
				return false;
			var item = prefab.m_itemData.Clone();
			item.m_dropPrefab = prefab.gameObject;
			string bytes = data.GetString(slot + ".item");
			try { DecodeEquipment(bytes, item); }
			catch (Exception ex)
			{
				if (!drop) { message = "Saved equipment needs recovery."; return false; }
				item = prefab.m_itemData.Clone();
				item.m_dropPrefab = prefab.gameObject;
				item.m_customData["KT.UnreadEquipment.v1"] = bytes;
				Plugin.Log.LogWarning("Preserved unreadable equipment data on the dropped " + id + ": " + ex.Message);
			}
			item.m_dropPrefab = prefab.gameObject;
			item.m_stack = 1;
			string token = data.GetString(MountCargo.Token);
			if (slot==Bags && token.Length==0 && RidingItems.Bags(id))
			{
				if (!drop && (!player || !player.GetInventory().CanAddItem(item,1))) { message="Make room for the bags."; return false; }
				string issue=CreatureCargo.Spill(data,drop ? position : data.GetPosition(),drop);
				if (issue!=null)
				{
					if (!drop) { message=issue; return false; }
					// Preserve opaque cargo if a modded item is missing at death.
					var remaining=CreatureCargo.Bytes(data);
					if (remaining?.Length>0) item.m_customData[CreatureCargo.Packed]=Convert.ToBase64String(remaining);
				}
				item.m_customData.Remove(MountCargo.Token);
				item.m_customData.Remove("KT.CargoWorld.v1");
			}
			if (slot == Bags && token.Length != 0)
			{
				var vault = MountCargo.Find(token);
				if (!drop)
				{
					string issue=vault ? vault.RemovalProblem(player) : "Open bags beside the creature to reconnect the inventory.";
					if (issue!=null) { message=issue; return false; }
				}
				item.m_customData[MountCargo.Token] = token;
				item.m_customData["KT.CargoWorld.v1"] = ZNet.instance.GetWorldUID().ToString();
			}
			if (drop)
			{
				if (!ItemDrop.DropItem(item, 1, position, Quaternion.identity))
					return false;
			}
			else if (!player.GetInventory().CanAddItem(item, 1) || !player.GetInventory().AddItem(item))
			{
				message = "Your inventory is full.";
				return false;
			}
			if (slot == Bags) { CreatureCargo.Clear(data); data.Set(MountCargo.Token, ""); }
			data.Set(slot, "");
			data.Set(slot + ".item", "");
			data.Set(EquipmentRevision, data.GetLong(EquipmentRevision) + 1);
			if (slot == Gear)
				data.Set(ZDOVars.s_haveSaddleHash, false);
			message = RidingItems.Bags(id) && !drop ? "Saddlebags returned to your inventory." : "Equipment removed.";
			return true;
		}
	}
}
