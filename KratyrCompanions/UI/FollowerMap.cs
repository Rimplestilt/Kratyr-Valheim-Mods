using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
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
		private static readonly Dictionary<ZDOID, Minimap.PinData> local = new();
		private static readonly FieldInfo visibleTypes = typeof(Minimap).GetField("m_visibleIconTypes", Fields);
		private static readonly FieldInfo pinUpdate = typeof(Minimap).GetField("m_pinUpdateRequired", Fields);
		private static HashSet<Minimap.PinData> hidden = new(), previousHidden = new();
		internal static void RefreshSoon() => nextRefresh = 0f;
		internal static void MarkPinsDirty() => pinUpdate?.SetValue(map, true);

		internal static void Install(Harmony harmony)
		{
			harmony.Patch(AccessTools.DeclaredMethod(typeof(Minimap), "UpdatePins"),
				transpiler: new HarmonyMethod(typeof(FollowerMap), nameof(FilterPinVisibility)));
		}

		// Extend the native icon filter so provider pins and their labels hide together.
		internal static IEnumerable<CodeInstruction> FilterPinVisibility(IEnumerable<CodeInstruction> instructions)
		{
			var code = new List<CodeInstruction>(instructions);
			var pinType = AccessTools.Field(typeof(Minimap.PinData), nameof(Minimap.PinData.m_type));
			for (int i = 3; i < code.Count; i++)
			{
				if (code[i].opcode != OpCodes.Ldelem_U1 || !code[i - 1].LoadsField(pinType)
					|| !code[i - 2].IsLdloc() || !code[i - 3].LoadsField(visibleTypes)) continue;
				code.InsertRange(i + 1, new[] { new CodeInstruction(code[i - 2].opcode, code[i - 2].operand),
					new CodeInstruction(OpCodes.Call, AccessTools.DeclaredMethod(typeof(FollowerMap), nameof(ShowPin))) });
				return code;
			}
			Plugin.Log.LogWarning("Map filter signature changed. Provider follower pins cannot be hidden.");
			return code;
		}

		private static bool ShowPin(bool visible, Minimap.PinData pin) => wanted.Contains(pin) || visible && !hidden.Contains(pin);

		private static readonly List<ZDOID> removed = new();
		private static FieldInfo mounts, trackers, trackedPin;
		private static bool probed;
		private static Minimap map;
		private static float nextRefresh;

		// Bake the color into the sprite: Minimap and map-pin providers routinely reset icon tints.
		private static readonly Dictionary<Color32, Sprite> sprites = new();
		private static Sprite MarkerSprite(Color32 fill)
		{
			if (sprites.TryGetValue(fill, out var sprite)) return sprite;
			const int size = 40;
			var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
			var pixels = new Color32[size * size];
			for (int y = 0; y < size; y++)
				for (int x = 0; x < size; x++)
				{
					float edge = 19f - Mathf.Abs(x - 19.5f) - Mathf.Abs(y - 19.5f);
					pixels[y * size + x] = edge < 0 ? Color.clear : edge < 2 ? Color.black : edge < 4 ? Color.white : (Color)fill;
				}
			texture.SetPixels32(pixels);
			texture.Apply(false, true);
			sprite = Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f));
			sprites.Add(fill, sprite);
			return sprite;
		}

		internal static void Update()
		{
			var current = Minimap.instance;
			var player = Player.m_localPlayer;
			if (map != current || !player)
			{
				if (map || local.Count != 0) Reset();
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
			wanted.Clear();
			(previousHidden, hidden) = (hidden, previousHidden);
			hidden.Clear();
			bool moved = false;
			const Minimap.PinType fallbackType = Minimap.PinType.Icon3;
			var world = GameAccess.Objects;
			if (actor != 0 && world != null && RosterIndex.Available)
				foreach (var data in RosterIndex.Entries(world)) Consider(data);
			else if (actor != 0)
				foreach (var creature in Character.GetAllCharacters())
					if (creature && !creature.IsPlayer()) Consider(GameAccess.Data(creature));

			if (moved || !hidden.SetEquals(previousHidden)) MarkPinsDirty();
			foreach (var pair in local)
				if (!wanted.Contains(pair.Value)) removed.Add(pair.Key);
			foreach (var id in removed) { map.RemovePin(local[id]); local.Remove(id); }
			removed.Clear();
			Minimap.PinData HideProviderPins(ZDOID id)
			{
				Minimap.PinData provider = null;
				if (mountPins != null && mountPins.TryGetValue(id, out var mount) && mount != null)
				{
					hidden.Add(mount);
					provider = mount;
				}
				if (tracked?[id.ToString()] is object record && trackedPin.GetValue(record) is Minimap.PinData existing)
				{
					hidden.Add(existing);
					provider = existing;
				}
				return provider;
			}

			void Consider(ZDO data)
			{
				if (data == null) return;
				if (data.GetBool(ZDOVars.s_dead, false) || CompanionFading.Blocking(data))
				{
					// A mount or tracker pin can otherwise cover the owner's X.
					if (CompanionLossPins.HasMarker(data.m_uid)) HideProviderPins(data.m_uid);
					return;
				}
				long handler = CompanionNetwork.FollowerTrainingActor(data);
				if (handler == 0 || CompanionNetwork.IsStationed(data, handler) || LeadershipAbilities.Holding(data, handler)) return;
				bool show = handler == actor ? Plugin.Settings.MapShowOwn.Value : Plugin.Settings.MapShowOthers.Value;
				var color = show ? FollowerMapPicker.MarkerColor(data, handler, actor) : null;
				var id = data.m_uid;
				var provider = HideProviderPins(id);
				if (!show) return;
				var body = GameAccess.Instance(id);
				if (!body && provider == null) return;
				var position = body ? body.transform.position : provider.m_pos;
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
				var icon = MarkerSprite(color ?? Color.white);
				marker.m_icon = icon;
				if (marker.m_iconElement && marker.m_iconElement.sprite != icon) marker.m_iconElement.sprite = icon;
				wanted.Add(marker);
			}
		}

		internal static void Reset()
		{
			if (map) foreach (var marker in local.Values) map.RemovePin(marker);
			local.Clear();
			previousHidden.Clear();
			hidden.Clear();
			wanted.Clear();
			removed.Clear();
			FollowerMapPicker.Reset();
			foreach (var sprite in sprites.Values) { Object.Destroy(sprite.texture); Object.Destroy(sprite); }
			sprites.Clear();
			map = null;
			nextRefresh = 0f;
		}
	}
}
