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
			if (m == null || !m.CargoAllowed(viewer) || !RidingItems.Bags(m.Data.GetString(GroundMount.Bags))) return false;
			string id = m.Data.GetString(MountCargo.Token);
			if (id.Length == 0)
			{
				slots = MountCargo.Columns * CreatureCargo.Rows(m.Data);
				occupied=m.Data.GetInt(CreatureCargo.Count);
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
			harmony.PatchAll(typeof(CreatureCargo.Range));
			harmony.PatchAll(typeof(CreatureCargo.Use));
			harmony.PatchAll(typeof(CreatureCargo.Stack));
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
			CreatureCargo.CancelBook(m);
            if (pending==m || m==null) pending=null;
			var chest=Find(m?.Data?.GetString(Token));
			if (chest) chest.CancelOpen();
		}
		internal static GroundMount Animal(string id) => Unique(mounts,id);
		internal static bool InRange(float distanceSquared,long rider,long peer) =>
			peer!=0 && (rider==0 ? distanceSquared<=100f : rider==peer);
		internal static void Clear() { CreatureCargo.Close(); CreatureCargo.Cancel(); pending = null; loaded.Clear(); mounts.Clear(); CargoRecovery.Clear(); }
		internal static void Open(GroundMount m)
		{
			var p = Player.m_localPlayer;
			if (m==null || !m.CargoAllowed(p) || !m.Profile(out var profile))
			{ MountRuntime.Message("Move within 10 m of an authorized creature with saddlebags."); return; }
			if (!m.Data.IsOwner()) { MountRuntime.RequestCargoOwnership(m); return; }
			string id=m.Data.GetString(Token);
			if (id.Length==0)
			{
				if (profile.CargoRows==0 && m.Data.GetInt(CreatureCargo.Count)==0) { MountRuntime.Message("Saddlebags disabled."); return; }
				CreatureCargo.Show(m);
				return;
			}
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
			CreatureCargo.Tick();
			if (pending==null || Time.unscaledTime<next) return;
			next=Time.unscaledTime+.25f;
			var m=pending;
			if (!m.CargoAllowed(Player.m_localPlayer) || !m.Data.IsOwner() || Time.unscaledTime>expires)
			{ pending=null; MountRuntime.Message("Bag transfer interrupted. Open the bags again to retry."); return; }
			if (Time.unscaledTime>=retry) Request(m,m.Data.GetString(Token));
		}
		private static IEnumerator Server(long sender, ZPackage packet)
		{
			if (ZNet.instance && ZNet.instance.IsServer() && ZNet.instance.GetPeer(sender)?.IsReady() == true)
				Commission(sender,packet);
			yield break;
		}
		private static IEnumerator Client(long sender, ZPackage packet)
		{
			if (ZNet.instance?.GetServerPeer()?.m_uid!=sender || packet.Size()>1024*1024) yield break;
			string id=packet.ReadString();
			if (!Valid(id)) yield break;
			if (packet.ReadBool())
			{
				var vault=ZDOMan.instance.GetZDO(packet.ReadZDOID());
				if (vault!=null && vault.IsOwner() && vault.GetPrefab()==Prefab.GetStableHashCode() &&
					vault.GetString(Token)==id && !BusyVault(vault,id)) vault.SetOwner(sender);
			}
			else Accept(id,packet.ReadInt(),packet.ReadByteArray());
			yield break;
		}
		private static void Accept(string id,int rows,byte[] bytes)
		{
			var m=pending;
			if (m==null || m.Data?.GetString(Token)!=id || !m.Data.IsOwner() || !m.CargoAllowed(Player.m_localPlayer)) return;
			pending=null;
			try
			{
				var inv=CreatureCargo.Decode(bytes,SavedRows(rows));
				CreatureCargo.Save(m.Data,inv);
				m.Data.Set(Token,"");
				m.TrackCargo();
				ZDOMan.instance.ForceSendZDO(m.Data.m_uid);
				CreatureCargo.Show(m);
			}
			catch(Exception e) { Plugin.Log.LogWarning(e.Message); MountRuntime.Message("Saddlebag import paused. Original data retained."); }
		}
		private static readonly int Backup="KT.CargoBackup.v2".GetStableHashCode();
        internal const string Archived="KT.CargoArchive.v2";
		private static bool BusyVault(ZDO vault,string id)
		{
			var loadedBag=Find(id);
			return loadedBag ? loadedBag.Chest.IsInUse() : vault.HasOwner() && ZNet.instance.GetPeer(vault.GetOwner())?.IsReady()==true && vault.GetInt(ZDOVars.s_inUse)!=0;
		}
		internal static bool Conflicts(bool sameSource,bool sameVault,bool cargo,bool hasBags) =>
			!sameSource && !sameVault && (cargo || hasBags);
		// A legacy inventory is frozen once, with a durable copy for interrupted transfers.
		// The server is the only importer. A client can only receive its own pending animal.
		private static void Migrate(long sender,ZDO source,string id,ZDO vault)
		{
			int rows=RidingItems.Rows(source.GetString(GroundMount.Bags));
			byte[] bytes=Array.Empty<byte>();
			if (vault!=null)
			{
				long writer=vault.GetOwner();
				if (writer!=0 && writer!=ZNet.GetUID() && ZNet.instance.GetPeer(writer)?.IsReady()==true)
				{
					var release=new ZPackage();
					release.Write(id); release.Write(true); release.Write(vault.m_uid);
					rpc.SendPackage(writer,release);
					return;
				}
				if (BusyVault(vault,id)) return;
				if (!vault.IsOwner()) vault.SetOwner(ZNet.GetUID());
				rows=SavedRows(vault.GetInt(Rows,2));
				string bound=vault.GetString(Archived);
				if (bound.Length>0 && bound!=source.m_uid.ToString()) throw new InvalidDataException("Cargo already assigned.");
				bytes=vault.GetByteArray(Backup) ?? vault.GetByteArray(ZDOVars.s_items) ?? Array.Empty<byte>();
				if (bound.Length==0)
				{
					// A retry may only read the backup for this animal. Retire the old chest.
                    var empty=new ZPackage();
                    new Inventory("Saddlebags",null,Columns,rows).Save(empty);
                    vault.Set(Backup,bytes);
                    vault.Set(Archived,source.m_uid.ToString());
                    vault.Set(ZDOVars.s_items,empty.GetArray());
                    Find(id)?.Retire();
					ZDOMan.instance.ForceSendZDO(vault.m_uid);
				}
			}
			if (sender==ZNet.GetUID()) Accept(id,rows,bytes);
			else
			{
				var reply=new ZPackage();
				reply.Write(id); reply.Write(false); reply.Write(rows); reply.Write(bytes);
				rpc.SendPackage(sender,reply);
			}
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
				if (!prefab || !MountRuntime.Policy.Species.TryGetValue(MountIdentity.FitKey(prefab.name,MountIdentity.Species(prefab.name,source),MountRuntime.Policy),out var profile)) return;
				var user = ZNet.instance.GetAllCharacterZDOS().Find(x => x.m_uid.UserID == sender && x.GetOwner() == sender);
				if (user==null || source.GetOwner()!=sender || !InRange((user.GetPosition()-source.GetPosition()).sqrMagnitude,
					source.GetLong(ZDOVars.s_user),sender)) return;
				long actor=user.GetLong(ZDOVars.s_playerID);
				if (!MountAccess.Allows(source,actor)) return;
				string path=Path.Combine(Plugin.DirectoryPath,"Cargo",ZNet.instance.GetWorldUID().ToString(),id+".receipt");
				ZDO vault=null;
                bool receipt=File.Exists(path);
                if (receipt)
                {
                    var issued=BirthLedger.Lookup(path,null,id);
                    if (issued==ZDOID.None) throw new InvalidDataException("Invalid cargo receipt.");
                    vault=ZDOMan.instance.GetZDO(issued);
                    if (vault!=null && (vault.GetPrefab()!=Prefab.GetStableHashCode() || vault.GetString(Token)!=id)) vault=null;
                }
                // Old worlds can remap object IDs on reload. Only a unique matching bag token is safe.
                if (vault==null) foreach (var candidate in CargoRecovery.Records(ZDOMan.instance).Values)
				{
					if (candidate.GetString(Token)!=id || candidate.m_uid==source.m_uid) continue;
					if (candidate.GetPrefab()==Prefab.GetStableHashCode() && vault==null) vault=candidate;
					else if (candidate.GetPrefab()==Prefab.GetStableHashCode() || RidingItems.Bags(candidate.GetString(GroundMount.Bags)))
						throw new InvalidDataException("Multiple objects share this cargo identity.");
				}
				if (receipt && vault==null) throw new InvalidDataException("Original cargo not found. Import held.");
                Migrate(sender,source,id,vault);
			}
			catch (Exception e)
            {
                Plugin.Log.LogWarning("Cargo request held: "+e.GetBaseException().Message);
                if (sender==ZNet.GetUID())
                {
                    pending=null;
                    MountRuntime.Message("Could not verify old saddlebags. Original inventory preserved.");
                }
            }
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
				MountCargo.Find(token) != this || view.GetZDO().GetString(MountCargo.Archived).Length!=0) return false;
			var m = MountCargo.Animal(token);
			if (Attached(m,out _) || MountCargo.Attached(token)) return false;
			if (Vector3.Distance(player.transform.position,transform.position)>5f) return false;
			return CargoRecovery.Allows(view.GetZDO().m_uid,player.GetPlayerID());
		}
		internal void Open(Player player)
		{
			if (Allows(player)) Chest.Interact(player,false,false);
			else MountRuntime.Message("You must be authorized and near the physical saddlebags.");
		}
		internal void Retire()
        {
            if (Chest) refresh(Chest);
            if (hitbox) hitbox.enabled=false;
            if (model) model.gameObject.SetActive(false);
            CancelInvoke(nameof(UpdatePosition));
        }
        private void UpdatePosition()
		{
			if (!view || !view.IsValid()) return;
			if (view.GetZDO().GetString(MountCargo.Archived).Length!=0)
			{
				Retire();
				return;
			}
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
