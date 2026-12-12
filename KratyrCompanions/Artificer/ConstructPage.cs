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
		private static readonly Rect[] targets = new Rect[3], moduleTargets = new Rect[ConstructPockets.ModuleSlots];
		private static ItemDrop.ItemData held, hoveredPart;
		private static Rect viewport;
		private static int dragFrame;
		private static GUIStyle slotStyle, countStyle;

		internal static void ResetModifications()
		{
			inventoryOpen = false;
			held = null;
			viewport = default;
			Array.Clear(targets, 0, targets.Length);
			Array.Clear(moduleTargets, 0, moduleTargets.Length);
			Array.Clear(replacements, 0, replacements.Length);
		}

		internal static void DrawInventory(Rect parent, Construct creature, GUIStyle heading, GUIStyle close, GUIStyle button, GUIStyle count,
			Action<Action> queue)
		{
			hoveredPart = null;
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
						if ((!repaint && !start) || item == null) continue;
						if (repaint && cell.Contains(input.mousePosition) && ConstructAssembly.PartType(item).HasValue) hoveredPart = item;
						bool eligible = ConstructModules.ItemKind(item) != ModuleKind.Empty
							? ConstructModules.Fits(creature.Data, ConstructModules.ItemKind(item))
							: ConstructAssembly.PartType(item) is ConstructPart partType && creature.Replacement(pack, partType, item, out _);
						if (!eligible) continue;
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
				if (viewport.Contains(point) && ConstructModules.ItemKind(held) != ModuleKind.Empty)
				{
					for (int i = 0; i < ConstructPockets.Available(creature.Data); i++)
					{
						if (!moduleTargets[i].Contains(point) || ConstructModules.Kind(creature.Data, i) != ModuleKind.Empty) continue;
						int slot = i;
						var module = held;
						queue(() => Plugin.Notify(ConstructModules.Install(Player.m_localPlayer, creature, slot, module)));
						if (input.type == EventType.MouseUp) input.Use();
						break;
					}
				}
				else if (viewport.Contains(point))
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
			if (Event.current.type != EventType.Repaint || (held == null && hoveredPart == null)) return;
			var pointer = Event.current.mousePosition;
			int depth = GUI.depth;
			GUI.depth = depth - 2;
			try
			{
				if (held != null) WardenCargoUi.DrawInventoryItem(new Rect(pointer.x + 8f, pointer.y + 8f, 44f, 44f), held, slotStyle, countStyle);
				else ConstructWorkbench.DrawItemTooltip(pointer, hoveredPart);
			}
			finally { GUI.depth = depth; }
		}

		internal static void SetModificationsViewport(Rect rect)
		{
			if (Event.current.type == EventType.Repaint) viewport = WardenCargoUi.ToScreen(rect);
		}

		internal static string Stats(Construct creature)
		{
			var materials = creature.Materials;
			var data = creature.Data;
			var creation = ConstructMaterials.CreatorBonuses(creature.CreatorLevel);
			var lines = new List<string> {
				$"{materials.MixText}",
				$"{creature.Body.GetMaxHealth():0.#} max HP · " + GolemStatText.Factor("base HP", creature.Body.GetMaxHealth() / creature.Shape.Health),
				GolemStatText.Factor("attack damage", creature.DamageFactor) + " · " + GolemStatText.Factor("attack speed", creature.AttackSpeedFactor),
				GolemStatText.Factor("movement", creature.MovementFactor) + " · " + GolemStatText.Factor("mass", materials.ActiveWeightFactor(creature.Working(ConstructPart.Chassis)), true),
				$"{creature.Armor:0.##} armor · " + GolemStatText.Percent("armor bonus", creature.BaseArmor > 0 ? creature.Armor / creature.BaseArmor - 1f : 0f)
					+ " · " + GolemStatText.Percent("damage reduction", creature.DamageReduction),
				$"Creator · Artificer {creature.CreatorLevel:0.#} · " + GolemStatText.Percent("HP", creation.Health) + " · " + GolemStatText.Percent("damage", creation.Damage)
			};
			lines.Add(CompanionAbilities.Name(creature.ActiveMode) + " · " + GolemStatText.Factor("incoming damage", creature.ModeIncoming, true)
				+ " · " + GolemStatText.Factor("Discharge cooldown", creature.AbilityCooldown, true));
			var training = creature.TrainingBonus;
			if (training.HasEffects)
				lines.Add("Training · " + string.Join(" · ", GolemStatText.Percent("HP", training.Health), GolemStatText.Percent("damage", training.Damage),
					GolemStatText.Percent("movement", training.Movement), GolemStatText.Percent("attack speed", training.AttackSpeed)));
			foreach (var part in ConstructAssembly.Parts)
			{
				string label = ConstructAssembly.Label(part);
				if (!creature.Working(part)) { lines.Add(label + (creature.PartMissing(part) ? " · Missing" : " · Broken")); continue; }
				var stats = materials.PartStats(part).Where(stat => !stat.Percent || stat.Value != 0f).Select(stat =>
					stat.Percent ? GolemStatText.Percent(stat.Label, part == ConstructPart.Chassis && stat.Label == "Damage reduction" ? creature.PlatingDefense : stat.Value, stat.LowerIsBetter)
						: GolemStatText.Factor(stat.Label, stat.Value, stat.LowerIsBetter));
				lines.Add(label + " · " + ConstructAssembly.DurabilityText(creature.Condition(part)));
				lines.Add(string.Join(" · ", stats));
				if (GolemAugments.Decode(data.GetString(GolemAugments.KeyFor(part)), out var rolls))
					foreach (var roll in rolls)
						lines.Add(roll.Def.Id == "attuned" || roll.Def.Id == "wellknit" || roll.Def.Id == "extramodule" ? roll.Text
							: roll.Def.Name + " · " + GolemStatText.Percent(roll.Def.Effect, (float)roll.Def.Values[roll.Tier-1] / 100f));
			}
			for (int i = 0; i < ConstructPockets.ModuleSlots; i++)
			{
				var kind = ConstructModules.Kind(data, i);
				if (kind == ModuleKind.Empty) continue;
				if (ConstructModules.Condition(data,i) <= 0f) lines.Add(ConstructModules.Name(kind) + " · Broken");
				else if (data.GetBool(ConstructModules.OffKey+i)) lines.Add(ConstructModules.Name(kind) + " · Off");
				else if (ModuleDefinition.All.TryGetValue(kind,out var def))
				{
					int tier = kind == ModuleKind.Storage ? ConstructPockets.SlotTier(data,i) : data.GetInt(ConstructModules.ItemTier+i,1);
					lines.Add(ConstructModules.Name(kind) + " · " + GolemStatText.Color(def.Effect(tier,ConstructModules.IsGilded(data,i)), 1));
				}
				else lines.Add(ConstructModules.Name(kind) + " · " + ConstructModules.Effect(kind));
			}
			return string.Join("\n", lines);
		}

		internal static void DrawRepair(Construct creature, GUIStyle label, GUIStyle heading, GUIStyle button, Action<Action> queue)
		{
			var player = Player.m_localPlayer;
			bool service = creature.CanService(player) && !player.NoCostCheat();
			if (ConstructRepairSupplies.Progress(creature) is string progress) GUILayout.Label(progress, heading);
			var materials = creature.Materials;
			foreach (var part in ConstructAssembly.Parts)
			{
				float condition = creature.Condition(part);
				bool missing = creature.PartMissing(part);
				var row = GUILayoutUtility.GetRect(0f, button.fixedHeight, GUILayout.ExpandWidth(true));
				float actionWidth = Mathf.Min(172f, row.width * 0.28f);
				GUI.Label(new Rect(row.x, row.y, row.width - 2f * (actionWidth + Gap), row.height),
					$"{ConstructAssembly.Label(part)} · {(missing ? "Missing" : ConstructAssembly.DurabilityText(condition))}", heading);
				bool repairable = service && !missing && condition < 100f && !ConstructRepairSupplies.Pending;
				if (FixedButton(new Rect(row.xMax - 2f * actionWidth - Gap, row.y, actionWidth, row.height), "Repair", repairable, button))
					queue(() => ConstructRepairSupplies.Request(player, creature, part, nearby: false));
				if (FixedButton(new Rect(row.xMax - actionWidth, row.y, actionWidth, row.height), "Repair from nearby", repairable, button))
					queue(() => ConstructRepairSupplies.Request(player, creature, part));
				GUILayout.Label(creature.PartMissing(part) ? "Install a replacement on Modifications."
					: DescribeCosts(ConstructAssembly.RepairCosts(materials, part, condition, player.GetPlayerID())), label);
				if (!missing) GUILayout.Label(ConstructMaterials.WearText(materials.ComponentWear(part)), label);
				if (!missing) GUILayout.Label($"Integrity {creature.Data.GetInt(AugmentIntegrity.PartKey(part), 100)}%"+GolemAugments.Details(creature.Data.GetString(GolemAugments.KeyFor(part))), label);
				if (condition <= 0f && !missing && Button("Remove broken part", service && !ConstructRepairSupplies.Pending, button))
					queue(() => Plugin.Notify(creature.RemoveBrokenPart(player, part)));
				GUILayout.Space(4f);
			}
			for (int i = 0; i < ConstructPockets.Available(creature.Data); i++)
			{
				int slot = i;
				if (ConstructModules.Kind(creature.Data, slot) == ModuleKind.Empty) continue;
				float condition = ConstructModules.Condition(creature.Data, slot);
				GUILayout.Label($"Slot {slot + 1} · {ConstructModules.Label(creature.Data, slot)} · {ConstructAssembly.DurabilityText(condition)}", heading);
				GUILayout.Label($"{ConstructMaterials.WearText(1f)} · Integrity {creature.Data.GetInt(AugmentIntegrity.ModuleKey(slot), 100)}%", label);
				if (condition >= 100f) continue;
				GUILayout.Label(DescribeCosts(ConstructModules.RepairCosts(creature.Data, slot, player.GetPlayerID())), label);
				bool ready = service && !ConstructRepairSupplies.Pending;
				using (new GUILayout.HorizontalScope())
				{
					if (Button("Repair from inventory", ready, button)) queue(() => ConstructRepairSupplies.Request(player, creature, default, false, slot));
					if (Button("Repair from nearby", ready, button)) queue(() => ConstructRepairSupplies.Request(player, creature, default, true, slot));
				}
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
			GUILayout.Label($"{creature.Shape.Name} Form · {ConstructPockets.Available(creature.Data)} module slots", heading);
			for (int i = 0; i < ConstructPockets.Available(creature.Data); i++)
			{
				int slot = i;
				var kind = ConstructModules.Kind(creature.Data, slot);
				GUILayout.Label($"Slot {slot + 1}  " + (kind != ModuleKind.Empty ? ConstructModules.Label(creature.Data, slot) + " · " + ConstructAssembly.DurabilityText(ConstructModules.Condition(creature.Data, slot)) : "Empty · drop a module here"), label);
				if (Event.current.type == EventType.Repaint) moduleTargets[slot] = WardenCargoUi.ToScreen(GUILayoutUtility.GetLastRect());
				if (kind != ModuleKind.Empty)
				{
					if (ModuleDefinition.All.TryGetValue(kind,out var def) && def.Toggle)
						if (Button(creature.Data.GetBool(ConstructModules.OffKey+slot) ? "Disabled · enable" : "Enabled · disable", service,button))
							queue(() => ConstructModules.Toggle(player,creature,slot));
					if (kind is ModuleKind.Excavation or ModuleKind.Logging)
					{
						if (Button("Work marked resource", service, button)) queue(() => Plugin.Notify(creature.SetModuleTask(player,false)));
						if (Button("Cancel resource task",service,button)) queue(() => Plugin.Notify(creature.SetModuleTask(player,true)));
					}
					if (kind == ModuleKind.Safeguard) GUILayout.Label($"Charges: {creature.Data.GetInt(ConstructModules.ItemTier+slot,3)-2-creature.Data.GetInt(ConstructModules.UsedKey+slot)}",label);
					if (Button("Remove module", service, button)) queue(() => Plugin.Notify(ConstructModules.Remove(player, creature, slot)));
					continue;
				}
				foreach (var module in pack.GetAllItems())
				{
					var candidate = ConstructModules.ItemKind(module);
					if (candidate != ModuleKind.Empty && Button("Install " + ConstructModules.Name(candidate) + (candidate == ModuleKind.Storage ? $" (tier {ConstructPockets.ItemTier(module)})" : ""), service && ConstructModules.Fits(creature.Data, candidate), button))
						queue(() => Plugin.Notify(ConstructModules.Install(player, creature, slot, module)));
				}
			}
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
				if (part == ConstructPart.Joints || part == ConstructPart.Core)
				{
					var visible = Enumerable.Range(0, originalStats.Length).Where(i => !originalStats[i].Percent || originalStats[i].Value != 0f || newStats != null && newStats[i].Value != 0f).ToArray();
					originalStats = visible.Select(i => originalStats[i]).ToArray();
					if (newStats != null) newStats = visible.Select(i => newStats[i]).ToArray();
				}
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
					: part == ConstructPart.Chassis ? $"Fits {creature.Shape.Name} form" : "",
					available ? ConstructAssembly.PartCondition(item) : -1f, newStats, available && !missing);
				if (!missing && creature.Data.GetString(GolemAugments.KeyFor(part)).Length>0) GUILayout.Label("Installed"+GolemAugments.Details(creature.Data.GetString(GolemAugments.KeyFor(part))),label);
				if (available && GolemAugments.Read(item).Length>0) GUILayout.Label("Replacement"+GolemAugments.Details(GolemAugments.Read(item)),label);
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
					GUI.Label(line, "Durability " + ConstructAssembly.DurabilityText(condition) + (compare ? Delta((condition - current) / 100f, true, false) : ""), label);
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
				return CoreFabrication.Expanded(fitted) ? CoreFabrication.Summary(fitted) : AnimationCoreMaterials.LegacySummary(fitted);
			if (part == ConstructPart.Joints && materials.ResinJoints)
				return $"{ConstructWorkbench.MaterialSummary(fitted)} · {JointMaterials.Summary(materials.JointBindings, materials.Reinforcement)}";
			if (part == ConstructPart.Chassis && materials.Plating.Length > 0)
				return $"{ConstructWorkbench.MaterialSummary(fitted)} · {ConstructWorkbench.MaterialSummary(materials.Plating)} plating";
			return ConstructWorkbench.MaterialSummary(fitted);
		}


		private static string Delta(float change, bool percent, bool lowerIsBetter)
		{
			if (Mathf.Abs(change) < 0.0001f) return " <color=#a8adb4>(=)</color>";
			string color = (change > 0f) != lowerIsBetter ? "#a3e394" : "#ff9e96";
			string value = percent ? $"{change * 100f:+0.##;-0.##}%" : $"{change:+0.###;-0.###}×";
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
