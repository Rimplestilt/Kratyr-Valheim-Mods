using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class FollowerHud
	{
		private readonly struct Row
		{
			internal readonly string Name, Health, ModeLetter;
			internal readonly float Fraction;
			internal readonly bool OutOfRange;
			internal readonly CompanionContext Context;
			internal readonly bool IsConstruct;
			internal readonly ZDOID Id;
			internal readonly Color Background, Outline, HealthColor, MarkColor;
			internal readonly CompanionNetwork.FollowerEffects Effects;

			internal Row(CompanionNetwork.FollowerHudEntry follower, Vector3 origin, float rangeSquared, ZDO data, Character creature = null)
			{
				Name = follower.Name;
				Id = follower.Id;
				IsConstruct = follower.Kind == CompanionKind.Construct;
				var palette = CompanionPalette.For(follower.Kind);
				Background = palette.Dark;
				Outline = palette.Light;
				MarkColor = CommandStaff.CompanionMarkColor(follower.Kind);
				ModeLetter = CombatModeLetter(follower.Mode);
				bool hasMax = TamedStatRules.Finite(follower.MaxHealth) && follower.MaxHealth > 0f;
				bool hasHealth = TamedStatRules.Finite(follower.Health) && follower.Health >= 0f;
				Health = !hasHealth ? "HP \u2014" : hasMax ? $"{follower.Health:0.#}/{follower.MaxHealth:0.#} HP" : $"{follower.Health:0.#} HP";
				Fraction = hasMax && hasHealth ? Mathf.Clamp01(follower.Health / follower.MaxHealth) : 0f;
				HealthColor = Fraction < 0.5f ? Color.Lerp(LowHealth, MidHealth, Fraction * 2f)
					: Color.Lerp(MidHealth, FullHealth, (Fraction - 0.5f) * 2f);
				OutOfRange = follower.Lost || (follower.Position - origin).sqrMagnitude > rangeSquared;
				Effects = follower.Effects;
				Context = CompanionContext.Read(Id, creature, data, Effects, follower.Mood, follower.Lost, follower.Kind);
			}
		}

		internal static string TaskName(TacticalOrder task) => task switch
		{
			TacticalOrder.Rest => "Resting", TacticalOrder.WorkDetail => "Work Detail", TacticalOrder.PackHunt => "Pack Hunt", TacticalOrder.Cripple => "Crippling",
			TacticalOrder.Haul => "Haul", TacticalOrder.Stockpile => "Stockpile", TacticalOrder.Attack => "Attack", TacticalOrder.Retreat => "Retreat",
			TacticalOrder.TreasureHunter => "Searching",
			_ => null
		};

		private static string CombatModeLetter(CombatMode? mode) => mode switch
		{
			CombatMode.Aggressive => "A",
			CombatMode.Defensive => "D",
			CombatMode.Passive => "P",
			CombatMode.Guard => "GP",
			CombatMode.GuardFollowers => "GF",
			CombatMode.FollowPlayer => "AS",
			_ => null
		};

		private static readonly List<Row> rows = new List<Row>();
		private static readonly List<CompanionNetwork.FollowerHudEntry> snapshot = new List<CompanionNetwork.FollowerHudEntry>();
		private static readonly Color Track = CompanionPalette.Menu.Inactive;
		private static readonly Color FullHealth = new Color32(112, 218, 103, 255);
		private static readonly Color MidHealth = new Color32(226, 181, 79, 255);
		private static readonly Color LowHealth = new Color32(237, 89, 79, 255);
		private static readonly Color Cream = CompanionPalette.Highlight;
		private static readonly Color Alert = new Color32(255, 123, 116, 255);
		internal static readonly Color SummonTimeColor = new Color32(231, 208, 255, 255);
		private static float nextRefresh, nextSnapshot;
		private static GUIStyle nameStyle, healthStyle, effectStyle, iconStyle, summonTimeStyle, lowSummonTimeStyle, guardianNameStyle;
		private static GUIStyle modeStyle, modeShadowStyle, constructNameStyle;
		private static readonly GUIContent summonTimeContent = new GUIContent();
		private static int previousFontSize;
		private static Vector2 scroll;

		internal static void Reset()
		{
			rows.Clear();
			snapshot.Clear();
			nextRefresh = nextSnapshot = 0f;
			scroll = Vector2.zero;
		}

		internal static void Update()
		{
			var player = Player.m_localPlayer;
			if (!Plugin.Settings.ShowFollowerHud.Value || !player || player.IsDead() || player.GetPlayerID() == 0)
			{
				if (nextRefresh != 0f) Reset();
				return;
			}
			float now = Time.unscaledTime;
			if (now < nextRefresh) return;
			using var timing = PerformanceTrace.Measure("Follower HUD refresh");
			nextRefresh = now + 0.4f;
			if (now >= nextSnapshot)
			{
				CompanionNetwork.RefreshFollowerHudSnapshot(player, snapshot);
				nextSnapshot = now + (CompanionNetwork.IsHost ? 2f : 0.4f);
			}

			rows.Clear();
			var origin = player.transform.position;
			long actor = player.GetPlayerID();
			string playerName = player.GetPlayerName();
			string legacyName = GameAccess.UniqueNativeName(playerName, actor) ? playerName : "";
			foreach (var creature in Character.GetAllCharacters())
			{
				if (!creature || creature.IsPlayer() || creature.IsDead()) continue;
				var data = GameAccess.Data(creature);
				if (Construct.Valid(data) && Construct.State(data).Controller == actor)
				{
					var construct = new CompanionNetwork.FollowerHudEntry(data.m_uid, creature.GetHoverName(), creature.transform.position,
						creature.GetHealth(), creature.GetMaxHealth(), CreatureMood.Normal, false, Construct.State(data).Mode, CompanionKind.Construct,
						CompanionNetwork.FollowerEffects.For(data));
					float constructRange = CompanionNetwork.LocalCommandRange(data);
					rows.Add(new Row(construct, origin, constructRange * constructRange, data, creature));
					continue;
				}
				if (!GameAccess.Tamed(data) || !CompanionNetwork.FollowerHudAssigned(data, actor, legacyName)
					|| RemovedCompanions.IsHidden(data.m_uid)) continue;
				var entry = new CompanionNetwork.FollowerHudEntry(data.m_uid, creature.GetHoverName(), creature.transform.position,
					creature.GetHealth(), creature.GetMaxHealth(), CompanionMood.Current(data), data.GetLong(CompanionState.LostKey, 0L) == 1,
					CompanionNetwork.FollowerHudCombatMode(data), Specializations.Classify(data), CompanionNetwork.FollowerEffects.For(data));
				float range = CompanionNetwork.LocalCommandRange(data);
				rows.Add(new Row(entry, origin, range * range, data, creature));
			}
			foreach (var entry in snapshot)
			{
				// Locally loaded creatures already supply their current assignment, mood and HP.
				if (GameAccess.Instance(entry.Id) || RemovedCompanions.IsHidden(entry.Id)) continue;
				string name = entry.Name.StartsWith("$", StringComparison.Ordinal) && Localization.instance != null
					? Localization.instance.Localize(entry.Name) : entry.Name;
				var data = ZDOMan.instance?.GetZDO(entry.Id);
				var follower = new CompanionNetwork.FollowerHudEntry(entry.Id, name, entry.Position, entry.Health, entry.MaxHealth,
					entry.Mood, entry.Lost, entry.Mode ?? CompanionNetwork.FollowerHudCombatMode(data), entry.Kind, entry.Effects);
				float range = CompanionNetwork.LocalCommandRange(data);
				rows.Add(new Row(follower, origin, range * range, data));
			}
			rows.Sort((a, b) => StringComparer.CurrentCultureIgnoreCase.Compare(a.Name, b.Name));
		}

		internal static void Draw()
		{
			if (!Plugin.Settings.ShowFollowerHud.Value || rows.Count == 0
				|| !Hud.instance || Hud.IsUserHidden() || !Hud.instance.IsVisible()
				|| CompanionMenu.BlockInput || CompanionMenu.NativeUiOpen()
				|| Menu.IsActive() || UnifiedPopup.IsVisible() || ZNet.IsPasswordDialogShowing()
				|| PlayerCustomizaton.BarberBlocksLook() || TextViewer.instance && TextViewer.instance.IsVisible()
				|| Cursor.visible && Cursor.lockState != CursorLockMode.Locked) return;
			var safe = Screen.safeArea;
			float scale = Mathf.Clamp(safe.height / 1080f, 0.8f, 1.5f);
			float modeGutter = Plugin.Settings.SimpleFollowerHud.Value ? 0f : 28f * scale;
			float gutter = modeGutter + 15f * scale;
			float width = Mathf.Min(safe.width - 24f * scale - gutter, 248f * scale), height = 38f * scale, gap = 3f * scale;
			if (width <= 0f) return;
			float bottom = Screen.height - safe.yMin - 96f * scale;
			float right = safe.xMax - 12f * scale;
			long now = Loyalty.Now;
			EnsureStyles(Mathf.RoundToInt(13f * scale));
			float RowHeight(Row row, float rowWidth)
			{
				float total = height;
				for (int i = 0; i < row.Context.Count; i++) total += StatusHeight(row.Context[i], rowWidth - 14f * scale, scale);
				return total;
			}
			float contentHeight = -gap;
			foreach (var row in rows) contentHeight += gap + RowHeight(row, width);
			float visibleHeight = Mathf.Min(contentHeight, safe.height * 0.62f);
			bool overflow = contentHeight > visibleHeight;
			bool repaint = Event.current.type == EventType.Repaint;
			if (!overflow && !repaint) return;
			if (overflow)
			{
				float narrow = width - GUI.skin.verticalScrollbar.fixedWidth - 5f;
				contentHeight = -gap;
				foreach (var row in rows) contentHeight += gap + RowHeight(row, narrow);
			}
			var previousColor = GUI.color;
			var previousContent = GUI.contentColor;
			try
			{
				GUI.color = Color.white;
				GUI.contentColor = Color.white;
				if (!overflow)
				{
					scroll = Vector2.zero;
					DrawRows(right - width, bottom - visibleHeight, width, bottom - visibleHeight, bottom);
					return;
				}
				float rowWidth = width - GUI.skin.verticalScrollbar.fixedWidth - 5f;
				float viewWidth = width + gutter;
				scroll.y = Mathf.Clamp(scroll.y, 0f, contentHeight - visibleHeight);
				scroll = GUI.BeginScrollView(new Rect(right - viewWidth, bottom - visibleHeight, viewWidth, visibleHeight), scroll,
					new Rect(0f, 0f, rowWidth + gutter, contentHeight), false, true, GUIStyle.none, GUI.skin.verticalScrollbar);
				if (repaint) DrawRows(gutter, 0f, rowWidth, scroll.y, scroll.y + visibleHeight);
				GUI.EndScrollView();
			}
			finally
			{
				GUI.color = previousColor;
				GUI.contentColor = previousContent;
			}
			void DrawRows(float x, float y, float rowWidth, float top, float end)
			{
				foreach (var row in rows)
				{
					if (y >= end) break;
					float rowHeight = RowHeight(row, rowWidth);
					if (y + rowHeight > top) DrawRow(row, new Rect(x, y, rowWidth, rowHeight), scale, modeGutter, now);
					y += rowHeight + gap;
				}
			}
		}

		private static void DrawRow(Row row, Rect bounds, float scale, float modeGutter, long now)
		{
			Fill(bounds, row.Background);
			float line = Mathf.Max(1f, scale);
			Fill(new Rect(bounds.x, bounds.y, bounds.width, line), row.Outline);
			Fill(new Rect(bounds.x, bounds.yMax - line, bounds.width, line), row.Outline);
			Fill(new Rect(bounds.x, bounds.y + line, line, bounds.height - 2f * line), row.Outline);
			Fill(new Rect(bounds.xMax - line, bounds.y + line, line, bounds.height - 2f * line), row.Outline);
			var bar = new Rect(bounds.x + 7f * scale, bounds.yMax - 7f * scale, bounds.width - 14f * scale, 4f * scale);
			Fill(bar, Track);
			if (row.Fraction > 0f) Fill(new Rect(bar.x, bar.y, bar.width * row.Fraction, bar.height), row.HealthColor);
			GUI.color = Color.white;
			if (CommandStaff.IsCompanionMarked(row.Id))
				CommandStaff.DrawMark(bounds.x - modeGutter - 8f * scale, bounds.center.y, 10f * scale, row.MarkColor);
			if (modeGutter > 0f && row.ModeLetter != null)
			{
				var modeBounds = new Rect(bounds.x - modeGutter, bounds.y, modeGutter - 5f * scale, bounds.height);
				var shadowBounds = new Rect(modeBounds.x + scale, modeBounds.y + scale, modeBounds.width, modeBounds.height);
				GUI.Label(shadowBounds, row.ModeLetter, modeShadowStyle);
				GUI.Label(modeBounds, row.ModeLetter, modeStyle);
			}
			var fading = CompanionFading.Inspect(row.Id);
			var timer = fading.Blocked ? default : SummonLifetime.View(row.Id);
			string lifetime = timer.Label;
			var timeStyle = timer.IsLow ? lowSummonTimeStyle : summonTimeStyle;
			float available = Mathf.Max(0f, bar.width - (row.OutOfRange ? 18f * scale : 0f));
			summonTimeContent.text = lifetime ?? "";
			float timeWidth = lifetime == null ? 0f : Mathf.Min(available, Mathf.Ceil(timeStyle.CalcSize(summonTimeContent).x));
			float y = bounds.y;
			GUI.Label(new Rect(bar.x, y, available, 18f * scale), row.Name, fading.Blocked || row.Effects.Enrage > now
				? fadingNameStyle : timer.Sustained ? sustainingNameStyle : row.Effects.Guardian > now ? guardianNameStyle
				: row.IsConstruct ? constructNameStyle : nameStyle);
			if (row.OutOfRange)
				GUI.Label(new Rect(bar.xMax - 17f * scale, y, 17f * scale, 18f * scale), "\u2297", iconStyle);
			var detail = new Rect(bar.x, y + 17f * scale, bar.width, 14f * scale);
			GUI.Label(detail, row.Health, healthStyle);
			if (lifetime != null)
				GUI.Label(new Rect(detail.x, detail.y, timeWidth, detail.height), summonTimeContent, timeStyle);
			y += 31f * scale;
			for (int i = 0; i < row.Context.Count; i++)
			{
				float lineHeight = StatusHeight(row.Context[i], bar.width, scale);
				GUI.Label(new Rect(bar.x, y, bar.width, lineHeight), row.Context[i], effectStyle);
				y += lineHeight;
			}
		}

		private static readonly GUIContent statusText = new GUIContent();
		private static float StatusHeight(string text, float width, float scale)
		{
			statusText.text = text;
			return Mathf.Max(14f * scale, effectStyle.CalcHeight(statusText, Mathf.Max(1f, width)));
		}

		private static void Fill(Rect rect, Color color)
		{
			GUI.color = color;
			GUI.DrawTexture(rect, Texture2D.whiteTexture);
		}

		private static GUIStyle fadingNameStyle, sustainingNameStyle;
		private static void EnsureStyles(int fontSize)
		{
			if (nameStyle != null && previousFontSize == fontSize) return;
			previousFontSize = fontSize;
			nameStyle = new GUIStyle(GUI.skin.label)
			{
				fontSize = fontSize, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft,
				padding = new RectOffset(), clipping = TextClipping.Clip, wordWrap = false, richText = false
			};
			nameStyle.normal.textColor = Cream;
			constructNameStyle = new GUIStyle(nameStyle);
			constructNameStyle.normal.textColor = ArtificerPalette.Ice;
			fadingNameStyle = new GUIStyle(nameStyle);
			fadingNameStyle.normal.textColor = FadingPatches.FadingNameColor;
			sustainingNameStyle = new GUIStyle(nameStyle);
			sustainingNameStyle.normal.textColor = SummonLifetime.SustainingColor;
			guardianNameStyle = new GUIStyle(nameStyle);
			guardianNameStyle.normal.textColor = FadingPatches.GuardianNameColor;
			healthStyle = new GUIStyle(nameStyle) { alignment = TextAnchor.MiddleRight, fontSize = fontSize - 1 };
			summonTimeStyle = new GUIStyle(healthStyle);
			summonTimeStyle.normal.textColor = SummonTimeColor;
			lowSummonTimeStyle = new GUIStyle(summonTimeStyle);
			lowSummonTimeStyle.normal.textColor = FadingPatches.FadingNameColor;
			effectStyle = new GUIStyle(nameStyle) { fontSize = fontSize - 1, richText = true, wordWrap = true };
			effectStyle.normal.textColor = Color.white;
			iconStyle = new GUIStyle(nameStyle) { alignment = TextAnchor.MiddleRight, fontSize = fontSize + 2 };
			iconStyle.normal.textColor = Alert;
			modeStyle = new GUIStyle(nameStyle) { alignment = TextAnchor.MiddleCenter, fontSize = fontSize };
			modeShadowStyle = new GUIStyle(modeStyle);
			modeShadowStyle.normal.textColor = new Color32(18, 12, 9, 240);
		}
	}
}
