using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionMenu
	{
		private struct RowMeta
		{
			internal string Name,Info,Price;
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
					fits?"Fits party":!haveUsage||units<0?"Pending":Rules.Full(usage.Followers,usage.FollowerLimit)?"Body limit":"Insufficient points" :
					summon ? SummonGroups[(int)row.SummonGroup] : tab==Tab.Claimed ? "Owned" : "Following";
				string status=row.Creature ? $"{Mathf.Sqrt(row.Distance):0} m   {row.Creature.GetHealth():0} HP" : "HP unknown";
				int stars=d==null ? row.Stars : CompanionNetwork.StarsOf(d);
				rowMeta.Add(row.Id,new RowMeta { Name=name, Units=units, Available=available,
					Info=reason+"   "+status, Portrait=PartyPortrait(prefab,summon),
					Price=(stars<0 ? "" : stars+"\u2605    ")+(units<0 ? "Pending" : Amount(units)+" pt") });
				roster[count++]=row;
			}
			if (count<roster.Count) roster.RemoveRange(count,roster.Count-count);
		}
		private static void DrawWideList()
		{
			using var timing=PerformanceTrace.Measure("Party visible rows");
			var e=Event.current;
			var tabs=new Rect(16,200,560,36);
			for(int i=0;i<3;i++)
			{
				var scope=PartyTabs[i];
				if(WideButton(GridCell(tabs,i,3),Tabs[i].text,MainTab(tab)==scope) && tab!=scope)
					queuedAction=()=>SelectRosterPage(scope);
			}
			var field=new Rect(16,240,235,32);
			GUI.SetNextControlName("RosterSearch");
			bool finishSearch=GUI.GetNameOfFocusedControl()=="RosterSearch" && e.type==EventType.KeyDown && (e.keyCode==KeyCode.Return || e.keyCode==KeyCode.KeypadEnter);
			string input=GUI.TextField(field,query,48);
			if (finishSearch) { partyTyping=false; clearPartyFocus=true; if(e.type!=EventType.Used) e.Use(); }
			if (input!=query && !GuardEdit()) {query=input; rosterScroll=Vector2.zero;}
			if (query.Length==0 && GUI.GetNameOfFocusedControl()!="RosterSearch") GUI.Label(field," Search creatures",wideSmall);
			if (e.rawType==EventType.MouseDown) partyTyping=field.Contains(e.mousePosition);
			if (WideButton(new Rect(257,240,100,32),sortName?"Name":"Distance"))
				queuedAction=()=>{sortName=!sortName; nextRosterRefresh=0;};
			var filter=new Rect(363,240,213,32);
			if (tab==Tab.Nearby)
			{
				if (WideButton(filter,"Fits party",fitsOnly)) queuedAction=()=>{if(!GuardEdit()){fitsOnly=!fitsOnly;nextRosterRefresh=0;}};
			}
			else if (tab==Tab.Claimed || tab==Tab.Summons)
			{
				if (WideButton(filter,tab==Tab.Summons?"Show owned":"Your summons",tab==Tab.Summons))
					queuedAction=()=>SelectRosterPage(tab==Tab.Claimed?Tab.Summons:Tab.Claimed);
			}
			else if (WideButton(filter,"Nearby")) queuedAction=()=>SelectRosterPage(Tab.Nearby);
			var view=new Rect(16,276,560,360);
			FillChronicle(view,PanelInk);
			if (showPartyOrders || planning || stanceOpen)
			{
				GUILayout.BeginArea(new Rect(26,282,540,345));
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
				if (WideButton(new Rect(32,344,220,36),"Show Nearby")) queuedAction=()=>{query="";fitsOnly=false;SelectRosterPage(Tab.Nearby);};
				return;
			}
			bool inside=view.Contains(e.mousePosition);
			rosterScroll=GUI.BeginScrollView(view,rosterScroll,new Rect(0,0,536,Math.Max(360,roster.Count*45)),false,true);
			try
			{
				int start=Mathf.Max(0,(int)(rosterScroll.y/45));
				for(int i=start;i<Math.Min(roster.Count,start+9);i++)
				{
					var row=roster[i];
					if(!rowMeta.TryGetValue(row.Id,out var meta)) continue;
					var r=new Rect(0,i*45,536,44);
					bool active=selectedRosterId==row.Id;
					if (inside && r.Contains(e.mousePosition))
					{
						hoverId=row.Id;
						if (e.type==EventType.MouseDown && e.button==0) dragRecruit=row.Id;
					}
					if (GUI.Button(r,GUIContent.none,GUIStyle.none)) queuedAction=()=>PickPartyRow(row);
					if (e.type!=EventType.Repaint) continue;
					FillChronicle(r,active?Chosen:i%2==0?PanelInk:Raised);
					if(active) CompanionPalette.Outline(r,Gold);
					HallPortrait(new Rect(6,r.y+6,32,32),meta.Portrait,(int)row.Kind);
					BookText(new Rect(46,r.y,340,22),meta.Name,wideLabel,meta.Name);
					BookText(new Rect(390,r.y,144,22),meta.Price,wideSmall);
					BookText(new Rect(46,r.y+21,353,21),meta.Info,wideSmall);
					if(row.Kind==CompanionKind.Summon) BookText(new Rect(400,r.y+21,135,21),SummonLifetime.View(row.Id).Label,wideSmall);
				}
			}
			finally { GUI.EndScrollView(); }
		}
		private static void DrawQuickActions()
		{
			FillChronicle(new Rect(16,648,560,286),PanelInk);
			var d=details;
			var data=GameAccess.Data(selected);
			if(d==null || data==null || data.m_uid!=selectedRosterId || !rowMeta.TryGetValue(selectedRosterId,out var meta))
			{
				BookText(new Rect(28,660,536,36),selectedRosterId==ZDOID.None?"Select a companion":"Move closer for live actions",wideSection);
				return;
			}
			HallPortrait(new Rect(28,660,128,128),meta.Portrait,(int)d.Kind);
			var controls=new OverviewControls(d.State,d.Actor,d.Mood,d.Allowed,d.InRange,CompanionNetwork.ClaimingAllowed,
				Plugin.Settings.UnclaimedFollow.Value,Plugin.Settings.Claiming.Value,CompanionNetwork.CanOrderFollowerCombat);
			long units=meta.Units;
			bool mounted=data.GetLong(ZDOVars.s_user)!=0;
			bool pending=d.State.AwaitingSlot || CompanionNetwork.HasPendingCommand(data.m_uid) || RecallNetwork.TargetBusy(data.m_uid);
			string reason=d.State.Lost?"Lost":CompanionFading.Blocking(data)?"Fading":pending?"Waiting for command or staff":mounted?"Dismount first":
				!d.InRange?$"Move within {d.CommandRange:0} m":!d.Allowed?"No permission":
				!controls.Following && !controls.CanFollow?"Check ownership and mood":!haveUsage||units<0||usage.PendingRank?"Price pending":
				controls.Following?"":Rules.Full(usage.Followers,usage.FollowerLimit)?"Active follower limit reached":
				!usage.Fits(units)?$"Need {Amount(usage.Spent+units-usage.Budget)} more points":"";
			long basis=usage.Quote(data.GetPrefab(),0);
			string breakdown=!haveUsage||units<0?"Waiting for host":units<basis?Amount(units)+" points (host quote)":$"{Amount(basis)} base + {Amount(units-basis)} stars = {Amount(units)} points";
			BookText(new Rect(168,660,396,34),d.Name,wideName,d.Name);
			BookText(new Rect(168,695,396,21),classes[(int)d.Kind]+"   "+meta.Price,wideLabel,breakdown);
			BookText(new Rect(168,717,396,21),d.Ownership+"   "+d.Movement,wideSmall);
			BookText(new Rect(168,739,396,21),d.Stats+"   "+d.Distance,wideSmall);
			BookText(new Rect(168,762,396,25),reason.Length>0?reason:!string.IsNullOrEmpty(Status)?Status:breakdown,wideSmall);
			var primary=new Rect(28,796,536,36);
			bool safe=!pending&&!mounted&&!d.State.Lost&&!CompanionFading.Blocking(data);
			if(WideButton(GridCell(primary,0,2),controls.Following?"Stop following":controls.BorrowOnFollow?"Borrow and follow":"Add to party",
				false,controls.Following?safe&&controls.Control:reason.Length==0,reason) && !GuardEdit())
				QueueCommand(controls.Following?Command.Wander:Command.Follow);
			if(!d.State.IsSummon && WideButton(GridCell(primary,1,2),controls.Owner?releasePending?"Confirm release":"Release claim":"Claim",
				releasePending,controls.CanClaim&&safe&&(controls.Owner||haveUsage&&!Rules.Full(usage.Claims,usage.ClaimLimit))) && !GuardEdit())
			{
				if (controls.Owner && !releasePending) releasePending=true;
				else {releasePending=false; QueueCommand(controls.Owner?Command.Release:Command.Claim);}
			}
			var secondary=new Rect(28,838,536,36);
			bool resume=LeadershipAbilities.Holding(data,d.Actor);
			bool hold=safe&&controls.Control&&CompanionAbilities.LocalRank(CompanionAbility.Hold)>0&&CompanionNetwork.CanUseAbilities;
			if(WideButton(GridCell(secondary,0,3),resume?"Release hold":"Hold",resume,hold &&
				LeadershipAbilities.BlockOrder(GameAccess.Data(Player.m_localPlayer),data,CompanionAbility.Hold,resume)==null))
				queuedAction=()=>LeadershipAbilities.RequestOrder(CompanionAbility.Hold,data.m_uid,resume);
			if(WideButton(GridCell(secondary,1,3),"Stance",stanceOpen,safe&&controls.Combat))
				queuedAction=()=>{stanceOpen=!stanceOpen;planning=showPartyOrders=false;};
			bool swap=!controls.Following&&CanPlan(selected)&&!usage.Fits(units);
			if(WideButton(GridCell(secondary,2,3),swap?"Plan swap":"More",planning))
				queuedAction=()=>{ if(GuardEdit())return; planning=swap&&!planning; showPartyOrders=stanceOpen=false;
					if(!swap){ChooseBookPage(CreatureTab.Overview);overviewOptions=true;detailScroll=Vector2.zero;} };
			DrawQuickDistance(d,safe&&controls.Control);
		}
		private static void DrawQuickDistance(Inspection d,bool allowed)
		{
			if(!CompanionNetwork.TryBounds(out var bounds)||!bounds.Enabled)
			{GUI.Label(new Rect(28,882,536,40),"Follow distance unavailable",wideSmall);return;}
			int actual=bounds.Effective(d.State.DistanceCm);
			if(distanceTarget!=selectedRosterId) { distanceTarget=selectedRosterId; metresText=null; draggingDistance=false; }
			if(!draggingDistance) sliderCm=actual;
			GUI.Label(new Rect(28,882,104,40),"Distance (m)",wideSmall);
			var slider=new Rect(134,894,135,20);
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
			var input=new Rect(276,884,60,34);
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
			if(WideButton(new Rect(344,884,52,34),"-1",false,actual>bounds.Min)) QueueCommand(Command.SetDistance,bounds.Clamp(actual-100));
			if(WideButton(new Rect(402,884,52,34),"+1",false,actual<bounds.Max)) QueueCommand(Command.SetDistance,bounds.Clamp(actual+100));
			if(WideButton(new Rect(460,884,104,34),"Default",false,d.State.DistanceCm!=0)) QueueCommand(Command.SetDistance,0);
			GUI.enabled=previous;
		}
	}
}
