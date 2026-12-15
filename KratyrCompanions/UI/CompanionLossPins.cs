using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class CompanionLossPins
	{
		private static Player character;
		private static long world, lastSequence, clearedAt;
		private static string saveKey;
		private static readonly List<CompanionLoss.Notice> dead = new();
		private static readonly Dictionary<ZDOID, Minimap.PinData> pins = new();
		private static readonly HashSet<ZDOID> visible = new();
		private static readonly List<ZDOID> removed = new();
		private static Minimap map;
		private static Sprite fadingIcon, deathIcon;
		private static float next;
		private const Minimap.PinType Type = Minimap.PinType.Death;

		private static void Load(Player player)
		{
			long uid = ZNet.instance.GetWorldUID();
			if (character == player && world == uid) return;
			Reset();
			character = player;
			world = uid;
			saveKey = "KC.LossPins." + uid;
			if (!player.m_customData.TryGetValue(saveKey, out string saved)) return;
			try
			{
				var packet = new ZPackage(saved);
				lastSequence = packet.ReadLong();
				clearedAt = packet.ReadLong();
				while (packet.GetPos() < packet.Size()) dead.Add(CompanionLoss.Notice.Read(packet));
			}
			catch (Exception ex) { Plugin.Log.LogWarning("Could not read companion map markers: " + ex.Message); }
		}

		private static void Save()
		{
			var packet = new ZPackage();
			packet.Write(lastSequence);
			packet.Write(clearedAt);
			foreach (var loss in dead) loss.Write(packet);
			character.m_customData[saveKey] = packet.GetBase64();
		}

		internal static bool Expired(long started, long current, int seconds)
			=> seconds > 0 && current - started >= seconds * TimeSpan.TicksPerSecond;

		internal static void Receive(Player player, CompanionLoss.Notice loss)
		{
			Load(player);
			if (loss.Sequence <= lastSequence) return;
			lastSequence = loss.Sequence;
			if (loss.When > clearedAt && !Expired(loss.When, DateTime.UtcNow.Ticks, Specializations.Config.LossMarkerSeconds.Value))
				dead.Add(loss);
			Save();
			Refresh();
			Plugin.Notify(LocalName(loss.Name) + " has died.", MessageHud.MessageType.TopLeft);
		}

		private static string LocalName(string name) => string.IsNullOrEmpty(name) ? "Companion" : Localization.instance?.Localize(name) ?? name;
		internal static void ClearDeaths()
		{
			if (!Player.m_localPlayer) return;
			Load(Player.m_localPlayer);
			clearedAt = DateTime.UtcNow.Ticks;
			dead.Clear();
			Save();
			Refresh();
		}
		internal static void Refresh() => next = 0f;
		internal static bool HasMarker(ZDOID id) => pins.ContainsKey(id);

		private static void PruneDeaths(int seconds)
		{
			long now = DateTime.UtcNow.Ticks;
			if (dead.RemoveAll(loss => Expired(loss.When, now, seconds)) != 0) Save();
		}

		internal static void Update(Minimap current, Player player)
		{
			Load(player);
			if (map != current) { RemovePins(); map = current; Refresh(); }
			if (Time.unscaledTime < next) return;
			next = Time.unscaledTime + 1f;
			int seconds = Specializations.Config.LossMarkerSeconds.Value;
			if (dead.Count != 0 && seconds > 0) PruneDeaths(seconds);
			visible.Clear();
			if (Specializations.Config.FadingMapMarkers.Value && FollowerMap.CanShow(current, Type))
			{
				long actor = player.GetPlayerID();
				foreach (var loss in dead) Show(loss.Id, loss.Position, loss.Name, true);
				if (actor != 0) CompanionFading.CollectOwnerFading(actor);
			}
			foreach (var pin in pins) if (!visible.Contains(pin.Key)) removed.Add(pin.Key);
			foreach (var id in removed) { map.RemovePin(pins[id]); pins.Remove(id); }
			removed.Clear();
		}

		internal static void Fading(ZDOID id, CompanionFading.View view)
		{
			// The host's Fading state controls this pin, even across pauses and reconnects.
			// A final death notice wins if it arrives before the last state update.
			if (visible.Contains(id)) return;
			string name = view.Name;
			if (string.IsNullOrEmpty(name) && ZDOMan.instance.GetZDO(id) is ZDO data) name = CompanionNetwork.RosterName(data);
			var body = GameAccess.Instance(id);
			Show(id, body ? body.transform.position : view.Position, name, false);
		}

		private static void Show(ZDOID id, Vector3 position, string name, bool died)
		{
			visible.Add(id);
			if (died && !deathIcon) deathIcon = Cross(new Color32(220, 20, 60, 255));
			if (!died && !fadingIcon) fadingIcon = Cross(new Color32(255, 92, 32, 255));
			var icon = died ? deathIcon : fadingIcon;
			string label = (died ? "Died · " : "Fading · ") + LocalName(name);
			if (!pins.TryGetValue(id, out var pin) || pin.m_name != label)
			{
				if (pin != null) map.RemovePin(pin);
				pins[id] = pin = map.AddPin(position, Type, label, false, false, 0L, default);
			}
			else if ((pin.m_pos - position).sqrMagnitude >= .25f)
			{
				pin.m_pos = position;
				FollowerMap.MarkPinsDirty();
			}
			pin.m_icon = icon;
			if (pin.m_iconElement && pin.m_iconElement.sprite != icon) pin.m_iconElement.sprite = icon;
		}

		private static Sprite Cross(Color32 color)
		{
			const int size = 48;
			var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
			var pixels = new Color32[size * size];
			for (int y = 4; y < size - 4; y++)
				for (int x = 4; x < size - 4; x++)
				{
					int distance = Math.Min(Math.Abs(x - y), Math.Abs(size - 1 - x - y));
					if (distance <= 6) pixels[y * size + x] = distance <= 4 ? color : new Color32(38, 20, 16, 255);
				}
			texture.SetPixels32(pixels);
			texture.Apply(false, true);
			return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f));
		}

		private static void RemovePins()
		{
			if (map) foreach (var pin in pins.Values) map.RemovePin(pin);
			pins.Clear();
		}
		internal static void Reset()
		{
			RemovePins();
			map = null;
			foreach (var icon in new[] { fadingIcon, deathIcon }) if (icon) { UnityEngine.Object.Destroy(icon.texture); UnityEngine.Object.Destroy(icon); }
			deathIcon = fadingIcon = null;
			character = null;
			lastSequence = clearedAt = world = 0;
			dead.Clear();
			Refresh();
		}
	}
}
