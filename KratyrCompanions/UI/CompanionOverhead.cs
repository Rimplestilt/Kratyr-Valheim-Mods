using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using TMPro;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class CompanionOverhead
	{
		private static readonly FieldInfo huds = AccessTools.Field(typeof(EnemyHud), "m_huds"),
			nameField = AccessTools.Field(AccessTools.Inner(typeof(EnemyHud), "HudData"), "m_name");
		private static readonly Dictionary<TMP_Text, TMP_Text> labels = new();
		private static readonly List<TMP_Text> expired = new();
		private static readonly Dictionary<TMP_Text, (Material Original, Material Outline)> outlines = new();
		private static readonly int outlineColor = Shader.PropertyToID("_OutlineColor"), outlineWidth = Shader.PropertyToID("_OutlineWidth");
		private static float nextRefresh;

		private static void RestoreOutline(TMP_Text name)
		{
			var materials = outlines[name];
			if (name && name.fontSharedMaterial == materials.Outline)
			{
				name.fontSharedMaterial = materials.Original;
				name.UpdateMeshPadding();
			}
			Object.Destroy(materials.Outline);
			outlines.Remove(name);
		}

		private static void SetOutline(TMP_Text name, Color? selected)
		{
			if (outlines.TryGetValue(name, out var materials))
			{
				if (selected.HasValue && name.fontSharedMaterial == materials.Outline)
				{
					if (materials.Outline.GetColor(outlineColor) != selected.Value) materials.Outline.SetColor(outlineColor, selected.Value);
					return;
				}
				RestoreOutline(name);
			}
			var original = name.fontSharedMaterial;
			if (!selected.HasValue || !original || !original.HasProperty(outlineWidth) || !original.HasProperty(outlineColor)) return;
			var outline = new Material(original);
			outline.EnableKeyword("OUTLINE_ON");
			outline.SetColor(outlineColor, selected.Value);
			outline.SetFloat(outlineWidth, .32f);
			outlines.Add(name, (original, outline));
			name.fontSharedMaterial = outline;
			name.UpdateMeshPadding();
		}

		internal static void Update()
		{
			if (!EnemyHud.instance || Time.unscaledTime < nextRefresh) return;
			nextRefresh = Time.unscaledTime + .4f;
			if (nameField == null || !(huds?.GetValue(EnemyHud.instance) is IDictionary visible)) return;
			foreach (var pair in labels)
				if (!pair.Key || !pair.Value) expired.Add(pair.Key);
			foreach (var key in expired) labels.Remove(key);
			expired.Clear();

			foreach (var key in outlines.Keys) if (!key || !key.isActiveAndEnabled) expired.Add(key);
			foreach (var key in expired) RestoreOutline(key);
			expired.Clear();
			var player = Player.m_localPlayer;
			long actor = player ? player.GetPlayerID() : 0L;
			foreach (DictionaryEntry pair in visible)
			{
				if (!(pair.Key is Character creature) || !creature) continue;
				var name = nameField.GetValue(pair.Value) as TMP_Text;
				if (!name || !name.isActiveAndEnabled) continue;
				var data = GameAccess.Data(creature);
				bool companion = !creature.IsPlayer() && GameAccess.IsCompanion(data);
				SetOutline(name, companion ? FollowerMapPicker.OutlineColor(data, CompanionNetwork.FollowerTrainingActor(data), actor) : null);
				var context = companion
					? CompanionContext.Read(data.m_uid, creature, data, CompanionNetwork.FollowerEffects.For(data),
						CompanionMood.Current(data), data.GetLong(CompanionState.LostKey, 0L) != 0, Specializations.Classify(data)) : default;
				if (!labels.TryGetValue(name, out var label))
				{
					if (context.Count == 0 || !name.font) continue;
					var obj = new GameObject("Kratyr companion status", typeof(RectTransform));
					obj.SetActive(false);
					label = obj.AddComponent<TextMeshProUGUI>();
					var rect = (RectTransform)obj.transform;
					rect.SetParent(name.rectTransform, false);
					rect.anchorMin = rect.anchorMax = new Vector2(.5f, 1f);
					rect.pivot = new Vector2(.5f, 0f);
					rect.anchoredPosition = new Vector2(0f, -3f);
					rect.sizeDelta = new Vector2(450f, 300f);
					label.font = name.font;
					label.fontSharedMaterial = outlines.TryGetValue(name, out var materials) ? materials.Original : name.fontSharedMaterial;
					label.alignment = TextAlignmentOptions.Bottom;
					label.richText = true;
					label.raycastTarget = false;
					labels.Add(name, label);
					obj.SetActive(true);
				}
				label.fontSize = name.fontSize * .92f;
				label.text = context.Text;
				label.enabled = context.Count != 0;
			}
		}

		internal static void Reset()
		{
			foreach (var label in labels.Values) if (label) Object.Destroy(label.gameObject);
			labels.Clear();
			foreach (var key in new List<TMP_Text>(outlines.Keys)) RestoreOutline(key);
			expired.Clear();
			nextRefresh = 0;
		}
	}
}
