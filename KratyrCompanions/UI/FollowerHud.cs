using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class FollowerHud
	{
		private readonly struct Row
		{
			internal readonly string Name, ModeLetter;
			private readonly string legacyHealth;
			internal string Health => legacyHealth ?? FormatHealth(Entry);
			private static string FormatHealth(CompanionNetwork.FollowerHudEntry follower)
			{
				if(!TamedStatRules.Finite(follower.Health) || follower.Health<0f) return "HP \u2014";
				return TamedStatRules.Finite(follower.MaxHealth) && follower.MaxHealth>0f
					? $"{follower.Health:0.#}/{follower.MaxHealth:0.#} HP" : $"{follower.Health:0.#} HP";
			}
			internal readonly CompanionNetwork.FollowerHudEntry Entry;
			internal readonly FollowerSummary Summary;
			internal readonly float Fraction;
			internal readonly bool OutOfRange, BeyondLossDistance;
			internal readonly CompanionContext Context;
			internal readonly bool IsConstruct;
			internal readonly ZDOID Id;
			internal readonly Color Background, Outline, HealthColor, MarkColor;
			internal readonly CompanionNetwork.FollowerEffects Effects;

			internal Row(CompanionNetwork.FollowerHudEntry follower, Vector3 origin, float range, ZDO data, Character creature = null)
			{
				Entry = follower;
				Summary = !Plugin.Settings.Presentation.Enabled.Value ? default : creature ? FollowerSummary.Read(data,creature) : follower.Summary;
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
				legacyHealth = Plugin.Settings.Presentation.Enabled.Value ? null : FormatHealth(follower);
				Fraction = hasMax && hasHealth ? Mathf.Clamp01(follower.Health / follower.MaxHealth) : 0f;
				HealthColor = CompanionPalette.HealthFill(Fraction);
				float distanceSquared=(follower.Position-origin).sqrMagnitude;
				OutOfRange=follower.Lost || distanceSquared>range*range;
				BeyondLossDistance=false;
				if(OutOfRange && !IsConstruct && !follower.Lost && data!=null && CompanionNetwork.FollowerLoss.Enabled
					&& !follower.Effects.Holding && data.GetLong(ZDOVars.s_user)==0 && data.GetLong(CompanionState.ControllerKey)!=0
					&& CompanionNetwork.TryBounds(out var bounds))
				{
					float limit=Rules.LostDistance(CompanionNetwork.FollowerLoss.Distance,range,bounds.Effective(data.GetLong(CompanionState.DistanceKey))/100f);
					BeyondLossDistance=FollowerNavigation.Separation(follower.Position-origin,
						FollowerNavigation.DrakeFlight(Player.m_localPlayer, null))>limit*limit;
				}
				Effects = follower.Effects;
				Context = CompanionContext.Read(Id, creature, data, Effects, follower.Mood, follower.Lost, follower.Kind, follower.Summary.Stage,creature ? CompanionCare.Published(data) : follower.Summary.Exceptional);
			}
		}

		internal static string TaskName(TacticalOrder task) => task switch
		{
			TacticalOrder.Rest => "Resting", TacticalOrder.WorkDetail => "Work Detail", TacticalOrder.PackHunt => "Pack Hunt", TacticalOrder.Cripple => "Crippling",
			TacticalOrder.Forage => "Gathering", TacticalOrder.Haul => "Haul", TacticalOrder.Stockpile => "Stockpile", TacticalOrder.Attack => "Attack", TacticalOrder.Retreat => "Retreat",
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
		private static readonly Color Cream = CompanionPalette.Primary;
		private static readonly Color Alert = new Color32(255, 123, 116, 255);
		internal static readonly Color SummonTimeColor = new Color32(231, 208, 255, 255);
		private static float nextRefresh, nextSnapshot;
		private static GUIStyle nameStyle => styles.nameStyle;
		private static GUIStyle healthStyle => styles.healthStyle;
		private static GUIStyle effectStyle => styles.effectStyle;
		private static GUIStyle iconStyle => styles.iconStyle;
		private static GUIStyle summonTimeStyle => styles.summonTimeStyle;
		private static GUIStyle lowSummonTimeStyle => styles.lowSummonTimeStyle;
		private static GUIStyle guardianNameStyle => styles.guardianNameStyle;
		private static GUIStyle modeStyle => styles.modeStyle;
		private static GUIStyle modeShadowStyle => styles.modeShadowStyle;
		private static GUIStyle constructNameStyle => styles.constructNameStyle;
		private static GUIStyle fadingNameStyle => styles.fadingNameStyle;
		private static GUIStyle sustainingNameStyle => styles.sustainingNameStyle;
		private static GUIStyle fixedEffect => styles.fixedEffect;
		private static readonly GUIContent summonTimeContent = new GUIContent();
		private static int previousFontSize;
		private static Vector2 scroll;

		internal static void Reset()
		{
			rows.Clear();
			ClearPresentation();
			snapshot.Clear();
			FollowerHudCanvas.Reset();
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
			if (Plugin.Settings.Presentation.Enabled.Value && !HudVisible()) return;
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
				var constructState = Construct.Valid(data) ? Construct.State(data) : default;
				if (constructState.Controller == actor)
				{
					var construct = new CompanionNetwork.FollowerHudEntry(data.m_uid, creature.GetHoverName(), creature.transform.position,
						creature.GetHealth(), creature.GetMaxHealth(), CreatureMood.Normal, false, constructState.Mode, CompanionKind.Construct,
						CompanionNetwork.FollowerEffects.For(data));
					float constructRange = CompanionNetwork.LocalCommandRange(data);
					rows.Add(new Row(construct, origin, constructRange, data, creature));
					continue;
				}
				if (!GameAccess.Tamed(data) || !CompanionNetwork.FollowerHudAssigned(data, actor, legacyName)
					|| RemovedCompanions.IsHidden(data.m_uid)) continue;
				var entry = new CompanionNetwork.FollowerHudEntry(data.m_uid, creature.GetHoverName(), creature.transform.position,
					creature.GetHealth(), creature.GetMaxHealth(), CompanionMood.Current(data), data.GetLong(CompanionState.LostKey, 0L) == 1,
					CompanionNetwork.FollowerHudCombatMode(data), Specializations.Classify(data), CompanionNetwork.FollowerEffects.For(data));
				float range = CompanionNetwork.LocalCommandRange(data);
				rows.Add(new Row(entry, origin, range, data, creature));
			}
			foreach (var entry in snapshot)
			{
				// Locally loaded creatures already supply their current assignment, mood and HP.
				if (GameAccess.Instance(entry.Id) || RemovedCompanions.IsHidden(entry.Id)) continue;
				string name = entry.Name.StartsWith("$", StringComparison.Ordinal) && Localization.instance != null
					? Localization.instance.Localize(entry.Name) : entry.Name;
				var data = ZDOMan.instance?.GetZDO(entry.Id);
				var follower = new CompanionNetwork.FollowerHudEntry(entry.Id, name, entry.Position, entry.Health, entry.MaxHealth,
					entry.Mood, entry.Lost, entry.Mode ?? CompanionNetwork.FollowerHudCombatMode(data), entry.Kind, entry.Effects,entry.Summary);
				float range = CompanionNetwork.LocalCommandRange(data);
				rows.Add(new Row(follower, origin, range, data));
			}
			rows.Sort(CompareRows);
			if (Plugin.Settings.Presentation.Enabled.Value) RefreshPresentation();
		}

		internal static void Draw()
		{
			if (Plugin.Settings.Presentation.Enabled.Value && Event.current.type!=EventType.Repaint) return;
			if (CompanionMenu.EditingHud || !Plugin.Settings.ShowFollowerHud.Value || rows.Count==0 || !HudVisible())
			{ FollowerHudCanvas.Hide(); return; }
			if (Settings.DirectHud.Value)
			{
				FollowerHudCanvas.Hide();
				// Native inventory and map normally cover the canvas. Direct drawing would cover them.
				if (CompanionMenu.NativeUiOpen()) return;
				if (Settings.Enabled.Value)
				{
					DrawScreenCards(ScreenArea(), false);
					return;
				}
			}
			else if (Settings.Enabled.Value) { DrawPresentation(); return; }
			renderedGeneration=-1;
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
				float rowWidth=overflow ? width-GUI.skin.verticalScrollbar.fixedWidth-5f : width;
				float viewWidth=width+gutter;
				var viewport=new Rect(right-viewWidth,bottom-visibleHeight,viewWidth,visibleHeight);
				scroll.y=overflow ? Mathf.Clamp(scroll.y,0f,contentHeight-visibleHeight) : 0f;
				if(overflow && !CompanionMenu.BlockInput && !CompanionMenu.NativeUiOpen() && !Menu.IsActive() && !Cursor.visible)
				{
					scroll=GUI.BeginScrollView(viewport,scroll,new Rect(0,0,rowWidth+gutter,contentHeight),false,true,GUIStyle.none,GUI.skin.verticalScrollbar);
					GUI.EndScrollView();
				}
				if(!repaint) return;
				if (Settings.DirectHud.Value)
				{
					GUI.BeginGroup(viewport);
					try { DrawRows(gutter,-scroll.y,rowWidth,0f,visibleHeight); }
					finally { GUI.EndGroup(); }
					return;
				}
				FollowerHudCanvas.Begin(viewport);paintingCanvas=true;
				DrawRows(right-width,viewport.y-scroll.y,rowWidth,viewport.y,bottom);
			}
			finally
			{
				if(paintingCanvas) { paintingCanvas=false;FollowerHudCanvas.End(); }
				GUI.color = previousColor;
				GUI.contentColor = previousContent;
			}
			void DrawRows(float x, float y, float rowWidth, float top, float end)
			{
				foreach (var row in rows)
				{
					if (y >= end) break;
					float rowHeight = RowHeight(row, rowWidth);
					if (y + rowHeight > top)
					{
						var rect=new Rect(x,y,rowWidth,rowHeight);
						DrawRow(row,rect,scale,modeGutter,now);
						if (CompanionNetwork.LocalLocked) LimitBorder(rect,scale);
					}
					y += rowHeight + gap;
				}
			}
		}

		internal static void LimitBorder(Rect r,float scale)
		{
			if (Event.current.type!=EventType.Repaint || r.width<2) return;
			float b=Mathf.Min(r.width/2,Mathf.Max(3,4*scale));
			Color red=new Color32(232,49,39,255);
			Fill(new Rect(r.x,r.y,r.width,b),red);
			Fill(new Rect(r.x,r.yMax-b,r.width,b),red);
			Fill(new Rect(r.x,r.y,b,r.height),red);
			Fill(new Rect(r.xMax-b,r.y,b,r.height),red);
			float size=Mathf.Min(16*scale,Mathf.Min(r.height,r.width));
			if(size<7) return;
			var badge=new Rect(r.xMax-size,r.y,size,size);
			Fill(badge,red);
			Fill(new Rect(badge.x+size*.4f,badge.y+size*.12f,size*.2f,size*.48f),Color.white);
			Fill(new Rect(badge.x+size*.4f,badge.y+size*.72f,size*.2f,size*.18f),Color.white);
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
				Mark(bounds.x - modeGutter - 8f * scale, bounds.center.y, 10f * scale, row.MarkColor);
			if (modeGutter > 0f && row.ModeLetter != null)
			{
				var modeBounds = new Rect(bounds.x - modeGutter, bounds.y, modeGutter - 5f * scale, bounds.height);
				var shadowBounds = new Rect(modeBounds.x + scale, modeBounds.y + scale, modeBounds.width, modeBounds.height);
				Label(shadowBounds, row.ModeLetter, modeShadowStyle);
				Label(modeBounds, row.ModeLetter, modeStyle);
			}
			var fading = CompanionFading.Inspect(row.Id);
			var timer = SummonLifetime.View(row.Id);
			string lifetime = timer.Countdown;
			var timeStyle = timer.RedTimer ? lowSummonTimeStyle : summonTimeStyle;
			float available = Mathf.Max(0f, bar.width - (row.OutOfRange ? 18f * scale : 0f));
			summonTimeContent.text = lifetime ?? "";
			float timeWidth = lifetime == null ? 0f : Mathf.Min(available, Mathf.Ceil(timeStyle.CalcSize(summonTimeContent).x));
			float y = bounds.y;
			Label(new Rect(bar.x, y, Mathf.Max(0,available-timeWidth-3*scale), 18f * scale), row.Name, fading.Blocked || row.Effects.Enrage > now
				? fadingNameStyle : timer.Sustained ? sustainingNameStyle : row.Effects.Guardian > now ? guardianNameStyle
				: row.IsConstruct ? constructNameStyle : nameStyle);
			if (row.OutOfRange)
				Label(new Rect(bar.xMax - 17f * scale, y, 17f * scale, 18f * scale), "\u2297", iconStyle);
			var detail = new Rect(bar.x, y + 17f * scale, bar.width, 14f * scale);
			Label(detail, row.Health, healthStyle);
			if (lifetime != null)
				Label(new Rect(bar.x+available-timeWidth, y, timeWidth, 18f*scale), lifetime, timeStyle);
			y += 31f * scale;
			for (int i = 0; i < row.Context.Count; i++)
			{
				float lineHeight = StatusHeight(row.Context[i], bar.width, scale);
				Label(new Rect(bar.x, y, bar.width, lineHeight), row.Context[i], effectStyle);
				y += lineHeight;
			}
		}

		private static readonly GUIContent statusText = new GUIContent();
		private static float StatusHeight(string text, float width, float scale)
		{
			statusText.text = text;
			return Mathf.Max(14f * scale, effectStyle.CalcHeight(statusText, Mathf.Max(1f, width)));
		}

		private static bool paintingCanvas;
		private static void Image(Rect rect,Texture tex,Color color)
		{
			if(paintingCanvas) FollowerHudCanvas.Image(rect,tex,color);
			else { GUI.color=color; GUI.DrawTexture(rect,tex); }
		}
		private static void Fill(Rect rect,Color color) => Image(rect,Texture2D.whiteTexture,color);
		private static void Label(Rect rect,string text,GUIStyle style)
		{
			if(paintingCanvas) FollowerHudCanvas.Label(rect,text,style,style.normal.textColor*GUI.contentColor);
			else { GUI.color=Color.white; GUI.Label(rect,text,style); }
		}
		private static void Mark(float x,float y,float size,Color color)
		{
			if(Event.current.type!=EventType.Repaint) return;
			var previous=GUI.color;
			Image(StaffMarkIcon.Bounds(x,y,size*StaffMarkIcon.Scale),StaffMarkIcon.Get(color),Color.white);
			GUI.color=previous;
		}

		private static readonly Dictionary<int,TextStyles> styleSizes=new();
		private static TextStyles styles;
		private static void EnsureStyles(int fontSize)
		{
			if(styles!=null && previousFontSize==fontSize) return;
			if(!styleSizes.TryGetValue(fontSize,out styles)) styleSizes[fontSize]=styles=new TextStyles(fontSize);
			previousFontSize=fontSize;
		}
		private sealed class TextStyles
		{
			internal readonly GUIStyle nameStyle, healthStyle, effectStyle, iconStyle, summonTimeStyle, lowSummonTimeStyle, guardianNameStyle;
			internal readonly GUIStyle modeStyle, modeShadowStyle, constructNameStyle, fadingNameStyle, sustainingNameStyle, fixedEffect;
			internal TextStyles(int fontSize)
			{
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
				lowSummonTimeStyle.normal.textColor = new Color32(255,87,87,255);
				effectStyle = new GUIStyle(nameStyle) { fontSize = fontSize - 1, richText = true, wordWrap = true };
				effectStyle.normal.textColor = Color.white;
				iconStyle = new GUIStyle(nameStyle) { alignment = TextAnchor.MiddleRight, fontSize = fontSize + 2 };
				iconStyle.normal.textColor = Alert;
				modeStyle = new GUIStyle(nameStyle) { alignment = TextAnchor.MiddleCenter, fontSize = fontSize };
				modeShadowStyle = new GUIStyle(modeStyle);
				modeShadowStyle.normal.textColor = new Color32(18, 12, 9, 240);
				fixedEffect=new GUIStyle(effectStyle){wordWrap=false};
			}
		}
	}
}
