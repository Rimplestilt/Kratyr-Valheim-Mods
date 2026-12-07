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
		private static float nextRefresh;

		internal static void Update()
		{
			if (!EnemyHud.instance || Time.unscaledTime < nextRefresh) return;
			nextRefresh = Time.unscaledTime + .4f;
			if (nameField == null || !(huds?.GetValue(EnemyHud.instance) is IDictionary visible)) return;
			foreach (var pair in labels)
				if (!pair.Key || !pair.Value) expired.Add(pair.Key);
			foreach (var key in expired) labels.Remove(key);
			expired.Clear();

			foreach (DictionaryEntry pair in visible)
			{
				if (!(pair.Key is Character creature) || !creature || creature.IsPlayer()) continue;
				var name = nameField.GetValue(pair.Value) as TMP_Text;
				if (!name || !name.isActiveAndEnabled) continue;
				var data = GameAccess.Data(creature);
				bool construct = Construct.Valid(data);
				var context = construct || GameAccess.Tamed(data)
					? CompanionContext.Read(data.m_uid, creature, data, CompanionNetwork.FollowerEffects.For(data),
						CompanionMood.Current(data), data.GetLong(CompanionState.LostKey, 0L) != 0, construct) : default;
				if (!labels.TryGetValue(name, out var label))
				{
					if (context.Count == 0) continue;
					var obj = new GameObject("Kratyr companion status", typeof(RectTransform), typeof(TextMeshProUGUI));
					label = obj.GetComponent<TextMeshProUGUI>();
					var rect = label.rectTransform;
					rect.SetParent(name.rectTransform, false);
					rect.anchorMin = rect.anchorMax = new Vector2(.5f, 1f);
					rect.pivot = new Vector2(.5f, 0f);
					rect.anchoredPosition = new Vector2(0f, 1f);
					rect.sizeDelta = new Vector2(450f, 300f);
					label.font = name.font;
					label.fontSharedMaterial = name.fontSharedMaterial;
					label.alignment = TextAlignmentOptions.Bottom;
					label.richText = true;
					label.raycastTarget = false;
					labels.Add(name, label);
				}
				label.fontSize = name.fontSize * .86f;
				label.text = context.Text;
				label.enabled = context.Count != 0;
			}
		}

		internal static void Reset()
		{
			foreach (var label in labels.Values) if (label) Object.Destroy(label.gameObject);
			labels.Clear();
			expired.Clear();
			nextRefresh = 0;
		}
	}
}
