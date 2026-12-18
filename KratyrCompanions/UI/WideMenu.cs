using System;
using System.Collections.Generic;
using BepInEx;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionMenu
	{
		private static readonly Color Earth=new Color32(38,36,31,255), PanelInk=new Color32(48,45,39,255),
			Raised=new Color32(59,55,47,255), Gold=new Color32(219,180,111,255), Chosen=new Color32(96,77,50,255),
			Parchment=new Color32(241,230,204,255), Muted=new Color32(208,196,169,255);
		private static GUIStyle wideTitle,wideName,wideLabel,wideSmall,wideButton,wideSection;
		private static Tab lastScope;
		private static Vector2 playerScroll;
		private static string query="",metresText;
		private static bool fitsOnly,partyTyping,stanceOpen,releasePending,sortName;
		private static ZDOID distanceTarget,hoverId;
		private static readonly Dictionary<(ZDOID,CreatureTab),Vector2> pageScroll=new();
		private static (ZDOID,CreatureTab) shownPage;
		private static GUIStyle WideText(int size,Color color,bool bold=false,bool centered=false)
		{
			var style=new GUIStyle(labelStyle) { fontSize=size,fontStyle=bold?FontStyle.Bold:FontStyle.Normal,
				alignment=centered?TextAnchor.MiddleCenter:TextAnchor.MiddleLeft,wordWrap=false,clipping=TextClipping.Clip,
				fixedHeight=0,fixedWidth=0,padding=new RectOffset(3,3,0,0),margin=new RectOffset() };
			style.normal.textColor=color;
			return style;
		}
		private static void EnsureWide()
		{
			if (wideLabel!=null) return;
			wideTitle=WideText(24,new Color32(242,210,142,255),true,true);
			wideName=WideText(28,Parchment,true);
			wideLabel=WideText(16,Parchment);
			wideSmall=WideText(15,Muted);
			wideSection=WideText(20,Parchment,true);
			wideButton=WideText(16,Parchment,true,true);
		}
		private static bool WideButton(Rect r,string text,bool active=false,bool enabled=true,string tip=null)
		{
			bool hot=r.Contains(Event.current.mousePosition) && GUI.enabled && enabled;
			FillChronicle(r,active?Chosen:hot?Raised:PanelInk);
			if (active || hot) CompanionPalette.Outline(r,Gold);
			if (active) FillChronicle(new Rect(r.x,r.yMax-3,r.width,3),Gold);
			bool pressed=enabled && GUI.Button(r,GUIContent.none,GUIStyle.none);
			var tint=GUI.color;
			if (!enabled) GUI.color=Muted;
			BookText(r,text,wideButton,tip);
			GUI.color=tint;
			return pressed;
		}
		private static void ResetWide()
		{
			pageScroll.Clear();
			shownPage=default;
			query="";
			partyTyping=releasePending=stanceOpen=fitsOnly=sortName=false;
			distanceTarget=hoverId=ZDOID.None;
			metresText=null;
			lastScope=tab==Tab.Player || tab==Tab.Settings ? Tab.Following : tab;
			playerScroll=savedPartyScroll=Vector2.zero;
		}
		private static void RememberScroll()
		{
			if (shownPage.Item1!=ZDOID.None) pageScroll[shownPage]=detailScroll;
		}
		private static void RestoreScroll()
		{
			if (!Wide || selectedRosterId==ZDOID.None) return;
			var key=(selectedRosterId,creatureTab);
			if (key==shownPage) return;
			shownPage=key;
			pageScroll.TryGetValue(key,out detailScroll);
		}
		private static bool GuardEdit()
		{
			if (!CapturesRenameInput && trainingDraftTotal==0 && trainingRequest==0 && specialDraft==CreatureTraining.AllocatePoints &&
				!mountPending && (!ShowsPlayer || !AbilityUi.HasSubclassDraft)) return false;
			Status="Finish or cancel the current edit before navigating.";
			return true;
		}
		private static bool HandleWideInput()
		{
			var keys=UnityInput.Current;
			bool back=keys.GetKeyDown(KeyCode.Escape)||keys.GetKeyDown(KeyCode.JoystickButton1);
			if (partyTyping)
			{
				if (!back) return false;
				partyTyping=false;
				clearPartyFocus=true;
				queuedAction=null;
				return true;
			}
			if (!back)
			{
				if (bookFocus && !ShowsPlayer && !ShowsSettings && details!=null && (keys.GetKeyDown(KeyCode.JoystickButton4)||keys.GetKeyDown(KeyCode.JoystickButton5)))
				{
					ChooseBookPage(MenuCycle.Book(BookOrder(details),creatureTab,keys.GetKeyDown(KeyCode.JoystickButton4)?-1:1,ShowTemperament(details)));
					return true;
				}
				return false;
			}
			if (dragRecruit!=ZDOID.None) { dragRecruit=ZDOID.None; releaseDrag=true; return true; }
			if (showPartyOrders||planning||stanceOpen||releasePending)
			{
				showPartyOrders=planning=stanceOpen=releasePending=false;
				staying.Clear();
				return true;
			}
			if (transferConfirmation.Borrower!=0 || abandonConfirmation!=ZDOID.None || specialDraft!=CreatureTraining.AllocatePoints)
			{
				transferConfirmation=default; abandonConfirmation=ZDOID.None; specialDraft=CreatureTraining.AllocatePoints;
				return true;
			}
			if (ShowsSettings) { SelectRosterPage(previousRosterTab); return true; }
			if (bookFocus && !ShowsPlayer) {bookFocus=false; return true;}
			if (GuardEdit()) return true;
			if (keys.GetKeyDown(KeyCode.JoystickButton1)) {Close();return true;}
			return false;
		}
		private static bool clearPartyFocus,releaseDrag;
		private static void DrawWideMenu()
		{
			EnsureWide();
			bool colors=ShowsSettings && choosingFollowerColor;
			bool interactive=GUI.enabled;
			if (colors)
			{
				GUI.enabled=false;
				if (Event.current.type==EventType.ScrollWheel) Event.current.Use();
			}
			bookHint=null;
			if (releaseDrag) { GUIUtility.hotControl=0; releaseDrag=false; }
			if (clearPartyFocus) { GUI.FocusControl(null); clearPartyFocus=false; }
			FillChronicle(new Rect(1,1,1638,948),Earth);
			var header=new Rect(16,16,1608,48);
			bool sub=ShowsSettings||compendiumOpen;
			if (WideButton(new Rect(16,22,122,36),sub?"Back":"Settings"))
				queuedAction=()=>{ if(compendiumOpen) GuideBack(); else SelectRosterPage(ShowsSettings?previousRosterTab:Tab.Settings); };
			if (compendiumOpen) DrawGuideNavigation(header,122);
			else if (!sub)
			{
				if (Plugin.Settings.ShowCompendium.Value && WideButton(new Rect(146,22,156,36),"Compendium"))
					queuedAction=()=>{if(!GuardEdit()) OpenGuide(null);};
				if (!ShowsPlayer || !AbilityUi.ClassesPage)
				{
					DrawHeaderCurrency(new Rect(1110,23,102,34),1,SoulEssence.Dust);
					DrawHeaderCurrency(new Rect(1214,23,104,34),0,SoulEssence.LocalWallet(Player.m_localPlayer).Balance);
				}
				if (WideButton(new Rect(1328,22,116,36),"Party",!ShowsPlayer) && ShowsPlayer) queuedAction=()=>SelectRosterPage(lastScope);
				if (WideButton(new Rect(1452,22,116,36),"Player",ShowsPlayer) && !ShowsPlayer) queuedAction=()=>SelectRosterPage(Tab.Player);
			}
			string title=compendiumOpen?"Kratyr Compendium":ShowsSettings?"Kratyr Settings":"Kratyr Companions";
			TitleFrill.Draw(header.center,145,400,1100);
			GUI.Label(new Rect(660,16,320,48),title,wideTitle);
			if (WideButton(new Rect(1580,22,44,36),"\u00d7")) queuedAction=()=>{if(!GuardEdit()) Close();};
			if (sub || ShowsPlayer)
			{
				bool bookmarks=compendiumOpen&&showBookmarks;
				if (bookmarks && Event.current.type==EventType.MouseDown && !BookmarkPanel.Contains(Event.current.mousePosition) && Event.current.mousePosition.y>64)
				{ queuedAction=()=>showBookmarks=false; Event.current.Use(); }
				bool enabled=GUI.enabled;
				GUI.enabled=enabled&&!bookmarks;
				GUILayout.BeginArea(new Rect(16,72,1608,862));
				if (compendiumOpen) DrawCompendium(1640);
				else if (ShowsSettings) DrawPresentationSettings();
				else
				{
					GUILayout.BeginVertical(GUILayout.Height(824));
					DrawPlayerPage();
					GUILayout.EndVertical();
				}
				GUILayout.EndArea();
				GUI.enabled=enabled;
				if (bookmarks) DrawBookmarks();
				if (ShowsPlayer && !compendiumOpen && !string.IsNullOrEmpty(Status))
					BookText(new Rect(16,900,1608,34),Status,wideLabel,Status);
			}
			else
			{
				DrawWideRail();
				if (!DrawDockedInventory())
				{
					DrawWideList();
					DrawQuickActions();
				}
				var page=new Rect(594,200,1030,734);
				FillChronicle(page,PanelInk);
				if (bookFocus) CompanionPalette.Outline(page,Gold);
				GUILayout.BeginArea(page);
				DrawCreaturePage();
				GUILayout.EndArea();
			}
			if (!sub && !ShowsPlayer)
			{
				WardenCargoUi.DrawDrag(new Rect(594,200,1030,734));
				if (creatureTab==CreatureTab.Modifications) ConstructPage.DrawDraggedPart();
				DrawHeldGear();
			}
			if (colors)
			{
				GUI.enabled=interactive;
				DrawFollowerColors();
				return;
			}
			DrawBookHint();
			GUI.DragWindow(new Rect(550,16,540,48));
		}
		private static void RevealPartyMember(ZDOID id)
		{
			for (int i=0;i<partyCards.Count;i++) if (partyCards[i].Entry.Id==id) { partyPage=i/8; break; }
		}
		private static void DrawWideRail()
		{
			using var timing=PerformanceTrace.Measure("Party rail");
			var e=Event.current;
			int pages=MenuMetrics.Pages(partyCards.Count,usage.FollowerLimit);
			partyPage=Mathf.Clamp(partyPage,0,pages-1);
			if (pages>1)
			{
				if(WideButton(new Rect(1306,72,40,32),"<")) partyPage=(partyPage+pages-1)%pages;
				GUI.Label(new Rect(1350,72,76,32),$"{partyPage+1}/{pages}",wideSmall);
				if(WideButton(new Rect(1430,72,40,32),">")) partyPage=(partyPage+1)%pages;
			}
			if(WideButton(new Rect(1480,72,144,32),"Orders",showPartyOrders))
				queuedAction=()=>{showPartyOrders=!showPartyOrders; planning=stanceOpen=false;};
			if (!haveUsage)
			{
				GUI.Label(new Rect(16,72,1100,32),"Waiting for host party...",wideLabel);
				if (displayedParty==null) return;
			}
			else
				BookText(new Rect(16,72,850,32),partySummary,wideLabel,partySummary);
			var bar=new Rect(16,178,1608,10);
			long scale=usage.Budget<0 ? Math.Max(5,usage.Spent) : Math.Max(usage.Spent,usage.Budget);
			FillChronicle(bar,Raised);
			for (int i=0;i<8;i++)
			{
				int index=partyPage*8+i;
				var r=new Rect(16+i*202,108,194,64);
				if (index>=partyCards.Count)
				{
					if ((usage.FollowerLimit<0||index<usage.FollowerLimit) && WideButton(r,"+ Nearby",tip:"Check available creatures and their costs"))
						queuedAction=()=>SelectRosterPage(Tab.Nearby);
					continue;
				}
				var card=partyCards[index];
				var item=card.Entry;
				if (r.Contains(e.mousePosition))
				{
					hoverId=item.Id;
					if (haveUsage && e.rawType==EventType.MouseUp && dragRecruit!=ZDOID.None && CanStay(item.Id))
					{
						var row=roster.Find(x=>x.Id==dragRecruit);
						if (row.Creature && CanPlan(row.Creature)) queuedAction=()=>{if(GuardEdit())return; PickPartyRow(row); planning=true; staying.Add(item.Id);};
					}
				}
				if (GUI.Button(r,GUIContent.none,GUIStyle.none)) queuedAction=()=>SelectPartyMember(item.Id);
				if (e.type!=EventType.Repaint) continue;
				bool active=item.Id==selectedRosterId||item.Id==hoverId;
				FillChronicle(r,active?Chosen:PanelInk);
				var accent=creaturePageStyles[card.Portrait.Branch].Accent;
				FillChronicle(new Rect(r.x,r.y,3,64),accent);
				HallPortrait(new Rect(r.x+7,r.y+6,48,48),card.Portrait,card.Portrait.Branch);
				BookText(new Rect(r.x+59,r.y+2,132,22),card.Label,wideLabel,card.Label);
				BookText(new Rect(r.x+59,r.y+24,132,20),card.Price,wideSmall);
				BookText(new Rect(r.x+59,r.y+42,132,17),card.Condition,wideSmall);
				if (card.Health>=0) FillChronicle(new Rect(r.x+5,r.yMax-4,184*card.Health,3),accent);
				if(active) CompanionPalette.Outline(r,Gold);
			}
			if(e.rawType==EventType.MouseUp) dragRecruit=ZDOID.None;
			long running=0;
			foreach (var card in partyCards)
			{
				float left=bar.x+bar.width*MenuMetrics.Meter(running,scale);
				running+=Math.Max(0,card.Entry.Units);
				float right=bar.x+bar.width*MenuMetrics.Meter(running,scale);
				var span=new Rect(left,bar.y,Math.Max(0,right-left),10);
				bool hot=span.Contains(e.mousePosition);
				if(hot) hoverId=card.Entry.Id;
				FillChronicle(span,hot||selectedRosterId==card.Entry.Id||hoverId==card.Entry.Id?Gold:creaturePageStyles[card.Portrait.Branch].Accent);
				FillChronicle(new Rect(left,bar.y,1,10),Earth);
				if (hot) BookText(new Rect(875,72,420,32),card.Label+"  "+card.Price,wideLabel);
				if(GUI.Button(span,GUIContent.none,GUIStyle.none)) queuedAction=()=>SelectPartyMember(card.Entry.Id);
			}
			float start=bar.x+bar.width*MenuMetrics.Meter(usage.Spent,scale);
			if (usage.Budget!=0 && start<bar.xMax && GUI.Button(new Rect(start,bar.y,bar.xMax-start,10),GUIContent.none,GUIStyle.none))
				queuedAction=()=>SelectRosterPage(Tab.Nearby);
			long interval=Math.Max(5,((scale+399)/400)*5);
			for(long tick=interval;tick<scale;tick+=interval)
				FillChronicle(new Rect(bar.x+bar.width*MenuMetrics.Meter(tick,scale),bar.y,1,4),Earth);
			var candidate=hoverId==ZDOID.None?selectedRosterId:hoverId;
			if (haveUsage && !usage.PendingRank && rowMeta.TryGetValue(candidate,out var meta) && meta.Available && meta.Units>=0)
			{
				long total=usage.Spent+meta.Units;
				float end=bar.x+bar.width*MenuMetrics.Meter(total,scale);
				for(float x=start;x<end;x+=6) FillChronicle(new Rect(x,bar.y,Math.Min(3,end-x),10),Gold);
				string projection=$"Projected {Amount(total)}/{(usage.Budget<0?"Unlimited":Amount(usage.Budget))}";
				if (usage.Budget>=0 && total>usage.Budget) projection+=$"   Need {Amount(total-usage.Budget)} more";
				if (Rules.Full(usage.Followers,usage.FollowerLimit)) projection+="   Body limit";
				BookText(new Rect(875,72,420,32),projection,wideLabel);
			}
			hoverId=ZDOID.None;
		}
	}
}
