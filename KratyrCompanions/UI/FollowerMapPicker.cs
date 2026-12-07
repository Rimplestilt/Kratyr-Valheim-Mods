using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Kratyr.Companions
{
	internal enum FollowerColor { BrightBlue, Cyan, Green, Red, Orange, Yellow, Purple, Pink, White, Lime }

	internal static class FollowerMapPicker
	{
		private static readonly Color32[] colors =
		{
			new(50, 140, 255, 255), new(0, 245, 255, 255), new(16, 211, 90, 255),
			new(255, 66, 66, 255), new(255, 145, 35, 255), new(255, 226, 40, 255),
			new(171, 97, 255, 255), new(255, 97, 191, 255), new(255, 255, 255, 255), new(171, 255, 46, 255)
		};
		private static RectTransform root, list;
		private static Image selected;
		private static TMP_Text markersLabel, durationLabel;
		private static int shownDuration = -1;
		private static readonly int[] durations = { 30, 60, 120, 300, 900, 0 };
		internal static Color SelectedColor
		{
			get
			{
				int index = (int)Plugin.Settings.FollowerMapColor.Value;
				return colors[(uint)index < colors.Length ? index : (int)FollowerColor.Cyan];
			}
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
				list = Rect("Colors", root, 0, -32, 188, (colors.Length + 3) * 28);
				for (int i = 0; i < colors.Length; i++)
				{
					var choice = (FollowerColor)i;
					string label = choice == FollowerColor.BrightBlue ? "Bright blue" : choice.ToString();
					var swatch = MakeButton(list, label, -28 * i, map.m_biomeNameLarge, () =>
					{
						Plugin.Settings.FollowerMapColor.Value = choice;
						list.gameObject.SetActive(false);
					});
					swatch.color = colors[i];
				}
				int y = -28 * colors.Length - 4;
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
