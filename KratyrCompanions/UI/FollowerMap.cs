using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Bootstrap;
using UnityEngine;
using UnityEngine.UI;

namespace Kratyr.Companions
{
	internal static class FollowerMap
	{
		private const string CarturGuid = "com.jekkle.valheim.carturmappins";
		private const BindingFlags Fields = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
		private static readonly HashSet<Minimap.PinData> wanted = new();
		private static readonly Dictionary<Minimap.PinData, Decoration> decorations = new();
		private static readonly Dictionary<ZDOID, Minimap.PinData> local = new();
		private static readonly FieldInfo visibleTypes = typeof(Minimap).GetField("m_visibleIconTypes", Fields);
		private static readonly FieldInfo pinUpdate = typeof(Minimap).GetField("m_pinUpdateRequired", Fields);
		private static readonly List<Minimap.PinData> obsolete = new();
		private static readonly List<ZDOID> removed = new();
		private static FieldInfo mounts, trackers, trackedPin;
		private static bool probed;
		private static Minimap map;
		private static float nextRefresh;
		private static Sprite ring;

		private sealed class Decoration
		{
			internal Image Icon, Border;
			internal Color OriginalTint;
			private Color applied;
			internal void Clear()
			{
				if (Border) Object.Destroy(Border.gameObject);
				if (Icon) Icon.canvasRenderer.SetColor(OriginalTint);
				Border = Icon = null;
			}

			internal void Update(Image icon, Color color)
			{
				if (!icon) { if (Icon || Border) Clear(); return; }
				if (icon == Icon && Border && color == applied) return;
				if (icon != Icon || !Border)
				{
					Clear();
					Icon = icon;
					OriginalTint = icon.canvasRenderer.GetColor();
					var obj = new GameObject("Follower highlight", typeof(RectTransform), typeof(Image));
					Border = obj.GetComponent<Image>();
					Border.raycastTarget = false;
					Border.sprite = Ring();
					Border.preserveAspect = true;
					var rect = Border.rectTransform;
					rect.SetParent(icon.rectTransform, false);
					rect.anchorMin = Vector2.zero;
					rect.anchorMax = Vector2.one;
					rect.offsetMin = new Vector2(-2f, -2f);
					rect.offsetMax = new Vector2(2f, 2f);
				}
				applied = color;
				Border.color = color;
				Icon.canvasRenderer.SetColor(OriginalTint * color);
			}
		}

		private static Sprite Ring()
		{
			if (ring) return ring;
			const int size = 48;
			var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
			var pixels = new Color32[size * size];
			for (int y = 0; y < size; y++)
				for (int x = 0; x < size; x++)
				{
					float radius = new Vector2(x - 23.5f, y - 23.5f).magnitude;
					float alpha = Mathf.Clamp01(2.0f - Mathf.Abs(radius - 21.5f));
					pixels[y * size + x] = new Color(1f, 1f, 1f, alpha);
				}
			texture.SetPixels32(pixels);
			texture.Apply(false, true);
			return ring = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f));
		}

		internal static void Update()
		{
			var current = Minimap.instance;
			var player = Player.m_localPlayer;
			if (map != current || !player)
			{
				if (map || decorations.Count != 0 || local.Count != 0) Reset();
				if (!player) return;
				map = current;
			}
			if (!map) return;
			FollowerMapPicker.Update(map);
			CompanionLossPins.Update(map, player);
			if (map.m_mode == Minimap.MapMode.None) return;
			if (Time.unscaledTime >= nextRefresh)
			{
				nextRefresh = Time.unscaledTime + 1f;
				Refresh(player);
			}
			Color color = FollowerMapPicker.SelectedColor;
			foreach (var entry in decorations) entry.Value.Update(entry.Key.m_iconElement, color);
		}

		internal static bool CanShow(Minimap current, Minimap.PinType type)
		{
			var filters = visibleTypes?.GetValue(current) as bool[];
			return filters != null && (uint)type < filters.Length && filters[(int)type];
		}

		private static void ProbeProviders()
		{
			probed = true;
			if (Chainloader.PluginInfos.TryGetValue(ProviderCompatibility.Zephyrfit, out var zephyr))
				mounts = zephyr.Instance.GetType().Assembly.GetType("Zephyrfit.Taming.MountMarkers")?.GetField("pins", Fields);
			if (Chainloader.PluginInfos.TryGetValue(CarturGuid, out var cartur))
			{
				var type = cartur.Instance.GetType().Assembly.GetType("CarturMapPins.Trackers");
				trackers = type?.GetField("Entries", Fields);
				trackedPin = type?.GetNestedType("Tracked", BindingFlags.NonPublic | BindingFlags.Public)?.GetField("Pin", Fields);
			}
		}

		private static void Refresh(Player player)
		{
			if (!probed) ProbeProviders();
			var mountPins = mounts?.GetValue(null) as Dictionary<ZDOID, Minimap.PinData>;
			var tracked = trackedPin == null ? null : trackers?.GetValue(null) as IDictionary;
			long actor = player.GetPlayerID();
			string name = player.GetPlayerName();
			string legacy = GameAccess.UniqueNativeName(name, actor) ? name : "";
			wanted.Clear();
			bool moved = false;
			const Minimap.PinType fallbackType = Minimap.PinType.Icon3;
			bool showFallback = CanShow(map, fallbackType);
			var world = GameAccess.Objects;
			if (actor != 0 && world != null && RosterIndex.Available)
				foreach (var data in RosterIndex.Entries(world)) Consider(data);
			else if (actor != 0)
				foreach (var creature in Character.GetAllCharacters())
					if (creature && !creature.IsPlayer()) Consider(GameAccess.Data(creature));

			if (moved) pinUpdate?.SetValue(map, true);
			foreach (var pair in local)
				if (!wanted.Contains(pair.Value)) removed.Add(pair.Key);
			foreach (var id in removed) { map.RemovePin(local[id]); local.Remove(id); }
			removed.Clear();
			foreach (var pair in decorations)
				if (!wanted.Contains(pair.Key)) { pair.Value.Clear(); obsolete.Add(pair.Key); }
			foreach (var pin in obsolete) decorations.Remove(pin);
			obsolete.Clear();
			foreach (var pin in wanted)
				if (!decorations.ContainsKey(pin)) decorations.Add(pin, new Decoration());

			void Consider(ZDO data)
			{
				if (!Following(data, actor, legacy)) return;
				var id = data.m_uid;
				bool found = false;
				if (mountPins != null && mountPins.TryGetValue(id, out var mount) && mount != null)
				{
					wanted.Add(mount);
					found = true;
				}
				if (tracked?[id.ToString()] is object record && trackedPin.GetValue(record) is Minimap.PinData existing)
				{
					wanted.Add(existing);
					found = true;
				}
				if (found || !showFallback) return;
				var body = GameAccess.Instance(id);
				if (!body) return;
				var position = body.transform.position;
				string label = CompanionNetwork.RosterName(data);
				if (!local.TryGetValue(id, out var marker) || marker.m_name != label)
				{
					if (marker != null) map.RemovePin(marker);
					local[id] = marker = map.AddPin(position, fallbackType, label, false, false, 0L, default);
				}
				else if ((position - marker.m_pos).sqrMagnitude >= .25f)
				{
					marker.m_pos = position;
					moved = true;
				}
				wanted.Add(marker);
			}
		}

		private static bool Following(ZDO data, long actor, string legacy)
		{
			if (data == null || data.GetBool(ZDOVars.s_dead, false)) return false;
			bool assigned = Construct.IsPrefab(data) ? Construct.Valid(data) && Construct.State(data).Controller == actor
				: GameAccess.Tamed(data) && (data.GetLong(CompanionState.ControllerKey, 0L) == actor
					|| data.GetLong(CompanionState.RevisionKey, 0L) == 0 && legacy.Length != 0 && GameAccess.SavedFollow(data) == legacy);
			return assigned && data.GetLong(CompanionState.LostKey, 0L) == 0 && !CompanionFading.Blocking(data)
				&& !CompanionNetwork.IsStationed(data, actor) && !LeadershipAbilities.Holding(data, actor);
		}

		internal static void Reset()
		{
			foreach (var entry in decorations.Values) entry.Clear();
			if (map) foreach (var marker in local.Values) map.RemovePin(marker);
			decorations.Clear();
			local.Clear();
			wanted.Clear();
			obsolete.Clear();
			removed.Clear();
			FollowerMapPicker.Reset();
			if (ring) { Object.Destroy(ring.texture); Object.Destroy(ring); }
			ring = null;
			map = null;
			nextRefresh = 0f;
		}
	}
}
