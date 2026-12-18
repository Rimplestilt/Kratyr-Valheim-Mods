using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionMenu
	{
		private const float BookGap = 3f, BookRow = 25f;
		private static readonly HashSet<string> openBookSections = new();
		private static readonly Texture2D[] bookIcons = new Texture2D[8];
		private static GUIStyle bookLeft, bookRight, bookStrong, bookTip;
		private static string bookHint;
		private static float bookScroll;
		private static readonly GUIContent bookMeasure = new();

		private static void PrepareBook()
		{
			bookLeft = new GUIStyle(labelStyle) { fontSize=14, alignment=TextAnchor.MiddleLeft, fixedHeight=0,
				clipping=TextClipping.Clip, richText=true, wordWrap=false, padding=new RectOffset(6,6,0,0), margin=new RectOffset() };
			bookRight = new GUIStyle(bookLeft) { alignment=TextAnchor.MiddleRight };
			bookStrong = new GUIStyle(bookRight) { fontStyle=FontStyle.Bold, fontSize=15 };
			bookTip = new GUIStyle(bookLeft) { wordWrap=true, padding=new RectOffset(9,9,6,6) };
			// Transparent pixel masks in channel order. Shared by all four themes.
			string[] masks = {
				"000,380,7C0,FE0,7F0,3E0,1F0,338,61C,C0E,806,000",
				"003,007,00F,01F,03E,07C,4F8,2F0,1C0,380,640,C00",
				"007,03F,0FE,0FE,0FC,078,0C0,180,300,600,C00,800",
				"020,030,070,0F2,1FE,3FE,7FF,7AF,72F,327,18E,078",
				"040,060,070,272,3FA,7FF,7FE,FF6,F66,646,30C,1F8",
				"020,124,0A8,622,324,1F8,324,622,0A8,124,020,000",
				"020,070,070,0F8,0F8,1FC,3FE,37E,33E,1FC,0F8,000",
				"03E,07C,0F8,1F0,3E0,7FE,0FC,0F8,070,0E0,0C0,080"
			};
			int[] colors = {0xBC986A,0xC3CDD7,0xD7BA87,0xC5A4F2,0xF58A42,0x7AD5FA,0x92C958,0xF4D45B};
			for (int i=0;i<8;i++)
			{
				var tex = new Texture2D(12,12,TextureFormat.RGBA32,false) { filterMode=FilterMode.Point, hideFlags=HideFlags.HideAndDontSave };
				int rgb=colors[i];
				var color=new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,255);
				var rows=masks[i].Split(',');
				for (int y=0;y<12;y++)
				{
					int bits=Convert.ToInt32(rows[y],16);
					for (int x=0;x<12;x++) tex.SetPixel(x,11-y,(bits & (1<<(11-x)))!=0 ? (Color)color : Color.clear);
				}
				tex.Apply(false,true);
				bookIcons[i]=tex;
				rosterTextures.Add(tex);
			}
		}

		private static Rect BookLine(float height=BookRow)
		{
			var rect=GUILayoutUtility.GetRect(0f,height,SliderWidth);
			GUILayout.Space(BookGap);
			return rect;
		}

		private static void BookText(Rect area,string text,GUIStyle style,string tip=null)
		{
			if (Event.current.type!=EventType.Repaint || string.IsNullOrEmpty(text)) return;
			var content=bookMeasure;
			content.text=text;
			int size=style.fontSize;
			int minimum=Wide ? 15 : 11;
			while (style.fontSize>minimum && style.CalcSize(content).x>area.width) style.fontSize--;
			if (area.Contains(Event.current.mousePosition) && (tip!=null || style.CalcSize(content).x>area.width)) bookHint=tip ?? text;
			GUI.Label(area,content,style);
			style.fontSize=size;
		}

		private static void BookHeading(string text, CreaturePageStyle theme,string tip=null)
		{
			GUILayout.Space(Wide?8:BookGap);
			var rect=BookLine(Wide?30:27);
			CompanionPalette.Fill(rect,theme.Base);
			CompanionPalette.Fill(new Rect(rect.x,rect.y,3,rect.height),theme.Accent);
			if(Wide)
			{
				rect.xMin+=6;
				BookText(rect,text,wideStrong,tip);
				GUILayout.Space(4);
			}
			else BookText(rect,text,theme.Caption,tip);
		}

		private static void BookRows(BookSection section,CreaturePageStyle theme)
		{
			foreach (string note in section.Notes) GUILayout.Label(note,theme.Note,SliderWidth);
			float width=Wide?MenuMetrics.BookWidth:window.width*(targeted ? 1f : .61f);
			int columns=width<490 ? 1 : width>=710 && section.Rows.Count>=6 ? 3 : 2;
			for (int start=0;start<section.Rows.Count;start+=columns)
			{
				var row=BookLine();
				if (Event.current.type!=EventType.Repaint) continue;
				for (int i=0;i<columns && start+i<section.Rows.Count;i++)
				{
					var stat=section.Rows[start+i];
					var cell=GridCell(row,i,columns);
					CompanionPalette.Fill(cell,theme.Tile);
					bookMeasure.text=stat.Value;
					float split=Mathf.Clamp(bookRight.CalcSize(bookMeasure).x+2,cell.width*.27f,cell.width*.52f);
					BookText(new Rect(cell.x,cell.y,cell.width-split,cell.height),stat.Label,bookLeft);
					BookText(new Rect(cell.xMax-split,cell.y,split,cell.height),stat.Value,bookRight);
				}
			}
		}

		private static void BookFold(BookSection section,CreaturePageStyle theme,string path="")
		{
			if (!section.Any) return;
			string key=path+"/"+section.Title;
			bool open=openBookSections.Contains(key);
			var rect=BookLine(28);
			if (GUI.Button(rect,GUIContent.none,open ? theme.Selected : theme.Button))
				queuedAction=()=>{ if (open) openBookSections.Remove(key); else openBookSections.Add(key); };
			BookText(rect,(open ? "−   " : "+   ")+section.Title,theme.Caption);
			if (!open) return;
			BookRows(section,theme);
			if (section.Children.Count==0) return;
			using (new GUILayout.HorizontalScope())
			{
				GUILayout.Space(10);
				using (new GUILayout.VerticalScope(SliderWidth))
					for (int i=0;i<section.Children.Count;i++) BookFold(section.Children[i],theme,key+i);
			}
		}

		private static void BookTypes(GUIContent[] values,CreaturePageStyle theme)
		{
			for (int line=0;line<2;line++)
			{
				bool compact = window.width*(targeted ? 1f : .61f)<670;
				var rect=BookLine(compact ? 46 : 34);
				if (Event.current.type!=EventType.Repaint) continue;
				for (int i=0;i<4;i++)
				{
					var cell=GridCell(rect,i,4);
					int k=line*4+i;
					bool hover=cell.Contains(Event.current.mousePosition);
					CompanionPalette.Fill(cell,hover ? theme.Base : theme.Tile);
					GUI.DrawTexture(new Rect(cell.x+5,cell.y+8,18,18),bookIcons[k]);
					if (compact)
					{
						BookText(new Rect(cell.x+21,cell.y,cell.width-21,22),CreatureBookStats.Types[k],bookLeft);
						BookText(new Rect(cell.x,cell.y+20,cell.width,24),values[k].text,bookStrong);
						if (hover) bookHint=values[k].tooltip;
						continue;
					}
					float width=(cell.width-23)*.51f;
					BookText(new Rect(cell.x+23,cell.y,width,cell.height),CreatureBookStats.Types[k],bookLeft);
					BookText(new Rect(cell.x+23+width,cell.y,cell.width-width-23,cell.height),values[k].text,bookStrong);
					if (hover) bookHint=values[k].tooltip;
				}
			}
		}

		private static void AttackLine(CreaturePageStyle theme,string name,string before,string added,string total,bool heading=false)
		{
			var r=BookLine();
			CompanionPalette.Fill(r,heading ? theme.Base : theme.Tile);
			float col=r.width*.20f;
			BookText(new Rect(r.x,r.y,r.width-3*col,r.height),name,bookLeft);
			BookText(new Rect(r.xMax-3*col,r.y,col,r.height),before,bookRight);
			BookText(new Rect(r.xMax-2*col,r.y,col,r.height),added,bookRight);
			BookText(new Rect(r.xMax-col,r.y,col,r.height),total,bookStrong);
		}

		private static void DrawBook(CreatureBookStats book,CreaturePageStyle theme)
		{
			if (book==null) return;
			var bar=BookLine(29);
			CompanionPalette.Fill(bar,theme.Inset);
			if (book.Fraction>0)
			{
				var fill=new Rect(bar.x+2,bar.y+2,(bar.width-4)*book.Fraction,bar.height-4);
				var health=CompanionPalette.HealthFill(book.Fraction);
				// Keep the full-strength health color below the cream labels.
				CompanionPalette.Fill(fill,Color.Lerp(health,Color.black,.47f));
				CompanionPalette.Fill(new Rect(fill.x,fill.yMax-3,fill.width,3),health);
			}
			BookText(bar,"Health",theme.Caption);
			BookText(bar,book.HealthText,bookStrong);
			BookRows(book.Summary,theme);
			AttackLine(theme,"Estimated per hit","Pre-Kratyr","Kratyr","Final",true);
			if (book.Attacks.Count==0) GUILayout.Label("No damaging attack data available",theme.Note);
			foreach (var hit in book.Attacks) AttackLine(theme,hit.Name,hit.Base,hit.Added,hit.Final);
			BookHeading("Damage Resistances",theme);
			BookTypes(book.Defense,theme);
			if (book.HasOutgoing)
			{
				BookHeading("Outgoing Damage Bonuses",theme);
				BookTypes(book.Outgoing,theme);
			}
			if (book.Final.Any) { BookHeading(book.Final.Title,theme); BookRows(book.Final,theme); }
			BookFold(book.Health,theme);
			BookFold(book.Damage,theme);
			BookFold(book.Full,theme);
			BookFold(book.Bonuses,theme);
			BookFold(book.Handler,theme);
			BookFold(book.Training,theme);
			BookFold(book.Parts,theme);
		}

		private static Rect HintRect(Vector2 mouse, float width, float height, Rect bounds, TooltipPosition position)
		{
			const float margin=8;
			float right=Mathf.Max(margin,bounds.width-width-margin);
			float bottom=Mathf.Max(margin,bounds.height-height-margin);
			if (position==TooltipPosition.BottomLeft) return new Rect(margin,bottom,width,height);
			float below=mouse.y+32, above=mouse.y-height-18;
			bool preferAbove=position==TooltipPosition.Above;
			if (below>bottom && above>=margin) preferAbove=true;
			if (above<margin && below<=bottom) preferAbove=false;
			return new Rect(Mathf.Clamp(mouse.x-width/2,margin,right),
				Mathf.Clamp(preferAbove ? above : below,margin,bottom),width,height);
		}

		// Docked inventories draw outside GUILayout.Window. Queue their hover and draw
		// the text once inside the window, after its scroll views and equipment rows.
		private static ItemDrop.ItemData bookItemHint, cachedHintItem;
		private static string cachedItemText;
		private static float refreshItemHint;
		internal static void BookItemHint(ItemDrop.ItemData item)
		{
			if (item != null && Event.current.type == EventType.Repaint) bookItemHint = item;
		}

		private static void DrawBookHint()
		{
			if (Event.current.type!=EventType.Repaint || Plugin.Settings.Presentation.Enabled.Value && !Plugin.Settings.Presentation.Tips.Value) return;
			if (bookItemHint != null)
			{
				if (cachedHintItem != bookItemHint || Time.unscaledTime >= refreshItemHint)
				{
					cachedItemText = ConstructWorkbench.ItemTooltipText(bookItemHint);
					cachedHintItem = bookItemHint;
					refreshItemHint = Time.unscaledTime + .5f;
				}
				bookHint = cachedItemText;
			}
			else { cachedHintItem = null; cachedItemText = null; }
			if (string.IsNullOrEmpty(bookHint)) return;
			var mouse=Event.current.mousePosition;
			var content=bookMeasure;
			content.text=bookHint;
			float width=Mathf.Min(Mathf.Min(330,window.width-16),bookTip.CalcSize(content).x+4);
			float height=bookTip.CalcHeight(content,width);
			if (height>window.height-16)
			{
				width=Mathf.Min(window.width-16,width*1.7f);
				height=Mathf.Min(window.height-16,bookTip.CalcHeight(content,width));
			}
			var rect=HintRect(mouse,width,height,window,Plugin.Settings.Presentation.Placement.Value);
			CompanionPalette.Fill(rect,new Color32(18,20,23,252));
			GUI.Label(rect,content,bookTip);
		}
	}
}
