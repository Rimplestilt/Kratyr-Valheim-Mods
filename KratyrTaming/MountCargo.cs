using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;

namespace Kratyr.Taming
{
	public static class MountCargoApi
	{
		public static bool TryGetSummary(Character animal, Player viewer, out int occupied, out int slots)
		{
			occupied = slots = 0;
			var m = MountRuntime.Known(animal);
			if (m == null || !m.Allowed(viewer) || !RidingItems.Bags(m.Data.GetString(GroundMount.Bags))) return false;
			string id = m.Data.GetString(MountCargo.Token);
			// Only unused bags have a known empty inventory before the first open.
			// Never report a missing or unloaded physical container as empty.
			if (id.Length == 0 && m.Profile(out var profile) && profile.CargoRows > 0)
			{
				slots = MountCargo.Columns * RidingItems.Rows(m.Data.GetString(GroundMount.Bags));
				return true;
			}
			var bag = MountCargo.Find(id);
			if (!bag || !bag.Allows(viewer)) return false;
			var inv = bag.Chest.GetInventory();
			occupied = inv.NrOfItems();
			slots = inv.GetWidth() * inv.GetHeight();
			return true;
		}
	}

	internal static class MountCargo
	{
		internal const int Columns = 4;
		// A token identifies a physical vault. Its original dimensions win forever.
		internal static int SavedRows(int rows) => Math.Max(1,Math.Min(5,rows));
		internal const string Prefab = "Kratyr_SaddlebagCargo", Token = "KT.CargoId.v1", Keeper = "KT.CargoKeeper.v1", Rows = "KT.CargoRows.v1";
		private static readonly Dictionary<string, HashSet<CargoCarrier>> loaded = new();
		private static readonly Dictionary<string, HashSet<GroundMount>> mounts = new();
		private static CustomRPC rpc;
		private static GroundMount pending;
		private static float expires, next, retry;
		internal static void Install(Harmony harmony)
		{
			rpc = NetworkManager.Instance.AddRPC("KratyrCargo1", Server, Client);
			harmony.PatchAll(typeof(Dimensions));
			harmony.PatchAll(typeof(Interact));
			harmony.PatchAll(typeof(OpenRequest));
			harmony.PatchAll(typeof(StackRequest));
			harmony.PatchAll(typeof(TakeRequest));
			harmony.PatchAll(typeof(OpenResponse));
			harmony.PatchAll(typeof(StackResponse));
			harmony.PatchAll(typeof(TakeResponse));
			new Terminal.ConsoleCommand("kt_cargo", "Open fitted saddlebags on your mount or the tame under the crosshair", a =>
				Open(MountRuntime.Riding(Player.m_localPlayer) ?? MountRuntime.Target()));
		}
		internal static void Register()
		{
			var pm = PrefabManager.Instance;
			if (pm.GetPrefab(Prefab)) throw new InvalidOperationException("Cargo prefab already registered.");
			var obj = pm.CreateEmptyPrefab(Prefab, true);
			obj.layer = LayerMask.NameToLayer("piece");
			UnityEngine.Object.DestroyImmediate(obj.GetComponent<Renderer>());
			UnityEngine.Object.DestroyImmediate(obj.GetComponent<MeshFilter>());
			var collider = obj.GetComponent<BoxCollider>();
			if (!collider) collider = obj.AddComponent<BoxCollider>();
			collider.size = new Vector3(.7f,.4f,.5f);
			collider.isTrigger = false;
			collider.enabled = false;
			obj.GetComponent<ZNetView>().m_persistent = true;
			MountEquipment.Model(obj.transform, MountEquipment.Bags, true).SetActive(false);
			obj.AddComponent<CargoCarrier>();
			var chest = obj.AddComponent<Container>();
			chest.m_name = "Saddlebags";
			chest.m_width = Columns;
			chest.m_height = 2;
			chest.m_checkGuardStone = true;
			pm.AddPrefab(obj);
		}
		// The item returns to inventory on removal. Its persistent storage is only
		// a physical recovery target when there are stranded contents.
		internal static string ReleaseProblem(bool inUse,bool owner,int items) =>
			inUse ? "Close the saddlebags before removing them." :
			!owner ? "Open and close the bags once to take control of their inventory." :
			items<0 ? "Bag inventory unavailable. Open the bags first." :
			items>0 ? "Empty the saddlebags first." : null;
		internal static bool ShowRecovery(bool attached, int itemCount) => !attached && itemCount > 0;
		internal static bool Valid(string token) => Guid.TryParseExact(token,"N",out var id) && id != Guid.Empty;
		private static void Index<T>(Dictionary<string,HashSet<T>> table, string id, T entry, bool add)
		{
			if (!Valid(id)) return;
			if (!table.TryGetValue(id,out var values))
			{
				if (!add) return;
				table[id] = values = new HashSet<T>();
			}
			if (add) values.Add(entry);
			else { values.Remove(entry); if (values.Count == 0) table.Remove(id); }
		}
		private static T Unique<T>(Dictionary<string,HashSet<T>> table, string id) where T : class
		{
			if (id != null && table.TryGetValue(id,out var values) && values.Count == 1)
				foreach (var v in values) return v;
			return null;
		}
		internal static void Track(CargoCarrier chest, string id, bool add) => Index(loaded,id,chest,add);
		internal static void Track(GroundMount mount, string id, bool add) => Index(mounts,id,mount,add);
		internal static CargoCarrier Find(string id) => Unique(loaded,id);
		internal static bool Attached(string id) => mounts.ContainsKey(id);
		internal static void CancelOpen(GroundMount m)
		{
			if (pending==m) pending=null;
			var chest=Find(m?.Data?.GetString(Token));
			if (chest) chest.CancelOpen();
		}
		internal static GroundMount Animal(string id) => Unique(mounts,id);
		internal static void Clear() { pending = null; loaded.Clear(); mounts.Clear(); CargoRecovery.Clear(); }
		internal static void Open(GroundMount m)
		{
			var p = Player.m_localPlayer;
			if (m == null || !m.Allowed(p) || !m.Profile(out var profile) || !RidingItems.Bags(m.Data.GetString(GroundMount.Bags)) ||
				m.Occupied && MountRuntime.Riding(p) != m) { MountRuntime.Message("Target an available tame with fitted saddlebags."); return; }
			string id = m.Data.GetString(Token);
			var chest = Find(id);
			if (chest && chest.Allows(p)) { chest.Open(p); return; }
			if (profile.CargoRows == 0 && id.Length == 0) { MountRuntime.Message("Saddlebags are disabled for this species."); return; }
			// Issuing a token needs the same ownership handoff as fitting. Existing tokens never rotate on retry.
			if (id.Length == 0 && !m.Data.IsOwner()) { MountRuntime.RequestCargoOwnership(m); return; }
			if (id.Length == 0) { id = Guid.NewGuid().ToString("N"); m.Data.Set(Token,id); m.TrackCargo(); }
			if (!Valid(id)) { MountRuntime.Message("The saved bag identity needs recovery."); return; }
			pending = m;
			expires = Time.unscaledTime + 8;
			next = 0;
			Request(m,id);
		}
		internal static ZPackage RequestPacket(ZDOID target, string token = null)
		{
			var packet = new ZPackage();
			packet.Write(target);
			if (token != null) packet.Write(token);
			// Solo and hosting dispatch directly, without a network reader resetting the cursor.
			packet.SetPos(0);
			return packet;
		}
		private static void Request(GroundMount m,string id)
		{
			retry = Time.unscaledTime + 2;
			var packet = RequestPacket(m.Data.m_uid, id);
			if (ZNet.instance.IsServer()) Commission(ZNet.GetUID(),packet);
			else rpc.SendPackage(ZNet.instance.GetServerPeer().m_uid,packet);
		}
		internal static void Tick()
		{
			if (pending == null || Time.unscaledTime < next) return;
			next = Time.unscaledTime + .25f;
			var m = pending;
			if (!m.Body || m.Data == null || Time.unscaledTime > expires || !m.Allowed(Player.m_localPlayer))
			{ pending = null; MountRuntime.Message("Cargo unavailable here. A detached bag remains at its last world position."); return; }
			var chest = Find(m.Data.GetString(Token));
			if (chest && chest.Allows(Player.m_localPlayer)) { pending = null; chest.Open(Player.m_localPlayer); }
			else if (Time.unscaledTime >= retry) Request(m,m.Data.GetString(Token));
		}
		private static IEnumerator Server(long sender, ZPackage packet)
		{
			if (ZNet.instance && ZNet.instance.IsServer() && ZNet.instance.GetPeer(sender)?.IsReady() == true)
				Commission(sender,packet);
			yield break;
		}
		private static IEnumerator Client(long sender, ZPackage packet)
		{
			if (pending != null && ZNet.instance?.GetServerPeer()?.m_uid == sender && packet.Size() < 512)
			{
				string token = packet.ReadString();
				if (pending.Data?.GetString(Token) == token) { pending = null; MountRuntime.Message(packet.ReadString()); }
			}
			yield break;
		}
		// Only an explicit, already authorized Open bags request can recall an old vault.
		// Never mint a second inventory or take control from another player.
		internal static bool Conflicts(bool sameSource,bool sameVault,bool cargo,bool hasBags) =>
			!sameSource && !sameVault && (cargo || hasBags);
		internal static bool CanRecall(string gear,long actor,long owner,long keeper,long writer,long server,bool inUse) =>
			gear.Length>0 && !inUse && (writer==0 || writer==server) &&
			CargoRecovery.Permitted(1,owner,keeper,actor);
		private static bool Recall(ZDO source,ZDO vault,string id,long actor)
		{
			var loadedBag=Find(id);
			if (!CanRecall(source.GetString(GroundMount.Gear),actor,source.GetLong("KratyrCompanions.Owner"),
				vault.GetLong(Keeper),vault.GetOwner(),ZNet.GetUID(),loadedBag && loadedBag.Chest.IsInUse())) return false;
			if (loadedBag && loadedBag.GetComponent<ZNetView>().GetZDO()?.m_uid!=vault.m_uid) return false;
			// Rare recovery only. Require a unique world record for both sides of the link.
			foreach(var row in CargoRecovery.Records(ZDOMan.instance).Values)
			{
				if (row.GetString(Token)!=id) continue;
				if (Conflicts(row.m_uid==source.m_uid,row.m_uid==vault.m_uid,
					row.GetPrefab()==Prefab.GetStableHashCode(),RidingItems.Bags(row.GetString(GroundMount.Bags)))) return false;
			}
			var position=source.GetPosition()+Vector3.up*.4f;
			if (vault.GetOwner()==0) vault.SetOwner(ZNet.GetUID());
			vault.SetPosition(position);
			if (loadedBag) loadedBag.transform.position=position;
			ZDOMan.instance.ForceSendZDO(vault.m_uid);
			return true;
		}
		private static void Commission(long sender, ZPackage packet)
		{
			if (!Plugin.Ready || !MountRuntime.Policy.Enabled || packet.Size() > 96) return;
			try
			{
				var source = ZDOMan.instance.GetZDO(packet.ReadZDOID());
				string id = packet.ReadString();
				if (!Valid(id) || packet.GetPos()!=packet.Size() || source == null || source.GetString(Token) != id ||
					source.GetLong(ZDOVars.s_user) != 0 && source.GetLong(ZDOVars.s_user) != sender ||
					!RidingItems.Bags(source.GetString(GroundMount.Bags)) || !MountIdentity.Domesticated(source) ||
					source.GetFloat(ZDOVars.s_health, 1) <= 0) return;
				var prefab = ZNetScene.instance.GetPrefab(source.GetPrefab());
				if (!prefab || !MountRuntime.Policy.Species.TryGetValue(MountIdentity.Species(prefab.name,source),out var profile)) return;
				var user = ZNet.instance.GetAllCharacterZDOS().Find(x => x.m_uid.UserID == sender && x.GetOwner() == sender);
				if (user == null || Vector3.Distance(user.GetPosition(),source.GetPosition()) > profile.MaxHeight + 4) return;
				long actor = user.GetLong(ZDOVars.s_playerID);
				if (actor == 0 || !MountAccess.Allows(source,actor)) return;
				string path = Path.Combine(Plugin.DirectoryPath,"Cargo",ZNet.instance.GetWorldUID().ToString(),id + ".receipt");
				if (File.Exists(path))
				{
					var receipt = BirthLedger.Lookup(path,null,id);
					if (receipt == ZDOID.None) throw new InvalidDataException("Cargo receipt identity mismatch.");
					var existing = ZDOMan.instance.GetZDO(receipt);
					if (existing?.GetString(Token) != id || existing.GetPrefab() != Prefab.GetStableHashCode())
					{
						existing = null;
						foreach (var candidate in CargoRecovery.Records(ZDOMan.instance).Values)
						{
							if (candidate.GetPrefab() != Prefab.GetStableHashCode() || candidate.GetString(Token) != id) continue;
							if (existing != null) throw new InvalidDataException("Multiple saved cargo objects share this identity.");
							existing = candidate;
						}
					}
					if (existing?.GetPrefab() == Prefab.GetStableHashCode() && existing.GetString(Token) == id &&
						(Vector3.Distance(existing.GetPosition(), source.GetPosition()) < 5 ||
						Recall(source,existing,id,actor))) return;
					string message = existing?.GetString(Token) == id ? "Retrieve your saddlebags at " + existing.GetPosition().ToString("F0") :
						"Existing cargo reserved. Visit the original bags or review the world backup.";
					if (sender == ZNet.GetUID()) { pending = null; MountRuntime.Message(message); }
					else { var reply = new ZPackage(); reply.Write(id); reply.Write(message); rpc.SendPackage(sender,reply); }
					return;
				}
				if (profile.CargoRows == 0 || !ZNetScene.instance.GetPrefab(Prefab)) return;
				// A restored world can contain the original vault even when its receipt directory is missing.
				foreach (var prior in CargoRecovery.Records(ZDOMan.instance).Values)
					if (prior.GetPrefab()==Prefab.GetStableHashCode() && prior.GetString(Token)==id)
					{
						BirthLedger.Reserve(path,source.m_uid,prior.m_uid,id);
						return;
					}
				var d = ZDOMan.instance.CreateNewZDO(source.GetPosition() + Vector3.up * .4f,0);
				try
				{
					BirthLedger.Reserve(path,source.m_uid,d.m_uid,id);
					d.Set(Token,id); d.Set(Rows,RidingItems.Rows(source.GetString(GroundMount.Bags)));
					long owner = source.GetLong("KratyrCompanions.Owner");
					d.Set(Keeper,owner != 0 ? owner : actor);
					d.SetPrefab(Prefab.GetStableHashCode()); d.Persistent = true;
				}
				finally { if (!d.Persistent && d.IsOwner()) ZDOMan.instance.DestroyZDO(d); }
			}
			catch (Exception e) { Plugin.Log.LogWarning("Cargo request held: " + e.GetBaseException().Message); }
		}
		private static bool Request(Container chest, long sender, long actor)
		{
			if (!chest.TryGetComponent<CargoCarrier>(out var bag)) return true;
			var player = MountAccess.Sender(sender);
			return player && player.GetPlayerID() == actor && bag.Allows(player);
		}
		[HarmonyPatch(typeof(Container),nameof(Container.Interact),typeof(Humanoid),typeof(bool),typeof(bool))]
		private static class Interact
		{
			static bool Prefix(Container __instance,Humanoid __0,bool __1)
			{
				if (!__instance.TryGetComponent<CargoCarrier>(out var bag)) return true;
				if (__1 || __0 != Player.m_localPlayer || !bag.Allows(Player.m_localPlayer)) return false;
				return bag.ExpectOpen();
			}
		}
		private static bool Response(Container chest, long sender, bool granted)
		{
			if (!chest.TryGetComponent<CargoCarrier>(out var bag)) return true;
			if (!bag.Receive(sender,granted)) return false;
			return !granted;
		}
		[HarmonyPatch(typeof(Container),"Awake")]
		private static class Dimensions
		{
			static void Prefix(Container __instance)
			{
				if (__instance.TryGetComponent<CargoCarrier>(out _))
					__instance.m_height = SavedRows(__instance.GetComponent<ZNetView>()?.GetZDO()?.GetInt(Rows,2) ?? 2);
			}
		}
		[HarmonyPatch(typeof(Container),"RPC_RequestOpen",typeof(long),typeof(long))]
		private static class OpenRequest { static bool Prefix(Container __instance,long __0,long __1) => Request(__instance,__0,__1); }
		[HarmonyPatch(typeof(Container),"RPC_RequestStack",typeof(long),typeof(long))]
		private static class StackRequest { static bool Prefix(Container __instance) => !__instance.TryGetComponent<CargoCarrier>(out _); }
		[HarmonyPatch(typeof(Container),"RPC_RequestTakeAll",typeof(long),typeof(long))]
		private static class TakeRequest { static bool Prefix(Container __instance) => !__instance.TryGetComponent<CargoCarrier>(out _); }
		[HarmonyPatch(typeof(Container),"RPC_OpenResponse",typeof(long),typeof(bool))]
		private static class OpenResponse { static bool Prefix(Container __instance,long __0,bool __1) => Response(__instance,__0,__1); }
		[HarmonyPatch(typeof(Container),"RPC_StackResponse",typeof(long),typeof(bool))]
		private static class StackResponse { static bool Prefix(Container __instance) => !__instance.TryGetComponent<CargoCarrier>(out _); }
		[HarmonyPatch(typeof(Container),"RPC_TakeAllResponse",typeof(long),typeof(bool))]
		private static class TakeResponse { static bool Prefix(Container __instance) => !__instance.TryGetComponent<CargoCarrier>(out _); }
	}

	internal sealed class CargoCarrier : MonoBehaviour
	{
		private static readonly AccessTools.FieldRef<InventoryGui, Container> current = AccessTools.FieldRefAccess<InventoryGui,Container>("m_currentContainer");
		private ZNetView view;
		internal Container Chest { get; private set; }
		private static readonly Func<Container,bool> refresh = AccessTools.MethodDelegate<Func<Container,bool>>(AccessTools.DeclaredMethod(typeof(Container),"Load",Type.EmptyTypes));
		private string token;
		// The inventory belongs to the creature even if its old saddle cannot be rendered.
		private bool Attached(GroundMount m,out Vector3 anchor)
		{
			anchor=default;
			if (m==null || !m.Body || m.Body.IsDead() || m.Data?.GetString(MountCargo.Token)!=token ||
				!RidingItems.Bags(m.Data.GetString(GroundMount.Bags)) || MountCargo.Find(token)!=this) return false;
			anchor=m.Fit?.HasBone==true ? m.Fit.CargoPosition : m.Body.GetCenterPoint();
			// The unique mount and inventory share a persistent identity even across teleports.
			return true;
		}
		internal Character AttachedBody
		{
			get
			{
				var m=MountCargo.Animal(token);
				return Attached(m,out _) ? m.Body : null;
			}
		}
		internal string RemovalProblem(Player p)
		{
			if (!Allows(p)) return "Open bags beside the creature to reconnect the inventory.";
			return MountCargo.ReleaseProblem(Chest.IsInUse(),view.IsOwner(),Chest.GetInventory()?.NrOfItems()??-1);
		}
		private long expectedOwner;
		private float openUntil;
		private bool granted;
		internal void CancelOpen() { expectedOwner=0; granted=false; openUntil=0; }
		internal bool ExpectOpen()
		{
			expectedOwner=view.GetZDO().GetOwner();
			openUntil=Time.unscaledTime+5;
			granted=false;
			return expectedOwner!=0;
		}
		internal bool Receive(long sender,bool accepted)
		{
			if (sender==0 || sender!=expectedOwner || Time.unscaledTime>openUntil) return false;
			expectedOwner=0;
			granted=accepted && Allows(Player.m_localPlayer);
			return true;
		}
		private void Start()
		{
			view = GetComponent<ZNetView>();
			Chest = GetComponent<Container>();
			if (!view || !view.IsValid()) return;
			hitbox = GetComponent<BoxCollider>();
			model = transform.Find(MountEquipment.Bags + " visual");
			token = view.GetZDO().GetString(MountCargo.Token);
			MountCargo.Track(this,token,true);
			InvokeRepeating(nameof(UpdatePosition),.2f,.5f);
		}
		private void OnDestroy() { MountCargo.Track(this,token,false); }
		private Transform model;
		private BoxCollider hitbox;
		internal bool Allows(Player player)
		{
			if (!Plugin.Ready || !player || player.IsDead() || player.IsTeleporting() || !view || !view.IsValid() ||
				MountCargo.Find(token) != this) return false;
			var m = MountCargo.Animal(token);
			if (Attached(m,out var anchor))
			{
				// A tall rider can be over five metres above the bags. Check proximity
				// to the animal and its cargo anchor, not the rider's head.
				if (!m.Allowed(player) || m.Occupied && m.Data.GetLong(ZDOVars.s_user)!=player.GetZDOID().UserID) return false;
				return (anchor-transform.position).sqrMagnitude<=25f || (m.Body.transform.position-transform.position).sqrMagnitude<=25f;
			}
			if (Vector3.Distance(player.transform.position,transform.position)>5f) return false;
			return CargoRecovery.Allows(view.GetZDO().m_uid,player.GetPlayerID());
		}
		internal void Open(Player player)
		{
			if (Allows(player)) Chest.Interact(player,false,false);
			else MountRuntime.Message("You must be authorized and near the physical saddlebags.");
		}
		private void UpdatePosition()
		{
			if (!view || !view.IsValid()) return;
			if (InventoryGui.instance && current(InventoryGui.instance) == Chest && !Allows(Player.m_localPlayer)) InventoryGui.instance.Hide();
			var d = view.GetZDO();
			if (granted && (Time.unscaledTime>openUntil || !Allows(Player.m_localPlayer))) granted=false;
			if (granted && d.IsOwner() && InventoryGui.instance)
			{
				granted=false;
				refresh(Chest);
				InventoryGui.instance.Show(Chest,1);
			}
			var m = MountCargo.Animal(token);
			bool attached = Attached(m,out var pos);
			if (attached && m.Data.IsOwner() && RideBridge.Rules.CarryStrength)
			{
				// Container.Load reads the replicated item blob and skips unchanged revisions.
				if (!d.IsOwner()) refresh(Chest);
				CargoMass.Publish(m,token,Chest.GetInventory());
			}
			bool recovery = MountCargo.ShowRecovery(attached, attached ? 0 : Chest.GetInventory()?.NrOfItems() ?? 0);
			if (hitbox)
			{
				if (hitbox.isTrigger != attached) hitbox.isTrigger = attached;
				if (hitbox.enabled != (attached || recovery)) hitbox.enabled = attached || recovery;
			}
			if (model && model.gameObject.activeSelf != recovery) model.gameObject.SetActive(recovery);
			if (!d.IsOwner()) { transform.position = d.GetPosition(); return; }
			if (!attached || Chest.IsInUse()) return;
			float gap = (pos - transform.position).sqrMagnitude;
			long owner = m.Data.GetLong("KratyrCompanions.Owner");
			if (owner != 0 && d.GetLong(MountCargo.Keeper) != owner) d.Set(MountCargo.Keeper,owner);
			if (gap > .36f) { transform.position = pos; d.SetPosition(pos); }
		}
	}
}
