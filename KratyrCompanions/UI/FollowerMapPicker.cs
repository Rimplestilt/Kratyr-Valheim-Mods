using System.Collections.Generic;
using System.Runtime.CompilerServices;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

namespace Kratyr.Companions
{
	internal enum FollowerColor { BrightBlue, Cyan, Green, Red, Orange, Yellow, Purple, Pink, White, Lime, Navy, Teal, Forest, Crimson, Rust, Ochre, Plum, Raspberry, Black, Slate, Silver, Lavender, Mint, Sky }

	internal sealed class FollowerMapDrag : MonoBehaviour, IBeginDragHandler, IDragHandler, IEndDragHandler
	{
		private Vector2 offset;
		private bool dragging;

		public void OnBeginDrag(PointerEventData e)
		{
			if (e.button != PointerEventData.InputButton.Left) return;
			e.eligibleForClick = false;
			var root = (RectTransform)transform.parent;
			dragging = RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)root.parent,
				e.pressPosition, e.pressEventCamera, out var start);
			offset = root.anchoredPosition - start;
		}

		public void OnDrag(PointerEventData e)
		{
			if (dragging && e.button == PointerEventData.InputButton.Left &&
				RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)transform.parent.parent,
					e.position, e.pressEventCamera, out var point))
				FollowerMapPicker.Move(point + offset);
		}

		public void OnEndDrag(PointerEventData e)
		{
			if (!dragging || e.button != PointerEventData.InputButton.Left) return;
			dragging = false;
			FollowerMapPicker.SavePosition();
		}

		private void OnDisable() => dragging = false;
	}

	internal static class FollowerMapPicker
	{
		internal static readonly Color32[] colors =
		{
			new(50, 140, 255, 255), new(0, 245, 255, 255), new(16, 211, 90, 255),
			new(255, 66, 66, 255), new(255, 145, 35, 255), new(255, 226, 40, 255),
			new(171, 97, 255, 255), new(255, 97, 191, 255), new(255, 255, 255, 255), new(171, 255, 46, 255),
			new(29, 62, 135, 255), new(0, 113, 119, 255), new(25, 109, 52, 255), new(152, 32, 48, 255),
			new(161, 68, 28, 255), new(150, 117, 24, 255), new(95, 50, 130, 255), new(155, 40, 99, 255),
			new(0, 0, 0, 255), new(78, 91, 108, 255), new(185, 193, 203, 255), new(206, 176, 250, 255),
			new(151, 240, 198, 255), new(144, 209, 255, 255)
		};
		internal const int Columns = 8;
		internal static readonly FollowerColor[] choices =
		{
			FollowerColor.BrightBlue, FollowerColor.Cyan, FollowerColor.Green, FollowerColor.Red, FollowerColor.Orange, FollowerColor.Yellow, FollowerColor.Purple, FollowerColor.Pink,
			FollowerColor.Navy, FollowerColor.Teal, FollowerColor.Forest, FollowerColor.Crimson, FollowerColor.Rust, FollowerColor.Ochre, FollowerColor.Plum, FollowerColor.Raspberry,
			FollowerColor.Black, FollowerColor.Slate, FollowerColor.Silver, FollowerColor.White, FollowerColor.Lime, FollowerColor.Mint, FollowerColor.Sky, FollowerColor.Lavender
		};
		private static RectTransform root, list;
		private static Image selected;
		private static GameObject sameAsName, showOwn, showOthers, showOtherColors;
		private static CanvasGroup palette;
		private static TMP_Text markersLabel, durationLabel;
		private static int shownDuration = -1;
		private static readonly int[] durations = { 30, 60, 120, 300, 900, 0 };
		internal static string ColorName(FollowerColor color) => color == FollowerColor.BrightBlue ? "Bright blue" : color.ToString();
		private const string ColorKey = "KC.FollowerOutlineColor";
		private const string HandlerKey = "KC.FollowerOutlineHandler";
		private static int SelectedIndex
		{
			get
			{
				int index = (int)Plugin.Settings.FollowerNameColor.Value;
				return (uint)index < colors.Length ? index : (int)FollowerColor.Cyan;
			}
		}
		private static Color OwnMapColor
		{
			get
			{
				int custom = Plugin.Settings.IndependentMapColor.Value;
				return colors[!Plugin.Settings.MapColorSameAsName.Value && (uint)custom < colors.Length ? custom : SelectedIndex];
			}
		}

		internal static Color? MarkerColor(ZDO follower, long handler, long viewer)
			=> handler == viewer ? OwnMapColor : Plugin.Settings.MapShowOtherColors.Value ? SharedNameColor(follower, handler, viewer) : null;

		private const string PublishColor = "KC_PublishFollowerNameColor_v1", SharedColor = "KC_SharedFollowerNameColor_v1";
		private static readonly Dictionary<long, int> shared = new();
		private static ConditionalWeakTable<ZNetPeer, object> subscribers = new();
		private static float nextPublish;

		internal static void RegisterColors(ZRoutedRpc rpc)
		{
			shared.Clear();
			subscribers = new();
			nextPublish = 0f;
			rpc.Register<int>(PublishColor, ReceiveChoice);
			rpc.Register<long, int>(SharedColor, ReceiveSharedColor);
		}

		private static void ReceiveChoice(long sender, int index)
		{
			if (!CompanionNetwork.IsHost || (uint)index >= colors.Length) return;
			var peer = ZNet.instance.GetPeer(sender);
			if (peer == null || !peer.IsReady()) return;
			var record = ZDOMan.instance.GetZDO(peer.m_characterID);
			long actor = GameAccess.PlayerId(record);
			if (actor == 0L || record.GetOwner() != sender) return;
			bool changed = !shared.TryGetValue(actor, out int previous) || previous != index;
			if (!subscribers.TryGetValue(peer, out _))
			{
				subscribers.Add(peer, new object());
				foreach (var entry in shared)
					if (entry.Key != actor) ZRoutedRpc.instance.InvokeRoutedRPC(sender, SharedColor, entry.Key, entry.Value);
			}
			if (changed) ShareChoice(actor, index);
			else ZRoutedRpc.instance.InvokeRoutedRPC(sender, SharedColor, actor, index);
		}

		private static void ShareChoice(long actor, int index)
		{
			shared[actor] = index;
			foreach (var peer in ZNet.instance.GetPeers())
				if (peer.IsReady() && subscribers.TryGetValue(peer, out _))
					ZRoutedRpc.instance.InvokeRoutedRPC(peer.m_uid, SharedColor, actor, index);
			FollowerMap.RefreshSoon();
		}

		private static void ReceiveSharedColor(long sender, long actor, int index)
		{
			if (CompanionNetwork.IsHost || ZNet.instance.GetServerPeer()?.m_uid != sender || actor == 0L || (uint)index >= colors.Length) return;
			shared[actor] = index;
			FollowerMap.RefreshSoon();
		}

		internal static void SyncColor()
		{
			var data = GameAccess.Data(Player.m_localPlayer);
			int index = SelectedIndex;
			if (data?.IsOwner() != true) return;
			bool changed = data.GetInt(ColorKey, -1) != index;
			if (changed) data.Set(ColorKey, index);
			long actor = GameAccess.PlayerId(data);
			if (actor == 0L || !CompanionNetwork.IsReady || shared.TryGetValue(actor, out int known) && known == index) return;
			if (CompanionNetwork.IsHost) ShareChoice(actor, index);
			else if ((changed || Time.unscaledTime >= nextPublish) && ZNet.instance.GetServerPeer() is ZNetPeer host && host.IsReady())
			{
				nextPublish = Time.unscaledTime + 10f;
				ZRoutedRpc.instance.InvokeRoutedRPC(host.m_uid, PublishColor, index);
			}
		}

		internal static Color? OutlineColor(ZDO follower, long handler, long viewer)
			=> handler == viewer || Plugin.Settings.ShowOtherFollowerColors.Value ? SharedNameColor(follower, handler, viewer) : null;

		private static Color? SharedNameColor(ZDO follower, long handler, long viewer)
		{
			if (handler == 0L || viewer == 0L) return null;
			int index = SelectedIndex;
			if (handler != viewer && !shared.TryGetValue(handler, out index))
			{
				var player = Specializations.PlayerRecord(handler);
				index = GameAccess.PlayerId(player) == handler ? player.GetInt(ColorKey, -1) : -1;
			}
			if ((uint)index < colors.Length)
			{
				// Keep the last known choice on the follower for observers outside its handler's streaming range.
				if (follower.IsOwner())
				{
					if (follower.GetInt(ColorKey, -1) != index) follower.Set(ColorKey, index);
					if (follower.GetLong(HandlerKey) != handler) follower.Set(HandlerKey, handler);
				}
			}
			else if (follower.GetLong(HandlerKey) == handler) index = follower.GetInt(ColorKey, -1);
			if ((uint)index >= colors.Length) return null;
			return colors[index];
		}

		private const string PositionKey = "KC.FollowerMapPicker.Position";
		private static Vector2 lastSize;

		private static void RestorePosition(Vector2 size)
		{
			lastSize = size;
			Vector2 position = new(-16f, -58f);
			if (Player.m_localPlayer.m_customData.TryGetValue(PositionKey, out string saved))
			{
				var parts = saved.Split(',');
				if (parts.Length == 2 && int.TryParse(parts[0], out int x) && int.TryParse(parts[1], out int y))
					position = Vector2.Scale(root.sizeDelta - size, new Vector2(x, y) / 10000f);
			}
			Move(position);
		}

		internal static void SavePosition()
		{
			if (!root || !Player.m_localPlayer) return;
			var span = lastSize - root.sizeDelta;
			var pos = -root.anchoredPosition;
			int x = Mathf.RoundToInt(10000f * pos.x / Mathf.Max(1f, span.x));
			int y = Mathf.RoundToInt(10000f * pos.y / Mathf.Max(1f, span.y));
			Player.m_localPlayer.m_customData[PositionKey] = $"{x},{y}";
		}

		internal static void Move(Vector2 position)
		{
			var p = Vector2.Min(Vector2.zero, Vector2.Max(position, root.sizeDelta - lastSize));
			root.anchoredPosition = p;
			// All controls pivot at the top right. Slide the palette inward or flip it above the button.
			var scale = Mathf.Min(1f, lastSize.x / list.sizeDelta.x);
			list.localScale = new Vector3(scale, scale, 1f);
			var panel = list.sizeDelta * scale;
			var leftLimit = panel.x - lastSize.x;
			float y = lastSize.y + p.y >= panel.y + 32f ? -32f : Mathf.Min(-p.y, panel.y + 2f);
			list.anchoredPosition = new Vector2(Mathf.Max(0f, leftLimit - p.x), y);
		}

		internal static void Update(Minimap map)
		{
			if (map.m_mode != Minimap.MapMode.Large)
			{
				if (list && list.gameObject.activeSelf) list.gameObject.SetActive(false);
				return;
			}
			if (!root && map.m_largeRoot)
			{
				root = Rect("Kratyr follower color", map.m_largeRoot.transform, -16, -58, 148, 30);
				selected = MakeButton(root, "Follower color", 0, map.m_biomeNameLarge, () => list.gameObject.SetActive(!list.gameObject.activeSelf));
				selected.transform.parent.gameObject.AddComponent<FollowerMapDrag>();
				list = Rect("Colors", root, 0, -32, Columns * 88, 3 * 24 + 150);
				lastSize = Vector2.zero;
				var settings = Plugin.Settings;
				showOwn = MapToggle("Show my followers", 0, 0, settings.MapShowOwn);
				showOthers = MapToggle("Show others' followers", -274, 0, settings.MapShowOthers);
				showOtherColors = MapToggle("Show other players' follower colors", -274, -30, settings.MapShowOtherColors);
				sameAsName = MapToggle("Same as name", 0, -30, settings.MapColorSameAsName);
				GameObject MapToggle(string title, int x, int y, BepInEx.Configuration.ConfigEntry<bool> setting)
				{
					var link = Rect(title, list, x, y, 270, 28);
					var background = link.gameObject.AddComponent<Image>();
					background.color = new Color(.15f, .14f, .12f, .98f);
					var button = link.gameObject.AddComponent<Button>();
					button.targetGraphic = background;
					var box = Rect("Checkbox", link, -246, -6, 16, 16).gameObject.AddComponent<Image>();
					box.color = new Color(.30f, .30f, .30f);
					box.raycastTarget = false;
					var check = Rect("Checkmark", box.transform, 0, 0, 16, 16);
					void Stroke(float x, float y, float length, float angle)
					{
						var stroke = Rect("Stroke", check, x, y, length, 2.5f);
						stroke.pivot = new Vector2(.5f, .5f);
						stroke.localRotation = Quaternion.Euler(0, 0, angle);
						var image = stroke.gameObject.AddComponent<Image>();
						image.color = Color.white;
						image.raycastTarget = false;
					}
					Stroke(-11f, -9f, 6f, -45f);
					Stroke(-6f, -8f, 11f, 52f);
					var caption = Rect("Label", link, -4, 0, 236, 28).gameObject;
					caption.SetActive(false);
					var captionText = caption.AddComponent<TextMeshProUGUI>();
					if (map.m_biomeNameLarge && map.m_biomeNameLarge.font) captionText.font = map.m_biomeNameLarge.font;
					captionText.fontSize = 15;
					captionText.alignment = TextAlignmentOptions.MidlineLeft;
					captionText.text = title;
					captionText.raycastTarget = false;
					caption.SetActive(true);
					check.gameObject.SetActive(setting.Value);
					button.onClick.AddListener(() =>
					{
						bool value = !setting.Value;
						if (setting == settings.MapColorSameAsName && !value && (uint)settings.IndependentMapColor.Value >= colors.Length)
							settings.IndependentMapColor.Value = SelectedIndex;
						setting.Value = value;
						check.gameObject.SetActive(value);
						FollowerMap.RefreshSoon();
					});
					return check.gameObject;
				}
				var grid = Rect("Map colors", list, 0, -62, Columns * 88, 3 * 24);
				palette = grid.gameObject.AddComponent<CanvasGroup>();
				for (int i = 0; i < choices.Length; i++)
				{
					var choice = choices[i];
					string label = ColorName(choice);
					var swatch = MakeButton(grid, label, -24 * (i / Columns), map.m_biomeNameLarge, () =>
					{
						Plugin.Settings.IndependentMapColor.Value = (int)choice;
						list.gameObject.SetActive(false);
					});
					swatch.color = colors[(int)choice];
					var cell = (RectTransform)swatch.transform.parent;
					cell.anchoredPosition += Vector2.left * (88 * (Columns - 1 - i % Columns));
					cell.sizeDelta = new Vector2(85, 21);
					var border = cell.gameObject.AddComponent<UnityEngine.UI.Outline>();
					border.effectColor = CompanionPalette.Menu.Light;
					border.effectDistance = new Vector2(1, -1);
					var chip = swatch.rectTransform;
					chip.anchoredPosition = new Vector2(-71, -5);
					chip.sizeDelta = new Vector2(10, 10);
					var caption = cell.GetComponentInChildren<TMP_Text>();
					caption.fontSize = 13;
					caption.rectTransform.sizeDelta = new Vector2(65, 21);
				}
				int y = -24 * (choices.Length / Columns) - 66;
				shownDuration = -1;
				markersLabel = Option("Loss markers", y, () =>
				{
					var enabled = Specializations.Config.FadingMapMarkers;
					enabled.Value = !enabled.Value;
					CompanionLossPins.Refresh();
				});
				durationLabel = Option("Death marker duration", y - 28, () =>
				{
					var duration = Specializations.Config.LossMarkerSeconds;
					int index = System.Array.IndexOf(durations, duration.Value);
					duration.Value = durations[(index + 1) % durations.Length];
					CompanionLossPins.Refresh();
				});
				Option("Clear death markers", y - 56, CompanionLossPins.ClearDeaths);
				list.gameObject.SetActive(false);
				TMP_Text Option(string title, int offset, UnityEngine.Events.UnityAction click)
				{
					var swatch = MakeButton(list, title, offset, map.m_biomeNameLarge, click);
					swatch.enabled = false;
					var surface = (RectTransform)swatch.transform.parent;
					surface.sizeDelta = new Vector2(188, 28);
					var label = surface.GetComponentInChildren<TMP_Text>();
					label.rectTransform.sizeDelta = new Vector2(174, 28);
					return label;
				}
			}
			if (root && root.parent is RectTransform parent && parent.rect.size != lastSize)
				RestorePosition(parent.rect.size);
			if (list && list.gameObject.activeSelf)
			{
				bool linked = Plugin.Settings.MapColorSameAsName.Value;
				sameAsName.SetActive(linked);
				showOwn.SetActive(Plugin.Settings.MapShowOwn.Value);
				showOthers.SetActive(Plugin.Settings.MapShowOthers.Value);
				showOtherColors.SetActive(Plugin.Settings.MapShowOtherColors.Value);
				palette.interactable = !linked;
				palette.blocksRaycasts = !linked;
				palette.alpha = linked ? .55f : 1f;
				markersLabel.text = Specializations.Config.FadingMapMarkers.Value ? "Loss markers: On" : "Loss markers: Off";
				int seconds = Specializations.Config.LossMarkerSeconds.Value;
				if (seconds != shownDuration)
				{
					durationLabel.text = seconds == 0 ? "Deaths: Never expire" : seconds % 60 == 0 ? $"Deaths: {seconds / 60} min" : $"Deaths: {seconds} sec";
					shownDuration = seconds;
				}
			}
			if (selected && selected.color != OwnMapColor) selected.color = OwnMapColor;
		}

		private static Image MakeButton(RectTransform parent, string label, int y, TMP_Text sample, UnityEngine.Events.UnityAction click)
		{
			var rect = Rect(label, parent, 0, y, 148, 28);
			var surface = rect.gameObject.AddComponent<Image>();
			surface.color = new Color(.15f, .14f, .12f, .98f);
			var button = rect.gameObject.AddComponent<Button>();
			button.targetGraphic = surface;
			button.onClick.AddListener(click);
			var swatch = Rect("Swatch", rect, -122, -7, 14, 14).gameObject.AddComponent<Image>();
			swatch.raycastTarget = false;
			var labelObject = Rect("Label", rect, -4, 0, 110, 28).gameObject;
			labelObject.SetActive(false);
			var text = labelObject.AddComponent<TextMeshProUGUI>();
			if (sample && sample.font) text.font = sample.font;
			text.fontSize = 17;
			text.alignment = TextAlignmentOptions.MidlineLeft;
			text.raycastTarget = false;
			text.text = label;
			labelObject.SetActive(true);
			return swatch;
		}

		private static RectTransform Rect(string name, Transform parent, float x, float y, float width, float height)
		{
			var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
			rect.SetParent(parent, false);
			rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one;
			rect.sizeDelta = new Vector2(width, height);
			rect.anchoredPosition = new Vector2(x, y);
			return rect;
		}

		internal static void Reset()
		{
			if (root) Object.Destroy(root.gameObject);
			root = list = null;
			selected = null;
			sameAsName = showOwn = showOthers = showOtherColors = null;
			palette = null;
			markersLabel = durationLabel = null;
		}
	}
}
