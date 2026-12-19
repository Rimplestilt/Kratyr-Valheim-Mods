using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionMenu
	{
		private struct RowMeta
		{
			internal string Name,Info,Price,Distance,Health;
			internal float Fraction;
			internal long Units;
			internal bool Available;
			internal HallSnapshot Portrait;
		}
		private static readonly Dictionary<ZDOID,RowMeta> rowMeta=new();
		private static void FilterPartyRows()
		{
			rowMeta.Clear();
			int count=0;
			for(int i=0;i<roster.Count;i++)
			{
				var row=roster[i];
				if (rowMeta.ContainsKey(row.Id)) continue;
				var d=GameAccess.Data(row.Creature);
				int prefab=d?.GetPrefab()??row.Prefab;
				long units=haveUsage && d!=null ? DisplayQuote(d) : hostQuotes.TryGetValue(row.Id,out long quoted)?quoted:-1;
				string name=row.Creature ? row.Creature.GetHoverName() : row.Name;
				if(query.Length>0 && name.IndexOf(query,StringComparison.OrdinalIgnoreCase)<0) continue;
				bool available=row.Eligible && d!=null && !row.Lost && !CompanionFading.Blocking(d) && !d.GetBool(ZDOVars.s_dead) && d.GetLong(ZDOVars.s_user)==0 &&
					!CompanionNetwork.HasPendingCommand(row.Id) && !RecallNetwork.TargetBusy(row.Id);
				bool fits=haveUsage && available && usage.Fits(units);
				if (fitsOnly && tab==Tab.Nearby && !fits) continue;
				bool summon=row.Kind==CompanionKind.Summon;
				string reason=row.Lost ? "Lost" : !row.Creature || d==null ? "Out of range" :
					CompanionFading.Blocking(d) ? "Fading" : row.Holding ? "Holding" :
					tab==Tab.Nearby ? !available ? row.Group==Group.Followers?"Already following":row.Group==Group.Others?"Check ownership":"Unavailable" :
					fits?"Fits party":!haveUsage||units<0?"Pending":Rules.Full(usage.Followers,usage.FollowerLimit)?"Body limit":"Would lock orders" :
					summon ? SummonGroups[(int)row.SummonGroup] : tab==Tab.Claimed ? "Owned" : "Following";
				float hp=row.Creature?row.Creature.GetHealth():-1;
				int stars=d==null ? row.Stars : CompanionNetwork.StarsOf(d);
				rowMeta.Add(row.Id,new RowMeta { Name=name, Units=units, Available=available,
					Info=reason, Distance=row.Creature?$"{Mathf.Sqrt(row.Distance):0} m":"",
					Health=hp<0?"Unknown":$"{hp:0} HP", Fraction=hp<0?-1:Mathf.Clamp01(hp/Math.Max(1,row.Creature.GetMaxHealth())),
					Portrait=PartyPortrait(prefab,summon),
					Price=(stars<0 ? "" : stars+"\u2605    ")+(units<0 ? "Pending" : Amount(units)+" pt") });
				roster[count++]=row;
			}
			if (count<roster.Count) roster.RemoveRange(count,roster.Count-count);
		}
		private static Rect WithSummonTimer(Rect area,ZDOID id)
		{
			if (Event.current.type!=EventType.Repaint) return area;
			var timer=SummonLifetime.View(id);
			if (!timer.Managed) return area;
			float width=Math.Min(76,area.width);
			BookText(new Rect(area.xMax-width,area.y,width,area.height),timer.Countdown,timer.RedTimer?wideTimerRed:wideGold,timer.Label);
			area.width=Math.Max(0,area.width-width);
			return area;
		}
		private static bool IsPartyMember(ZDOID id)
		{
			foreach (var card in partyCards) if (card.Entry.Id==id) return true;
			return false;
		}
		private static void DrawWideList()
		{
			using var timing=PerformanceTrace.Measure("Party visible rows");
			var e=Event.current;
			var tabs=new Rect(16,200,MenuMetrics.ListWidth,36);
			for(int i=0;i<3;i++)
			{
				var scope=PartyTabs[i];
				if(WideButton(GridCell(tabs,i,3),Tabs[i].text,MainTab(tab)==scope) && tab!=scope)
					queuedAction=()=>SelectRosterPage(scope);
			}
			var field=new Rect(16,242,346,34);
			GUI.SetNextControlName("RosterSearch");
			bool finishSearch=GUI.GetNameOfFocusedControl()=="RosterSearch" && e.type==EventType.KeyDown && (e.keyCode==KeyCode.Return || e.keyCode==KeyCode.KeypadEnter);
			string input=GUI.TextField(field,query,48);
			if (finishSearch) { partyTyping=false; clearPartyFocus=true; if(e.type!=EventType.Used) e.Use(); }
			if (input!=query && !GuardEdit()) {query=input; rosterScroll=Vector2.zero; nextRosterRefresh=0;}
			if (query.Length==0 && GUI.GetNameOfFocusedControl()!="RosterSearch") GUI.Label(field," Search creatures",wideSmall);
			if (e.rawType==EventType.MouseDown) partyTyping=field.Contains(e.mousePosition);
			if (WideButton(new Rect(370,242,168,34),sortName?"Sort by name":"Sort by distance"))
				queuedAction=()=>{sortName=!sortName; nextRosterRefresh=0;};
			var filter=new Rect(546,242,180,34);
			if (tab==Tab.Nearby)
			{
				if (WideButton(filter,"Fits party",fitsOnly)) queuedAction=()=>{if(!GuardEdit()){fitsOnly=!fitsOnly;nextRosterRefresh=0;}};
			}
			else if (tab==Tab.Claimed || tab==Tab.Summons)
			{
				if (WideButton(filter,tab==Tab.Summons?"Show owned":"Your summons",tab==Tab.Summons))
					queuedAction=()=>SelectRosterPage(tab==Tab.Claimed?Tab.Summons:Tab.Claimed);
			}
			else GUI.Label(filter,roster.Count==1?"1 follower":roster.Count+" followers",wideHint);
			var view=new Rect(16,MenuMetrics.ListTop,MenuMetrics.ListWidth,MenuMetrics.ListHeight);
			FillChronicle(view,PanelInk);
			if (showPartyOrders || planning || stanceOpen)
			{
				GUILayout.BeginArea(new Rect(26,292,690,320));
				if (GUILayout.Button("Back to list",buttonStyle)) queuedAction=()=>{showPartyOrders=planning=stanceOpen=false;};
				if (showPartyOrders) DrawFollowerOrders();
				else if (stanceOpen && details!=null)
				{
					var d=details;
					DrawCombatGrid((r,name,command,mode)=>CommandCell(r,name,command,d.InRange && d.Allowed &&
						d.State.CanControl(d.Actor) && CompanionNetwork.CanOrderFollowerCombat,buttonStyle,"Choose stance"),34);
				}
				else if (planning && selected && GameAccess.Data(selected) is ZDO data)
				{
					previewScroll=GUILayout.BeginScrollView(previewScroll,Grow);
					DrawStayPreview(DisplayQuote(data));
					GUILayout.EndScrollView();
				}
				GUILayout.EndArea();
				return;
			}
			if(roster.Count==0)
			{
				GUI.Label(new Rect(32,294,520,36),!haveUsage?"Refreshing roster...":"No matching creatures.",wideLabel);
				if (WideButton(new Rect(32,344,220,36),tab==Tab.Nearby?"Reset filters":"Show Nearby")) queuedAction=()=>{query="";fitsOnly=false;SelectRosterPage(Tab.Nearby);};
				return;
			}
			bool inside=view.Contains(e.mousePosition);
			rosterScroll=GUI.BeginScrollView(view,rosterScroll,new Rect(0,0,view.width-22,Math.Max(view.height,roster.Count*MenuMetrics.Row)),false,false);
			try
			{
				int start=Mathf.Max(0,(int)(rosterScroll.y/MenuMetrics.Row));
				for(int i=start;i<Math.Min(roster.Count,start+MenuMetrics.VisibleRows+1);i++)
				{
					var row=roster[i];
					if(!rowMeta.TryGetValue(row.Id,out var meta)) continue;
					var r=new Rect(0,i*MenuMetrics.Row,view.width-22,MenuMetrics.Row-2);
					bool active=selectedRosterId==row.Id;
					if (inside && r.Contains(e.mousePosition))
					{
						hoverId=row.Id;
						if (e.type==EventType.MouseDown && e.button==0) dragRecruit=row.Id;
					}
					if (GUI.Button(r,GUIContent.none,GUIStyle.none)) queuedAction=()=>PickPartyRow(row);
					if (e.type!=EventType.Repaint) continue;
					var accent=partyColors[(int)row.Kind];
					bool hover=inside && r.Contains(e.mousePosition);
					FillChronicle(r,active?Chosen:hover?Raised:Color.Lerp(PanelInk,accent,i%2==0?.055f:.025f));
					FillChronicle(new Rect(0,r.y,3,r.height),active?Honey:accent);
					if(active) CompanionPalette.Outline(r,Gold);
					PartyPortraitFrame(new Rect(10,r.y+5,44,44),meta.Portrait,(int)row.Kind,active);
					if (usage.Locked && (tab==Tab.Following || IsPartyMember(row.Id))) FollowerHud.LimitBorder(r,1f);
					var nameRect=new Rect(65,r.y+3,302,24);
					BookText(row.Kind==CompanionKind.Summon?WithSummonTimer(nameRect,row.Id):nameRect,meta.Name,wideStrong,meta.Name);
					BookText(new Rect(65,r.y+27,155,22),meta.Info,row.Holding?wideGold:meta.Available?wideMeta:wideSmall);

					BookText(new Rect(368,r.y+13,78,25),meta.Distance,wideHint);
					BookText(new Rect(453,r.y+5,112,24),meta.Health,wideHint);
					if(meta.Fraction>=0)
					{
						FillChronicle(new Rect(453,r.y+34,112,5),Dusk);
						FillChronicle(new Rect(453,r.y+34,112*meta.Fraction,5),CompanionPalette.HealthFill(meta.Fraction));
					}
					BookText(new Rect(573,r.y+13,110,25),meta.Price,wideNumber);
				}
			}
			finally { GUI.EndScrollView(); }
		}
		private static void DrawQuickActions()
		{
			var panel=new Rect(16,MenuMetrics.SelectionTop,MenuMetrics.ListWidth,302);
			FillChronicle(panel,PanelInk);
			CompanionPalette.Outline(panel,CompanionPalette.Divider);
			var d=details;
			var data=GameAccess.Data(selected);
			if(d==null || data==null || data.m_uid!=selectedRosterId || !rowMeta.TryGetValue(selectedRosterId,out var meta))
			{
				BookText(new Rect(28,660,536,36),selectedRosterId==ZDOID.None?"Select a companion":"Move closer for live actions",wideSection);
				return;
			}
			var accent=partyColors[(int)d.Kind];
			FillChronicle(new Rect(17,633,708,192),Color.Lerp(PanelInk,accent,.07f));
			FillChronicle(new Rect(17,633,708,3),accent);
			PartyPortraitFrame(new Rect(30,646,172,172),meta.Portrait,(int)d.Kind,true);
			if (usage.Locked && IsPartyMember(selectedRosterId)) FollowerHud.LimitBorder(new Rect(30,646,172,172),1f);
			var controls=new OverviewControls(d.State,d.Actor,d.Mood,d.Allowed,d.InRange,CompanionNetwork.ClaimingAllowed,
				Plugin.Settings.UnclaimedFollow.Value,Plugin.Settings.Claiming.Value,CompanionNetwork.CanOrderFollowerCombat);
			long units=meta.Units;
			bool mounted=data.GetLong(ZDOVars.s_user)!=0;
			bool guestRide=mounted && controls.Following && CompanionNetwork.GuestCanStayMounted(data,d.Actor);
			bool pending=d.State.AwaitingSlot || CompanionNetwork.HasPendingCommand(data.m_uid) || RecallNetwork.TargetBusy(data.m_uid);
			string reason=d.State.Lost?"Lost":CompanionFading.Blocking(data)?"Fading":pending?"Waiting for command or staff":mounted&&!guestRide?"Dismount first":
				!d.InRange?$"Move within {d.CommandRange:0} m":!d.Allowed?"No permission":
				!controls.Following && !controls.CanFollow?"Check ownership and mood":!haveUsage||units<0||usage.PendingRank?"Price pending":
				controls.Following?"":Rules.Full(usage.Followers,usage.FollowerLimit)?"Active follower limit reached":
				"";
			bool willLock=!controls.Following && reason.Length==0 && CommandCosts.Over(usage.Spent+units,usage.Budget);
			long basis=usage.Quote(data.GetPrefab(),0);
			string breakdown=!haveUsage||units<0?"Waiting for host":units<basis?Amount(units)+" points (host quote)":$"{Amount(basis)} base + {Amount(units-basis)} stars = {Amount(units)} points";
			BookText(new Rect(218,644,345,26),classes[(int)d.Kind],wideGold);
			BookText(new Rect(565,644,143,26),meta.Price,wideRight,breakdown);
			var nameRect=new Rect(218,669,490,36);
			BookText(d.State.IsSummon?WithSummonTimer(nameRect,data.m_uid):nameRect,d.Name,wideName,d.Name);
			BookText(new Rect(218,706,370,24),d.Movement,wideMeta);
			BookText(new Rect(589,706,119,24),d.Distance,wideRight);
			FillChronicle(new Rect(221,737,484,6),Dusk);
			FillChronicle(new Rect(221,737,484*Mathf.Clamp01(d.HealthFraction),6),CompanionPalette.HealthFill(d.HealthFraction));
			BookText(new Rect(218,748,235,24),d.Stats,wideStrong);
			BookText(new Rect(457,748,251,24),d.Ownership,wideRight);
			string line=reason.Length>0?reason:willLock?"Adding locks orders and riding":!string.IsNullOrEmpty(Status)?Status:d.Training;
			bool swap=!controls.Following && controls.CanFollow && CanPlan(selected) && !usage.Fits(units);
			BookText(new Rect(218,782,swap?338:490,26),line,willLock?wideWarning:reason.Length>0?wideGold:wideSmall,line);
			if(swap && WideButton(new Rect(565,779,143,34),planning?"Close plan":"Plan swap",planning))
				queuedAction=()=>{if(GuardEdit()) return; planning=!planning; showPartyOrders=stanceOpen=false;};
			var primary=new Rect(30,832,682,40);
			bool claim=!d.State.IsSummon && (!controls.Owner || d.State.Community) && controls.CanClaim;
			int count=claim?5:4;
			bool safe=!pending&&!mounted&&!d.State.Lost&&!CompanionFading.Blocking(data);
			if(WideButton(GridCell(primary,0,count),controls.Following?"Stop following":willLock?"Add over limit":controls.BorrowOnFollow?"Borrow and follow":"Add to party",
				false,controls.Following?(safe || guestRide && !pending && !d.State.Lost && !CompanionFading.Blocking(data))&&controls.Control:reason.Length==0,reason) && !GuardEdit())
				QueueCommand(controls.Following?Command.Wander:Command.Follow);
			if(claim && WideButton(GridCell(primary,4,count),"Claim",false,
				safe && haveUsage && !Rules.Full(usage.Claims,usage.ClaimLimit)) && !GuardEdit()) QueueCommand(Command.Claim);
			bool resume=LeadershipAbilities.Holding(data,d.Actor);
			bool hold=safe&&controls.Control&&CompanionAbilities.LocalRank(CompanionAbility.Hold)>0&&CompanionNetwork.CanUseAbilities;
			if(WideButton(GridCell(primary,1,count),resume?"Release hold":"Hold",resume,hold &&
				LeadershipAbilities.BlockOrder(GameAccess.Data(Player.m_localPlayer),data,CompanionAbility.Hold,resume)==null))
				queuedAction=()=>LeadershipAbilities.RequestOrder(CompanionAbility.Hold,data.m_uid,resume);
			if(WideButton(GridCell(primary,2,count),"Stance",stanceOpen,safe&&controls.Combat))
				queuedAction=()=>{stanceOpen=!stanceOpen;planning=showPartyOrders=false;};
			bool managing=overviewOptions && creatureTab==CreatureTab.Overview;
			if(!d.Wild && WideButton(GridCell(primary,3,count),managing?"Overview":"Manage",managing))
				queuedAction=()=>
				{
					if(GuardEdit()) return;
					planning=showPartyOrders=stanceOpen=false;
					ChooseBookPage(CreatureTab.Overview);
					overviewOptions=!managing;
					detailScroll=Vector2.zero;
				};
			DrawQuickDistance(d,safe&&controls.Control);
		}
		private static void DrawQuickDistance(Inspection d,bool allowed)
		{
			if(!CompanionNetwork.TryBounds(out var bounds)||!bounds.Enabled)
			{GUI.Label(new Rect(28,882,536,40),"Follow distance unavailable",wideSmall);return;}
			int actual=bounds.Effective(d.State.DistanceCm);
			if(distanceTarget!=selectedRosterId) { distanceTarget=selectedRosterId; metresText=null; draggingDistance=false; }
			if(!draggingDistance) sliderCm=actual;
			GUI.Label(new Rect(28,882,151,40),"Follow distance (m)",wideSmall);
			var slider=new Rect(190,894,220,20);
			var e=Event.current;
			bool previous=GUI.enabled;
			GUI.enabled=previous&&allowed;
			if(GUI.enabled&&e.type==EventType.MouseDown&&slider.Contains(e.mousePosition)) draggingDistance=true;
			float value=GUI.HorizontalSlider(slider,sliderCm,bounds.Min,bounds.Max);
			if(draggingDistance) sliderCm=bounds.Clamp(Mathf.RoundToInt(value/10)*10);
			if(draggingDistance&&e.rawType==EventType.MouseUp)
			{
				draggingDistance=false;
				if(GUI.enabled&&sliderCm!=actual) QueueCommand(Command.SetDistance,sliderCm);
			}
			var input=new Rect(424,884,60,34);
			GUI.SetNextControlName("FollowMetres");
			if(GUI.enabled&&e.rawType==EventType.MouseDown&&input.Contains(e.mousePosition)) partyTyping=true;
			bool focused=GUI.GetNameOfFocusedControl()=="FollowMetres";
			if(!focused||metresText==null) metresText=(sliderCm/100f).ToString("0.##");
			bool commit=focused && GUI.enabled && e.type==EventType.KeyDown && (e.keyCode==KeyCode.Return||e.keyCode==KeyCode.KeypadEnter);
			metresText=GUI.TextField(input,metresText,6);
			if (commit)
			{
				if (float.TryParse(metresText,out var metres) && TamedStatRules.Finite(metres))
					QueueCommand(Command.SetDistance,bounds.Clamp(Mathf.RoundToInt(Mathf.Clamp(metres,bounds.Min/100f,bounds.Max/100f)*100)));
				clearPartyFocus=true;
				partyTyping=false;
				if(e.type!=EventType.Used) e.Use();
			}
			if(WideButton(new Rect(492,884,52,34),"-1",false,actual>bounds.Min)) QueueCommand(Command.SetDistance,bounds.Clamp(actual-100));
			if(WideButton(new Rect(550,884,52,34),"+1",false,actual<bounds.Max)) QueueCommand(Command.SetDistance,bounds.Clamp(actual+100));
			if(WideButton(new Rect(608,884,104,34),"Default",false,d.State.DistanceCm!=0)) QueueCommand(Command.SetDistance,0);
			GUI.enabled=previous;
		}
	}
}
