using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class ConstructPage
	{
		private const float Gap = 4f;
		private static bool inventoryOpen;
		private static readonly ItemDrop.ItemData[] replacements = new ItemDrop.ItemData[3];
		private static readonly Rect[] targets = new Rect[3];
		private static ItemDrop.ItemData held;
		private static Rect viewport;
		private static int dragFrame;
		private static GUIStyle slotStyle, countStyle;

		internal static void ResetModifications()
		{
			inventoryOpen = false;
			held = null;
			viewport = default;
			Array.Clear(targets, 0, targets.Length);
			Array.Clear(replacements, 0, replacements.Length);
		}

		internal static void DrawInventory(Rect parent, Construct creature, GUIStyle heading, GUIStyle close, GUIStyle button, GUIStyle count,
			Action<Action> queue)
		{
			if (!inventoryOpen || !creature) return;
			var pack = Player.m_localPlayer.GetInventory();
			int columns = pack.GetWidth(), rows = pack.GetHeight();
			if (columns < 1 || rows < 1) return;
			var safe = WardenCargoUi.GuiSafeArea();
			float side = WardenCargoUi.FitCells(safe, safe.xMax - parent.xMin, columns, rows);
			if (side < 18f)
				side = Mathf.Min(34f, WardenCargoUi.FitCells(safe, 0f, columns, rows));
			var panel = WardenCargoUi.InventoryBounds(parent, safe, columns, rows, side);
			var theme = CompanionPalette.For(CompanionKind.Construct);
			slotStyle ??= WardenCargoUi.InventorySlotStyle(button);
			countStyle ??= WardenCargoUi.InventoryCountStyle(count);
			int depth = GUI.depth;
			GUI.depth = depth - 1;
			try
			{
				CompanionPalette.Fill(panel, theme.Dark);
				CompanionPalette.Outline(panel, theme.Light);
				GUI.Label(new Rect(panel.x + WardenCargoUi.PanelPadding, panel.y, panel.width - 46f, WardenCargoUi.PanelHeader), "Player inventory", heading);
				if (GUI.Button(new Rect(panel.xMax - 33f, panel.y + Gap, 24f, 24f), "×", close))
					queue(() => { inventoryOpen = false; held = null; });
				var input = Event.current;
				bool repaint = input.type == EventType.Repaint;
				bool start = input.type == EventType.MouseDown && input.button == 0;
				for (int row = 0; row < rows; row++)
					for (int column = 0; column < columns; column++)
					{
						var item = pack.GetItemAt(column, row);
						var cell = new Rect(panel.x + WardenCargoUi.PanelPadding + column * (side + Gap),
							panel.y + WardenCargoUi.PanelHeader + row * (side + Gap), side, side);
						WardenCargoUi.DrawInventoryItem(cell, item == held ? null : item, slotStyle, countStyle);
						if ((!repaint && !start) || item == null || ConstructAssembly.PartType(item) is not ConstructPart partType
							|| !creature.Replacement(pack, partType, item, out _)) continue;
						if (repaint) CompanionPalette.Outline(cell, ConstructWorkbench.Eligible, 1f);
						if (start && cell.Contains(input.mousePosition))
						{
							held = item;
							dragFrame = Time.frameCount;
							input.Use();
						}
					}
				bool released = input.rawType == EventType.MouseUp && input.button == 0
					|| repaint && dragFrame != Time.frameCount && !UnityInput.Current.GetMouseButton(0);
				if (held == null || !released) return;
				Vector2 point = GUIUtility.GUIToScreenPoint(input.mousePosition);
				if (viewport.Contains(point))
					foreach (var part in ConstructAssembly.Parts)
						if (targets[(int)part].Contains(point) && creature.Replacement(pack, part, held, out _))
						{
							var candidate = held;
							queue(() => replacements[(int)part] = candidate);
							if (input.type == EventType.MouseUp) input.Use();
							break;
						}
				held = null;
			}
			finally { GUI.depth = depth; }
		}

		internal static void DrawDraggedPart()
		{
			if (held == null || Event.current.type != EventType.Repaint) return;
			var cursor = Event.current.mousePosition + new Vector2(8, 8);
			int depth = GUI.depth;
			GUI.depth = depth - 2;
			try { WardenCargoUi.DrawInventoryItem(new Rect(cursor.x, cursor.y, 44f, 44f), held, slotStyle, countStyle); }
			finally { GUI.depth = depth; }
		}

		internal static void SetModificationsViewport(Rect rect)
		{
			if (Event.current.type == EventType.Repaint) viewport = WardenCargoUi.ToScreen(rect);
		}

		internal static string Stats(Construct creature)
		{
			var materials = creature.Materials;
			var creation = ConstructMaterials.CreatorBonuses(creature.CreatorLevel);
			return $"Chassis · {materials.MixText}\n"
				+ $"Max HP {creature.Body.GetMaxHealth():0.#} · {creature.Shape.Health * materials.HealthFactor:0.#} from parts\n"
				+ $"Creation · Artificer {creature.CreatorLevel:0.#} · +{creation.Health:0.#%} HP · +{creation.Damage:0.#%} melee\n"
				+ $"{materials.WeightFactor:0.##}× mass · {creature.AttackSpeedFactor:0.##}× attack speed · {creature.DamageReduction:0.#%} part damage reduction";
		}

		internal static void DrawRepair(Construct creature, GUIStyle label, GUIStyle heading, GUIStyle button, Action<Action> queue)
		{
			var player = Player.m_localPlayer;
			bool service = creature.CanService(player) && !player.NoCostCheat();
			var materials = creature.Materials;
			foreach (var part in ConstructAssembly.Parts)
			{
				float condition = creature.Condition(part);
				bool missing = creature.PartMissing(part);
				var row = GUILayoutUtility.GetRect(0f, button.fixedHeight, GUILayout.ExpandWidth(true));
				float actionWidth = Mathf.Min(172f, row.width * 0.28f);
				GUI.Label(new Rect(row.x, row.y, row.width - 2f * (actionWidth + Gap), row.height),
					$"{ConstructAssembly.Label(part)} · {ConditionText(condition, missing)}", heading);
				bool repairable = service && !missing && condition < 100f && !ConstructRepairSupplies.Pending;
				if (FixedButton(new Rect(row.xMax - 2f * actionWidth - Gap, row.y, actionWidth, row.height), "Repair", repairable, button))
					queue(() => Plugin.Notify(creature.RepairPart(player, part)));
				if (FixedButton(new Rect(row.xMax - actionWidth, row.y, actionWidth, row.height), "Repair from nearby", repairable, button))
					queue(() => ConstructRepairSupplies.Request(player, creature, part));
				GUILayout.Label(creature.PartMissing(part) ? "Install a replacement on Modifications."
					: DescribeCosts(ConstructAssembly.RepairCosts(materials, part, condition)), label);
				if (condition <= 0f && !missing && Button("Remove broken part", service && !ConstructRepairSupplies.Pending, button))
					queue(() => Plugin.Notify(creature.RemoveBrokenPart(player, part)));
				GUILayout.Space(4f);
			}
			GUILayout.Label($"HP {creature.Body.GetHealth():0.#} of {creature.Body.GetMaxHealth():0.#}", heading);
			string status = creature.RepairStatus();
			if (status.Length > 0) GUILayout.Label(Localization.instance.Localize(status), label);
			using (new GUILayout.HorizontalScope())
			{
				if (Button("Feed 1 resin", Construct.RepairBlock(player, creature, "Resin") == null, button))
					queue(() => creature.Feed(player, "Resin"));
				if (Button("Feed 1 coal", Construct.RepairBlock(player, creature, "Coal") == null, button))
					queue(() => creature.Feed(player, "Coal"));
			}
			DrawServiceControl(creature, player, button, queue);
		}

		internal static void DrawModifications(Construct creature, GUIStyle label, GUIStyle heading, GUIStyle button, Action<Action> queue)
		{
			var player = Player.m_localPlayer;
			var pack = player.GetInventory();
			bool service = creature.CanService(player) && !player.NoCostCheat();
			var materials = creature.Materials;
			if (Button(inventoryOpen ? "Hide player inventory" : "Show player inventory", true, button))
				queue(() => { inventoryOpen = !inventoryOpen; held = null; });
			foreach (var part in ConstructAssembly.Parts)
			{
				int index = (int)part;
				var item = replacements[index];
				bool available = creature.Replacement(pack, part, item, out var plan);
				if (!available) replacements[index] = null;
				bool missing = creature.PartMissing(part);
				float current = creature.Condition(part);
				var originalStats = materials.PartStats(part).ToArray();
				var newStats = available ? plan.PartStats(part).ToArray() : null;
				CompanionMenu.DrawDivider();
				GUILayout.Label(ConstructAssembly.Label(part), heading);
				const float TitleHeight = 28f, MaterialsHeight = 40f, HeaderHeight = TitleHeight + MaterialsHeight, LineHeight = 20f;
				var row = GUILayoutUtility.GetRect(0f, HeaderHeight + LineHeight * (originalStats.Length + 1), GUILayout.ExpandWidth(true));
				float width = (row.width - Gap) / 2f;
				var left = new Rect(row.x, row.y, width, row.height);
				var right = new Rect(row.x + width + Gap, row.y, width, row.height);
				var theme = CompanionPalette.For(CompanionKind.Construct);
				CompanionPalette.Fill(left, theme.Dark);
				CompanionPalette.Fill(right, theme.Dark);
				bool accepts = held != null && creature.Replacement(pack, part, held, out _);
				CompanionPalette.Outline(right, accepts ? theme.Light : theme.Medium);
				if (Event.current.type == EventType.Repaint) targets[index] = WardenCargoUi.ToScreen(right);
				DrawSide(left, missing ? "Current · Missing" : "Current", missing ? "" : DescribeFitted(materials, part),
					missing ? -1f : current, missing ? null : originalStats, false);
				DrawSide(right, available ? "Replacement" : "Drag a finished part here", available ? DescribeFitted(plan, part)
					: part == ConstructPart.Chassis ? $"Fits {creature.Shape.Name} chassis" : "",
					available ? ConstructAssembly.PartCondition(item) : -1f, newStats, available && !missing);
				if (available)
				{
					using (new GUILayout.HorizontalScope())
					{
						GUILayout.Space(width + Gap);
						if (Button("Clear", true, button)) queue(() => replacements[index] = null);
						if (Button(missing ? "Install part" : "Replace part", service, button))
							queue(() =>
							{
								Plugin.Notify(creature.ReplacePart(player, part, item));
								if (!pack.ContainsItem(item)) replacements[index] = null;
							});
					}
				}

				void DrawSide(Rect panel, string title, string fitted, float condition,
					(string Label, float Value, bool Percent, bool LowerIsBetter)[] stats, bool compare)
				{
					GUI.Label(new Rect(panel.x + Gap, panel.y, panel.width - 2f * Gap, TitleHeight), title, heading);
					GUI.Label(new Rect(panel.x + Gap, panel.y + TitleHeight, panel.width - 2f * Gap, MaterialsHeight), new GUIContent(fitted, fitted), label);
					if (stats == null) return;
					var line = new Rect(panel.x + Gap, panel.y + HeaderHeight, panel.width - 2f * Gap, LineHeight);
					GUI.Label(line, "Durability " + ConditionText(condition, false) + (compare ? Delta((condition - current) / 100f, true, false) : ""), label);
					for (int i = 0; i < stats.Length; i++)
					{
						line.y += LineHeight;
						var stat = stats[i];
						string value = stat.Percent ? $"{stat.Value:0.##%}" : $"{stat.Value:0.###}×";
						GUI.Label(line, $"{stat.Label} {value}" + (compare ? Delta(stat.Value - originalStats[i].Value, stat.Percent, stat.LowerIsBetter) : ""), label);
					}
				}
			}
			DrawServiceControl(creature, player, button, queue);
		}

		private static string DescribeFitted(ConstructMaterials materials, ConstructPart part)
		{
			string fitted = materials.Part(part);
			if (part == ConstructPart.Core && materials.CoreRecipeVersion == AnimationCoreMaterials.RecipeVersion)
				return $"{AnimationCoreMaterials.SourceName(fitted)} · {ConstructWorkbench.MaterialSummary(fitted.Substring(1))}";
			if (part == ConstructPart.Chassis && materials.Plating.Length > 0)
				return $"{ConstructWorkbench.MaterialSummary(fitted)} · {ConstructWorkbench.MaterialSummary(materials.Plating)} plating";
			return ConstructWorkbench.MaterialSummary(fitted);
		}

		private static string ConditionText(float condition, bool missing) => missing ? "Missing" : condition <= 0f ? "BROKEN" : $"{condition:0.##}%";

		private static string Delta(float change, bool percent, bool lowerIsBetter)
		{
			if (Mathf.Abs(change) < 0.0001f) return " <color=#a8adb4>(=)</color>";
			string color = (change > 0f) != lowerIsBetter ? "#a3e394" : "#ff9e96";
			string value = percent ? $"{change * 100f:+0.##;-0.##} pp" : $"{change:+0.###;-0.###}×";
			return $" <color={color}>({value})</color>";
		}

		private static string DescribeCosts(Dictionary<string, int> costs)
		{
			if (costs.Count == 0) return "Full condition";
			var lines = new List<string>();
			foreach (var cost in costs)
			{
				var prefab = ObjectDB.instance ? ObjectDB.instance.GetItemPrefab(cost.Key) : null;
				var item = prefab ? prefab.GetComponent<ItemDrop>() : null;
				string name = item ? Localization.instance.Localize(item.m_itemData.m_shared.m_name) : cost.Key;
				lines.Add($"{cost.Value} {name}");
			}
			return string.Join(" · ", lines);
		}

		private static void DrawServiceControl(Construct creature, Player player, GUIStyle button, Action<Action> queue)
		{
			if (creature.CanOrder(player) && !creature.CanService(player) && Button("Take service control", true, button))
				queue(() => CompanionNetwork.RequestConstructCommand(creature.Data, Command.ConstructService));
		}

		private static bool Button(string text, bool enabled, GUIStyle style)
		{
			bool previous = GUI.enabled;
			GUI.enabled = previous && enabled;
			try { return GUILayout.Button(text, style); }
			finally { GUI.enabled = previous; }
		}

		private static bool FixedButton(Rect rect, string text, bool enabled, GUIStyle style)
		{
			bool previous = GUI.enabled;
			GUI.enabled = previous && enabled;
			try { return GUI.Button(rect, text, style); }
			finally { GUI.enabled = previous; }
		}
	}
}
