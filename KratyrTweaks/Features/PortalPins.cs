using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using HarmonyLib;
using UnityEngine;

namespace KratyrTweaks.Features
{
	internal static class PortalPins
	{
		private static ConfigEntry<bool> enabled;
		private static Minimap map;
		private static ZNet session;
		private static long playerId;
		private static bool rebuild, portalsChanged;
		private const string RequestRpc = "KratyrTweaks_PortalPinsRequest_v1", SnapshotRpc = "KratyrTweaks_PortalPinsSnapshot_v1";
		private const int SnapshotPageSize = 256;
		private static ZRoutedRpc router;
		private static int request, nextPage;
		private static bool hasSnapshot, awaitingSnapshot;
		private static float snapshotDeadline;
		private static readonly HashSet<ZDOID> removedDuringSnapshot = new();
		private static readonly Dictionary<long, float> lastRequest = new Dictionary<long, float>();
		private static readonly Dictionary<ZDOID, Portal> shared = new Dictionary<ZDOID, Portal>();
		private static readonly Dictionary<ZDOID, Portal> staging = new Dictionary<ZDOID, Portal>();
		private static AccessTools.FieldRef<Minimap, Minimap.MapMode> mapMode;
		private static AccessTools.FieldRef<Minimap, List<Minimap.PinData>> mapPins;
		private static readonly Dictionary<ZDOID, Minimap.PinData> added = new Dictionary<ZDOID, Minimap.PinData>();
		private static readonly HashSet<ZDOID> observed = new HashSet<ZDOID>();
		private static readonly HashSet<ZDOID> dirty = new HashSet<ZDOID>();
		private readonly struct Portal
		{
			internal readonly Vector3 Position;
			internal readonly string Name;
			internal Portal(Vector3 position, string name) { Position = position; Name = name; }
		}

		internal static void Configure(ConfigFile config, Harmony harmony)
		{
			enabled = config.Bind("Portal Pins", "Enabled", true, "Mark player-built portals on the map and minimap. Updated hosts share the full portal list when a player opens the map.");
			mapPins = AccessTools.FieldRefAccess<Minimap, List<Minimap.PinData>>("m_pins");
			mapMode = AccessTools.FieldRefAccess<Minimap, Minimap.MapMode>("m_mode");
			var awake = AccessTools.DeclaredMethod(typeof(TeleportWorld), "Awake", Type.EmptyTypes);
			if (awake != null) harmony.Patch(awake, postfix: new HarmonyMethod(typeof(PortalPins), nameof(ObservePortal)));
			Patch(harmony, typeof(ZDOMan), "set_DirtyPortalObjects", nameof(PortalListChanged), typeof(bool));
			Patch(harmony, typeof(ZDOMan), "HandleDestroyedZDO", nameof(PortalDestroyed), typeof(ZDOID));
			Patch(harmony, typeof(ZDO), nameof(ZDO.Set), nameof(TagChanged), typeof(int), typeof(string));
			Patch(harmony, typeof(ZDO), nameof(ZDO.Set), nameof(CreatorChanged), typeof(int), typeof(long));
			Patch(harmony, typeof(ZDO), "Deserialize", nameof(PortalReceived), typeof(ZPackage));
			Patch(harmony, typeof(Minimap), "SetMapData", nameof(MapLoaded), typeof(byte[]));
			var setMode = AccessTools.DeclaredMethod(typeof(Minimap), "SetMapMode", new[] { typeof(Minimap.MapMode) });
			if (setMode != null) harmony.Patch(setMode, prefix: new HarmonyMethod(typeof(PortalPins), nameof(BeforeMapMode)),
				postfix: new HarmonyMethod(typeof(PortalPins), nameof(AfterMapMode)));
		}

		private static void Patch(Harmony harmony, Type type, string method, string postfix, params Type[] arguments)
		{
			var original = AccessTools.DeclaredMethod(type, method, arguments);
			if (original != null) harmony.Patch(original, postfix: new HarmonyMethod(typeof(PortalPins), postfix));
		}

		private static void ObservePortal(TeleportWorld __instance)
		{
			var view = __instance.GetComponent<ZNetView>();
			if (!ZNet.instance || !view || !view.IsValid()) return;
			ObserveSession();
			var id = view.GetZDO().m_uid;
			observed.Add(id);
			dirty.Add(id);
		}

		private static void PortalListChanged(bool __0) { if (__0) portalsChanged = true; }
		private static void PortalDestroyed(ZDOID __0)
		{
			bool known = observed.Remove(__0) | shared.Remove(__0);
			if (awaitingSnapshot) removedDuringSnapshot.Add(__0);
			if (known) dirty.Add(__0);
		}
		private static void TagChanged(ZDO __instance, int __0) { if (__0 == ZDOVars.s_tag) PortalReceived(__instance); }
		private static void CreatorChanged(ZDO __instance, int __0) { if (__0 == ZDOVars.s_creator) PortalReceived(__instance); }
		private static void PortalReceived(ZDO __instance) { if (observed.Contains(__instance.m_uid)) dirty.Add(__instance.m_uid); }
		private static void MapLoaded() => rebuild = true;
		private static void BeforeMapMode(Minimap __instance, out bool __state) => __state = mapMode(__instance) == Minimap.MapMode.Large;
		private static void AfterMapMode(Minimap __instance, bool __state)
		{
			if (__state || mapMode(__instance) != Minimap.MapMode.Large || enabled?.Value != true || !ZNet.instance) return;
			ObserveSession();
			RegisterRouter();
			portalsChanged = rebuild = true;
			if (ZNet.instance.IsServer() || router == null || ZNet.instance.GetServerPeer() is not ZNetPeer host || !host.IsReady()) return;
			if (awaitingSnapshot && Time.unscaledTime < snapshotDeadline) return;
			staging.Clear();
			removedDuringSnapshot.Clear();
			awaitingSnapshot = true;
			snapshotDeadline = Time.unscaledTime + 10f;
			nextPage = 0;
			router.InvokeRoutedRPC(host.m_uid, RequestRpc, ++request);
		}

		private static void RegisterRouter()
		{
			if (ZRoutedRpc.instance == null || ReferenceEquals(router, ZRoutedRpc.instance)) return;
			router = ZRoutedRpc.instance;
			router.Register<int>(RequestRpc, SendSnapshot);
			router.Register<ZPackage>(SnapshotRpc, ReceiveSnapshot);
		}

		private static void SendSnapshot(long sender, int sequence)
		{
			if (!ZNet.instance || !ZNet.instance.IsServer() || enabled?.Value != true
				|| ZNet.instance.GetPeer(sender)?.IsReady() != true || ZDOMan.instance == null) return;
			float now = Time.unscaledTime;
			if (lastRequest.TryGetValue(sender, out float previous) && now - previous < 0.5f) return;
			lastRequest[sender] = now;
			var portals = ZDOMan.instance.GetPortalList();
			portals.RemoveAll(data => data == null || data.GetLong(ZDOVars.s_creator, 0L) == 0L);
			var seen = new HashSet<ZDOID>();
			foreach (var data in portals) seen.Add(data.m_uid);
			foreach (var id in observed)
				if (seen.Add(id) && ZDOMan.instance.GetZDO(id) is ZDO data && data.GetLong(ZDOVars.s_creator, 0L) != 0L) portals.Add(data);
			for (int start = 0;; start += SnapshotPageSize)
			{
				int count = Math.Min(SnapshotPageSize, portals.Count - start);
				bool final = start + count >= portals.Count;
				var packet = new ZPackage();
				packet.Write(sequence);
				packet.Write(start / SnapshotPageSize);
				packet.Write(final);
				packet.Write(count);
				for (int i = start; i < start + count; i++)
				{
					var data = portals[i];
					packet.Write(data.m_uid);
					packet.Write(data.GetPosition());
					string name = PortalName(data);
					packet.Write(name.Length > 128 ? name.Substring(0, 128) : name);
				}
				router.InvokeRoutedRPC(sender, SnapshotRpc, packet);
				if (final) break;
			}
		}

		private static void ReceiveSnapshot(long sender, ZPackage packet)
		{
			if (!ZNet.instance || ZNet.instance.IsServer() || ZNet.instance.GetServerPeer()?.m_uid != sender
				|| packet == null || packet.Size() < 13 || packet.Size() > 136000) return;
			try
			{
				if (!awaitingSnapshot || packet.ReadInt() != request || packet.ReadInt() != nextPage) return;
				snapshotDeadline = Time.unscaledTime + 10f;
				bool final = packet.ReadBool();
				int count = packet.ReadInt();
				if (count < 0 || count > SnapshotPageSize) return;
				for (int i = 0; i < count; i++)
				{
					var id = packet.ReadZDOID();
					staging[id] = new Portal(packet.ReadVector3(), packet.ReadString());
				}
				nextPage++;
				if (!final) return;
				shared.Clear();
				foreach (var entry in staging)
					if (!removedDuringSnapshot.Contains(entry.Key)) shared.Add(entry.Key, entry.Value);
				removedDuringSnapshot.Clear();
				awaitingSnapshot = false;
				staging.Clear();
				hasSnapshot = rebuild = true;
			}
			catch (Exception) { staging.Clear(); }
		}

		private static string PortalName(ZDO data)
		{
			string tag = data.GetString(ZDOVars.s_tag, "");
			return string.IsNullOrWhiteSpace(tag) ? "Portal" : tag;
		}

		private static void ObserveSession()
		{
			if (session == ZNet.instance) return;
			Reset();
			session = ZNet.instance;
		}

		internal static void Update()
		{
			if (ZNet.instance) { ObserveSession(); RegisterRouter(); }
			if (enabled?.Value != true || mapPins == null || !Minimap.instance || !ZNet.instance || !Player.m_localPlayer || ZDOMan.instance == null)
			{
				if (map) ClearMapPins();
				if (!ZNet.instance) Reset();
				return;
			}
			if (awaitingSnapshot && Time.unscaledTime >= snapshotDeadline)
			{
				awaitingSnapshot = false;
				removedDuringSnapshot.Clear();
				staging.Clear();
			}
			long actor = Player.m_localPlayer.GetPlayerID();
			if (map != Minimap.instance || playerId != actor)
			{
				ClearMapPins();
				map = Minimap.instance;
				playerId = actor;
				rebuild = portalsChanged = true;
			}
			if (actor == 0 || !rebuild && !portalsChanged && dirty.Count == 0) return;
			if (portalsChanged)
			{
				portalsChanged = false;
				foreach (var data in ZDOMan.instance.GetPortalList())
					if (observed.Add(data.m_uid)) dirty.Add(data.m_uid);
			}
			if (rebuild)
			{
				if (hasSnapshot)
				{
					dirty.UnionWith(observed);
					dirty.UnionWith(shared.Keys);
					dirty.UnionWith(added.Keys);
				}
				else dirty.UnionWith(observed);
			}
			var pins = mapPins(map);
			// A full map rebuild may touch hundreds of portals. Index the current map pins once.
			var byCell = rebuild ? new Dictionary<Vector2i, List<Minimap.PinData>>() : null;
			var present = rebuild ? new HashSet<Minimap.PinData>(pins) : null;
			if (byCell != null) foreach (var pin in pins) IndexPin(pin);
			foreach (var id in dirty) UpdatePin(id);
			dirty.Clear();
			rebuild = false;

			void UpdatePin(ZDOID id)
			{
				added.TryGetValue(id, out var existing);
				Portal portal;
				bool live = observed.Contains(id) && ZNetScene.instance && ZNetScene.instance.FindInstance(id);
				bool found;
				if (live)
				{
					found = TryLocalPortal(id, out portal);
					if (hasSnapshot)
					{
						if (found) shared[id] = portal;
						else shared.Remove(id);
					}
				}
				else found = hasSnapshot ? shared.TryGetValue(id, out portal) : TryLocalPortal(id, out portal);
				if (!found)
				{
					if (existing != null) { map.RemovePin(existing); present?.Remove(existing); added.Remove(id); }
					return;
				}
				var position = portal.Position;
				string name = portal.Name;
				if (!rebuild && existing != null && existing.m_name == name && existing.m_pos == position) return;
				string prefixed = "Portal: " + name;
				bool Matches(Minimap.PinData pin) => pin != existing && (pin.m_pos - position).sqrMagnitude <= 1f
					&& (string.Equals(pin.m_name, name, StringComparison.OrdinalIgnoreCase)
						|| string.Equals(pin.m_name, prefixed, StringComparison.OrdinalIgnoreCase));
				bool duplicate = false;
				if (byCell == null) duplicate = pins.Exists(Matches);
				else
				{
					var cell = Cell(position);
					for (int x = -1; x <= 1 && !duplicate; x++)
						for (int z = -1; z <= 1 && !duplicate; z++)
							if (byCell.TryGetValue(new Vector2i(cell.x + x, cell.y + z), out var near))
								foreach (var pin in near)
									if (present.Contains(pin) && Matches(pin)) { duplicate = true; break; }
				}
				if (existing != null && (!(present?.Contains(existing) ?? pins.Contains(existing)) || existing.m_name != name || existing.m_pos != position || duplicate))
				{
					map.RemovePin(existing);
					present?.Remove(existing);
					added.Remove(id);
					existing = null;
				}
				if (!duplicate && existing == null)
					{
					var pin = map.AddPin(position, Minimap.PinType.Icon4, name, false, false, 0L, default);
					added[id] = pin;
					if (byCell != null) { present.Add(pin); IndexPin(pin); }
				}
			}

			Vector2i Cell(Vector3 point) => new Vector2i(Mathf.FloorToInt(point.x), Mathf.FloorToInt(point.z));
			void IndexPin(Minimap.PinData pin)
			{
				var cell = Cell(pin.m_pos);
				if (!byCell.TryGetValue(cell, out var list)) byCell[cell] = list = new List<Minimap.PinData>();
				list.Add(pin);
			}
		}

		private static bool TryLocalPortal(ZDOID id, out Portal portal)
		{
			var data = observed.Contains(id) ? ZDOMan.instance.GetZDO(id) : null;
			if (data == null || data.GetLong(ZDOVars.s_creator, 0L) == 0L) { portal = default; return false; }
			portal = new Portal(data.GetPosition(), PortalName(data));
			return true;
		}

		internal static void Reset()
		{
			ClearMapPins();
			observed.Clear();
			dirty.Clear();
			lastRequest.Clear();
			shared.Clear();
			staging.Clear();
			hasSnapshot = awaitingSnapshot = false;
			removedDuringSnapshot.Clear();
			request = nextPage = 0;
			rebuild = portalsChanged = false;
			session = null;
			router = null;
		}

		private static void ClearMapPins()
		{
			if (map)
				foreach (var pin in added.Values) map.RemovePin(pin);
			added.Clear();
			map = null;
		}
	}
}
