using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Kratyr.Companions
{
	internal enum FollowerColor { BrightBlue, Cyan, Green, Red, Orange, Yellow, Purple, Pink, White, Lime, Navy, Teal, Forest, Crimson, Rust, Ochre, Plum, Raspberry, Black, Slate, Silver, Lavender, Mint, Sky }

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
				int index = (int)Plugin.Settings.FollowerMapColor.Value;
				return (uint)index < colors.Length ? index : (int)FollowerColor.Cyan;
			}
		}
		internal static Color SelectedColor => colors[SelectedIndex];

		internal static void SyncColor()
		{
			var data = GameAccess.Data(Player.m_localPlayer);
			int index = SelectedIndex;
			if (data?.IsOwner() == true && data.GetInt(ColorKey, -1) != index) data.Set(ColorKey, index);
		}

		internal static Color? OutlineColor(ZDO follower, long handler, long viewer)
		{
			if (handler == 0L || viewer == 0L) return null;
			var player = handler == viewer ? null : Specializations.PlayerRecord(handler);
			int index = handler == viewer ? SelectedIndex : GameAccess.PlayerId(player) == handler ? player.GetInt(ColorKey, -1) : -1;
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
			if ((handler != viewer && !Plugin.Settings.ShowOtherFollowerColors.Value) || (uint)index >= colors.Length) return null;
			return colors[index];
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
				list = Rect("Colors", root, 0, -32, Columns * 88, 3 * 24 + 88);
				for (int i = 0; i < choices.Length; i++)
				{
					var choice = choices[i];
					string label = ColorName(choice);
					var swatch = MakeButton(list, label, -24 * (i / Columns), map.m_biomeNameLarge, () =>
					{
						Plugin.Settings.FollowerMapColor.Value = choice;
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
				int y = -24 * (choices.Length / Columns) - 4;
				shownDuration = -1;
				markersLabel = Option("Loss markers", y, () =>
				{
					var enabled = Specializations.Config.FadingMapMarkers;
					enabled.Value = !enabled.Value;
					CompanionLossPins.Refresh();
				});
				durationLabel = Option("Marker duration", y - 28, () =>
				{
					var duration = Specializations.Config.LossMarkerSeconds;
					int index = System.Array.IndexOf(durations, duration.Value);
					duration.Value = durations[(index + 1) % durations.Length];
					CompanionLossPins.Refresh();
				});
				Option("Clear loss markers", y - 56, CompanionLossPins.Clear);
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
			if (list && list.gameObject.activeSelf)
			{
				markersLabel.text = Specializations.Config.FadingMapMarkers.Value ? "Loss markers: On" : "Loss markers: Off";
				int seconds = Specializations.Config.LossMarkerSeconds.Value;
				if (seconds != shownDuration)
				{
					durationLabel.text = seconds == 0 ? "Expiry: Never" : seconds % 60 == 0 ? $"Expiry: {seconds / 60} min" : $"Expiry: {seconds} sec";
					shownDuration = seconds;
				}
			}
			if (selected && selected.color != SelectedColor) selected.color = SelectedColor;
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
			var text = Rect("Label", rect, -4, 0, 110, 28).gameObject.AddComponent<TextMeshProUGUI>();
			if (sample && sample.font) text.font = sample.font;
			text.fontSize = 17;
			text.alignment = TextAlignmentOptions.MidlineLeft;
			text.raycastTarget = false;
			text.text = label;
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
			markersLabel = durationLabel = null;
		}
	}
}
