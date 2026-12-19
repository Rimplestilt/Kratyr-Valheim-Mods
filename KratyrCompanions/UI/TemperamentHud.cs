using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class SummonHudStatus
	{
		// Keep the time visible even when secondary statuses are hidden or clipped.
		internal static void AddSustain(List<string> statuses, string lifetime)
		{
			statuses.Insert(0, "<color=" + SummonLifetime.SustainingHex + ">" + lifetime + " " + SummonLifetime.SustainingLabel + "</color>");
		}
	}

	internal static partial class FollowerHud
	{
		private static PresentationSettings Settings => Plugin.Settings.Presentation;
		private sealed class Card
		{
			internal bool Asleep;
			internal string Name, Species, Mood, Icon, Hp, Critical, Letter, ShortName, ShortSpecies, ShortMood, Line1, Line2, Lifetime;
			internal readonly List<string> Status = new();
			internal Color Base, Edge, Mark, Bar;
			internal float Fraction, DisplayFraction, Width = -1, LastPaint;
			internal int Font, Generation, PrefRevision, FittedRevision;
			internal bool Dirty = true, Marked, Outside, Far, Lost;
			internal float HpWidth, LostWidth, MoodWidth, SpeciesWidth, FittedLine;
			internal GUIStyle HpStyle;
			internal Wellbeing General;
			internal Row Previous;
		}
		private static readonly Dictionary<ZDOID,Card> cards=new();
		private static readonly List<ZDOID> expiredCards=new();
		private static readonly List<Card> ordered=new(), previewCards=new();
		private static readonly GUIContent measure=new();
		private static int generation;
		private static HealthFormat previewHealth;
		private static bool previewTimers;
		private static long bindings;
		private static float nextNotice;
		private static string overflowText; private static int overflowCount=-1, overflowDanger=-1;
		private static string rosterKey;
		private static KeyCode cachedRosterKey;
		private static bool HudVisible() => Hud.instance && !Hud.IsUserHidden();
		internal static bool WantsSnapshot => Plugin.Settings.ShowFollowerHud.Value && (!Settings.Enabled.Value || HudVisible());
		private static int CompareRows(Row a,Row b)
		{
			int kind = Settings.Enabled.Value && Settings.GroupKind.Value ? a.Entry.Kind.CompareTo(b.Entry.Kind) : 0;
			int name = kind == 0 ? StringComparer.CurrentCultureIgnoreCase.Compare(a.Name,b.Name) : kind;
			if (name != 0) return name;
			int user = a.Id.UserID.CompareTo(b.Id.UserID);
			return user != 0 ? user : a.Id.ID.CompareTo(b.Id.ID);
		}
		private static void ClearPresentation() { cards.Clear(); ordered.Clear(); generation=0; bindings=0; nextNotice=0; }
		internal static long Bindings => bindings;
		private static void RefreshPresentation()
		{
			generation++; ordered.Clear();
			foreach (var row in rows)
			{
				bool fresh = !cards.TryGetValue(row.Id,out var card);
				if (fresh) cards[row.Id]=card=new Card();
				ordered.Add(card); card.Generation=generation;
				var old=card.Previous;
				bool marked=Settings.Marks.Value && CommandStaff.IsCompanionMarked(row.Id);
				string lifetime=Settings.Timers.Value ? SummonLifetime.View(row.Id).Label : null;
				bool changed=fresh || card.Asleep!=row.Context.Asleep || card.PrefRevision!=Settings.Revision || card.Lifetime!=lifetime || card.Marked!=marked
					|| !old.Entry.Health.Equals(row.Entry.Health) || !old.Entry.MaxHealth.Equals(row.Entry.MaxHealth) || old.Name!=row.Name || old.ModeLetter!=row.ModeLetter || old.Entry.Kind!=row.Entry.Kind
					|| old.BeyondLossDistance!=row.BeyondLossDistance || card.Mark!=row.MarkColor || old.Entry.Lost!=row.Entry.Lost || old.Entry.Mood!=row.Entry.Mood || old.OutOfRange!=row.OutOfRange
					|| !old.Summary.Matches(row.Summary) || old.Context.Count!=row.Context.Count;
				for (int i=0;!changed && i<row.Context.Count;i++) changed=old.Context[i]!=row.Context[i];
				if (!changed) continue;
				if (!fresh && Time.unscaledTime>=nextNotice)
				{
					bool danger=row.Summary.General==Wellbeing.Distressed || Settings.Alerts.Value==AlertLevel.Agitation && row.Summary.General==Wellbeing.Unhappy;
					bool recovered=Settings.Recovery.Value && old.Summary.General==Wellbeing.Distressed && row.Summary.General>=Wellbeing.Neutral;
					bool earned=row.Summary.Exceptional != 0 && row.Summary.Exceptional != old.Summary.Exceptional;
					bool effect=Settings.Effects.Value && (earned || row.Effects.Guardian>old.Effects.Guardian || row.Effects.Enrage>old.Effects.Enrage
						|| row.Effects.Ward>old.Effects.Ward || row.Effects.Trailblaze>old.Effects.Trailblaze);
					if (!row.Summary.LastKnown && old.Summary.General!=Wellbeing.Unknown && old.Summary.General!=row.Summary.General
						&& (danger && Settings.Alerts.Value!=AlertLevel.Quiet || recovered) || effect)
					{ Plugin.Notify(row.Name+" · "+(effect ? (earned ? PresentationText.Get(((ExceptionalState)(row.Summary.Exceptional & 15)).ToString()) : PresentationText.Get("Ability active")) : PresentationText.Get(row.Summary.General.ToString())),MessageHud.MessageType.TopLeft); nextNotice=Time.unscaledTime+8; }
				}
				card.Outside=row.OutOfRange;card.Far=row.BeyondLossDistance;card.Lost=row.Entry.Lost;
				card.Previous=row; card.Lifetime=lifetime; card.Marked=marked; card.PrefRevision=Settings.Revision;
				card.Name=row.Name; card.Letter=row.ModeLetter; card.Base=row.Background; card.Edge=row.Outline; card.Mark=row.MarkColor; card.Bar=row.HealthColor;
				if (card.DisplayFraction==card.Fraction && card.Fraction!=row.Fraction) card.LastPaint=Time.unscaledTime;
				card.Fraction=row.Fraction; if (fresh) card.DisplayFraction=row.Fraction;
				card.Hp=Settings.Health.Value switch { HealthFormat.Hidden=>"", HealthFormat.Percent=>row.Entry.MaxHealth>0 ? row.Fraction.ToString("P0") : "—",
					HealthFormat.Rounded=>row.Entry.MaxHealth>0 ? ShortHealth(row.Entry.Health)+"/"+ShortHealth(row.Entry.MaxHealth) : row.Health, _=>row.Health };
				var prefab=ZNetScene.instance ? ZNetScene.instance.GetPrefab(row.Summary.Prefab) : null;
				string species=prefab ? prefab.GetComponent<Character>()?.m_name ?? prefab.name : PresentationText.Get("Unknown");
				if (species.StartsWith("$") && Localization.instance!=null) species=Localization.instance.Localize(species);
				card.Species=species+" ★"+row.Summary.Stars;
				card.Mood=row.IsConstruct && !OriginRules.MachineLabel(row.Summary.Primary) ? PresentationText.Get("Construct") : row.Summary.Primary==SpecificMood.Unknown ? "—" :
					(row.Summary.LastKnown ? "~" : "")+PresentationText.Get(OriginRules.Label(row.Summary.Primary));
				card.General=row.Summary.General; card.Icon=row.IsConstruct && OriginRules.MachineLabel(row.Summary.Primary) ? "⚙" : OriginRules.MagicLabel(row.Summary.Primary) ? "◇" : null;
				if(Settings.Secondary.Value && row.Summary.Secondary!=SpecificMood.Unknown) card.Mood+=" / "+PresentationText.Get(OriginRules.Label(row.Summary.Secondary));
				card.Critical=(row.Summary.Fading || CompanionFading.Inspect(row.Id).Stage==FadingStage.Fading ? PresentationText.Get("Fading")+" " : "")
					+(MoodRules.IsHostile(row.Entry.Mood) ? PresentationText.Get("Hostile") : "");
				card.Critical=card.Critical.Trim();
				card.Status.Clear();
				card.Asleep=row.Context.Asleep;
				if (row.Summary.Stage==EpisodeStage.Normal && row.Entry.Mood!=CreatureMood.Normal) card.Status.Add("<color=#FF9B79>"+PresentationText.Get("Episode")+" · "+PresentationText.Get(row.Entry.Mood.ToString())+"</color>");
				for (int i=0;i<row.Context.Count;i++)
				{
					string s=row.Context[i]; int start=s.IndexOf('>')+1,end=s.LastIndexOf('<');
					string label=end>start ? s.Substring(start,end-start) : s;
					if (label == SummonLifetime.SustainingLabel && !string.IsNullOrEmpty(lifetime))
					{
						SummonHudStatus.AddSustain(card.Status, lifetime);
						lifetime = null; // The card retains the original value for change detection.
						continue;
					}
					if (label=="Lost" || label=="Idle" && (row.Effects.Holding || row.Effects.TaskEnds>Loyalty.Now)
						|| row.Entry.Mood!=CreatureMood.Normal && (label==row.Entry.Mood.ToString() || label.StartsWith("Disobeying") || label.StartsWith("Scared ·"))) continue;
					if (!Settings.Timers.Value && label.IndexOf(':')>=0) { int space=label.LastIndexOf(' '); if(space>0) s=s.Substring(0,start)+label.Substring(0,space)+"</color>"; }
					card.Status.Add(s);
				}
				if (row.Summary.Order==AssignedOrder.Follow && !card.Status.Contains("<color=#FFFFFF>Following</color>"))
					card.Status.Add("<color=#F7A2CA>"+PresentationText.Get("Follow")+"</color>");
				if (!string.IsNullOrEmpty(lifetime)) card.Status.Add(lifetime);
				card.Dirty=true; bindings++;
			}
			expiredCards.Clear();
			foreach (var pair in cards) if(pair.Value.Generation!=generation) expiredCards.Add(pair.Key);
			foreach (var id in expiredCards) cards.Remove(id);
		}

		private static string ShortHealth(float hp) => hp>=1000000 ? (hp/1000000).ToString("0.#")+"M" : hp>=10000 ? (hp/1000).ToString("0.#")+"k" : hp.ToString("0");
		private static float Measure(string s,GUIStyle style) { measure.text=s; return style.CalcSize(measure).x; }
		private static string Fit(string s,float width,GUIStyle style)
		{
			return FollowerLayout.FitText(s,width,text=>Measure(text,style));
		}
		private static string StatusLine(Card card,ref int i,float width,bool last)
		{
			string line="";
			int start=i, limit=Settings.Secondary.Value ? 3 : 1;
			while(i<card.Status.Count && i<start+limit)
			{
				string trial=line.Length==0 ? card.Status[i] : line+" · "+card.Status[i];
				string suffix=last && i+1<card.Status.Count ? " +"+(card.Status.Count-i-1) : "";
				if (Measure(trial+suffix,fixedEffect)>width)
				{
					if(i==start)
					{
						string raw=card.Status[i];
						int tag=raw.IndexOf('>')+1, end=raw.LastIndexOf('<');
						string plain=end>tag ? raw.Substring(tag,end-tag) : raw;
						string fitted=Fit(plain,width-Measure(suffix,fixedEffect),fixedEffect);
						line=end>tag ? raw.Substring(0,tag)+fitted+"</color>" : fitted;
						i++;
					}
					break;
				}
				line=trial;i++;
			}
			if (last && i<card.Status.Count) line+=" +"+(card.Status.Count-i);
			return line;
		}
		private static int renderedGeneration=-1, renderedSettings;
		private static Rect renderedArea;
		private static bool animatingHealth;
		private static void DrawPresentation()
		{
			if (Event.current.type!=EventType.Repaint) return;
			var area=ScreenArea();
			if (FollowerHudCanvas.Visible && renderedGeneration==generation && renderedSettings==Settings.Revision
				&& renderedArea==area && !animatingHealth) return;
			FollowerHudCanvas.Begin(area); paintingCanvas=true; animatingHealth=false;
			try
			{
				DrawScreenCards(area,false);
				renderedGeneration=generation; renderedSettings=Settings.Revision; renderedArea=area;
			}
			finally { paintingCanvas=false;FollowerHudCanvas.End(); }
		}
		private static Rect ScreenArea()
		{
			Rect safe=Screen.safeArea;
			return new Rect(safe.xMin,Screen.height-safe.yMax,safe.width,safe.height);
		}
		private static void DrawScreenCards(Rect area,bool guides)
		{
			float scale=ScreenScale(area);
			DrawCards(area,ordered,scale,Settings.Corner.Value is HudCorner.BottomLeft or HudCorner.TopLeft,
				Settings.Corner.Value is HudCorner.TopLeft or HudCorner.TopRight,false,
				guides && !Plugin.Settings.ShowFollowerHud.Value ? 0 : ordered.Count,guides);
		}
		private static float ScreenScale(Rect area)=>Mathf.Clamp(area.height/1080f,.8f,1.5f)*Settings.Scale.Value/100f;
		internal const int PreviewLimit=49; // One beyond the maximum visible count to exercise overflow.
		internal static void Preview(Rect bounds,int count)
		{
			if(bounds.width<1 || bounds.height<1) return;
			if(CompanionMenu.EditingHud) HandlePlacementDrag(bounds,previewBounds,true,bounds.Contains(Event.current.mousePosition));
			if(Event.current.type!=EventType.Repaint) return;
			if (previewHealth!=Settings.Health.Value || previewTimers!=Settings.Timers.Value)
			{
				previewHealth=Settings.Health.Value; previewTimers=Settings.Timers.Value;
				previewCards.Clear();
			}
			while (previewCards.Count<count)
			{
				int i=previewCards.Count; var palette=CompanionPalette.For((CompanionKind)(i%3));
				var c=new Card { Name=i==0 ? "Frostbound Hoarding Brutus" : "Companion "+(i+1),Species=i%2==0 ? "Lox ★7" : "Wolf ★2",
					Mood=i%2==0 ? "Irritated" : "Settled",General=i%2==0 ? Wellbeing.Unhappy : Wellbeing.Neutral, Hp=Settings.Health.Value switch { HealthFormat.Hidden=>"",HealthFormat.Percent=>"82%",HealthFormat.Exact=>"1790.4/2183.5 HP",_=>"1790/2183" },
					Critical="",Outside=i%5 is 1 or 2 or 3, Far=i%5==3, Lost=i==2, Letter="A",Marked=i%3==0, Base=palette.Dark,Edge=palette.Light,Mark=CommandStaff.CompanionMarkColor((CompanionKind)(i%3)),Bar=CompanionPalette.HealthFill(1f),Fraction=.82f,DisplayFraction=.82f };
				c.Status.Add(i%2==0 ? "<color=#89DC92>Resting"+(Settings.Timers.Value ? " 0:10" : "")+"</color>" : "Pursuing");
				c.Status.Add("<color=#F7A2CA>"+(i%2==0 ? "Holding" : "Follow")+"</color>"); previewCards.Add(c);
			}
			DrawCards(bounds,previewCards,Mathf.Min(bounds.width/740f,bounds.height/570f)*Settings.Scale.Value/100f,
				Settings.Corner.Value is HudCorner.BottomLeft or HudCorner.TopLeft,
				Settings.Corner.Value is HudCorner.TopLeft or HudCorner.TopRight,true,count,true);
		}
		private static Rect previewBounds;
		private static void DrawCards(Rect area,List<Card> list,float scale,bool left,bool top,bool preview,int count=-1,bool guides=false)
		{
			if(count<0) count=list.Count;
			if((count==0 && !guides) || scale<=0) return;
			EnsureStyles(Mathf.Max(7,Mathf.RoundToInt(Settings.FontSize.Value*scale)));
			bool detailed=Settings.Preset.Value==HudPreset.Detailed;
			float line=Mathf.Max(nameStyle.lineHeight+2, (Settings.FontSize.Value+4)*scale*Settings.Density.Value/100f);
			float h=line*(FollowerLayout.Lines(Settings.Preset.Value)+1)+2*Settings.BorderWidth.Value*scale, gap=Settings.Gap.Value*scale;
			float gutter=42*scale, column=Mathf.Min(Settings.Width.Value*scale+gutter,area.width);
			if (column<=gutter) return;
			// Reserve a footer for overflow so population changes never push the grid off screen.
			int fit=Mathf.FloorToInt((area.height-line)/(h+gap));
			if(fit<1) return;
			FollowerLayout Layout(int population)=>new FollowerLayout(population,Settings.Preset.Value,Settings.Flow.Value,Settings.Limit.Value,Settings.Threshold.Value,
				Settings.AlwaysTwo.Value,fit,Settings.Maximum.Value,area.width>=2*column+gap);
			var capacity=Layout(Settings.Maximum.Value);
			var layout=Layout(count);
			int singleColumnRows=Settings.AlwaysTwo.Value ? 0 : Math.Min(Settings.Maximum.Value,Math.Min(fit,Math.Min(Settings.Limit.Value,Settings.Threshold.Value)));
			int max=Math.Max(Math.Max(capacity.First,capacity.Second),singleColumnRows);
			float w=column-gutter, gridWidth=capacity.TwoColumns ? column*2+gap : column;
			float gridHeight=max*(h+gap)-gap+(layout.Overflow>0 ? line+gap : 0);
			int offsetX=placementPending ? draftX : Settings.PositionX.Value;
			int offsetY=placementPending ? draftY : Settings.PositionY.Value;
			float x=area.x+FollowerLayout.Position(area.width-gridWidth,area.width,offsetX,left,12*scale);
			float y=area.y+FollowerLayout.Position(area.height-gridHeight,area.height,offsetY,top,top ? area.height*.24f : 96f*scale);
			if(preview && CompanionMenu.EditingHud && placementBounds.width>0)
			{
				float travelX=placementArea.width-placementBounds.width,travelY=placementArea.height-placementBounds.height;
				if(travelX>0) x=area.x+(area.width-gridWidth)*Mathf.Clamp01((placementBounds.x-placementArea.x)/travelX);
				if(travelY>0) y=area.y+(area.height-gridHeight)*Mathf.Clamp01((placementBounds.y-placementArea.y)/travelY);
			}
			var footprint=new Rect(x,y,gridWidth,gridHeight);
			if(preview) previewBounds=footprint;
			if(guides && !preview)
			{
				placementArea=area; placementBounds=footprint;
				placementLeft=left; placementTop=top;
			}
			bool gutterOnRight=footprint.center.x<area.center.x;
			Rect Slot(bool secondary,int index)
			{
				bool right=capacity.TwoColumns && (left ? secondary : !secondary);
				int j=FollowerLayout.SlotRow(index,max,Settings.GrowDown.Value);
				return new Rect(x+(gutterOnRight ? 0 : gutter)+(right ? column+gap : 0),y+(!Settings.GrowDown.Value && layout.Overflow>0 ? line+gap : 0)+j*(h+gap),w,h);
			}
			var old=GUI.color; var contentColor=GUI.contentColor; GUI.contentColor=Color.white;
			try
			{
				for(int i=0;i<count-layout.Overflow;i++)
				{
					bool second=i>=layout.First;
					var rect=Slot(second,second ? i-layout.First : i);
					Paint(list[i],rect,line,scale,detailed,gutterOnRight);
					if (!preview && CompanionNetwork.LocalLocked) LimitBorder(rect,scale);
				}
				if(guides)
				{
					int firstSlots=Math.Max(capacity.First,layout.First);
					int secondSlots=capacity.First+capacity.Second-firstSlots;
					for(int i=0;i<firstSlots;i++) Guide(Slot(false,i),i>=layout.First);
					for(int i=0;i<secondSlots;i++) Guide(Slot(true,i),i>=layout.Second);
					Guide(footprint,false);
					if(!preview)
					{
						var slot=Slot(false,0);
						var handle=new Rect(slot.x,Slot(false,Settings.GrowDown.Value ? 0 : max-1).y,slot.width,h);
						GUI.contentColor=Color.black;
						for(int dx=-1;dx<=1;dx++) for(int dy=-1;dy<=1;dy++) if(dx!=0 || dy!=0)
							Label(new Rect(handle.x+dx,handle.y+dy,handle.width,h),"Drag HUD",modeStyle);
						GUI.contentColor=Color.yellow;
						Label(handle,"Drag HUD",modeStyle);
						GUI.contentColor=Color.white;
					}
				}
				if(layout.Overflow>0)
				{
					int hiddenDanger=0;
					for(int i=count-layout.Overflow;i<count;i++) if(list[i].Critical.Length!=0 || list[i].Lost) hiddenDanger++;
					if(overflowCount!=layout.Overflow || overflowDanger!=hiddenDanger || cachedRosterKey!=Plugin.Settings.OpenMenu.Value.MainKey)
					{ overflowCount=layout.Overflow; cachedRosterKey=Plugin.Settings.OpenMenu.Value.MainKey; rosterKey=Plugin.Settings.OpenMenu.Value.ToString(); overflowDanger=hiddenDanger; overflowText=$"+{overflowCount} more"+(hiddenDanger>0 ? $" · ! {hiddenDanger} in danger" : "")+$" · {rosterKey} roster"; }
					GUI.color=Color.white; Label(new Rect(Slot(false,0).x,Settings.GrowDown.Value ? y+max*(h+gap) : y,w,line),overflowText,nameStyle);
				}
			}
			finally { GUI.color=old; GUI.contentColor=contentColor; }
		}
		internal const string LostLabel="LOST";
		internal static readonly Color FarColor=new Color32(201,47,58,255), OutsideColor=new Color32(255,130,72,255), LostColor=new Color32(255,67,71,255);
		internal static Texture2D RangeIcon=>Prohibited();
		private static Texture2D prohibited;
		private static Texture2D Prohibited()
		{
			if(prohibited) return prohibited;
			const int size=48;
			prohibited=new Texture2D(size,size,TextureFormat.RGBA32,false) { name="Kratyr range mark",hideFlags=HideFlags.HideAndDontSave,filterMode=FilterMode.Bilinear };
			var pixels=new Color32[size*size];
			for(int y=0;y<size;y++) for(int x=0;x<size;x++)
			{
				float dx=x+.5f-size/2f,dy=y+.5f-size/2f,r=Mathf.Sqrt(dx*dx+dy*dy);
				float ring=2.6f-Mathf.Abs(r-19f), slash=Mathf.Min(19f-r,2.6f-Mathf.Abs(dx+dy)*.7071f);
				pixels[y*size+x]=new Color(1,1,1,Mathf.Clamp01(Mathf.Max(ring,slash)+.5f));
			}
			prohibited.SetPixels32(pixels);prohibited.Apply(false,true);return prohibited;
		}
		private static readonly Dictionary<int,GUIStyle> smallerHp=new();
		private static GUIStyle HealthStyleFor(int size)
		{
			if(size==healthStyle.fontSize) return healthStyle;
			if(!smallerHp.TryGetValue(size,out var style)) smallerHp[size]=style=new GUIStyle(healthStyle){fontSize=size};
			return style;
		}
		private static void Paint(Card c,Rect rect,float line,float scale,bool detailed,bool gutterOnRight)
		{
			float border=Mathf.Min(Settings.BorderWidth.Value*scale,rect.height/4);
			float pad=border+4*scale,width=Mathf.Max(1,rect.width-2*pad),icon=Settings.Icons.Value ? line : 0;
			float mark=c.Outside || c.Far || c.Lost ? line : 0;
			if(c.Dirty || c.Width!=width || c.FittedLine!=line || c.Font!=previousFontSize || c.FittedRevision!=Settings.Revision)
			{
				c.LostWidth=c.Lost ? Mathf.Ceil(Measure(LostLabel,nameStyle))+pad : 0;
				c.MoodWidth=Mathf.Min(width*.4f,Mathf.Ceil(Measure(c.Mood,healthStyle))+1);
				c.ShortMood=Fit(c.Mood,c.MoodWidth,healthStyle);
				float headerFree=Mathf.Max(0,width-icon-c.MoodWidth-pad);
				c.SpeciesWidth=detailed ? (c.Critical.Length==0 ? width : width*.55f) : Settings.Species.Value
					? Mathf.Min(headerFree*.35f,Mathf.Ceil(Measure(c.Species,healthStyle))+1) : 0;
				float nameWidth=headerFree-(!detailed && c.SpeciesWidth>0 ? c.SpeciesWidth+pad : 0);
				c.ShortName=Fit(c.Name,nameWidth,nameStyle);
				c.ShortSpecies=Fit(c.Species,c.SpeciesWidth,healthStyle);
				c.HpStyle=healthStyle;
				float maxHp=Mathf.Max(1,width-Mathf.Min(40*scale,width*.2f)-pad);
				for(int size=healthStyle.fontSize;size>6 && Measure(c.Hp,c.HpStyle)>maxHp;)
					c.HpStyle=HealthStyleFor(--size);
				c.HpWidth=c.Hp.Length==0 ? 0 : Mathf.Min(maxHp,Mathf.Ceil(Measure(c.Hp,c.HpStyle))+2);
				int i=0;
				float actionWidth=Mathf.Max(0,width-mark-c.LostWidth-(mark>0 ? pad : 0));
				string prefix="";
				if(!detailed && c.Critical.Length>0) prefix="<color=#FF998C>"+c.Critical+"</color> · ";
				c.Line1=prefix+(c.Status.Count==0 ? "—" : StatusLine(c,ref i,actionWidth-(c.Asleep ? line : 0)-Measure(prefix,fixedEffect),true));
				c.Line2=c.Critical.Length==0 ? "" : "<color=#FF998C>"+c.Critical+"</color>";
				c.FittedLine=line;c.Width=width;c.Font=previousFontSize;c.FittedRevision=Settings.Revision;c.Dirty=false;
			}
			Color background=c.Base;background.a=Settings.Opacity.Value/100f;
			Fill(rect,background);
			Fill(new Rect(rect.x,rect.y,border,rect.height),c.Edge);
			if(Settings.Border.Value==HudBorder.Frame)
			{
				Fill(new Rect(rect.xMax-border,rect.y,border,rect.height),c.Edge);
				Fill(new Rect(rect.x+border,rect.y,rect.width-2*border,border),c.Edge);
				Fill(new Rect(rect.x+border,rect.yMax-border,rect.width-2*border,border),c.Edge);
			}
			GUI.color=Color.white;
			if(c.Marked && Settings.Marks.Value) Mark(gutterOnRight ? rect.xMax+33*scale : rect.x-33*scale,rect.center.y,9*scale,c.Mark);
			if(!Plugin.Settings.SimpleFollowerHud.Value && c.Letter!=null) Label(new Rect(gutterOnRight ? rect.xMax+2*scale : rect.x-27*scale,rect.y,25*scale,rect.height),c.Letter,modeStyle);
			float x=rect.x+pad,y=rect.y+border;
			float moodX=x+width-icon-c.MoodWidth;
			float headerSpecies=!detailed ? c.SpeciesWidth : 0;
			float nameEnd=moodX-pad-headerSpecies-(headerSpecies>0 ? pad : 0);
			Label(new Rect(x,y,Mathf.Max(0,nameEnd-x),line),c.ShortName,nameStyle);
			if(headerSpecies>0) Label(new Rect(moodX-pad-headerSpecies,y,headerSpecies,line),c.ShortSpecies,healthStyle);
			Label(new Rect(moodX,y,c.MoodWidth,line),c.ShortMood,healthStyle);
			float warningX=x+width-c.LostWidth-mark;
			float actionY=y+line;
			if(mark>0)
			{
				Image(new Rect(warningX+c.LostWidth,actionY+line*.07f,line*.86f,line*.86f),Prohibited(),c.Far || c.Lost ? FarColor : OutsideColor);
				if(c.Lost)
				{
					GUI.contentColor=LostColor;
					Label(new Rect(warningX,actionY,c.LostWidth,line),LostLabel,nameStyle);
					GUI.contentColor=Color.white;
				}
			}
			if(icon>0)
			{
				if(c.Icon!=null) Label(new Rect(x+width-icon,y,icon,line),c.Icon,modeStyle);
				else
				{
					var face=new Rect(x+width-icon,y+line*.05f,icon*.9f,line*.9f);
					Image(face,TemperamentIcons.Get(TemperamentIcons.FaceGlyph(c.General)),TemperamentIcons.FaceColor(c.General));
					GUI.color=Color.white;
				}
			}
			if(detailed)
			{
				float detailY=y+2*line;
				if(c.Line2.Length>0) Label(new Rect(x,detailY,Mathf.Max(0,width-c.SpeciesWidth-pad),line),c.Line2,fixedEffect);
				Label(new Rect(x+width-c.SpeciesWidth,detailY,c.SpeciesWidth,line),c.ShortSpecies,healthStyle);
			}
			var action = new Rect(x,actionY,Mathf.Max(0,warningX-x-(mark>0 ? pad : 0)),line);
			if (c.Asleep)
			{
				var kind = c.Previous.Entry.Kind;
				Image(new Rect(action.x,action.y,line,line),TemperamentIcons.ActivityIcon(kind),TemperamentIcons.ActivityInk(kind));
				GUI.color=Color.white;
				action.xMin += line;
			}
			Label(action,c.Line1,fixedEffect);
			float footY=rect.yMax-border-line;
			var bar=new Rect(x,footY+line*.5f-2*scale,Mathf.Max(1,width-(c.HpWidth>0 ? c.HpWidth+pad : 0)),4*scale);
			Fill(bar,Track);
			float now=Time.unscaledTime;
			c.DisplayFraction=Mathf.MoveTowards(c.DisplayFraction,c.Fraction,Mathf.Max(0,now-c.LastPaint)*1.8f);
			c.LastPaint=now;
			if (paintingCanvas && c.DisplayFraction!=c.Fraction) animatingHealth=true;
			Fill(new Rect(bar.x,bar.y,bar.width*c.DisplayFraction,bar.height),c.Bar);
			if(c.HpWidth>0) Label(new Rect(x+width-c.HpWidth,footY,c.HpWidth,line),c.Hp,c.HpStyle);
		}
	}
}
