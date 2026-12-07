using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Kratyr.LegendarySkills
{
	// Sorting is local UI only. Never mutate character skill data or the game's
	// underlying skill collection, even when other mods register custom skill IDs.
	public enum SkillSortMode
	{
		Default,
		Name,
		Type
	}

	internal static class KratyrSkillSorting
	{
		[ThreadStatic] private static int _skillsDialogDepth;
		[ThreadStatic] private static Stopwatch _dialogTimer;
		[ThreadStatic] private static List<Skills.Skill> dialogSkills;
		[ThreadStatic] private static Skills dialogOwner;
		private static bool _warned;
		private const string ButtonName = "KratyrLegendarySkillsSortButton";
		private static readonly ConditionalWeakTable<TMP_Text, LevelStyle> LevelStyles = new ConditionalWeakTable<TMP_Text, LevelStyle>();
		private static readonly Dictionary<Material, Material> GodMaterials = new Dictionary<Material, Material>();
		private static readonly ConditionalWeakTable<GuiBar, LevelColor> BarColors = new ConditionalWeakTable<GuiBar, LevelColor>();
		private sealed class LevelStyle { internal Color Color; internal Material Material; }
		private sealed class LevelColor { internal Color Default; }

		private static readonly Dictionary<int, string> KnownCustomNames = new Dictionary<int, string>
		{
			{ 15001, "Vitality" },
			{ 15002, "Arcana" },
			{ 15003, "Endurance" },
			{ 15004, "Exploration" },
			{ 15005, "Fortitude" },
			{ 15006, "Hauling" },
			{ 15007, "Sailing" },
			{ 15008, "Taming" },
			{ 16050, "Runeforging" }
		};

		// Cache expensive localization/reflection work across menu openings. Never cache
		// skill LEVELS or mutate the underlying Skills collection.
		private static readonly Dictionary<int, string> CachedNames = new Dictionary<int, string>();
		private static readonly Dictionary<int, int> CachedGroups = new Dictionary<int, int>();
		private static string CachedOverrides = "";
		private static bool LocalizerInitialized;
		private static object LocalizerObject;
		private static MethodInfo LocalizeMethod;
		private static readonly Dictionary<string, string> DefaultGroups = BuildDefaultGroups();
		private static readonly string[] GroupOrder = { "Movement", "Combat", "Magic", "Survival", "Gathering", "Crafting", "Other" };

		private static Dictionary<string, string> BuildDefaultGroups()
		{
			var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			AddGroup(result, "Movement", "Run", "Jump", "Swim", "Sneak", "Dodge", "Riding", "Sailing", "Exploration");
			AddGroup(result, "Combat", "Swords", "Knives", "Clubs", "Polearms", "Spears", "Axes", "Bows", "Crossbows", "Unarmed", "Fists", "Blocking", "Slingshots", "Throwing", "Dual Mastery", "DualMastery");
			AddGroup(result, "Magic", "ElementalMagic", "Elemental Magic", "BloodMagic", "Blood Magic", "Arcana", "Runeforging", "MagicSupremacy", "Magic Supremacy", "Wizardry");
			AddGroup(result, "Survival", "Vitality", "Endurance", "Fortitude", "Taming");
			AddGroup(result, "Gathering", "WoodCutting", "Wood Cutting", "Pickaxes", "Fishing", "Farming", "Hauling", "Mining");
			AddGroup(result, "Crafting", "Crafting", "Cooking", "Fermenting", "Blacksmithing", "Smelting");
			return result;
		}

		private static void AddGroup(Dictionary<string, string> groups, string group, params string[] names)
		{
			foreach (string name in names)
				groups[Normalize(name)] = group;
		}

		private static string Normalize(string value)
		{
			return new string((value ?? string.Empty).Where(char.IsLetterOrDigit).ToArray());
		}

		// Admin skill selection reuses the display-name mapping for modded skills
		// (e.g. Balrond Extra Skills Sailing = 15007), without UI sorting.
		internal static string GetSkillDisplayName(Skills.Skill skill) { return GetName(skill); }

		private static string GetName(Skills.Skill skill)
		{
			if (skill == null || skill.m_info == null) return string.Empty;
			Skills.SkillType type = skill.m_info.m_skill;
			int id = (int)type;
			if (KnownCustomNames.TryGetValue(id, out string customName)) return customName;
			if (CachedNames.TryGetValue(id, out string cached)) return cached;
			string enumName = type.ToString();
			if (string.IsNullOrEmpty(enumName)) enumName = id.ToString(CultureInfo.InvariantCulture);
			if (!LocalizerInitialized)
			{
				LocalizerInitialized = true;
				try
				{
					Type localizationType = AccessTools.TypeByName("Localization");
					if (localizationType != null)
					{
						FieldInfo singleton = AccessTools.Field(localizationType, "instance");
						LocalizerObject = singleton != null ? singleton.GetValue(null) : null;
						if (LocalizerObject == null)
						{
							PropertyInfo singletonProperty = AccessTools.Property(localizationType, "instance");
							if (singletonProperty != null) LocalizerObject = singletonProperty.GetValue(null, null);
						}
						if (LocalizerObject != null)
							LocalizeMethod = localizationType.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
								.FirstOrDefault(method => method.Name == "Localize" && method.GetParameters().Length >= 1 &&
									method.GetParameters()[0].ParameterType == typeof(string));
					}
				}
				catch { LocalizeMethod = null; }
			}
			string display = enumName;
			if (LocalizeMethod != null && LocalizerObject != null)
			{
				try
				{
					var parameters = LocalizeMethod.GetParameters();
					object[] arguments = new object[parameters.Length];
					arguments[0] = "$skill_" + enumName.ToLowerInvariant();
					for (int i = 1; i < arguments.Length; i++)
						arguments[i] = parameters[i].ParameterType == typeof(string[]) ? new string[0] :
							(parameters[i].IsOptional ? parameters[i].DefaultValue : null);
					string translated = LocalizeMethod.Invoke(LocalizerObject, arguments) as string;
					if (!string.IsNullOrEmpty(translated) && !(translated.StartsWith("[") && translated.EndsWith("]")))
						display = translated;
				}
				catch { }
			}
			CachedNames[id] = display;
			return display;
		}

		private static string GroupOverride(int id, string enumName, string displayName)
		{
			string overrides = KratyrLegendarySkills.SkillSortCategoryOverrides.Value;
			if (string.IsNullOrWhiteSpace(overrides)) return null;
			foreach (string raw in overrides.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
			{
				int separator = raw.IndexOf(':');
				if (separator <= 0) continue;
				string key = raw.Substring(0, separator).Trim();
				string proposed = raw.Substring(separator + 1).Trim();
				if (!key.Equals(id.ToString(CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase) &&
					!Normalize(key).Equals(Normalize(enumName), StringComparison.OrdinalIgnoreCase) &&
					!Normalize(key).Equals(Normalize(displayName), StringComparison.OrdinalIgnoreCase)) continue;
				return GroupOrder.FirstOrDefault(group => group.Equals(proposed, StringComparison.OrdinalIgnoreCase));
			}
			return null;
		}

		private static int GetGroupIndex(Skills.Skill skill)
		{
			if (skill == null || skill.m_info == null) return GroupOrder.Length - 1;
			string overrides = KratyrLegendarySkills.SkillSortCategoryOverrides.Value ?? "";
			if (!string.Equals(CachedOverrides, overrides, StringComparison.Ordinal))
			{
				CachedOverrides = overrides;
				CachedGroups.Clear();
			}
			int id = (int)skill.m_info.m_skill;
			if (CachedGroups.TryGetValue(id, out int cachedGroup)) return cachedGroup;
			string enumName = skill.m_info.m_skill.ToString();
			string name = GetName(skill);
			string group = GroupOverride(id, enumName, name);
			if (group == null && !DefaultGroups.TryGetValue(Normalize(name), out group))
				DefaultGroups.TryGetValue(Normalize(enumName), out group);
			int result = GroupOrder.Length - 1;
			if (group != null)
				for (int i = 0; i < GroupOrder.Length; i++)
					if (GroupOrder[i].Equals(group, StringComparison.OrdinalIgnoreCase)) { result = i; break; }
			CachedGroups[id] = result;
			return result;
		}

		[HarmonyPatch(typeof(SkillsDialog), "Setup", new Type[] { typeof(Player) })]
		private static class DialogSetupPatch
		{
			[HarmonyPrefix]
			private static void Prefix()
			{
				if (_skillsDialogDepth == 0) _dialogTimer = Stopwatch.StartNew();
				_skillsDialogDepth++;
			}

			[HarmonyPostfix]
			private static void Postfix(SkillsDialog __instance, Player player, List<GameObject> ___m_elements)
			{
				try
				{
					ColorLevels(player, ___m_elements);
					if (KratyrLegendarySkills.ShowSkillSortButton.Value) EnsureButton(__instance);
				}
				catch (Exception ex) { WarnOnce("Cannot display the sort button", ex); }
			}

			[HarmonyFinalizer]
			private static Exception Finalizer(Exception __exception)
			{
				_skillsDialogDepth = Math.Max(0, _skillsDialogDepth - 1);
				dialogSkills = null;
				dialogOwner = null;
				if (_skillsDialogDepth == 0 && _dialogTimer != null)
				{
					_dialogTimer.Stop();
					if (_dialogTimer.ElapsedMilliseconds >= 500 && KratyrLegendarySkills.Instance != null)
						KratyrLegendarySkills.Instance.LogWarningForSort("SkillsDialog.Setup took " + _dialogTimer.ElapsedMilliseconds + " ms (sort mode " + KratyrLegendarySkills.SkillSortOrder.Value + "). Other mods and UI construction are included in this timing.");
					_dialogTimer = null;
				}
				return __exception;
			}
		}

		private static void ColorLevels(Player player, List<GameObject> rows)
		{
			if (!player || !player.GetSkills() || rows == null) return;
			var negativeColor = ParseColor(KratyrLegendarySkills.NegativeColor.Value);
			var oneStarColor = ParseColor(KratyrLegendarySkills.ExtendedColor.Value);
			var twoStarColor = ParseColor(KratyrLegendarySkills.TwoStarColor.Value);
			var threeStarColor = ParseColor(KratyrLegendarySkills.ThreeStarColor.Value);
			var fourStarColor = ParseColor(KratyrLegendarySkills.FourStarColor.Value);
			var godlikeNumber = new Color32(255, 246, 215, 255);
			var godlikeStar = new Color32(255, 232, 163, 255);
			var godText = new Color32(239, 173, 49, 255);
			var godBar = new Color32(162, 105, 24, 255);
			var component = player.GetSkills();
			var skills = dialogOwner == component && dialogSkills != null ? dialogSkills : component.GetSkillList();
			var policy = KratyrLegendarySkills.Policy;
			for (int i = 0; i < skills.Count && i < rows.Count; i++)
			{
				var row = rows[i];
				var skill = skills[i];
				if (!row || skill?.m_info == null) continue;
				var level = Utils.FindChild(row.transform, "leveltext");
				if (!level || !level.TryGetComponent<TMP_Text>(out var label)) continue;
				int id = (int)skill.m_info.m_skill;
				float raw = policy.LevelWithProgress(id, skill.m_level, skill.m_accumulator);
				var (rank, stars) = policy.DisplayLevel(id, raw);
				bool god = stars == 5;
				var style = LevelStyles.GetValue(label, text => new LevelStyle { Color = text.color, Material = text.fontSharedMaterial });
				ApplyGodOutline(label, style.Material, god);
				Color? tint = stars switch
				{
					0 => raw < 0f ? negativeColor : null, 1 => oneStarColor, 2 => twoStarColor, 3 => threeStarColor,
					4 => fourStarColor, _ => (Color)godBar
				};
				label.color = god ? (Color)godText : tint.HasValue
					? stars == 4 ? (Color)godlikeNumber : Color.Lerp(tint.Value, Color.white, 0.85f)
					: style.Color;
				string number = rank.ToString(CultureInfo.InvariantCulture);
				if (stars == 0) label.text = number;
				else
				{
					string glyphs = new string(LegendaryStar(label), stars);
					if (god) label.text = number + glyphs;
					else if (tint.HasValue)
					{
						Color star = stars == 4 ? (Color)godlikeStar : Color.Lerp(tint.Value, Color.white, 0.38f);
						label.richText = true;
						label.text = number + "<color=#" + ColorUtility.ToHtmlStringRGBA(star) + ">" + glyphs + "</color>";
					}
					else label.text = number + glyphs;
				}

				var progress = FindBar(row, "currentlevel");
				if (progress)
				{
					progress.SetValue(policy.ProgressFraction(id, skill.m_level, skill.m_accumulator));
					ColorBar(progress, tint);
				}
				var tier = FindBar(row, "levelbar");
				var total = FindBar(row, "levelbar_total");
				Color? tierTint = stars > 0 ? tint : null;
				if (tier) ColorBar(tier, tierTint);
				if (total) ColorBar(total, tierTint.HasValue ? Color.Lerp(tierTint.Value, Color.white, 0.25f) : (Color?)null);
				if (stars == 0) continue;
				float cap = policy.Limits(id).Maximum;
				if (tier) tier.SetValue(god ? 1f : SkillProgression.TierProgress(raw, cap, stars));
				if (total) total.SetValue(god ? 1f : SkillProgression.TierProgress(component.GetSkillLevel(skill.m_info.m_skill), cap, stars));
			}
		}

		private static void ApplyGodOutline(TMP_Text label, Material original, bool god)
		{
			if (!original || !original.HasProperty(ShaderUtilities.ID_OutlineWidth)) return;
			Material material = original;
			if (god && !GodMaterials.TryGetValue(original, out material))
			{
				material = new Material(original);
				material.SetColor(ShaderUtilities.ID_OutlineColor, Color.white);
				material.SetFloat(ShaderUtilities.ID_OutlineWidth, 0.24f);
				material.EnableKeyword("OUTLINE_ON");
				GodMaterials.Add(original, material);
			}
			if (label.fontSharedMaterial == material) return;
			label.fontSharedMaterial = material;
			label.UpdateMeshPadding();
		}

		internal static void ReleaseGodMaterials()
		{
			foreach (var material in GodMaterials.Values)
				if (material) UnityEngine.Object.Destroy(material);
			GodMaterials.Clear();
		}

		private static Color? ParseColor(string value)
			=> ColorUtility.TryParseHtmlString(value, out Color color) ? color : (Color?)null;

		private static char LegendaryStar(TMP_Text label)
			=> label.font && label.font.HasCharacter('★', searchFallbacks: true, tryAddCharacter: true) ? '★' : '*';

		private static GuiBar FindBar(GameObject row, string path)
		{
			var child = Utils.FindChild(row.transform, path);
			return child ? child.GetComponent<GuiBar>() : null;
		}

		private static void ColorBar(GuiBar bar, Color? color)
		{
			if (color.HasValue)
			{
				BarColors.GetValue(bar, b => new LevelColor { Default = b.GetColor() });
				bar.SetColor(color.Value);
			}
			else if (BarColors.TryGetValue(bar, out var previous))
			{
				bar.SetColor(previous.Default);
				BarColors.Remove(bar);
			}
		}

		[HarmonyPatch(typeof(Skills), "GetSkillList")]
		private static class GetSkillListPatch
		{
			[HarmonyPostfix, HarmonyPriority(Priority.Last)]
			private static void Postfix(Skills __instance, ref List<Skills.Skill> __result)
			{
				if (_skillsDialogDepth <= 0 || __result == null) return;
				dialogOwner = __instance;
				dialogSkills = __result;
				if (__result.Count <= 1) return;
				SkillSortMode mode = KratyrLegendarySkills.SkillSortOrder.Value;
				if (mode == SkillSortMode.Default) return;
				Stopwatch sortTimer = Stopwatch.StartNew();
				try
				{
					// Create a NEW list; do not reorder the game-owned collection.
					var withOriginalOrder = __result.Select((skill, index) => new { Skill = skill, Index = index });
					if (mode == SkillSortMode.Name)
						__result = withOriginalOrder.OrderBy(item => GetName(item.Skill), StringComparer.CurrentCultureIgnoreCase)
							.ThenBy(item => item.Index).Select(item => item.Skill).ToList();
					else if (mode == SkillSortMode.Type)
						__result = withOriginalOrder.OrderBy(item => GetGroupIndex(item.Skill))
							.ThenBy(item => GetName(item.Skill), StringComparer.CurrentCultureIgnoreCase)
							.ThenBy(item => item.Index).Select(item => item.Skill).ToList();
				}
				catch (Exception ex) { WarnOnce("Skills window sort failed; leaving original order", ex); }
				finally
				{
					dialogSkills = __result;
					sortTimer.Stop();
					if (sortTimer.ElapsedMilliseconds >= 100 && KratyrLegendarySkills.Instance != null)
						KratyrLegendarySkills.Instance.LogWarningForSort("GetSkillList sort spent " + sortTimer.ElapsedMilliseconds + " ms sorting " + __result.Count + " skill entries.");
				}
			}
		}

		private static void EnsureButton(SkillsDialog dialog)
		{
			if (dialog == null) return;
			// Some SkillsDialog prefab variants put the component on a non-RectTransform
			// node. Anchor the control to the nearest usable UI RectTransform.
			RectTransform owner = dialog.transform as RectTransform;
			if (owner == null) owner = dialog.GetComponentInParent<RectTransform>();
			if (owner == null || owner.GetComponentInParent<Canvas>() == null)
			{
				WarnOnce("Sort button has no compatible RectTransform / Canvas parent", new InvalidOperationException("SkillsDialog UI hierarchy is incompatible"));
				return;
			}
			Transform existing = owner.Find(ButtonName);
			GameObject root;
			Button button;
			TMP_Text caption;
			if (existing != null)
			{
				root = existing.gameObject;
				button = root.GetComponent<Button>();
				caption = root.GetComponentInChildren<TMP_Text>(true);
			}
			else
			{
				root = new GameObject(ButtonName, typeof(RectTransform), typeof(Image), typeof(Button));
				root.transform.SetParent(owner, false);
				Image background = root.GetComponent<Image>();
				background.color = new Color(0.21f, 0.13f, 0.075f, 0.94f);
				button = root.GetComponent<Button>();
				button.targetGraphic = background;
				GameObject textObject = new GameObject("Label", typeof(RectTransform), typeof(TextMeshProUGUI));
				textObject.transform.SetParent(root.transform, false);
				caption = textObject.GetComponent<TextMeshProUGUI>();
				caption.alignment = TextAlignmentOptions.Center;
				caption.color = new Color(1f, 0.78f, 0.34f, 1f);
				caption.fontSize = 16f;
				caption.raycastTarget = false;
				caption.textWrappingMode = TextWrappingModes.NoWrap;
				// Reuse the player's actual Valheim font when one is available.
				TMP_Text template = dialog.GetComponentsInChildren<TMP_Text>(true)
					.FirstOrDefault(text => text.name.Equals("name", StringComparison.OrdinalIgnoreCase));
				if (template != null)
				{
					caption.font = template.font;
					caption.fontSize = Mathf.Clamp(template.fontSize * 0.9f, 13f, 19f);
				}
				RectTransform textRect = (RectTransform)textObject.transform;
				textRect.anchorMin = Vector2.zero;
				textRect.anchorMax = Vector2.one;
				textRect.offsetMin = Vector2.zero;
				textRect.offsetMax = Vector2.zero;
				button.onClick.AddListener(() => CycleMode(dialog));
			}
			RectTransform rect = (RectTransform)root.transform;
			rect.anchorMin = Vector2.one;
			rect.anchorMax = Vector2.one;
			rect.pivot = new Vector2(0.5f, 0.5f);
			rect.sizeDelta = new Vector2(166f, 32f);
			rect.anchoredPosition = new Vector2(KratyrLegendarySkills.SkillSortButtonX.Value, KratyrLegendarySkills.SkillSortButtonY.Value);
			root.transform.SetAsLastSibling();
			if (caption != null) caption.text = "Sort: " + (KratyrLegendarySkills.SkillSortOrder.Value == SkillSortMode.Default ? "Default" : KratyrLegendarySkills.SkillSortOrder.Value.ToString());
		}

		private static void CycleMode(SkillsDialog dialog)
		{
			SkillSortMode mode = KratyrLegendarySkills.SkillSortOrder.Value;
			KratyrLegendarySkills.SkillSortOrder.Value = mode == SkillSortMode.Default ? SkillSortMode.Name :
				mode == SkillSortMode.Name ? SkillSortMode.Type : SkillSortMode.Default;
			try
			{
				Player player = Player.m_localPlayer;
				if (dialog != null && player != null)
				{
					var setup = AccessTools.Method(typeof(SkillsDialog), "Setup", new[] { typeof(Player) });
					if (setup != null) setup.Invoke(dialog, new object[] { player });
				}
			}
			catch (Exception ex) { WarnOnce("Cannot refresh skills menu; reopen it after sorting", ex); }
		}

		private static void WarnOnce(string message, Exception ex)
		{
			if (_warned) return;
			_warned = true;
			if (KratyrLegendarySkills.Instance != null)
				KratyrLegendarySkills.Instance.LogWarningForSort(message + ": " + ex);
		}
	}
}
