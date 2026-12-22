using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using Jotunn.Managers;
using UnityEngine;

namespace Kratyr.Taming
{
	internal static partial class MountRuntime
	{
		internal static readonly Dictionary<Sadle, GroundMount> Controllers = new();
		private static readonly Dictionary<Character, GroundMount> mounts = new();
		internal static MountDocument Policy => MountSettings.Current;
		internal static readonly Action<Sadle> ResetControls = AccessTools.MethodDelegate<Action<Sadle>>(AccessTools.DeclaredMethod(typeof(Sadle), "ResetControlls"));
		private static readonly AccessTools.FieldRef<Player, Vector3> detach = AccessTools.FieldRefAccess<Player, Vector3>("m_detachOffset");
		private static readonly Dictionary<MonsterAI, GroundMount> managedAi = new();
		private static readonly HashSet<GroundMount> changed = new();
		private static readonly HashSet<GroundMount> independent=new();
		private static float nextSync,nextAppearance;
		private static GroundMount forced, pending;
		private static string operation, nonce;
		private static ItemDrop.ItemData pendingItem;
		private static float expires;
		private static long equipmentRevision;
		internal static void Install(Harmony h)
		{
			MountAccess.Bind(h);
			MountOwnership.Install(h);
			MountedPortal.Install(h);
			RideBridge.InstallAptitudes();
			h.Patch(AccessTools.DeclaredMethod(typeof(ZNet),nameof(ZNet.Save),new[]{typeof(bool),typeof(bool),typeof(bool)}),
				prefix:new HarmonyMethod(typeof(RideTraining),nameof(RideTraining.Flush)));
			new Terminal.ConsoleCommand("kt_riding","Inspect selected mount profile, authority and pending Riding progress",a =>
				RideBridge.Dump(Target()?.Body ?? RideHandling.Current?.Body,a.Context));
			RideHandling.Install(h);
			h.PatchAll(typeof(SaveRide));
			h.PatchAll(typeof(LoadRide));
			MountSettings.Install();
			PrefabManager.OnVanillaPrefabsAvailable += MountEquipment.Register;
			foreach (var t in new[]{typeof(MountIdentity.Controller),typeof(PermanentRemoval),typeof(Spawn),typeof(Forget),typeof(Sync),typeof(UseGear),typeof(UseOnSaddle),typeof(Click),
				typeof(BodyUse),typeof(SaddleHint),typeof(BodyHint),typeof(Stop),typeof(Detach),typeof(Portal),typeof(Control),typeof(LevelChanged),typeof(Death),typeof(Drop),typeof(UseStop)})
				h.PatchAll(t);
			foreach (var name in new[] { "RPC_RequestControl", "RPC_RequestRespons", "RPC_ReleaseControl", "RPC_RemoveSaddle" })
				h.Patch(AccessTools.DeclaredMethod(typeof(Sadle), name), prefix: new HarmonyMethod(typeof(MountRuntime), nameof(NativeOnly)));
			new Terminal.ConsoleCommand("kt_riding_export","Host only. Export loaded ground profiles and calibration candidates",a=>
				a.Context.AddString(RideBridge.Export(mounts.Values)));
			new Terminal.ConsoleCommand("kt_gear","Audit loaded riding gear, recipes and host settings without modifying them",
				a=>MountEquipment.Audit(line=>a.Context.AddString(line)));
			new Terminal.ConsoleCommand("kt_mount", "Open placement editor for the creature under the crosshair", a =>
			{
				try
				{
					MountEditor.Open(Target());
				}
				catch (Exception e) { a.Context.AddString(e.GetBaseException().Message); }
			});
			new Terminal.ConsoleCommand("kt_mountinfo", "Inspect the target mount's equipment, seat and physical size", a =>
			{
				var m = Target();
				if (m == null)
				{
					a.Context.AddString(Policy?.Enabled == true ? "No supported tame under crosshair." : "Ground riding is disabled in the host Mounts.yaml.");
					return;
				}
				a.Context.AddString(m.Species + "  gear=" + m.Data.GetString(GroundMount.Gear) + "  bags=" + m.Data.GetString(GroundMount.Bags) +
					"  height=" + m.Body.GetCollider().bounds.size.y.ToString("0.00") + " m  rider=" + m.Data.GetLong(ZDOVars.s_user));
				if (m.FitId==MountIdentity.BearSummon)
				{
					var d=m.Data;
					var visual=m.Body.transform.Find("Visual");
					var mode=d.GetBool("KratyrCompanions.NormalSize") ? (d.GetBool("KratyrCompanions.HalfSize")?"half":"normal"):"true";
					string report=$"Fit {m.FitId}, size {mode}, body {m.Body.transform.localScale}, visual {visual?.lossyScale}, SLS {d.GetVec3("SLS_SIZE",Vector3.zero)}, individual {d.GetString(GroundMount.Override).Length>0}";
					a.Context.AddString(report);
					Plugin.Log.LogInfo(report);
				}
				if (m.Profile(out var profile))
					a.Context.AddString(RideStats.Resolve(Policy,m.Species,profile.Posture).ToString());
				if (m.Fit != null)
					a.Context.AddString("Bone " + m.Fit.Path + "  base fit x" + m.Fit.BaseFitScale.ToString("0.###") + "  seat " + m.Fit.Seat.position + "  live scale " + m.Fit.Frame.lossyScale + "  " + (m.Fit.SeatProblem(m.Body) ?? "Fit OK"));
			});
			new Terminal.ConsoleCommand("kt_unfit", "Return the targeted creature's bags or saddle to your inventory", a =>
			{
				if (Plugin.HasCompanions) { a.Context.AddString("Remove equipment in Creature Book > Mount."); return; }
				var m = Target();
				if (m == null && Player.m_localPlayer && Player.m_localPlayer.GetHoverObject() is GameObject target &&
					target && target.GetComponentInParent<Tameable>()?.m_saddle is Sadle native && native)
				{
					a.Context.AddString(RemoveNative(native.GetCharacter(),Player.m_localPlayer));
					return;
				}
				if (m == null)
					a.Context.AddString("Target a supported tame.");
				else
					Begin(m, "remove", null);
			});
		}
		internal static GroundMount Known(Character c) => c && mounts.TryGetValue(c, out var m) ? m : null;
		internal static void RequestCargoOwnership(GroundMount m) => Begin(m, "cargo", null);
		internal static GroundMount Target(float range=15f)
		{
			var hover = Player.m_localPlayer ? Player.m_localPlayer.GetHoverObject() : null;
			var c = hover ? hover.GetComponentInParent<Character>() : null;
			if (!c && Camera.main && Player.m_localPlayer)
			{
				var camera = Camera.main.transform;
				var hits = Physics.RaycastAll(camera.position, camera.forward, range, LayerMask.GetMask("character", "character_net", "Default", "piece", "terrain"), QueryTriggerInteraction.Ignore);
				Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
				foreach (var hit in hits)
				{
					c = hit.collider.GetComponentInParent<Character>();
					if (c == Player.m_localPlayer)
						continue;
					break;
				}
			}
			return c ? Bind(c) : null;
		}
		internal static GroundMount Bind(Character c)
		{
			if (!Plugin.Ready || !c || c is Player)
				return null;
			if (mounts.TryGetValue(c, out var m))
				return m;
			var v = c.GetComponent<ZNetView>();
			var d = v ? v.GetZDO() : null;
			if (d == null || Policy == null)
				return null;
			var prefab = ZNetScene.instance.GetPrefab(d.GetPrefab());
			if (!prefab) return null;
			string species=MountIdentity.Species(prefab.name,d);
			if (species.Length==0 || (!Policy.Species.ContainsKey(species) || !Policy.Enabled) && d.GetString(GroundMount.Gear).Length == 0)
				return null;
			if (!RideFlight.Supported(species) && (c.m_flying || c.GetBaseAI() && c.GetBaseAI().m_randomFly) ||
				d.GetBool(ZDOVars.s_haveSaddleHash) && d.GetString(GroundMount.Gear).Length == 0)
				return null;
			var tame = c.GetComponent<Tameable>();
			bool reuse=tame && tame.m_saddle && (MountSettings.CustomSaddle(prefab.name) ||
				((prefab.name=="Lox" || MountSettings.MonstrumMount(prefab.name)) && d.GetString(GroundMount.Gear).Length>0));
			if ((!reuse && ((!tame ? !MountIdentity.Managed(d) : tame.m_saddle) || c.GetComponentInChildren<Sadle>(true))) || LegacyGuard.Gear(d) || !c.GetComponent<MonsterAI>() || c.GetComponent<Growup>() || !MountIdentity.Safe(c, d))
				return null;
			m = new GroundMount(c, tame, v, species,reuse,prefab.name);
			if (!tame || !tame.enabled) independent.Add(m);
			mounts.Add(c, m);
			RideBridge.Ensure(c,false);
			managedAi[m.Brain] = m;
			v.Register<string>("KT_FitResult1", (sender, message) => { if (m.Data?.GetOwner() == sender && message.Length < 256) Message(message); });
			v.Register<string, string>("KT_SetFit1", (sender, prior, raw) => MountSettings.Individual(m, sender, prior, raw));
			m.Refresh();
			return m;
		}
		internal static bool OccupiedSpecies(string id)
		{
			foreach (var m in mounts.Values) if (m.FitId==id && m.Occupied) return true;
			return false;
		}
		internal static void CheckGearChange(Dictionary<string,MountPlacement> edits)
		{
			foreach (var m in mounts.Values)
			{
				if (!edits.TryGetValue(m.FitId,out var fit) && (!MountSettings.Inherits(m.FitId) ||
					!edits.TryGetValue(Standalone.FitParent(m.FitId),out fit))) continue;
				if (!m.Profile(out var current) || fit.Posture==current.Posture || m.Data is not ZDO d) continue;
				if (d.GetString(GroundMount.Gear).Length>0)
					throw new InvalidOperationException("Remove riding gear from "+m.Species+" before changing its gear style.");
			}
		}
		internal static bool FamilyOccupied(string id)
		{
			if (id is not ("Draugr" or "Skeleton" or "Blob")) return false;
			foreach(var m in mounts.Values)
				if (m.Occupied && Standalone.FitParent(m.Species)==id && MountSettings.Inherits(m.Species)) return true;
			return false;
		}
		internal static void PolicyChanged(bool discovery, bool global, HashSet<string> species)
		{
			if (!Plugin.Ready)
				return;
			if (discovery)
			foreach (var c in Character.GetAllCharacters())
				Bind(c);
			foreach (var m in mounts.Values)
			if (global || species.Contains(m.FitId))
				m.Refresh();
		}
		internal static void Clear()
		{
			MountedControls.ResetRide();
			RideBridge.ClearSession();
			MountedPortal.Clear();
			loginRide = null;
			spawnSeen = false;
			selection=null; receipt=outcome=null;
			MountLab.Stop();
			MountEditor.Close();
			Cancel();
			foreach (var m in mounts.Values)
				m.Dispose();
			mounts.Clear();
			independent.Clear(); nextSync=nextAppearance=0;
			Controllers.Clear();
			managedAi.Clear();
			changed.Clear();
			MountCargo.Clear();
			MountSettings.Clear();
		}
		internal static void Message(string s)
		{
			if (Player.m_localPlayer)
				Player.m_localPlayer.Message(MessageHud.MessageType.Center, s);
		}
		private static void Cancel()
		{
			if (operation=="book" && selection!=null) FinishBook("Cancelled or expired. Review gear before retrying.");
			pending = null;
			operation = nonce = null;
			pendingItem = null;
		}
		internal static bool RequestPending => pending != null;
		internal static void ResumeAtExit(GroundMount m) => Begin(m,"ride",null);
        private static void Begin(GroundMount m, string op, ItemDrop.ItemData item)
		{
			var p = Player.m_localPlayer;
			if (pending != null || !(op=="cargo" ? m.CargoAllowed(p) : op=="ride" ? m.RideAllowed(p) : m.Allowed(p)) || m.Occupied || p.IsAttached())
			{
				Message("Mount is busy or unavailable.");
				return;
			}
			if (op == "ride" && m.RideProblem(p) is string reason)
			{
				if (m.Fit!=null && m.Species=="Bjorn" && m.Fit.SeatProblem(m.Body)!=null)
					Plugin.Log.LogWarning($"Bear ride refused on {m.Body.name}: {reason} Bone {m.Fit.Path}, base fit {m.Fit.BaseFitScale:0.###}, live scale {m.Fit.Frame?.lossyScale}, body {m.Body.GetCollider()?.bounds.size}");
				Message(reason);
				return;
			}
			pending = m;
			equipmentRevision = m.Data.GetLong(GroundMount.EquipmentRevision);
			operation = op;
			pendingItem = item;
			nonce = Guid.NewGuid().ToString("N");
			expires = Time.unscaledTime + 6;
			if (op == "ride")
				m.View.InvokeRPC("KT_Ride1", nonce, m.Data.GetLong(GroundMount.Epoch));
			else if (!m.Data.IsOwner())
				m.View.InvokeRPC(op=="cargo" ? "KT_CargoOwner2" : "KT_EquipmentOwner1");
			Tick();
		}
		internal static void Tick()
		{
			RideTraining.Tick();
            MountedPortal.Remount();
			if (loginRide != null) TryLoginRide();
			// TamingUpdate runs only every three seconds. Poll only registered
			// saddles for rider changes. Per-frame pose alignment stays in RideView.
			if (Controllers.Count!=0 && Time.unscaledTime>=nextAppearance)
			{
				nextAppearance=Time.unscaledTime+.1f;
				foreach (var mount in Controllers.Values) mount.SyncAppearance();
			}
			if (independent.Count!=0 && Time.unscaledTime>=nextSync)
			{
				nextSync=Time.unscaledTime+.5f;
				foreach (var mount in independent) changed.Add(mount);
			}
			if (changed.Count != 0)
			{
				foreach (var target in changed)
				if (target.Body && target.Data != null)
				{
					target.Refresh();
					target.CheckSession();
				}
				changed.Clear();
			}
			if (pending == null)
				return;
			var m = pending;
			var p = Player.m_localPlayer;
			if (!p || !m.Body || m.Data == null || !(operation=="cargo" ? m.CargoAllowed(p) : operation=="ride" ? m.RideNear(p) : m.Near(p)) || Time.unscaledTime > expires)
			{
				Cancel();
				Message("Mount request expired.");
				return;
			}
			if (!m.Data.IsOwner())
				return;
			if (operation == "ride")
			{
				if (m.Data.GetString(GroundMount.Session) != nonce)
					return;
				m.Attach(p, nonce);
				Cancel();
				return;
			}
			if (m.Data.GetLong(GroundMount.EquipmentRevision) != equipmentRevision) { Cancel(); Message("The equipment changed. Try again."); return; }
			if (operation=="book")
			{
				try { FinishBook(CommitBook(m,p)); }
				catch (Exception e) { FinishBook("Gear unavailable. "+e.GetBaseException().Message); }
				finally { Cancel(); }
				return;
			}
			var item = pendingItem;
			string op = operation;
			Cancel();
			try
			{
				string message;
				if (op == "cargo") { MountCargo.Open(m); return; }
				if (op == "remove")
					m.Remove(p, m.Data.GetString(GroundMount.Bags).Length != 0 ? GroundMount.Bags : GroundMount.Gear, out message);
				else
					m.Equip(p, item, op, out message);
				Message(message);
			}
			catch (Exception e) { Message(e.GetBaseException().Message); }
		}
		internal static bool KcMovement(MonsterAI __0) => Controllers.Count == 0 || !managedAi.TryGetValue(__0, out var m) ||
			!m.Occupied || !m.Controller || !m.Controller.HaveValidUser();
		internal static void SizeChanged(Character __0)
		{
			if (__0 && mounts.TryGetValue(__0, out var m) && m.Fit != null)
			{
				m.RefreshSeat();
				changed.Add(m);
			}
		}
		[HarmonyPatch(typeof(Character), nameof(Character.SetLevel), typeof(int))]
		private static class LevelChanged
		{
			private static void Postfix(Character __instance) => SizeChanged(__instance);
		}
		internal static void ForceEnd(GroundMount m,string reason=null)
		{
			var player = Player.m_localPlayer;
			if (Riding(player) != m)
				return;
			if (reason!=null) Plugin.Log.LogInfo("Ride ended on "+m.Species+" ("+reason+").");
			forced = m;
			try
			{
				player.StopDoodadControl();
			}
			finally { forced = null; }
		}
		internal const string Small="Too small to ride. Restore normal or true size.";
		private static bool SmallSaddle(Sadle saddle)
		{
			if (Controllers.TryGetValue(saddle,out var mount)) return mount.TooSmall;
			var c=saddle.GetCharacter();
			return c && GroundMount.NativeLoad(c)<=0;
		}
		private static bool NativeOnly(Sadle __instance, System.Reflection.MethodBase __originalMethod) =>
			!Controllers.ContainsKey(__instance) && (__originalMethod.Name!="RPC_RequestControl" || !SmallSaddle(__instance));
		private static bool Use(GroundMount m, Humanoid who, ItemDrop.ItemData item, ref bool result)
		{
			string id = item?.m_dropPrefab ? item.m_dropPrefab.name : "";
			if (!MountEquipment.Item(id) || m == null)
				return true;
			if (who == Player.m_localPlayer)
				Begin(m, id, item);
			result = true;
			return false;
		}
		[HarmonyPatch]
		internal static class Spawn
		{
			// Humanoid.Start gives default items but never calls Character.Start.
			// Both paths run after Awake, when the network view and tame are ready.
			[HarmonyTargetMethods]
			internal static IEnumerable<MethodBase> TargetMethods()
			{
				const BindingFlags flags = BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
				yield return typeof(Character).GetMethod("Start", flags, null, Type.EmptyTypes, null);
				yield return typeof(Humanoid).GetMethod("Start", flags, null, Type.EmptyTypes, null);
			}
			private static void Postfix(Character __instance)
			{
				if (__instance is Player) return;
				Bind(__instance);
				RideBridge.Ensure(__instance,false);
			}
		}
		[HarmonyPatch(typeof(Character), "OnDestroy")]
		private static class Forget
		{
			private static void Prefix(Character __instance)
			{
				if (RideHandling.Current?.Body==__instance) MountedControls.ResetRide();
				if (mounts.TryGetValue(__instance, out var m))
				{
					mounts.Remove(__instance);
					independent.Remove(m);
					managedAi.Remove(m.Brain);
					changed.Remove(m);
					m.Dispose();
				}
			}
		}
		[HarmonyPatch(typeof(Tameable), "TamingUpdate")]
		private static class Sync
		{
			private static void Postfix(Tameable __instance)
			{
				if (!Plugin.Ready) return;
				// Keep an existing native saddle until its owner removes it.
				if (__instance.m_saddle && !Controllers.ContainsKey(__instance.m_saddle) &&
					!__instance.m_saddle.gameObject.activeSelf && MountSettings.CustomSaddle(__instance.GetComponent<ZNetView>()?.GetZDO()?.GetPrefab()))
					Bind(__instance.GetComponent<Character>());
				if (mounts.Count==0) return;
				var c = __instance.GetComponent<Character>();
				if (c && mounts.TryGetValue(c, out var m))
				{
					m.Refresh();
					m.CheckSession();
				}
			}
		}
		internal static bool ConstructGear(Component __instance,Humanoid __0,ItemDrop.ItemData __1,ref bool __result)
		{
			if (!(__1?.m_dropPrefab) || !MountEquipment.Item(__1.m_dropPrefab.name)) return true;
			return Use(Bind(__instance.GetComponent<Character>()),__0,__1,ref __result);
		}
		[HarmonyPatch(typeof(Tameable), nameof(Tameable.UseItem), typeof(Humanoid), typeof(ItemDrop.ItemData))]
		private static class UseGear
		{
			private static bool Prefix(Tameable __instance, Humanoid __0, ItemDrop.ItemData __1, ref bool __result)
			{
				if (!(__1?.m_dropPrefab)) return true;
				if (__1.m_dropPrefab.name=="SaddleLox" && MountSettings.CustomLox &&
					__instance.GetComponent<ZNetView>()?.GetZDO()?.GetPrefab()=="Lox".GetStableHashCode())
				{
					if (__0==Player.m_localPlayer) Message("Use a Kratyr saddle on this Lox.");
					__result=false;
					return false;
				}
				if (!MountEquipment.Item(__1.m_dropPrefab.name)) return true;
				var body = __instance.GetComponent<Character>();
				var mount = Bind(body);
				if (mount != null) return Use(mount, __0, __1, ref __result);
				if (__0 != Player.m_localPlayer || !body) return true;
				Message(body.GetComponent<Growup>() ? "Wait for this animal to grow up." :
					__instance.m_saddle && MountSettings.CustomSaddle(body.GetComponent<ZNetView>()?.GetZDO()?.GetPrefab()) ?
						"Remove the existing saddle first." :
					__instance.m_saddle ? "Use this creature's own saddle." :
					Policy?.Enabled != true ? "Ground riding is disabled in the host Mounts.yaml." :
					!body.IsTamed() ? "Tame this creature before fitting gear." :
					"No compatible Kratyr mount profile for this creature.");
				__result = true;
				return false;
			}
		}
		[HarmonyPatch(typeof(Sadle), nameof(Sadle.UseItem), typeof(Humanoid), typeof(ItemDrop.ItemData))]
		private static class UseOnSaddle
		{
			private static bool Prefix(Sadle __instance, Humanoid __0, ItemDrop.ItemData __1, ref bool __result) =>
			!Controllers.TryGetValue(__instance, out var m) || Use(m, __0, __1, ref __result);
		}
		// Intercept the game's existing use target before petting, saddle removal or rename.
		[HarmonyPatch(typeof(Player), "Interact", typeof(GameObject), typeof(bool), typeof(bool))]
		private static class BodyUse
		{
			private static bool Prefix(Player __instance, GameObject __0, bool __1)
			{
				bool bags = MountedControls.Control || MountedControls.Alt;
				if (__1 || !Plugin.Ready || __instance != Player.m_localPlayer ||
					!(bags || ZInput.GetKey(KeyCode.LeftShift) || ZInput.GetKey(KeyCode.RightShift)) ||
					MountAccess.InputBlocked || __instance.InAttack() || __instance.InDodge()) return true;
				if (RideHandling.Mounted) return false;
				if (!__0 || __instance.GetDoodadController()!=null) return true;
				var body = __0.GetComponentInParent<Character>();
				if (!body) return true;
				// A modded character can also replace Start or gain Tameable late.
				var m = Bind(body);
				if (bags)
				{
					if (m==null || !RidingItems.Bags(m.Data?.GetString(GroundMount.Bags))) return true;
					MountCargo.Open(m);
					return false;
				}
				if (m == null)
				{
					var saddle=body.GetComponent<Tameable>()?.m_saddle;
					if (!saddle || !saddle.isActiveAndEnabled || Controllers.ContainsKey(saddle)) return true;
					saddle.Interact(__instance,false,false);
					return false;
				}
				if (!m.Controller || !m.Controller.gameObject.activeSelf) return true;
				Begin(m,"ride",null);
				return false;
			}
		}
		[HarmonyPatch(typeof(Sadle), nameof(Sadle.GetHoverText))]
		private static class SaddleHint
		{
			private static void Postfix(Sadle __instance,ref string __result)
			{
				if (!Plugin.Ready || Policy?.Enabled!=true) return;
				var c=__instance.GetCharacter();
				if (c) __result=c.GetHoverText();
			}
		}
		[HarmonyPatch(typeof(Tameable), nameof(Tameable.GetHoverText))]
		private static class BodyHint
		{
			[HarmonyPriority(Priority.Last)]
			private static void Postfix(Tameable __instance, ref string __result)
			{
				if (!__instance.m_saddle || !__instance.m_saddle.isActiveAndEnabled || RideHandling.Mounted) return;
				if (Controllers.TryGetValue(__instance.m_saddle,out var m) && (m.Occupied || !m.RideAllowed(Player.m_localPlayer))) return;
				if (__instance.HaveRider() || !__instance.IsTamed()) return;
				if (RidingItems.Bags(m?.Data?.GetString(GroundMount.Bags)) && m.CargoAllowed(Player.m_localPlayer))
					__result+=Localization.instance.Localize("\n[<color=yellow>Ctrl / Alt + $KEY_Use</color>] Open saddlebags");
				if (SmallSaddle(__instance.m_saddle)) return;
				__result += Localization.instance.Localize("\n[<color=yellow>Shift + $KEY_Use</color>] Mount");
			}
		}
		[HarmonyPatch(typeof(Sadle), nameof(Sadle.Interact), typeof(Humanoid), typeof(bool), typeof(bool))]
		private static class Click
		{
			private static bool Prefix(Sadle __instance, Humanoid __0, bool __1, bool __2, ref bool __result)
			{
				if (__2 && !bookRemoval && Plugin.Ready && Policy?.Enabled==true)
				{
					__result=true;
					return false;
				}
				if (!__2 && SmallSaddle(__instance))
				{
					if (!__1 && __0==Player.m_localPlayer) Message(Small);
					__result=true;
					return false;
				}
				if (!Controllers.TryGetValue(__instance, out var m))
					return true;
				if (!__1 && __0 == Player.m_localPlayer)
					Begin(m,"ride",null);
				__result = true;
				return false;
			}
		}
		[HarmonyPatch(typeof(Sadle), "RPC_Controls", typeof(long), typeof(Vector3), typeof(int), typeof(float))]
		private static class Control
		{
			private static bool Prefix(Sadle __instance, long __0) => !Controllers.TryGetValue(__instance, out var m) ||
				m.Data?.IsOwner() == true && m.Data.GetOwner() == __0 && m.Data.GetLong(ZDOVars.s_user) == __0 && m.Data.GetString(GroundMount.Session).Length != 0;
		}
		internal static GroundMount Riding(Player p) => p && p.GetDoodadController() is Sadle s && s && Controllers.TryGetValue(s, out var m) ? m : null;
		[HarmonyPatch(typeof(Player), nameof(Player.StopDoodadControl))]
		private static class Stop
		{
			private static bool Prefix(Player __instance)
			{
				var m = Riding(__instance);
				if (m?.Fit == null || forced == m || m.Data == null || __instance.IsDead() || !m.Body || m.Body.IsDead())
					return true;
				if (m.Fit.Exit(__instance, out _))
					return true;
				Message("No clear dismount spot. Move to open ground.");
				return false;
			}
		}
		[HarmonyPatch(typeof(Player), nameof(Player.AttachStop))]
		private static class Detach
		{
			private static void Prefix(Player __instance)
			{
				var m = Riding(__instance);
				if (m?.Fit?.Seat)
					detach(__instance) = m.Fit.Seat.InverseTransformPoint(!__instance.IsTeleporting() && m.Fit.Exit(__instance, out var pt) ? pt : __instance.transform.position);
			}
		}
		[HarmonyPatch(typeof(Sadle), nameof(Sadle.OnUseStop), typeof(Player))]
		private static class UseStop
		{
			private static bool Prefix(Sadle __instance, Player __0)
			{
				if (!Controllers.TryGetValue(__instance, out var m))
				{
					if (__0==Player.m_localPlayer && RideHandling.Current?.Controller==__instance) MountedControls.ResetRide();
					return true;
				}
				if (m.Data != null && m.LocalRide != null)
				{
					if (m.Data.IsOwner())
						m.Release(__0.GetZDOID().UserID, m.LocalRide);
					else
						m.View.InvokeRPC("KT_Release1", m.LocalRide);
				}
				MountedControls.EndRide(m);
				m.LocalRide = null;
				__0.AttachStop();
				return false;
			}
		}
		[HarmonyPatch(typeof(Player), nameof(Player.TeleportTo), typeof(Vector3), typeof(Quaternion), typeof(bool))]
		private static class Portal
		{
			private static bool Prefix(Player __instance,Vector3 __0,Quaternion __1,out MountedPortal.Trip __state) =>
				MountedPortal.Begin(__instance,__0,__1,out __state);
			private static void Postfix(Player __instance,bool __result,MountedPortal.Trip __state) =>
				MountedPortal.Accepted(__instance,__state,__result);
		}
		[HarmonyPatch(typeof(Tameable), "OnDeath")]
		private static class Death
		{
			// Only the actual native death callback reaches this point. Companions
			// suppresses Character.OnDeath while fading and during revival.
			private static bool Prefix(Tameable __instance) => !DropAll(__instance,true,out _);
		}

		private static readonly HashSet<ZDOID> dropping = new();
		internal static bool CanDrop(bool owner,bool death,bool fading) => owner && (death || !fading);
		private static bool DropAll(Tameable tame,bool death,out bool success)
		{
			success=false;
			var data=tame.GetComponent<ZNetView>()?.GetZDO();
			return ReleaseEquipment(data,tame.GetComponent<Character>(),death,out success);
		}

		// Only explicit network destruction is terminal. Streaming out of a zone,
		// local OnDestroy and entering Fading must never turn gear into loot.
		[HarmonyPatch(typeof(ZDOMan),nameof(ZDOMan.DestroyZDO),typeof(ZDO))]
		private static class PermanentRemoval
		{
			private static readonly int saddle=GroundMount.Gear.GetStableHashCode(), bags=GroundMount.Bags.GetStableHashCode();
			private static void Prefix(ZDO __0)
			{
				if (!Plugin.Ready || __0==null || !__0.IsOwner() ||
					(string.IsNullOrEmpty(__0.GetString(saddle)) && string.IsNullOrEmpty(__0.GetString(bags)))) return;
				var obj=ZNetScene.instance ? ZNetScene.instance.FindInstance(__0.m_uid) : null;
				ReleaseEquipment(__0,obj ? obj.GetComponent<Character>() : null,true,out _);
			}
		}

		private static bool ReleaseEquipment(ZDO data,Character body,bool death,out bool success)
		{
			success=false;
			if (data==null) return false;
			bool gear=data.GetString(GroundMount.Gear).Length!=0;
			bool bags=data.GetString(GroundMount.Bags).Length!=0;
			if (!gear && !bags) return false;
			// An explicit DropSaddle request must never strip a revivable companion.
			if (!CanDrop(data.IsOwner(),death,!death && MountAccess.Fading(data)) || !dropping.Add(data.m_uid))
				return true;
			try
			{
				if (death && body) RideBridge.BeforeDrop(body);
				var origin=(body ? body.transform.position : data.GetPosition())+Vector3.up;
				var offset=gear && bags ? (body ? body.transform.right : Vector3.right)*.4f : Vector3.zero;
				bool DropSlot(string slot,Vector3 point)
				{
					try
					{
						if (GroundMount.DropSaved(data,slot,point)) return true;
					}
					catch (Exception ex)
					{
						Plugin.Log.LogWarning($"Mount drop {slot} failed on {data.m_uid}: {ex.GetType().Name}");
						return false;
					}
					Plugin.Log.LogWarning($"Could not drop saved {slot} on {data.m_uid}.");
					return false;
				}
				// Commit each slot independently, even when the other one is damaged.
				bool bagOk=!bags || DropSlot(GroundMount.Bags,origin-offset);
				bool gearOk=!gear || DropSlot(GroundMount.Gear,origin+offset);
				success=bagOk && gearOk;
				var mount=Known(body);
				if (death) mount?.TrackCargo();
				else mount?.Refresh();
				return true;
			}
			finally { dropping.Remove(data.m_uid); }
		}
		[HarmonyPatch(typeof(Tameable), nameof(Tameable.DropSaddle), typeof(Vector3))]
		private static class Drop
		{
			private static bool Prefix(Tameable __instance, ref bool __result)
			{
				if (!DropAll(__instance,false,out bool dropped)) return true;
				__result = dropped;
				return false;
			}
		}
	}
}
