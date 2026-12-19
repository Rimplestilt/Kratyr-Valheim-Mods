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
		private static GUIStyle wideTitle,wideName,wideLabel,wideSmall,wideButton,wideSection,wideSlot,wideSlotInk;
		private static GUIStyle wideStrong,wideMeta,wideNumber,wideHint,wideGold,wideRight,wideWarning,wideTimerRed;
		private static Rect BookPanel=>new Rect(MenuMetrics.BookX,200,MenuMetrics.BookWidth,MenuMetrics.BookHeight);
		private static readonly Color[] partyColors={
			new Color32(202,163,255,255),new Color32(144,212,155,255),
			new Color32(244,151,123,255),new Color32(134,199,243,255),new Color32(242,204,119,255)
		};
		private static readonly Color Sea=new Color32(116,213,206,255), Honey=new Color32(255,201,109,255),
			Dusk=new Color32(31,30,28,255), Lilac=new Color32(207,169,245,255);

		private static void Trim(Rect rect,Color ink,int size)
		{
			if(Event.current.type!=EventType.Repaint) return;
			for(int i=0;i<4;i++)
			{
				bool left=(i&1)==0, top=i<2;
				FillChronicle(new Rect(left?rect.x:rect.xMax-size,top?rect.y:rect.yMax-2,size,2),ink);
				FillChronicle(new Rect(left?rect.x:rect.xMax-2,top?rect.y:rect.yMax-size,2,size),ink);
			}
		}
		private static void PartyPortraitFrame(Rect r,HallSnapshot image,int branch,bool selected)
		{
			if(Event.current.type!=EventType.Repaint) return;
			var accent=partyColors[branch];
			bool large=r.width>100;
			float inset=large?21:4;
			FillChronicle(r,Dusk);
			var edge=selected?Honey:accent;
			CompanionPalette.Outline(r,Color.Lerp(Dusk,edge,.52f));
			if(large)
			{
				for(int i=0;i<12;i++)
				{
					float d=5+i*5;
					FillChronicle(new Rect(r.x+d,r.y+d,r.width-2*d,r.height-2*d),Color.Lerp(Dusk,accent,.07f+i*.016f));
				}
				CompanionPalette.Outline(new Rect(r.x+8,r.y+8,r.width-16,r.height-16),Color.Lerp(Dusk,edge,.32f));
			}
			else FillChronicle(new Rect(r.x+1,r.y+1,r.width-2,r.height-2),Color.Lerp(Dusk,accent,.15f));
			HallIcon(new Rect(r.x+inset,r.y+inset,r.width-2*inset,r.height-2*inset),image,branch);
			if(large || selected) Trim(r,edge,large?19:7);
			if(large)
			{
				var seal=new Rect(r.xMax-39,r.yMax-39,35,35);
				FillChronicle(seal,Dusk);
				CompanionPalette.Outline(seal,accent);
				GUI.DrawTexture(new Rect(seal.x+4,seal.y+4,27,27),TemperamentIcons.Get(classGlyphs[branch]));
			}
		}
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
			wideSlot=WideText(14,Parchment,true,true);
			wideSlotInk=WideText(14,Earth,true,true);
			wideStrong=WideText(17,Parchment,true);
			wideGold=WideText(15,Honey,true);
			wideTimerRed=WideText(14,new Color32(255,87,87,255),true);
			wideMeta=WideText(15,Sea,true);
			wideWarning=WideText(15,new Color32(255,142,114,255),true);
			wideNumber=WideText(16,Honey,true,true);
			wideHint=WideText(15,Muted,false,true);
			wideRight=WideText(15,Parchment);
			wideRight.alignment=TextAnchor.MiddleRight;
		}
		private static bool WideButton(Rect r,string text,bool active=false,bool enabled=true,string tip=null)
		{
			bool hot=r.Contains(Event.current.mousePosition) && GUI.enabled && enabled;
			FillChronicle(r,!enabled?Dusk:active?Chosen:hot?Color.Lerp(Raised,Gold,.16f):Raised);
			if(enabled && !active && !hot) CompanionPalette.Outline(r,CompanionPalette.Divider);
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
			if (transferConfirmation.Borrower==0 && specialDraft==CreatureTraining.AllocatePoints && overviewOptions && creatureTab==CreatureTab.Overview && !ShowsPlayer && !ShowsSettings && !compendiumOpen && !CapturesRenameInput)
			{
				overviewOptions=false;
				detailScroll=Vector2.zero;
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
			FillChronicle(new Rect(0,0,1640,950),Earth);
			CompanionPalette.Outline(new Rect(2,2,1636,946),CompanionPalette.Divider);
			Trim(new Rect(2,2,1636,946),Gold,38);
			FillChronicle(new Rect(16,52,1608,1),CompanionPalette.Divider);
			var header=new Rect(16,12,1608,30);
			float titleRight=1100f;
			bool sub=ShowsSettings||compendiumOpen;
			if (WideButton(new Rect(16,12,122,30),compendiumOpen?"Back  (Esc)":sub?"Back":"Settings"))
				queuedAction=()=>{ if(compendiumOpen) GuideBack(); else SelectRosterPage(ShowsSettings?previousRosterTab:Tab.Settings); };
			if (compendiumOpen) DrawGuideNavigation(header,122);
			else if (!sub)
			{
				if (Plugin.Settings.ShowCompendium.Value && WideButton(new Rect(146,12,164,30),"     Compendium"))
					queuedAction=()=>{if(!GuardEdit()) OpenGuide(null);};
				if (Plugin.Settings.ShowCompendium.Value) InkIcon(new Rect(157,17,20,20),TemperamentIcons.Get(TemperamentIcons.Glyph.Book),Gold);
				float essenceLeft=DrawHeaderCurrency(1316,header.center.y,0,SoulEssence.LocalWallet(Player.m_localPlayer).Balance);
				titleRight=DrawHeaderCurrency(essenceLeft-8,header.center.y,1,SoulEssence.Dust)-10;
				if (WideButton(new Rect(1328,12,116,30),"Party",!ShowsPlayer) && ShowsPlayer) queuedAction=()=>SelectRosterPage(lastScope);
				if (WideButton(new Rect(1452,12,116,30),"Player",ShowsPlayer) && !ShowsPlayer) queuedAction=()=>SelectRosterPage(Tab.Player);
			}
			string title=compendiumOpen?"Kratyr Compendium":ShowsSettings?"Kratyr Settings":"Kratyr Companions";
			var titleCenter=header.center;
			titleCenter.x=Mathf.Min(titleCenter.x,titleRight-160);
			TitleFrill.Draw(titleCenter,145,400,titleRight);
			GUI.Label(new Rect(titleCenter.x-160,9,320,36),title,wideTitle);
			if (WideButton(new Rect(1580,12,44,30),"\u00d7")) queuedAction=()=>{if(!GuardEdit()) Close();};
			if (sub || ShowsPlayer)
			{
				bool bookmarks=compendiumOpen&&showBookmarks;
				if (bookmarks && Event.current.type==EventType.MouseDown && !BookmarkPanel.Contains(Event.current.mousePosition) && Event.current.mousePosition.y>52)
				{ queuedAction=()=>showBookmarks=false; Event.current.Use(); }
				bool enabled=GUI.enabled;
				GUI.enabled=enabled&&!bookmarks;
				GUILayout.BeginArea(new Rect(16,56,1608,878));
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
				var page=BookPanel;
				FillChronicle(page,PanelInk);
				if (bookFocus) CompanionPalette.Outline(page,Gold);
				GUILayout.BeginArea(page);
				DrawCreaturePage();
				GUILayout.EndArea();
			}
			if (!sub && !ShowsPlayer)
			{
				WardenCargoUi.DrawDragInWindow(window.size);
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
		private static readonly string[] slotLabels=SlotLabels();
		private static string[] SlotLabels()
		{
			var labels=new string[80];
			for(int i=0;i<labels.Length;i++) labels[i]=(i+1).ToString();
			return labels;
		}
		private static void DrawWideRail()
		{
			using var timing=PerformanceTrace.Measure("Party rail");
			var e=Event.current;
			if(WideButton(new Rect(1480,56,144,32),"Orders",showPartyOrders))
				queuedAction=()=>{showPartyOrders=!showPartyOrders; planning=stanceOpen=false;};
			if (!haveUsage)
			{
				GUI.Label(new Rect(16,56,1100,32),"Waiting for host party...",wideLabel);
				if (displayedParty==null) return;
			}
			else
			{
				bool over=usage.Locked;
				BookText(new Rect(16,56,196,32),partySummary,wideGold,"Each numbered slot is one command point.");
				BookText(new Rect(216,56,331,32),partyBalance,over?wideWarning:wideMeta);
				BookText(new Rect(550,56,148,32),partyActive,wideLabel,"Active followers have a separate creature limit.");
				BookText(new Rect(702,56,169,32),partyClaims,wideSmall);
			}
			var bar=new Rect(16,170,1608,18);
			bool pending=usage.PendingRank;
			long scale=MenuMetrics.RailUnits(usage.Budget,usage.Spent,partyCards.Count,pending);
			if (scale<=0)
			{
				GUI.Label(new Rect(16,92,1608,64),pending?"Waiting for ranks...":"No command slots available",wideLabel);
				if(e.rawType==EventType.MouseUp) dragRecruit=ZDOID.None;
				hoverId=ZDOID.None;
				return;
			}
			float X(long units)=>bar.x+bar.width*MenuMetrics.Meter(units,scale);
			FillChronicle(bar,Raised);
			long running=0;
			foreach (var card in partyCards)
			{
				float left=X(running);
				running+=pending ? MenuMetrics.Point : Math.Max(0,card.Entry.Units);
				float right=X(running);
				float gap=Math.Min(3,(right-left)*.04f);
				var r=new Rect(left+gap,92,right-left-2*gap,75);
				if (r.width<=0) continue;
				var item=card.Entry;
				if (new Rect(left,92,right-left,96).Contains(e.mousePosition))
				{
					hoverId=item.Id;
					if (haveUsage && e.rawType==EventType.MouseUp && dragRecruit!=ZDOID.None && CanStay(item.Id))
					{
						var row=roster.Find(x=>x.Id==dragRecruit);
						if (row.Creature && CanPlan(row.Creature)) queuedAction=()=>{if(GuardEdit())return; PickPartyRow(row); planning=true; staying.Add(item.Id);};
					}
				}
				if (GUI.Button(new Rect(left,92,right-left,96),GUIContent.none,GUIStyle.none)) queuedAction=()=>SelectPartyMember(item.Id);
				if (e.type!=EventType.Repaint) continue;
				bool active=item.Id==selectedRosterId||item.Id==hoverId;
				var accent=partyColors[card.Portrait.Branch];
				FillChronicle(r,Color.Lerp(PanelInk,accent,active?.23f:.095f));
				FillChronicle(new Rect(r.x,r.y,3,r.height),accent);
				FillChronicle(new Rect(left,bar.y,right-left,bar.height),active?Gold:accent);
				var timer=item.Summon?SummonLifetime.View(item.Id):default;
				if (r.width>=112)
				{
					float icon=r.width>=174?46:36;
					float contentX=r.x+Math.Max(0,(r.width-240)/2);
					PartyPortraitFrame(new Rect(contentX+6,r.y+(70-icon)/2,icon,icon),card.Portrait,card.Portrait.Branch,active);
					float x=contentX+icon+11, width=r.xMax-x-3;
					bool full=r.width>=174;
					BookText(new Rect(x,r.y+8+(full||timer.Managed?0:5),width,21),card.Label,wideLabel,card.Label);
					BookText(new Rect(x,r.y+8+(full||timer.Managed?19:28),width,18),full?card.Price:card.Cost,wideGold);
					if (timer.Managed) BookText(new Rect(x,r.y+44,width,18),timer.Countdown,timer.RedTimer?wideTimerRed:wideGold,timer.Label);
					else if (full) BookText(new Rect(x,r.y+44,width,18),card.Condition,wideSmall);
				}
				else if(r.width>=24)
				{
					float icon=Math.Min(34,r.width-4);
					PartyPortraitFrame(new Rect(r.center.x-icon/2,r.y+(timer.Managed?0:10),icon,icon),card.Portrait,card.Portrait.Branch,active);
					if(r.width>=44) BookText(new Rect(r.x,r.y+(timer.Managed?31:44),r.width,18),card.Cost,wideSlot);
					if(timer.Managed) BookText(new Rect(r.x+2,r.y+47,r.width-2,17),timer.Countdown,timer.RedTimer?wideTimerRed:wideSlot,timer.Label);
				}
				if (card.Health>=0 && r.width>8) FillChronicle(new Rect(r.x+3,r.yMax-4,(r.width-6)*card.Health,3),CompanionPalette.HealthFill(card.Health));
				if(active) { CompanionPalette.Outline(r,Gold); Trim(r,Honey,9); }
				if (usage.Locked) FollowerHud.LimitBorder(r,1f);
				if(hoverId==item.Id) BookText(new Rect(875,56,595,32),card.Label+"   "+card.Price+"   "+card.Condition,wideLabel);
			}
			if(e.rawType==EventType.MouseUp) dragRecruit=ZDOID.None;
			float start=pending?bar.xMax:X(usage.Spent);
			if (start<bar.xMax)
			{
				var free=new Rect(start,92,bar.xMax-start,96);
				FillChronicle(new Rect(start,92,free.width,75),PanelInk);
				if(GUI.Button(free,GUIContent.none,GUIStyle.none)) queuedAction=()=>SelectRosterPage(Tab.Nearby);
				if(free.Contains(e.mousePosition)) bookHint="Browse nearby creatures";
			}
			if(!pending && usage.Locked)
			{
				float limit=X(usage.Budget);
				var over=new Color32(195,75,60,255);
				FillChronicle(new Rect(limit,bar.y,bar.xMax-limit,bar.height),over);
				FillChronicle(new Rect(limit,92,2,96),over);
			}
			var candidate=hoverId==ZDOID.None?selectedRosterId:hoverId;
			if (haveUsage && !usage.PendingRank && rowMeta.TryGetValue(candidate,out var meta) && meta.Available && meta.Units>=0)
			{
				long total=usage.Spent+meta.Units;
				float end=X(total);
				for(float x=start;x<end;x+=6) FillChronicle(new Rect(x,bar.y,Math.Min(3,end-x),5),Gold);
				string projection=$"Projected {Amount(total)}/{(usage.Budget<0?"Unlimited":Amount(usage.Budget))}";
				if (CommandCosts.Over(total,usage.Budget)) projection+="   Orders lock";
				if (Rules.Full(usage.Followers,usage.FollowerLimit)) projection+="   Body limit";
				BookText(new Rect(875,56,420,32),projection,wideLabel);
			}
			if (!pending && e.type==EventType.Repaint)
			{
				long step=MenuMetrics.RailStep(scale);
				for(long unit=0;unit<scale;unit+=step)
				{
					float x=X(unit),w=X(unit+step)-x;
					if(unit>0) FillChronicle(new Rect(x-1,bar.y,2,bar.height),Earth);
					bool empty=unit>=usage.Spent;
					if(!empty && unit>0 && unit<usage.Spent)
						FillChronicle(new Rect(x-1,92,2,6),Earth);
					if(empty)
					{
						if(unit>0) FillChronicle(new Rect(x-2,92,4,75),Earth);
						if(w>=24)
						{
							var cell=new Rect(x+3,92,w-6,75);
							bool hot=cell.Contains(e.mousePosition);
							CompanionPalette.Outline(cell,hot?Gold:CompanionPalette.Divider);
							GUI.Label(cell,"+",hot?wideNumber:wideHint);
						}
					}
					else if(x<start && start<x+w && x+w-start>=24)
						GUI.Label(new Rect(start,92,x+w-start,75),"+",wideButton);
					if(step==MenuMetrics.Point && w>=30 && unit+step<=scale && usage.Budget>=0)
						GUI.Label(new Rect(x,bar.y,w,bar.height),slotLabels[unit/MenuMetrics.Point],empty?wideSlot:wideSlotInk);
				}
			}
			hoverId=ZDOID.None;
		}
	}
}
