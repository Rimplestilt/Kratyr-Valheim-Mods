using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionMenu
	{
		private static readonly int[] sectionOrder={0,5,6,1,2,3,4};
		private const string UnreadKey="KC.Chronicle.Unread";
		private static bool unread;
		internal static void UnreadDiamond(Rect rect)
		{
			if(!unread || Event.current.type!=EventType.Repaint) return;
			var old=GUI.color; GUI.color=new Color32(255,210,110,255);
			GUI.DrawTexture(new Rect(rect.xMax-15,rect.center.y-6,10,12),ChronicleArt.Symbol(3));
			GUI.color=old;
		}
		private static readonly string[] sections = { "Overview", "Companions", "Combat", "Progression", "Resources", "Milestones", "Hall of Companions" };
		private static readonly string[] headings = { "Your Chronicle", "Companion history", "Battle record", "Path of mastery", "Spoils and service", "Milestones", "Hall of Companions" };
		private static readonly string[] classes = { "Summoner", "Beastmaster", "Warden", "Artificer", "Leadership" };
		private static readonly string[][] filters = {
			Array.Empty<string>(), new[]{"Ownership","Relationships","Losses"}, new[]{"General","Records"},
			new[]{"All","Leadership","Summoner","Beastmaster","Warden","Artificer"},
			new[]{"All","Summoner","Beastmaster","Warden","Artificer"},
			new[]{"All","Fellowship","Care & Bonds","Training","Combat","Journeys","Service","Resources","Loans & Transfers","Breeding & Riding"}
		};
		private static readonly string[] states = {"All states","In progress","Completed","Not started"};
		private static readonly string[] sorts = {"Closest next","Name","Recent","Highest tier"};
		private static readonly TemperamentIcons.Glyph[] symbols = {TemperamentIcons.Glyph.Compass,TemperamentIcons.Glyph.Group,TemperamentIcons.Glyph.Blades,TemperamentIcons.Glyph.Power,TemperamentIcons.Glyph.Search,TemperamentIcons.Glyph.Sun,TemperamentIcons.Glyph.Book};
		private static readonly Color[] metals = { new Color(.76f,.55f,.38f),new Color(.75f,.78f,.81f),new Color(.88f,.74f,.39f),new Color(.65f,.83f,.87f),new Color(.85f,.66f,.95f),new Color(.94f,.34f,.32f) };
		private static int section, filter, state, sort, page, cabinetTier;
		private static readonly int[] chroniclePages=new int[sections.Length];
		private static readonly int[] chronicleFilters=new int[sections.Length];
		private static GUIStyle milestoneTitle, milestoneText;
		private static readonly string[] awardTypes={"All awards","Milestones","Deeds","Mythic"};
		private static readonly string[] awardClasses={"All classes","Leadership","Summoner","Beastmaster","Warden","Artificer"};
		private static int awardType,awardClass;
		private static string[] topics=filters[5];
		private static ChronicleCollection displayed;
		private static ChronicleSnapshot history;
		private static string chronicleDetail;
		private static float nextRead;
		private static Player reader;
		private static readonly List<ChronicleBadge> cards = new();
		private static readonly List<(string Label,string Value,string Tip,int Class)> rows = new();
		private static bool rebuild;
		private static readonly List<ChronicleBadge> highlights = new();
		private static readonly List<string> highlightLabels = new();
		private static readonly int[] overviewSections = {1,1,1,2,1,3}, overviewFilters = {0,0,1,0,2,0};
		private static readonly TemperamentIcons.Glyph[] classGlyphs = {TemperamentIcons.Glyph.Spirit,TemperamentIcons.Glyph.Group,TemperamentIcons.Glyph.Shield,TemperamentIcons.Glyph.Power,TemperamentIcons.Glyph.Compass};
		private static int returnSection=5, returnPage;
		private static int milestoneCapacity,focusIndex=-1;
		private static string focusedTrack;
		private static string classSummary;
		private static float skillProgress;
		private static readonly Dictionary<int,CompanionAbility> usageTiles = new();

		private static void OpenDetail(string id)
		{
			if(section==5){ focusedTrack=id; focusIndex=cards.FindIndex(c=>c.Track.Id==id); }
			returnSection=section; returnPage=page;
			if(section!=5) Go(5);
			chronicleDetail=id;
		}
		private static void CloseChronicleDetail()
		{
			chronicleDetail=null;
			if(returnSection!=5) { Go(returnSection); page=returnPage; }
		}
		private static string EarnedDate(ChronicleBadge b,int index)
		{
			if(index>=b.Earned) return index==b.Earned?"Next tier":"Locked";
			long date=b.EarnedUtc[index];
			return date==0?"Earned · date unknown":"Earned "+new DateTime(date,DateTimeKind.Utc).ToLocalTime().ToShortDateString();
		}
		private static string MissingSource(string key)
		{
			var missing=ChronicleMetrics.Required(key) & ~Chronicle.CurrentSources();
			return "Tracking unavailable · "+missing.ToString().Replace("Elites","Elite Creatures Reborn").Replace("Host","host recording");
		}
		private static readonly Dictionary<string,float> combatShares = new();
		private static Rect Slice(Rect r,float y,float h) => new Rect(r.x,r.y+y,r.width,h);
		private static void FillChronicle(Rect r,Color color)
		{
			var old=GUI.color; GUI.color=color; GUI.DrawTexture(r,Texture2D.whiteTexture); GUI.color=old;
		}
		private static string Nice(string key) => CultureInfo.CurrentCulture.TextInfo.ToTitleCase(key.Replace('_',' '));
		private static string Quantity(ChronicleBadge b,double n) => b.Track.Quantity(n,CultureInfo.CurrentCulture);
		private static string Tier(int n) => n==0 ? "Not started" : medalNames[n-1];
		private static void Go(int target)
		{
			chroniclePages[section]=page;
			chronicleFilters[section]=filter;
			section=target;
			page=chroniclePages[target];
			filter=chronicleFilters[target];
			chronicleDetail=null;
			rebuild=true;
		}
		private static void BrowseAwards(int tier)
		{
			Go(5);
			if(filter!=0 || state!=0 || awardType!=0 || awardClass!=0 || cabinetTier!=tier) page=0;
			filter=state=awardType=awardClass=0;
			cabinetTier=tier;
		}
		private static void DrawChronicle(float width)
		{
			var area=GUILayoutUtility.GetRect(width,width,1,10000,GUILayout.ExpandHeight(true));
			if(Event.current.type==EventType.Layout) return;
			var player=Player.m_localPlayer;
			if(reader!=player || Time.unscaledTime>=nextRead)
			{
				if(reader!=player)
				{
					Array.Clear(chroniclePages,0,chroniclePages.Length);
					Array.Clear(chronicleFilters,0,chronicleFilters.Length);
					milestoneCapacity=0; focusIndex=-1; overviewScroll=Vector2.zero;
					page=filter=cabinetTier=awardType=awardClass=state=sort=0;
					Go(historyReturn!=ZDOID.None ? 1 : 0);
					reader=player;
					ResetHall();
				}
				nextRead=Time.unscaledTime+2;
				var collection=Chronicle.Collection(player);
				if(displayed!=collection && collection!=null)
				{
					int topic=section==5?filter:chronicleFilters[5];
					string chosen=topic<topics.Length?topics[topic]:"All";
					topics=filters[5].Where(t=>t=="All" || collection.Badges.Any(b=>b.Track.Topic==t)).ToArray();
					chronicleFilters[5]=Math.Max(0,Array.IndexOf(topics,chosen));
					if(section==5) filter=chronicleFilters[5];
				}
				rebuild |= displayed!=collection;
				displayed=collection; history=Chronicle.Snapshot(player);
			}
			float rail=Mathf.Clamp(width*.18f,159,192);
			float railY=area.y;
			foreach(int i in sectionOrder)
			{
				bool main=i==0 || i==5 || i==6;
				var button=new Rect(area.x,railY,rail,main?37:30);
				if(GUI.Button(button,GUIContent.none,GUIStyle.none)) Go(i);
				FillChronicle(button,i==section?CompanionPalette.Menu.Selected:button.Contains(Event.current.mousePosition)?CompanionPalette.Menu.HoverSurface:CompanionPalette.Menu.Normal);
				var icon=i==5?ChronicleArt.Symbol(4):i==6?ChronicleArt.Symbol(5):TemperamentIcons.Get(symbols[i]);
				var old=GUI.color; if(main) GUI.color=new Color32(239,210,143,255);
				GUI.DrawTexture(new Rect(button.x+8,button.center.y-10,20,20),icon); GUI.color=old;
				BookText(new Rect(button.x+33,button.y,rail-36,button.height),sections[i],main?milestoneTitle:labelStyle);
				if(i==5) UnreadDiamond(button);
				railY+=button.height+(i==6?12:4);
			}
			if(Plugin.Settings.ShowCompendium.Value)
			{
				GuideShortcut(new Rect(area.x,railY,26,26),section==6?"chronicle.hall":section==5?"chronicle.milestones":"chronicle.records");
				railY+=30;
			}
			if(historyReturn!=ZDOID.None && GUI.Button(new Rect(area.x,railY,rail,31),"Back to creature",buttonStyle)) queuedAction=ReturnToHistory;
			var body=new Rect(area.x+rail+12,area.y,width-rail-14,area.height);
			if(section==6){ DrawHall(body,player); return; }
			if(section!=0 || history==null || displayed==null) GUI.Label(Slice(body,0,28),headings[section],titleStyle);
			if(history==null || displayed==null){GUI.Label(Slice(body,36,54),"Character history is unavailable. Check Chronicle recording in the local configuration.",labelStyle);return;}
			if(section==5 && chronicleDetail!=null)
			{
				var badge=displayed.Badges.FirstOrDefault(b=>b.Track.Id==chronicleDetail);
				if(badge!=null){ DrawChronicleDetail(body,badge);return; }
				chronicleDetail=null;
			}
			if(section==5 && unread && player==toastPlayer && Event.current.type==EventType.Repaint){ unread=false; player.m_customData.Remove(UnreadKey); }
			float top=34;
			bool hideMilestoneFilters=!Plugin.Settings.ShowMilestoneFilters.Value;
			if(section==5 && GUI.Button(new Rect(body.xMax-116,body.y,116,26),hideMilestoneFilters?"Show filters":"Hide filters",buttonStyle))
				Plugin.Settings.ShowMilestoneFilters.Value=hideMilestoneFilters;
			if(section>0 && !(section==5 && hideMilestoneFilters))
			{
				void Choices(Rect strip,string[] choices,int count,ref int selected,ref float y)
				{
					float x=0;
					for(int i=0;i<count;i++)
					{
						float w=Mathf.Min(strip.width,Mathf.Max(64,buttonStyle.CalcSize(new GUIContent(choices[i])).x+18));
						if(x>0 && x+w>strip.width){x=0;y+=29;}
						var button=new Rect(strip.x+x,strip.y+y,w,26);
						if(GUI.Button(button,choices[i],i==selected?activeButtonStyle:buttonStyle) && selected!=i)
						{ selected=i; page=0; rebuild=true; }
						if(section==5 && button.Contains(Event.current.mousePosition))
							bookHint=choices[i] switch
							{
								"Mythic"=>"Standalone Mythics and optional sixth stages.",
								"Deeds"=>"One achievement, one medal of its stated rarity.",
								"Milestones"=>"Tracks with two or more authored stages.",
								"Closest next"=>"Highest progress toward the next medal first.",
								"Recent"=>"Most recently earned medals first.",
								"Highest tier"=>"Highest medal rarity earned first.",
								_=>"Show "+choices[i]+". Filters do not change collection totals or balances."
							};
						x+=w+4;
					}
					y+=30;
				}
				if(section!=5) Choices(body,filters[section],filters[section].Length,ref filter,ref top);
				else
				{
					Choices(body,topics,topics.Length,ref filter,ref top);
					void Pair(string[] left,ref int a,string[] right,ref int b,float split,ref float y)
					{
						if(body.width<850){Choices(body,left,left.Length,ref a,ref y);Choices(body,right,right.Length,ref b,ref y);return;}
						float other=y;
						Choices(new Rect(body.x,body.y,body.width*split-6,body.height),left,left.Length,ref a,ref y);
						Choices(new Rect(body.x+body.width*split,body.y,body.width*(1-split),body.height),right,right.Length,ref b,ref other);
						y=Mathf.Max(y,other);
					}
					Pair(awardClasses,ref awardClass,awardTypes,ref awardType,.60f,ref top);
					Pair(states,ref state,sorts,ref sort,.50f,ref top);
				}
			}
			if(rebuild){BuildChronicleRows(); rebuild=false;}
			if(section==0) { DrawChronicleOverview(body); return; }
			if(section==3 && filter>0)
			{
				int branch=Array.IndexOf(classes,filters[3][filter]);
				var header=Slice(body,top,37);
				FillChronicle(header,branch==4?new Color(.94f,.91f,.82f):creaturePageStyles[branch].Base);
				var old=GUI.contentColor;
				GUI.contentColor=branch==4?new Color(.33f,.23f,.08f):Color.white;
				GUI.DrawTexture(new Rect(header.x+8,header.y+7,22,22),TemperamentIcons.Get(classGlyphs[branch]));
				GUI.Label(new Rect(header.x+38,header.y,header.width-42,33),classSummary,sectionStyle);
				GUI.contentColor=old;
				if(skillProgress>=0) FillChronicle(new Rect(header.x,header.yMax-4,header.width*skillProgress,4),branch==4?new Color(.43f,.32f,.13f):creaturePageStyles[branch].Accent);
				top+=42;
			}
			if(section==5)
			{
				GUI.Label(Slice(body,top,24),$"{displayed.ActiveEarned:N0} / {displayed.ActiveStages:N0} active tiers   ·   {displayed.ActiveComplete} completed tracks",labelStyle);
				if(cabinetTier>0 && GUI.Button(new Rect(body.xMax-145,body.y+top,145,24),Tier(cabinetTier)+" earned ×",activeButtonStyle))
				{cabinetTier=0;page=0;rebuild=true;}
				if(body.width>=560) GUI.Label(new Rect(body.xMax-(cabinetTier==0?140:292),body.y+top,140,24),"MP = Medal Points",labelStyle);
				top+=28;
				int perRow=body.width>=1320 ? 6 : body.width>=650 ? 3 : 2;
				for(int i=0;i<6;i++)
				{
					float step=body.width/perRow; var item=new Rect(body.x+(i%perRow)*step,body.y+top+(i/perRow)*23,step-4,21);
					GUI.DrawTexture(new Rect(item.x,item.y,18,18),Seal(i+1));
					GUI.Label(new Rect(item.x+22,item.y,step-24,22),medalNames[i]+" "+(i<displayed.TierCounts.Count?displayed.TierCounts[i]:0)+"/"+displayed.Collectible[i]+" · "+MedalStage.Standard((MedalRank)(i+1)).ToString("N0")+" MP",labelStyle);
					if(item.Contains(Event.current.mousePosition)) bookHint=$"{medalNames[i]} · {displayed.TierCounts[i]} earned, {displayed.Collectible[i]-displayed.Archived[i]} eligible and {displayed.Archived[i]} archived. Standard reward {MedalStage.Standard((MedalRank)(i+1)):N0} MP. Open a medal for its actual value.";
				}
				top+=(6/perRow)*23+2;
			}
			bool milestones=section==5;
			float navWidth=milestones ? 98 : 62;
			float counterWidth=milestones ? 66 : 52;
			float pagerWidth=2*navWidth+counterWidth+8;
			bool sharedFooter=milestones && body.width>=pagerWidth+466;
			var grid=Slice(body,top,Mathf.Max(48,body.height-top-(section==5 && !sharedFooter ? 62 : 34)));
			int columns=section==5?Mathf.Clamp((int)(grid.width/272),1,3):Mathf.Clamp((int)(grid.width/310),1,2);
			int across=columns, down=section==5 ? Mathf.Clamp((int)(grid.height/(hideMilestoneFilters?125:130)),1,hideMilestoneFilters?4:3) : Mathf.Max(1,(int)(grid.height/45));
			int capacity=across*down, total=section==5?cards.Count:rows.Count;
			if(milestones)
			{
				if(milestoneCapacity>0 && capacity!=milestoneCapacity)
				{
					int anchor=page*milestoneCapacity;
					if(focusIndex>=anchor && focusIndex<anchor+milestoneCapacity && focusIndex<cards.Count && cards[focusIndex].Track.Id==focusedTrack)
						anchor=focusIndex;
					page=anchor/capacity;
				}
				milestoneCapacity=capacity;
			}
			int pages=Math.Max(1,(total+capacity-1)/capacity);page=Mathf.Clamp(page,0,pages-1);
			float h=section==5 ? grid.height/down : Math.Min(49,grid.height/down);
			for(int i=0;i<capacity && page*capacity+i<total;i++)
			{
				int ix=page*capacity+i;
				float cellWidth=(grid.width-(across-1)*5)/across;
				var cell=new Rect(grid.x+i%across*(cellWidth+5),grid.y+i/across*h,cellWidth,h-4);
				if(section==5) DrawChronicleCard(cell,cards[ix]);
				else
				{
					var row=rows[ix]; GUI.Box(cell,GUIContent.none);
					if(usageTiles.TryGetValue(ix,out var ability))
					{
						int branch=CompanionAbilities.IsLeadership(ability)?4:(int)CompanionAbilities.Kind(ability);
						GUI.DrawTexture(new Rect(cell.x+5,cell.center.y-10,20,20),TemperamentIcons.Get(classGlyphs[branch]));
						cell.xMin+=24;
					}
					if(cell.Contains(Event.current.mousePosition)) bookHint=row.Label+" · "+row.Value+"\n"+row.Tip;
					if(combatShares.TryGetValue(row.Label,out var share))
					{
						var bar=new Rect(cell.x+7,cell.yMax-5,cell.width-14,3);
						FillChronicle(bar,new Color(.28f,.26f,.22f));bar.width*=Mathf.Clamp01(share);FillChronicle(bar,metals[2]);
					}
					if(row.Class==4) FillChronicle(new Rect(cell.x,cell.y,4,cell.height),new Color(.94f,.91f,.82f));
					if(row.Class>=0 && row.Class<4) GUI.Box(new Rect(cell.x,cell.y,4,cell.height),"",creaturePageStyles[row.Class].Band);
					int currency=section!=4 ? -1 : row.Label.StartsWith("Soul Essence",StringComparison.OrdinalIgnoreCase) ? 0 :
						row.Label.StartsWith("Anima Dust",StringComparison.OrdinalIgnoreCase) ? 1 : -1;
					float inset=8;
					if(currency>=0)
					{
						GUI.DrawTexture(new Rect(cell.x+6,cell.center.y-10,20,20),CurrencyIcon(currency));
						inset=30;
					}
					GUI.Label(new Rect(cell.x+inset,cell.y,cell.width*.67f-inset,cell.height),new GUIContent(row.Label,row.Tip),labelStyle);
					GUI.Label(new Rect(cell.x+cell.width*.67f,cell.y,cell.width*.33f,cell.height),new GUIContent(row.Value,row.Tip),sectionStyle);
				}
			}
			if(total==0) GUI.Label(Slice(grid,0,40),"No records match this selection.",labelStyle);
			var foot=Slice(body,body.height-(section==5 && !sharedFooter?58:27),27);
			if(section==5)
			{
				var bank=Slice(body,body.height-27,26);
				if(sharedFooter) bank.xMin+=pagerWidth+12;
				DrawBankFooter(bank);
			}
			if(page>0 && GUI.Button(new Rect(foot.x,foot.y,navWidth,27),milestones?"[Q] Previous":"Back",buttonStyle)) page--;
			GUI.Label(new Rect(foot.x+navWidth+4,foot.y,counterWidth,27),$"{page+1} / {pages}",overviewCenter);
			if(page+1<pages && GUI.Button(new Rect(foot.x+pagerWidth-navWidth,foot.y,navWidth,27),milestones?"Next [E]":"Next",buttonStyle)) page++;
		}
		private static void BuildChronicleRows()
		{
			rows.Clear(); cards.Clear(); combatShares.Clear(); highlights.Clear(); highlightLabels.Clear(); usageTiles.Clear();
			var sources=Chronicle.CurrentSources();
			void Metric(string key,string caption=null,int branch=-1)
			{
				if(!ChronicleMetrics.Describe(history,key,sources,out var m)) return;
				string name=caption??Nice(key.Substring(key.LastIndexOf('.')+1));
				string tip=m.Measure+" · "+m.Unit+" · recorded since "+new DateTime(m.Since).ToShortDateString();
				if(key.StartsWith("combat.kills_")) tip+=" · Boss, elite and starred kills can overlap.";
				if(!m.Available) tip+=" · "+MissingSource(key);
				string value=m.Available?m.Value.ToString(m.Unit=="HP"?"N1":"N0"):"Unavailable";
				if(key.EndsWith(".activations") && m.Available)
				{
					value+=" uses";
					if(ChronicleMetrics.TryRead(history,key.Replace(".activations",".targets"),out double targets))
						tip+=" · "+targets.ToString("N0")+" affected targets";
				}
				rows.Add((name,value,tip,branch));
			}
			void History(int i)
			{
				string prefix="class."+classes[i].ToLowerInvariant()+".";
				Metric(prefix+"highest_level",classes[i]+" · highest level",i);
				Metric(prefix+"xp_lifetime",classes[i]+" · lifetime XP",i);
			}
			string f=section==0?"":section==5?topics[filter]:filters[section][filter];
			if(section==0)
			{

				Metric("creatures.owned_unique","Lifetime companions");Metric("creatures.species_unique","Distinct species");
				Metric("relationship.max_bonds_unique","Maximum bonds");Metric("combat.kills","Credited kills");Metric("lifecycle.permanent_deaths","Permanent deaths");
				int pools=classes.Count(c=>ChronicleMetrics.Available("class."+c.ToLowerInvariant()+".xp_lifetime",sources));
				rows.Add(("Lifetime XP"+(pools<5?" · partial":""),Enumerable.Range(0,5).Sum(history.Experience).ToString("N0"),"Recorded XP across five classes; currently tracking "+pools+" of 5 pools.",-1));
				foreach(int i in new[]{4,0,1,2,3})
				{
					double xp=history.Experience(i);
					var local=Player.m_localPlayer;
					overviewLevels[i]=local?(i==4?Leadership.Level(local):Specializations.RawLevel(local,(CompanionKind)i)).ToString("N0"):"—";
					string level=" · level "+overviewLevels[i];
					rows.Add((classes[i]+level+" · peak "+history.Best(i),xp.ToString("N0")+" XP","Lifetime awarded experience and highest recorded level.",i));
				}
				var latest=displayed.Recent.FirstOrDefault();
				var recent=displayed.Badges.FirstOrDefault(b=>b.Track.Id==latest.Track);
				var highest=displayed.Badges.OrderByDescending(b=>b.Rank).ThenByDescending(b=>b.EarnedUtc.Max()).ThenBy(b=>b.Track.Id,StringComparer.Ordinal).FirstOrDefault(b=>b.Earned>0);
				var closest=displayed.Badges.Where(b=>!b.Complete && b.Availability==ChronicleAvailability.Active).OrderByDescending(b=>b.Fraction).ThenBy(b=>b.Track.Id,StringComparer.Ordinal).FirstOrDefault();
				foreach(var pair in new[]{("Recently earned",recent),("Closest next",closest),("Highest tier",highest)})
					if(pair.Item2!=null) { highlights.Add(pair.Item2); highlightLabels.Add(pair.Item1); }
			}
			else if(section==1)
			{
				string prefix=filter==0?"creatures.":filter==1?"relationship.":"lifecycle.";
				foreach(ChronicleFact fact in Enum.GetValues(typeof(ChronicleFact)))
				{
					string key=ChronicleMetrics.FactKey((int)fact);
					if(key.StartsWith(prefix))
					{
						bool closure=fact==ChronicleFact.Expired || fact==ChronicleFact.Recalled || fact==ChronicleFact.Subsumed || fact==ChronicleFact.Reclaimed;
						Metric(key,closure?"Non-death · "+Nice(key.Substring(prefix.Length)):null);
					}
				}
				if(filter==0) Metric("creatures.species_unique");
				foreach(string key in ChronicleActivity.Keys.Where(k=>k.StartsWith(prefix))) Metric(key);
			}
			else if(section==2)
			{
				if(filter==0)
				{
					Metric("combat.kills","Total credited kills");
					ChronicleMetrics.TryRead(history,"combat.kills",out double total);
					if(total==0 && ChronicleMetrics.Available("combat.kills",sources)) rows.Add(("No recorded combat","—","Only confirmed follower kills count.",-1));
					foreach(string c in classes.Take(4).Concat(new[]{"Unclassified"}))
					{
						string key="class."+c.ToLowerInvariant()+".kills";
						ChronicleMetrics.TryRead(history,key,out double kills);
						string caption=c+" kills"+(total>0?" · "+(kills/total).ToString("P0"):"");
						Metric(key,caption);
						combatShares[caption]=total>0?(float)(kills/total):0;
					}
				}
				foreach(string key in ChronicleActivity.Keys.Where(k=>k.StartsWith("combat.") && (filter==1)==k.Contains("revivals"))) Metric(key);
			}
			else if(section==3)
			{
				for(int i=0;i<5;i++) if(filter==0 || f==classes[i])
				{
					History(i);
					if(filter>0)
					{
						var player=Player.m_localPlayer;
						double level=i==4?Leadership.Level(player):Specializations.RawLevel(player,(CompanionKind)i);
						int points=i==4?LeadershipAbilities.Points:CompanionAbilities.Points((CompanionKind)i);
						classSummary=classes[i]+"    ·    Level "+level.ToString("N0")+"    ·    "+points+" available points";
						skillProgress=Leadership.ChronicleProgress(player,i);
					}
					if(filter>0) foreach(string suffix in new[]{"points_lifetime","extra_points_lifetime","purchased_points_lifetime"}) Metric("class."+f.ToLowerInvariant()+"."+suffix,null,i);
				}
				if(filter>0) foreach(string key in ChronicleActivity.Keys.Where(k=>k.StartsWith("ability.") && k.EndsWith(".activations")))
				{
					string name=key.Split('.')[1];
					if(Enum.TryParse(name.Replace("_",""),true,out CompanionAbility ability) && (CompanionAbilities.IsLeadership(ability)?"Leadership":classes[(int)CompanionAbilities.Kind(ability)])==f) { usageTiles[rows.Count]=ability; Metric(key,Nice(name)+" · rank "+CompanionAbilities.LocalRank(ability),(int)Array.IndexOf(classes,f)); }
				}
			}
			else if(section==4)
			{
				foreach(string key in ChronicleActivity.Keys)
				{
					string category=key.Split('.')[0];
					if(category=="essence" || category=="dust")
						if(filter==0 || category==f.ToLowerInvariant() || category=="essence" && f=="Summoner" || category=="dust" && f=="Artificer")
							Metric(key,Nice(key.Replace("essence.","Soul Essence ").Replace("dust.","Anima Dust ").Replace('.',' ')));
				}
				if(filter==0 || f=="Summoner") { Metric("creatures.summoned","Successful summons");Metric("lifecycle.recalled","Summons recalled");Metric("lifecycle.subsumed","Summons subsumed"); }
				if(filter==0 || f=="Beastmaster") Metric("relationship.feeds","Successful feeds");
				if(filter==0 || f=="Artificer") Metric("creatures.animated","Golems animated");
				foreach(string key in ChronicleActivity.Keys)
				{
					string category=key.Split('.')[0];
					if((category=="beastmaster" || category=="warden" || category=="artificer") && (filter==0 || category==f.ToLowerInvariant()))
						Metric(key,Nice(key.Replace('.',' ')),Array.IndexOf(classes,Nice(category)));
				}
			}
			else
			{
				bool Finished(ChronicleBadge b) => awardType==3 ? b.Complete : b.Earned>=b.Track.CoreCount;
				var visible=displayed.Badges.Where(b=>b.HasRank(cabinetTier) && b.Availability!=ChronicleAvailability.Unavailable && (filter==0 || b.Track.Topic==f)
					&& (awardClass==0 || b.Track.Affiliation==awardClasses[awardClass])
					&& (awardType==0 || awardType==1 && !b.Track.Deed || awardType==2 && b.Track.Deed || awardType==3 && b.Track.Mythic && (b.Complete || b.Availability==ChronicleAvailability.Active))
					&& (state==0 || state==1 && !Finished(b) && (b.Value>0 || b.Earned>0) || state==2 && Finished(b) || state==3 && b.Value==0 && b.Earned==0));
				var sorted=sort==1?visible.OrderBy(b=>b.Track.Title):sort==2?visible.OrderByDescending(b=>b.EarnedUtc.Max()):
					sort==3?visible.OrderByDescending(b=>b.Rank):visible.OrderBy(Finished).ThenByDescending(b=>awardType==3 ? b.Value/b.Track.Thresholds[b.Track.Stages.Count-1] : b.Fraction);
				cards.AddRange(sorted.ThenBy(b=>b.Track.Id,StringComparer.Ordinal));
			}
		}
		private static bool ChronicleTile(Rect box)
		{
			bool hover=box.Contains(Event.current.mousePosition);
			FillChronicle(box,hover ? CompanionPalette.Menu.HoverSurface : CompanionPalette.Menu.Normal);
			return GUI.Button(box,GUIContent.none,GUIStyle.none);
		}
		private static readonly string[] overviewLevels=new string[5];
		private static Vector2 overviewScroll;
		private static HallArchive previewArchive;
		private static int previewRevision;
		private static HallArchive.Entry previewEntry;
		private static HallBoard previewRecord;
		private static readonly TemperamentIcons.Glyph[] overviewIcons={TemperamentIcons.Glyph.Group,TemperamentIcons.Glyph.Feather,
			TemperamentIcons.Glyph.ShieldCheck,TemperamentIcons.Glyph.Blades,TemperamentIcons.Glyph.Moon,TemperamentIcons.Glyph.Spirit};
		private static void DrawChronicleOverview(Rect body)
		{
			bool narrow=body.width<760;
			int columns=body.width>=865?6:3;
			float banner=body.height<590?54:80;
			float tileH=columns==6 && body.height>=590?73:55;
			float cabinet=body.height<590?111:139;
			float table=185,summary=highlights.Count*29+6;
			float height=banner+10+tileH*(6/columns)+cabinet+9+table+(narrow?168:0)+summary;
			var viewport=Slice(body,0,body.height-36);
			var content=new Rect(0,0,body.width-(height>viewport.height?21:0),height);
			overviewScroll=GUI.BeginScrollView(viewport,overviewScroll,content);
			var bannerRect=Slice(content,0,banner);
			float visible=Mathf.Min(1,banner*1024/(content.width*88));
			GUI.DrawTextureWithTexCoords(bannerRect,ChronicleArt.Landscape(),new Rect(0,(1-visible)*.63f,1,visible));
			BookText(new Rect(13,2,content.width*.56f,banner-22),headings[0],titleStyle);
			BookText(new Rect(13,banner-25,content.width*.58f,23),"Recorded since "+history.Since.ToLocalTime().ToLongDateString(),labelStyle);
			float y=banner+5;
			for(int i=0;i<6;i++)
			{
				var box=GridCell(Slice(content,y+i/columns*tileH,tileH-4),i%columns,columns);
				var row=rows[i];
				if(ChronicleTile(box))
				{
					int target=i; queuedAction=()=>{ Go(overviewSections[target]);if(filter!=overviewFilters[target]) page=0;filter=overviewFilters[target]; };
				}
				InkIcon(new Rect(box.x+10,box.y+8,21,21),TemperamentIcons.Get(overviewIcons[i]),metals[2]);
				BookText(new Rect(box.x+37,box.y+2,box.width-41,box.height-23),row.Value,titleStyle);
				BookText(new Rect(box.x+7,box.yMax-24,box.width-12,22),row.Label,labelStyle);
				PlayerHint(box,row.Label+" · "+row.Value+"\n"+row.Tip+(i==0?"\nCounts recorded ownership events. The Hall also retains older roster samples and departures.":i==3?"\nOnly kills credited to your Chronicle. Individual training records can include earlier kills.":""));
			}
			y+=tileH*(6/columns)+5;
			FillChronicle(Slice(content,y,cabinet),new Color(.18f,.16f,.14f));
			BookText(new Rect(12,y+3,content.width-180,26),"Medal cabinet",sectionStyle);
			if(GUI.Button(new Rect(content.width-164,y+3,158,26),"View milestones  ›",buttonStyle)) queuedAction=()=>BrowseAwards(0);
			for(int i=0;i<medalNames.Length;i++)
			{
				int tier=i+1;
				var slot=GridCell(Slice(content,y+31,cabinet-32),i,6);
				if(GUI.Button(slot,GUIContent.none,GUIStyle.none)) queuedAction=()=>BrowseAwards(tier);
				int earned=displayed.TierCounts[i];
				float size=Mathf.Min(slot.width-6,slot.height-40);
				InkIcon(new Rect(slot.center.x-size/2,slot.y,size,size),Seal(tier),earned==0?new Color(.78f,.75f,.71f,.73f):Color.white);
				BookText(Slice(slot,size,20),medalNames[i],overviewCenter);
				BookText(Slice(slot,size+19,20),earned+" / "+displayed.Collectible[i],overviewCenter);
				PlayerHint(slot,medalNames[i]+" · "+earned+" earned · "+(displayed.Collectible[i]-displayed.Archived[i])+" eligible · "+displayed.Archived[i]+" archived");
			}
			y+=cabinet+9;
			var left=Slice(content,y,table);
			if(!narrow) left.width=content.width*.55f;
			var right=narrow?Slice(content,y+table+4,164):new Rect(left.xMax+7,y,content.width-left.width-7,table);
			FillChronicle(left,new Color(.185f,.17f,.15f));
			Rect Cell(int col,int line)
			{
				float start=col==0?0:col==1?.39f:col==2?.56f:.72f;
				float end=col==0?.39f:col==1?.56f:col==2?.72f:1;
				return new Rect(left.x+left.width*start+5,left.y+line*30+2,left.width*(end-start)-12,27);
			}
			BookText(Cell(0,0),"Class",sectionStyle);
			BookText(Cell(1,0),"Level",overviewRight);
			BookText(Cell(2,0),"Peak",overviewRight);
			BookText(Cell(3,0),"Lifetime XP",overviewRight);
			for(int i=1;i<=5;i++)
			{
				var row=rows[i+5]; int branch=row.Class;
				var box=Slice(left,i*30,29);
				if(GUI.Button(box,GUIContent.none,GUIStyle.none)) queuedAction=()=>{Go(3);int selected=Array.IndexOf(filters[3],classes[branch]);if(filter!=selected) page=0;filter=selected;};
				if(box.Contains(Event.current.mousePosition)) FillChronicle(box,CompanionPalette.Menu.HoverSurface);
				var color=branch==4?new Color(.99f,.87f,.6f):creaturePageStyles[branch].Accent;
				FillChronicle(new Rect(box.x,box.y+2,3,25),color);
				InkIcon(new Rect(box.x+9,box.y+5,19,19),TemperamentIcons.Get(classGlyphs[branch]),color);
				var name=Cell(0,i); name.xMin+=26;
				var old=milestoneTitle.normal.textColor;
				milestoneTitle.normal.textColor=Color.Lerp(color,Color.white,.24f);
				BookText(name,classes[branch],milestoneTitle); milestoneTitle.normal.textColor=old;
				BookText(Cell(1,i),overviewLevels[branch],overviewRight);
				BookText(Cell(2,i),history.Best(branch).ToString("N0"),overviewRight);
				BookText(Cell(3,i),row.Value,overviewRight);
				PlayerHint(box,row.Label+" · "+row.Value);
			}
			DrawHallPreview(right);
			y+=table+(narrow?168:0)+5;
			for(int i=0;i<highlights.Count;i++)
			{
				var b=highlights[i];var box=Slice(content,y,26);
				if(ChronicleTile(box)) queuedAction=()=>OpenDetail(b.Track.Id);
				BookText(box,highlightLabels[i]+"   ·   "+b.Track.Title+"   ·   "+(highlightLabels[i]=="Closest next"?Tier(b.Track.Rank(b.Earned+1)):Tier(b.Rank)),overviewCenter);
				y+=29;
			}
			GUI.EndScrollView();
			DrawBankFooter(Slice(body,body.height-28,26));
		}
		private static void InkIcon(Rect r,Texture image,Color ink)
		{
			var old=GUI.color; GUI.color=ink; GUI.DrawTexture(r,image); GUI.color=old;
		}
		private static void DrawHallPreview(Rect box)
		{
			FillChronicle(box,new Color(.21f,.18f,.145f));
			var hall=Chronicle.Hall(Player.m_localPlayer);
			if(hall!=previewArchive || (hall?.Revision??0)!=previewRevision)
			{
				previewArchive=hall; previewRevision=hall?.Revision??0;
				previewEntry=hall?.Entries.Where(e=>e.Featured>0).OrderBy(e=>e.Featured).ThenBy(e=>e.History.Key).FirstOrDefault() ??
					(hall==null?null:HallBoard.Holders(hall).FirstOrDefault());
				previewRecord=previewEntry==null?null:HallBoard.All.FirstOrDefault(b=>b.Winners(hall).Contains(previewEntry));
			}
			box.xMin+=12; box.xMax-=12;
			BookText(Slice(box,4,28),"Hall of Companions",sectionStyle);
			if(GUI.Button(new Rect(box.xMax-108,box.y+4,108,27),"Visit Hall  ›",buttonStyle)) queuedAction=()=>{HallBack();Go(6);};
			if(previewEntry==null)
			{
				WrappedMilestoneText(Slice(box,52,80),hall==null?"Hall unavailable.":"No record holder yet. Visit All Records to see the qualifying marks for retained companions.");
				return;
			}
			if(GUI.Button(Slice(box,37,box.height-39),GUIContent.none,GUIStyle.none))
			{
				var chosen=previewEntry;
				queuedAction=()=>{Go(6);OpenHallBook(chosen,0,true);};
			}
			var h=previewEntry.History; int branch=Mathf.Clamp(h.Branch,0,3);
			var theme=creaturePageStyles[branch];
			HallPortrait(new Rect(box.x,box.y+43,65,65),h,branch);
			var name=Slice(box,39,24); name.xMin+=76;
			BookText(name,previewEntry.Featured>0?"Featured":"Record holder",labelStyle);
			HallText(Slice(name,22,28),HallName(h),theme.Title);
			HallText(Slice(name,48,24),HallIdentity(h),theme.Caption);
			HallText(Slice(box,119,32),previewRecord==null?HallSummary(previewEntry):previewRecord.Name+" · "+previewRecord.Format(h[previewRecord.Stat]),milestoneTitle);
		}
		private static void WrappedMilestoneText(Rect area,string text)
		{
			if(Event.current.type!=EventType.Repaint || area.height<=0 || area.width<=0) return;
			bookMeasure.text=text;
			int normal=milestoneText.fontSize;
			while(milestoneText.fontSize>11 && milestoneText.CalcHeight(bookMeasure,area.width)>area.height)
				milestoneText.fontSize--;
			GUI.Label(area,bookMeasure,milestoneText);
			milestoneText.fontSize=normal;
		}
		private static void DrawChronicleCard(Rect r,ChronicleBadge b)
		{
			var surface=new Color(.188f,.173f,.154f);
			FillChronicle(r,r.Contains(Event.current.mousePosition)?Color.Lerp(surface,CompanionPalette.Menu.Selected,.23f):surface);
			if(GUI.Button(r,GUIContent.none,GUIStyle.none)) OpenDetail(b.Track.Id);
			var inner=new Rect(r.x+7,r.y+3,r.width-14,r.height-6);
			var iconInk=GUI.color;
			if(b.Earned==0) GUI.color=new Color(.55f,.54f,.52f,.62f);
			GUI.DrawTexture(new Rect(inner.x,inner.y,29,29),Seal(b.Track.Rank(Math.Max(1,b.Earned))));
			GUI.color=iconInk;
			bool extension=awardType==3 && b.Track.Stages.Count==6;
			long goalValue=extension ? b.Track.Thresholds[5] : b.Next;
			double fraction=extension ? Math.Min(1,b.Value/goalValue) : b.Fraction;
			string progress=b.Availability==ChronicleAvailability.Historical?"Archived":b.Complete?"100%":Quantity(b,b.Value)+" / "+Quantity(b,goalValue)+" · "+fraction.ToString("P0");
			float valueWidth=Mathf.Min(inner.width*.44f,labelStyle.CalcSize(new GUIContent(progress)).x+5);
			BookText(new Rect(inner.x+34,inner.y,inner.width-valueWidth-38,29),extension?b.Track.Extension:b.Track.Title,milestoneTitle);
			BookText(new Rect(inner.xMax-valueWidth,inner.y,valueWidth,29),progress,loyaltyStyle);
			int branch=Array.IndexOf(classes,b.Track.Affiliation);
			if(branch>=0) FillChronicle(new Rect(r.x,r.y,5,r.height),branch==4?CompanionPalette.Leadership.Light:CompanionPalette.For((CompanionKind)branch).Light);
			bool archived=b.Availability==ChronicleAvailability.Historical;
			int next=extension?5:b.Earned;
			string earned=b.Earned==0?"No tier yet":Tier(b.Rank)+" earned";
			string target=archived?"Archived":b.Complete?"Complete":(extension?"Mythic":"Next "+Tier(b.Track.Rank(next+1)))+" · "+StageCredit(b,next).ToString("N0")+" MP";
			float middle=inner.width*.43f;
			BookText(new Rect(inner.x,inner.y+29,middle,20),earned,overviewLeft);
			BookText(new Rect(inner.x+middle,inner.y+29,inner.width-middle,20),target,overviewRight);
			WrappedMilestoneText(Slice(inner,50,Mathf.Max(0,inner.height-77)),b.Track.Objective);
			if(r.Contains(Event.current.mousePosition)) bookHint=b.Track.Title+" · "+b.Track.Category+" · "+Math.Min(b.Earned,b.Track.CoreCount)+"/"+b.Track.CoreCount+"\n"+b.Track.Criteria+"\n"+progress+" · "+earned+" · "+target;
			var bar=Slice(inner,inner.height-24,5);
			FillChronicle(bar,new Color(.33f,.3f,.26f));
			bar.width*=Mathf.Clamp01((float)fraction);
			FillChronicle(bar,metals[(b.Complete || archived?b.Rank:b.Track.Rank(next+1))-1]);
			for(int i=0;i<b.Track.Stages.Count;i++)
			{
				var slot=new Rect(inner.x+i*inner.width/b.Track.Stages.Count,inner.yMax-17,inner.width/b.Track.Stages.Count,17);
				var old=GUI.color;
				if(i>=b.Earned) GUI.color=new Color(.55f,.54f,.52f,.62f);
				GUI.DrawTexture(new Rect(slot.x,slot.y,16,16),Seal(b.Track.Rank(i+1)));GUI.color=old;
				if((extension?i==5 && !b.Complete:i==b.Earned)) FillChronicle(new Rect(slot.x,slot.yMax-1,slot.width-3,1),metals[b.Track.Rank(i+1)-1]);
				long goal=b.Track.Thresholds[i];
				BookText(new Rect(slot.x+17,slot.y-2,slot.width-17,21),goal.ToString("N0"),overviewLeft);
				if(slot.Contains(Event.current.mousePosition)) bookHint=Tier(b.Track.Rank(i+1))+" · "+Quantity(b,goal)+" · "+EarnedDate(b,i)+" · "+StageCredit(b,i).ToString("N0")+" MP";
			}
		}
		private static int StageCredit(ChronicleBadge b,int i) => Chronicle.Record(Player.m_localPlayer)?.Milestones.Credit(b.Track,i+1) ?? b.Track.Stages[i].Points;
		private static readonly string[] medalNames = { "Bronze","Silver","Gold","Platinum","Legendary","Mythic" };
		private static readonly Texture2D[] seals = new Texture2D[medalNames.Length];
		private static Texture2D Seal(int tier)
		{
			int index=tier-1;
			if(seals[index]) return seals[index];
			return seals[index]=LoadChronicleIcon("Medal_"+medalNames[index]);
		}
		private static Texture2D LoadChronicleIcon(string name)
		{
			using var stream=typeof(CompanionMenu).Assembly.GetManifestResourceStream("Kratyr.Companions."+name+".png");
			if(stream==null) throw new InvalidOperationException("Missing Chronicle medal "+name);
			using var image=new System.IO.MemoryStream();
			stream.CopyTo(image);
			var texture=new Texture2D(2,2,TextureFormat.RGBA32,true) { name=name, filterMode=FilterMode.Trilinear, wrapMode=TextureWrapMode.Clamp };
			if(!EmbeddedPng.Load(texture,image.ToArray()))
			{
				UnityEngine.Object.Destroy(texture);
				throw new InvalidOperationException("Invalid Chronicle medal "+name);
			}
			return texture;
		}
		private static void DrawChronicleDetail(Rect body,ChronicleBadge b)
		{
			float step=Mathf.Clamp((body.height-177)/b.Track.Stages.Count,20,32);
			GUI.Label(Slice(body,35,30),b.Track.Title+" · "+b.Track.Topic+(b.Track.Affiliation==""?"":" · "+b.Track.Affiliation),sectionStyle);
			WrappedMilestoneText(Slice(body,69,45),b.Track.Criteria);
			GUI.Label(Slice(body,113,30),"Lifetime "+Quantity(b,b.Value)+" · "+(b.Availability==ChronicleAvailability.Historical?MissingSource(b.Track.Metric):b.Complete?Tier(b.Rank)+" achieved":"Next "+Quantity(b,b.Next)),labelStyle);
			for(int i=0;i<b.Track.Stages.Count;i++)
			{
				var r=Slice(body,139+i*step,step); FillChronicle(new Rect(r.x,r.y+4,4,20),metals[b.Track.Rank(i+1)-1]);
				var date=b.EarnedUtc[i];
				GUI.Label(new Rect(r.x+10,r.y,r.width-10,r.height),(i==5?"Mythic · "+b.Track.Extension:Tier(b.Track.Rank(i+1)))+"   "+Quantity(b,b.Track.Thresholds[i])+"   ·   "+StageCredit(b,i).ToString("N0")+" MP   ·   "+(i>=b.Earned?"Unearned":date==0?"Earned · date unknown":new DateTime(date,DateTimeKind.Utc).ToLocalTime().ToShortDateString()),labelStyle);
			}
			if(GUI.Button(new Rect(body.x,body.y+142+b.Track.Stages.Count*step,120,28),returnSection==0?"Back to overview":"Back to tracks",buttonStyle)) CloseChronicleDetail();
		}

		private static Player toastPlayer;
		private static string toast;
		private static int toastTier;
		private static float toastUntil, pollToast;
		private static readonly Queue<ChronicleUnlock> toastQueue = new();
		internal static void UpdateMilestoneToast()
		{
			var player=Player.m_localPlayer;
			if(player!=toastPlayer){toastPlayer=player;unread=player && player.m_customData.ContainsKey(UnreadKey);toastQueue.Clear();toast=null;pollToast=0;}
			if(!player || Time.unscaledTime<pollToast) return;
			pollToast=Time.unscaledTime+1;
			bool show=Plugin.Settings.MilestoneNotifications.Value;
			foreach(var unlock in Chronicle.DrainUnlocks(player))
			{
				if(!unread && !(ShowsPlayer && AbilityUi.ChroniclePage && section==5 && !compendiumOpen && !bankOpen)){ unread=true; player.m_customData[UnreadKey]="1"; }
				if(!show) continue;
				if(toastQueue.Count>=10) toastQueue.Dequeue();
				toastQueue.Enqueue(unlock);
			}
			if(!show){toastQueue.Clear();toast=null;return;}
			if(Time.unscaledTime<toastUntil || toastQueue.Count==0) return;
			var next=toastQueue.Dequeue(); var track=ChronicleCatalog.Tracks.FirstOrDefault(t=>t.Id==next.Track);
			if(track==null) return;
			toastTier=track.Rank(next.Tier); toast=(next.Tier==6?track.Extension:track.Title)+"   ·   "+Tier(toastTier)+"\n"+track.Objective+"   ·   "+track.Quantity(track.Thresholds[next.Tier-1],CultureInfo.CurrentCulture);
			toastUntil=Time.unscaledTime+4;
			if(!Plugin.Settings.MilestoneSound.Value) return;
			var effect=ZNetScene.instance?.GetPrefab("sfx_gui_craftitem");
			if(effect && !effect.GetComponent<ZNetView>()) UnityEngine.Object.Instantiate(effect,player.transform.position,Quaternion.identity);
		}
		internal static void DrawMilestoneToast()
		{
			if(toast==null || !toastPlayer || Time.unscaledTime>=toastUntil) return;
			var old=GUI.color;GUI.color=new Color(1,1,1,Mathf.Clamp01((toastUntil-Time.unscaledTime)*2));
			var r=new Rect(Screen.width/2f-185,52,370,74);
			var fade=GUI.color.a;
			FillChronicle(r,new Color(.12f,.11f,.09f,fade));
			GUI.Box(r,"Milestone achieved\n"+toast);
			GUI.DrawTexture(new Rect(r.x+9,r.y+10,24,24),Seal(toastTier));
			GUI.color=old;
		}
	}
}
