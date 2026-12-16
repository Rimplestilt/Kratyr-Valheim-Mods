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
		internal ZDO Data => View ? View.GetZDO() : null;
		internal Sadle Controller;
		internal MountFit Fit;
		private GameObject handle;
		private BoxCollider target;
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
			string id = d != null && d.GetString(Bags) == MountEquipment.Bags ? d.GetString(MountCargo.Token) : "";
			if (indexedCargo == id) return;
			MountCargo.Track(this,indexedCargo,false);
			indexedCargo = id;
			MountCargo.Track(this,id,true);
		}
		internal bool Occupied => Data?.GetLong(ZDOVars.s_user) != 0 && Data != null;
		internal GroundMount(Character c, Tameable tame, ZNetView view, string species)
		{
			Body = c;
			Brain = c.GetComponent<MonsterAI>();
			Tame = tame;
			View = view;
			Species = species;
			View.Register<string, long>("KT_Ride1", RequestRide);
			View.Register<string>("KT_Release1", Release);
			View.Register("KT_EquipmentOwner1", EquipmentOwner);
		}
		internal bool Profile(out MountPlacement p)
		{
			p = null;
			return MountRuntime.Policy?.Enabled == true && MountRuntime.Policy.Species.TryGetValue(Species, out p);
		}
		internal MountPlacement Effective(MountPlacement basic)
		{
			return MountDocument.Resolve(basic, Data.GetString(Override), MountRuntime.Policy.IndividualOverrides);
		}
		internal bool Near(Player player)
		{
			if (!player || !Body || !Body.GetCollider())
				return false;
			Vector3 pos = player.transform.position + Vector3.up;
			return Vector3.Distance(Body.GetCollider().bounds.ClosestPoint(pos), pos) <= 3f ||
				Fit?.Seat && Vector3.Distance(Fit.Seat.position,player.transform.position)<=3f;
		}
		internal bool Allowed(Player p) => Data != null && Near(p) && MountAccess.Allows(Data, p) && !Body.IsDead() && (Body.IsTamed() || MountIdentity.Managed(Data)) && MountIdentity.Safe(Body, Data) && !Body.GetComponent<Growup>();
		internal static float NativeLoad(Character body) => body && body.GetCollider() ? MountFit.CarryFactor(body.GetCollider().bounds.size.y,.55f) : 0f;
		internal bool TooSmall => Fit!=null && Fit.Capacity(Body)<=0;
		internal float LoadFactor {get;private set;}=1f;
		internal bool CanRide(Player p) => RideProblem(p)==null;
		internal string RideProblem(Player p)
		{
			if (!Allowed(p) || !Profile(out _)) return "Move closer and check mount permissions.";
			if (Fit==null || !Controller || !Controller.gameObject.activeSelf) return "Fit a compatible saddle or back carrier.";
			if (TooSmall) return MountRuntime.Small;
			if (!Fit.Safe(Body)) return "The seat does not fit this creature. Check the mount placement.";
			if (Body.IsFlying() || Brain.m_randomFly || Body.InWater()) return "Mount on dry ground.";
			if (Brain.IsAlerted() || Brain.IsSleeping()) return "Wait for the creature to be awake and calm.";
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
			if (Occupied && Fit != null && gear == priorGear)
				return; // Freeze a committed placement for the current rider.
			if (gear == priorGear && bags == priorBags && basic == priorProfile && individual == priorOverride && priorAllowsOverrides == MountRuntime.Policy.IndividualOverrides && (Fit == null ? retryFit == 0 || Time.unscaledTime < retryFit : Fit.HasBone))
				return;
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
				Fit.Show(gear, bags.Length != 0);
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
				handle.transform.localPosition = Fit.Interaction.localPosition;
				target.size = Fit.InteractionSize;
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
			MountCargo.Track(this,indexedCargo,false);
			MountedControls.EndRide(this);
			MountRuntime.ForceEnd(this);
			if (Controller)
				MountRuntime.Controllers.Remove(Controller);
			Hide();
			if (handle)
				UnityEngine.Object.Destroy(handle);
		}
		internal void EquipmentOwner(long sender)
		{
			if (Data?.IsOwner() == true && !Occupied && Allowed(MountAccess.Sender(sender)))
				Data.SetOwner(sender);
		}
		internal static bool ValidRequest(string token, long expected, long actual, long user) =>
			Guid.TryParseExact(token, "N", out _) && expected == actual && actual < long.MaxValue && user == 0;

		internal void RequestRide(long sender, string token, long expected)
		{
			var d = Data;
			if (d == null || !d.IsOwner() || !ValidRequest(token, expected, d.GetLong(Epoch), d.GetLong(ZDOVars.s_user)))
				return;
			var actor = MountAccess.Sender(sender);
			Refresh();
			if (!CanRide(actor) || actor.IsAttached() || actor.GetDoodadController() != null)
				return;
			MountAccess.Wake(d);
			d.Set(Epoch, expected + 1);
			d.Set(Session, token);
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
			d.Set(Session, "");
			missingSince = 0;
			if (Controller)
				MountRuntime.ResetControls(Controller);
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
			recheckAt=0;
			LocalRide = token;
			p.StartDoodadControl(Controller);
			p.AttachStart(Fit.Seat, Body.gameObject, false, false, false, Controller.m_attachAnimation, Fit.Seat.InverseTransformPoint(exit), null);
			LoadFactor=Fit.Capacity(Body);
			MountedControls.StartRide(this);
			if (LoadFactor<1f) MountRuntime.Message("You are too heavy for "+Localization.instance.Localize(Body.GetHoverName())+". Movement speed reduced by "+(1f-LoadFactor).ToString("P0")+".");
			return true;
		}
		private float recheckAt;
		internal bool NeedsFitCheck => recheckAt>0 && Time.unscaledTime>=recheckAt;
		internal static bool PersistentIssue(float firstRetry,float now) => firstRetry>0 && now>=firstRetry;
		internal void CheckSession()
		{
			var d = Data;
			if (d == null || !Occupied)
			{
				missingSince = 0;
				return;
			}
			var local = Player.m_localPlayer;
			if (local && local.GetDoodadController() as Sadle == Controller && Controller)
			{
				string issue=!d.IsOwner() ? "ownership changed" : d.GetString(Session)!=LocalRide ? "ride session changed" :
					Fit==null || !Fit.HasBone ? "seat missing" : !Profile(out _) ? "profile disabled" :
					!Allowed(local) ? "access or proximity changed" : null;
				if (issue!=null) MountRuntime.ForceEnd(this,issue);
				else
				{
					// Movement can briefly swing an animated seat into scenery or outside its reference pose.
					string transient=!Fit.Safe(Body) ? "unstable seat fit" : !Fit.ClearSeat(local) ? "seat obstructed" : null;
					if (transient==null) { recheckAt=0; LoadFactor=Fit.Capacity(Body); }
					else if (PersistentIssue(recheckAt,Time.unscaledTime)) MountRuntime.ForceEnd(this,transient);
					else if (recheckAt==0) recheckAt=Time.unscaledTime+.45f;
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
			if (id == MountEquipment.Bags)
				return gear.Length != 0 && bags.Length == 0 ? Bags : null;
			return gear.Length == 0 && (id == MountEquipment.Carrier || id == MountEquipment.Makeshift || id == MountEquipment.Riding) ? Gear : null;
		}
		internal bool Equip(Player player, ItemDrop.ItemData item, string id, out string message)
		{
			message = "Equipment could not be fitted.";
			if (!Allowed(player) || !Data.IsOwner() || Occupied || !Profile(out var basic) || !MountEquipment.Fits(id, basic.Posture))
				return false;
			bool bag = id == MountEquipment.Bags;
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
						world != ZNet.instance.GetWorldUID().ToString()) { message = "Return these bags to their original world."; return false; }
				}
			}
			string saved = EncodeEquipment(item);
			if (saved.Length > 16384 || !inventory.RemoveOneItem(item))
				return false;
			if (bag) Data.Set(MountCargo.Token, cargoId ?? "");
			Data.Set(slot + ".item", saved);
			Data.Set(slot, id);
			Data.Set(EquipmentRevision, Data.GetLong(EquipmentRevision) + 1);
			if (!bag)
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
			if (slot == Bags && token.Length != 0)
			{
				var vault = MountCargo.Find(token);
				if (!drop && (!vault || !vault.GetComponent<ZNetView>().IsOwner() || !vault.Allows(player) || vault.Chest.IsInUse() || vault.Chest.GetInventory().NrOfItems() != 0))
				{ message = "Empty and close the physical saddlebags before removal."; return false; }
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
			if (slot == Bags) data.Set(MountCargo.Token, "");
			data.Set(slot, "");
			data.Set(slot + ".item", "");
			data.Set(EquipmentRevision, data.GetLong(EquipmentRevision) + 1);
			if (slot == Gear)
				data.Set(ZDOVars.s_haveSaddleHash, false);
			message = slot == Bags && !drop ? "Saddlebags returned to your inventory." : "Equipment removed.";
			return true;
		}
	}
}
