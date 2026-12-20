using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionMenu
	{
		private sealed class GuideArticle
		{
			internal readonly string Id, Category, Title, FirstHeading, FirstBody, SecondHeading, SecondBody, SearchText, ColoredBody, ColoredSecond;
			internal readonly string[] Related;
			internal readonly (int Section,string Target,string Label,string Description)[] Links;
			internal string Summary;
			internal readonly Action Select;
			internal GuideArticle(string id,string category,string title,string firstHeading,string firstBody,string secondHeading,string secondBody,string keywords,string related,
				params (int Section,string Target,string Label,string Description)[] links)
			{
				Id=id;
				Select=()=>SelectArticle(this);
				string Read(string field,string fallback)
				{
					var token="$kc_guide_"+id.Replace('.','_')+"_"+field;
					string localized=Localization.instance?.Localize(token);
					return string.IsNullOrEmpty(localized) || localized==token || localized[0]=='['?PresentationText.Get(fallback):localized;
				}
				Category=PresentationText.Get(category); Title=Read("title",title);
				FirstHeading=Read("heading1",firstHeading); FirstBody=Read("body1",firstBody);
				SecondHeading=Read("heading2",secondHeading); SecondBody=Read("body2",secondBody);
				Related=related.Split(' ');
				Links=links;
				for(int i=0;i<links.Length;i++)
				{
					var link=links[i];
					string label=Read("link"+i+"_label",link.Label);
					string description=Read("link"+i+"_body",link.Description);
					Links[i]=(link.Section,link.Target,label,description);
					keywords+=" "+label+" "+description;
				}
				ColoredBody=id=="ride.ground" ? GuideColors(FirstBody) : null;
				ColoredSecond=id=="start.staff" ? GuideTargetColors(SecondBody) : null;
				SearchText=string.Join(" ",Category,Title,FirstHeading,FirstBody,SecondHeading,SecondBody,keywords,GuideIllustrations.Keywords(id));
			}
		}
		private static class Handbook
		{
			internal static GuideArticle[] Articles;
			internal static readonly GuideArticle[] Base=BuildGuide(new GuideArticle[]{
			new GuideArticle("start.first", "Getting started", "Your First Companion",
				"Choose your first companion", "Start with any of these three paths. Select a guide below for more detail.",
				"Give your first order", "At a workbench, craft a Shepherd's Command Staff with 6 Wood and 2 Leather Scraps. Equip it, left-click your follower to mark it, then right-click to choose an order.",
				"tame recruit slots stay", "start.ownership start.hud class.leadership",
				(1,"taming.start","Tame a creature","Leave food it likes nearby, back away and keep the area calm. Once it is tame, open Nearby and select the creature to see Claim and Follow in its book."),
				(1,"class.summoner","Summon a companion","Cast a summoning staff to call an ally. Open Summons to find it if your follower slots are full. Tames, summons and borrowed companions share those slots."),
				(1,"class.artificer","Craft a golem","Prepare a core, a form and joints at the golem workbench. Assemble the parts into a kit and animate it to bring your golem to life."),
				(2,"start.staff","Command Staff","Learn how to mark several followers, choose a target and clear marks."),
				(2,"start.socket","Command Staff slot","Shift-click the staff into its dedicated slot to keep it on death. Press Z by default to draw or stow it.")),
			new GuideArticle("start.ownership", "Getting started", "Ownership and Loans", "Lend a companion", "Open the claimed creature’s book and choose Make loanable. This parks it and lets another player borrow it. The borrower can issue orders during the loan.", "Get it back", "Use Return loan as the borrower or Recall loan as the owner. Unfollowing frees a follower slot and keeps the loan active. Each handler builds a personal Bond. If a companion dies on loan, the owner and borrower share its reward in proportion to their Bonds. With no Bond on either side, the owner receives it all.\n\nChoose Community claim on your own or an unclaimed permanent tame or golem. Anyone can lead it while idle. Only its current handler can make it personal using a free claim slot. Community companions charge command points to their handler and use no personal claim slots. Their full death reward is split by bond. Without bonds it goes to the handler, then the contributor if idle.", "transfer release permissions owner borrower", "care.trust_bond start.first"),
			new GuideArticle("start.staff", "Getting started", "Command Staff", "Mark followers", "Equip the staff. Left-click each follower to add or remove it. Right-click to review your group, orders and costs.", "Mark a target", "Yellow plus    Friendly target for protection or healing\nRed crosshair    Enemy target for attacks\nAqua mark    Item or resource for work\n\nLeadership 10 unlocks Target. Mark followers and up to three enemies. Each follower pursues its nearest mark for up to 12 seconds and gives up after 5 seconds without progress.\n\nFocus Fire at Leadership 40 prioritizes one enemy. Followers gain movement speed, deal more damage and cannot disobey while focused.\n\nFor Guardian, mark the protector and the ally. For Haul, mark the worker and a dropped item.", "marks aim range guardian focus fire friendly aggression", "start.socket class.warden start.hud"),
			new GuideArticle("start.socket","Getting started","Command Staff slot","Craft at a workbench", "Shepherd's staff takes 6 Wood and 2 Leather Scraps.\nOathmark takes 6 Wood, 2 Troll Hide and 1 Bronze.\nBoth give the same commands.", "Keep a staff on death", "Pick up a dropped staff manually. Close any chest, then Shift-click the staff to move it between your inventory and the dedicated slot. Only the slotted staff stays with you on death.\n\nZ draws or stows it by default. Right-click the slot to equip. Left-click to pick it up, then click a slot to place it or outside to drop it.\n\nWith inventory open, drag the HUD icon to move it. Use the HUD button to hide it. Customize saves colors immediately. Reset restores the originals.","staff socket","start.staff start.ownership"),
            new GuideArticle("start.hud", "Getting started", "Reading the Follower HUD", "Read a follower card", "The letter shows combat mode: A is Aggressive, D Defensive and P Passive. A red crossed marker means the follower is unavailable for normal commands. Check its roster entry for its last reported state.", "Adjust the display", "Open Settings → Follower HUD to change layout, placement and scale. Simple mode hides combat-mode letters. Mood and activity indicators describe the companion’s current condition.", "simple compact detailed range lost combat mode", "start.staff care.moods"),
			new GuideArticle("care.trust_bond", "Wellbeing", "Trust, Bond and Reliability", "Trust and Bond", "Trust reflects familiarity with keepers. Bond is personal. A borrower builds a separate Bond with the same creature.", "Reliability", "Reliable companions follow orders more consistently. Check Temperament under Relationships for your values.", "conditioning handling trust party loyalty", "care.behavior start.ownership"),
			new GuideArticle("care.moods", "Wellbeing", "Moods and Personality", "Read the mood line", "The first word rates wellbeing. The second highlights a feeling. Tense can mean high stress.\n\nAn owner sample is a live reading from the computer running the creature. A checkpoint is the last saved reading.", "Choose care", "Hover over emotions to see what changed. Check hunger, injuries, rest and nearby companions. Personality describes lasting tendencies.\n\nSurvivors credited with a boss defeat can gain up to 15 Happiness for 8 minutes, once every 30 minutes.", "happiness stress emotions temperament traits mood", "care.rest_sleep care.behavior"),
			new GuideArticle("care.behavior", "Wellbeing", "Misbehavior and Recovery", "When an order fails", "Inspect the creature’s mood and episode in Temperament. Nearby players get a warning at Severe and Extreme, for hostile or destructive behavior, and when a bond breaks. A frightened creature may flee; a tired one may pause.", "Help it settle", "Move an injured companion to safety. Offer suitable food when hungry, allow rest, or use Console when available. Watch the next sample and episode state before issuing another order.", "episode disobey recovery console guidance", "care.moods care.trust_bond"),
			new GuideArticle("care.rest_sleep", "Wellbeing", "Rest, Sleep and Recovery", "Sleep", "Use Sleep in the Creature Book to settle a companion or wake it. Danger interrupts sleep. Summons can go dormant and golems can enter standby. Check the creature’s sleep settings to control automatic sleep.", "Rest and feeding", "Rest is a Beastmaster ability. Select the beast and inspect the ability tile for range, availability and cooldown. Feed a hungry creature appropriate food and watch actual health and fatigue changes.", "recovery fatigue wake dormant healing", "class.beastmaster care.moods"),
			new GuideArticle("creature.overview", "Companions", "Creature Book overview",
				"Health and training", "HP shows current and maximum health. Training shows progress toward the next level. Spend training points (TP) in Attributes.\n\nOpen Mount to inspect or change fitted gear.",
				"Relationships and mood", "Trust reflects familiarity with keepers. Your Bond is personal. Reliability helps the creature follow orders.\n\nCheck the mood line for immediate needs. Open Temperament for details.",
				"overview health happiness equipped saddle", "care.trust_bond care.moods creature.training ride.gear start.ownership"),
			new GuideArticle("creature.training", "Companions", "Training and Attributes", "Train through activity", "Combat trains Vitality and Agility. Healing and revival train Recovery. Travel trains Agility, Endurance and Discipline.\n\nTree damage can train Ingenuity for faster harvesting strikes. Potency improves Rest healing. Focus trains when a creature starts an ability cooldown and shortens future creature cooldowns by up to 15%. It adds 0.2% maximum summon time per effective rank, including overflow. Summons gain Focus as time runs down and when abilities refill it. Loans use the higher bond of summoner and borrower, with the original summoner’s skill and Soulweaver bonuses.", "Spend training points", "Open Attributes to add ranks with training points (TP). Give Soul Essence for training XP, or Anima Dust for golems.\n\nReset allocations refunds invested TP for 100 Soul Essence or 100 Anima Dust for golems.", "training attributes TP damage healing harvesting", "attr.index stats.training stats.attack stats.health care.rest_sleep"),
			new GuideArticle("creature.stars" , "Companions", "Stars, Modifiers and Traits", "Inspect a creature", "Find stars in the Creature Book header and individual effects under Traits/Modifiers. Show modifiers changes the displayed names. Hosts control star limits and available modifiers.", "Size and golems", "Use Shrink or Resize to change size. Restore true size returns the creature to its full scale. For golem components, open Repair/Modify.", "star limit shrink resize training modifiers", "traits.index aspects.index class.artificer"),
			new GuideArticle("class.leadership", "Classes", "Leadership and Progression", "Choose a class", "Open Player → Classes to see current skill levels, available points and requirements for selecting a specialization. Open Abilities to preview each rank and its cost before confirming changes.", "Read your history", "Leadership and the four specializations keep separate progression records. Chronicle shows lifetime awarded XP and the highest recorded level. Purchased points and extra points earned through practice have separate totals.", "points xp practice respec rank", "chronicle.records class.summoner"),
			new GuideArticle("class.summoner", "Classes", "Summoner and Soul Essence", "Manage summons", "Open Summons to find your existing summons, including ones outside the loaded area. A parked or loaned summon uses its caster’s staff capacity. At 100 Bond with the borrower, transfer it permanently from Overview. The borrower needs room for a claim and the summon type. Their best matching carried staff sets capacity, or quality 1 if absent. Use secondary attack (middle-click by default) with the same staff to extend nearby summons at the normal HP and Eitr cost, even with free slots.", "Recall or Subsume", "Spirit Recall previews the Soul Essence recoverable when dismissing a summon permanently. Subsume is a separate paid ability. Review its targets and cost before confirming. Chronicle keeps recovered and spent Essence separate.", "currency soul ward bind circle lifetime dismissal", "chronicle.records start.staff"),
			new GuideArticle("class.beastmaster", "Classes", "Beastmaster", "Care for your pack", "Use the Creature Book to check a tamed beast’s Bond, Rest and available skills. Prevent Breeding pauses mating and birth for designated beasts. Existing pregnancies can resume once the toggle is off.", "Field orders", "Forage gathers wild food between fights; open the beast’s pack for its harvest. For Pack Hunt, select two ready beasts and mark a hostile target. Inspect ability tiles for current requirements.", "treasure hunting pack taming forage babies", "care.rest_sleep start.staff"),
			new GuideArticle("class.warden", "Classes", "Warden", "Assign work", "Select workers with the staff, then choose a target.\nWork Detail    Aim at or mark a tree, log, deposit or breakable boulder.\nHaul    Mark dropped items.\nStockpile    Mark a chest.", "Support orders", "Rations draws food from inventory or cargo. Revival Duty needs health mead and an eligible casualty. Check targeting settings before sending a medic.", "rations revive logistics chest deposit wood ore", "start.staff chronicle.records"),
			new GuideArticle("class.artificer", "Classes", "Artificer", "Build and service a golem", "Prepare a form and the required components at the construct workbench, then assemble and animate the kit. The golem’s book shows its current mode, condition and modification options.", "Track your work", "Inspect the core and module requirements before spending Anima Dust. Repair restores missing health. Reclaim recovers the construct as a kit; waking or redeploying the same recorded construct does not earn another Stonewright animation.", "construct kit infuse reclaim dust repair modules", "chronicle.milestones start.staff"),
			new GuideArticle("chronicle.honors", "Chronicle", "Companion Honors",
				"How to earn points", "Each character earns the listed Medal Points once per companion and rank. Ranks stack. Legend counts each honor category once, regardless of rank. Legend itself does not count. Beloved pays both bonded players 25 MP each. Open Chronicle > Milestones > History to review credits. Claim Rewards lets you spend each point on one Soul Essence or one Anima Dust.",
				"All honors and rewards", "Against All Odds requires a confirmed boss victory with combat credit. Falling or being revived during that fight disqualifies the attempt. Guardian Angel counts successful Revival Duty rescues of companions. Quartermaster counts whole stacks delivered to storage. Keeper of the Flame counts only time actually restored.",
				"honours rewards ranks badges "+HallRank.Label(HallRank.AllRanks), "chronicle.hall chronicle.points"),
			new GuideArticle("chronicle.hall", "Chronicle", "Hall of Companions", "Compare records", "Open Player > Chronicle > Hall of Companions. All Records shows each minimum and the top three companions. Select a badge for ranks or a portrait for the saved Creature Book.\n\nOnly combine duplicate records when you know they belong to the same creature. Names can change.", "Treasures and Memorial", "Select Treasure in an owned companion's live History. Edit its card to add a title or private note.\n\nMemorial records permanent losses. Your note stays with the companion.", "gallery records history", "chronicle.records chronicle.honors"),
			new GuideArticle("chronicle.records", "Chronicle", "Your Chronicle", "Find a record", "Open Player > Chronicle and select a category. Use the buttons at the top to change views. Records travel with your character.", "Read totals", "Each count begins when tracking started. Kill categories can overlap. A hauled item can also count as deposited, so adding the totals counts it twice.", "statistics since world source unavailable", "chronicle.milestones class.leadership"),
			new GuideArticle("chronicle.milestones", "Chronicle", "Milestones and Deeds", "Read your medals", "A Deed grants one medal. Tracks grant only the tiers listed. Some five-stage tracks unlock a final Mythic challenge. Archived medals stay in your collection.", "Find a goal", "Select Show filters to narrow by topic, class or progress. Q and E change pages. Open a card for requirements, rewards and dates.", "medal cabinet reward achievement", "chronicle.points chronicle.records"),
			new GuideArticle("chronicle.points", "Chronicle", "Medal Points", "Standard medal rewards", "Milestones and Deeds award Medal Points (MP) once per medal. Some awards pay a different amount. Open the card for its exact value.", "Claim rewards", "Earned MP is your lifetime total. Unclaimed MP is available to spend. Each point buys one unit of either resource. You keep every medal.\n\nOpen Milestones > Claim Rewards. Enter an amount or select Claim all, choose a resource and confirm. Multiplayer hosts must allow portable payouts.", "medal currency claim achievement soul essence anima dust", "chronicle.milestones chronicle.records chronicle.honors"),
			});
		}
		private static bool compendiumOpen,guideTyping,clearGuideFocus;
		private static string guideQuery="",guideCategory;
		private static GUIStyle guideSectionStyle;
		private static GuideArticle guideArticle;
		private static Vector2 guideRail,guideBody;
		private static void ExitGuide()
		{
			queuedAction=null;
			if(guideFromPause) Close();
			else CloseGuide();
		}
		private static void GuideBack()
		{
			if(guideFromPause) { ExitGuide(); return; }
			if(showBookmarks) { showBookmarks=false; return; }
			if(!guideDirect && guideArticle!=null) NavigateGuide(null);
			else CloseGuide();
		}
		private static bool guideDirect,commandsVisible;
		private sealed class GuideIndex
		{
			internal readonly Dictionary<string,GuideArticle> Pages=new();
			internal readonly Dictionary<string,List<GuideArticle>> Categories=new();
			internal readonly List<GuideArticle> Home=new(),Species=new();
			private readonly List<GuideArticle> rail=new();
			private string query,category;
			private bool revealed;

			internal GuideIndex()
			{
				foreach(var a in Handbook.Articles)
				{
					if(!Pages.ContainsKey(a.Id)) Pages.Add(a.Id,a);
					if(!Categories.TryGetValue(a.Category,out var group)) Categories[a.Category]=group=new();
					group.Add(a);
					if(a.Id=="field.index" || a.Id=="start.first" || a.Id=="start.staff" || a.Id=="care.moods" || a.Id=="chronicle.records" || a.Id=="stats.health" || a.Id=="traits.index" || a.Id=="aspects.index" || a.Id=="attr.index" || a.Id=="taming.start" || a.Id=="skills.start" || a.Id=="admin.start") Home.Add(a);
					if(a.Id.StartsWith("species.",StringComparison.Ordinal)) Species.Add(a);
				}
			}

			internal List<GuideArticle> Rail()
			{
				if(query==guideQuery && category==guideCategory && revealed==commandsVisible) return rail;
				query=guideQuery;
				category=guideCategory;
				revealed=commandsVisible;
				rail.Clear();
				string previous=null;
				foreach(var a in Handbook.Articles)
				{
					if(query.Length==0 && category!=a.Category && previous==a.Category) continue;
					if(!MatchesGuideSearch(a)) continue;
					rail.Add(a);
					previous=a.Category;
				}
				return rail;
			}
		}
		private static GuideIndex guideIndex;
		private static void QueueGuideCategory(string category) => queuedAction=()=>guideCategory=category;
		private const string LastPageKey="Kratyr.Compendium.LastPage";
		private static string lastGuideId;
		private static long lastReader;
		private static Vector2 lastRail,lastBody;
		private static bool lastRevealed;
		internal static void ResetGuideSession()
		{
			lastReader=0;
			lastGuideId=guideCategory=null;
			lastRevealed=false;
		}
		private static void CloseGuide()
		{
			// Contextual help is a separate visit. Preserve the reader's normal article and scroll.
			if(compendiumOpen && !guideDirect && Player.m_localPlayer)
			{
				var reader=Player.m_localPlayer;
				lastReader=reader.GetPlayerID();
				lastGuideId=guideArticle?.Id;
				lastRevealed=commandsVisible;
				lastRail=guideRail;
				lastBody=guideBody;
				if(lastGuideId==null) reader.m_customData.Remove(LastPageKey);
				else reader.m_customData[LastPageKey]=lastGuideId;
			}
			if(guideFromPause)
			{
				guideFromPause=false;
				if(pauseDialog) pauseDialog.gameObject.SetActive(true);
			}
			if(guideIndex!=null)
			{
				guideIndex=null;
				families.Clear();
				Handbook.Articles=Handbook.Base;
				guideMarks.Clear();
				guideSprites.Clear();
				bookMeasure.text="";
			}
			guideTyping=false;
			compendiumOpen=guideDirect=commandsVisible=showBookmarks=false;
			guideHistory.Clear();
			guideArticle=null;
		}
		private static void OpenGuide(string id)
		{
			BuildDiscoveries();
			guideIndex=new GuideIndex();
			guideTyping=false;
			clearGuideFocus=true;
			compendiumOpen=true;
			choosingFollowerColor=commandsVisible=false;
			guideQuery="";
			guideBody=guideRail=Vector2.zero;
			guideArticle=null;
			GuideArticle page=null;
			guideDirect=id!=null;
			var reader=Player.m_localPlayer;
			if(guideDirect)
			{
				guideIndex.Pages.TryGetValue(id,out page);
			}
			else if(reader && reader.m_customData.TryGetValue(LastPageKey,out var saved) &&
				guideIndex.Pages.TryGetValue(saved,out page))
			{
				if(saved==lastGuideId && reader.GetPlayerID()==lastReader)
				{
					guideRail=lastRail;
					guideBody=lastBody;
					commandsVisible=lastRevealed;
				}
				if(!VisibleArticle(page)) guideIndex.Pages.TryGetValue("admin.start",out page);
			}
			guideHistory.Clear();
			showBookmarks=false;
			LoadBookmarks();
			guideArticle=page;
			if(page!=null) guideCategory=page.Category;
		}
		private static void DrawHonorGuide()
		{
			string family=null;
			foreach(var rank in HallRank.All)
			{
				if(family!=rank.Family)
				{
					family=rank.Family;
					GUILayout.Space(9);
					GuideLabel((ulong)rank.Id>uint.MaxValue ? rank.Name : family,sectionStyle);
				}
				GUILayout.BeginHorizontal();
				var badge=GUILayoutUtility.GetRect(32,26,GUILayout.Width(32));
				if(Event.current.type==EventType.Repaint) DrawHonorBadge(badge,rank);
				GUILayout.Label(rank.Caption,loyaltyStyle,GUILayout.Width(210));
				GUILayout.Label(rank.Requirement,labelStyle,GUILayout.ExpandWidth(true));
				GUILayout.Label($"+{rank.Points} MP",loyaltyStyle,GUILayout.Width(85));
				GUILayout.EndHorizontal();
			}
		}
		private static void GuideShortcut(Rect rect,string id)
		{
			if(GUI.Button(rect,GUIContent.none,buttonStyle)) queuedAction=()=>OpenGuide(id);
			if(Event.current.type==EventType.Repaint && rect.Contains(Event.current.mousePosition))
			{
				foreach(var article in Handbook.Base)
					if(article.Id==id) { PlayerHint(rect,"Compendium  /  "+article.Title); break; }
			}
			var ink=GUI.color;
			GUI.color=metals[2];
			GUI.DrawTexture(new Rect(rect.center.x-9,rect.center.y-9,18,18),TemperamentIcons.Get(TemperamentIcons.Glyph.Book));
			GUI.color=ink;
		}
		private static void SelectArticle(GuideArticle article)
		{
			NavigateGuide(article);
		}
		private static int GuideMatch(string text,int start) => text.IndexOf(guideQuery,start,StringComparison.OrdinalIgnoreCase);
		private static bool VisibleArticle(GuideArticle article) => commandsVisible || article.Id=="admin.start" || !article.Id.StartsWith("admin.",StringComparison.Ordinal);
		private static bool MatchesGuideSearch(GuideArticle article) => VisibleArticle(article) &&
			(guideQuery.Length==0 || GuideMatch(article.SearchText,0)>=0 || (commandsVisible && article.Id=="admin.start" && GuideMatch(CommandGuide.Search,0)>=0));

		// Measure plain text with the style that actually laid it out. Search input and
		// translated strings never become markup, and highlighting cannot change wrapping.
		private static readonly Dictionary<(string,GUIStyle,Vector2),Rect[]> guideMarks=new();
		private static readonly Dictionary<GUIStyle,GUIStyle> guideInk=new();
		private static string measuredQuery;
		private static Rect[] MeasureGuideMatches(GUIStyle style,GUIContent content,Vector2 size)
		{
			string text=content.text;
			int start=GuideMatch(text,0);
			if(start<0) return Array.Empty<Rect>();
			var area=new Rect(Vector2.zero,size);
			var marks=new List<Rect>();
			Vector2 Cursor(int i)=>style.GetCursorPixelPosition(area,content,i);
			while(start>=0)
			{
				int end=start+guideQuery.Length;
				// Merge overlapping matches such as "ana" in "banana".
				int next=GuideMatch(text,start+1);
				while(next>=0 && next<=end) { end=next+guideQuery.Length; next=GuideMatch(text,next+1); }
				while(start<end)
				{
					var from=Cursor(start);
					int stop=end;
					var to=Cursor(stop);
					if(to.y!=from.y)
					{
						stop=start+1;
						while(stop<end && Cursor(stop).y==from.y) stop++;
						var last=Cursor(stop-1);
						to.x=last.x+style.CalcSize(new GUIContent(text.Substring(stop-1,1))).x-style.padding.horizontal;
					}
					float right=Mathf.Min(size.x,Mathf.Ceil(to.x));
					float left=Mathf.Max(0,Mathf.Floor(from.x));
					if(right>left) marks.Add(new Rect(left,from.y,right-left,style.lineHeight));
					start=stop;
				}
				start=next;
			}
			return marks.ToArray();
		}
		private static void HighlightGuide(string text,GUIStyle style)
		{
			if(guideQuery.Length==0 || Event.current.type!=EventType.Repaint) return;
			if(measuredQuery!=guideQuery){guideMarks.Clear(); measuredQuery=guideQuery;}
			var area=GUILayoutUtility.GetLastRect();
			var key=(text,style,area.size);
			var content=bookMeasure;
			content.text=text;
			if(!guideMarks.TryGetValue(key,out var matches))
			{
				if(guideMarks.Count>=1024) guideMarks.Clear();
				guideMarks[key]=matches=MeasureGuideMatches(style,content,area.size);
			}
			if(matches.Length==0) return;
			if(!guideInk.TryGetValue(style,out var ink))
			{
				guideInk[style]=ink=new GUIStyle(style);
				ink.normal.background=null;
				ink.normal.textColor=new Color32(35,27,14,255);
			}
			foreach(var mark in matches)
			{
				var box=mark;
				box.position+=area.position;
				GUI.BeginClip(box);
				try
				{
					FillChronicle(new Rect(Vector2.zero,box.size),new Color32(255,214,103,255));
					ink.Draw(new Rect(-mark.position,area.size),content,false,false,false,false);
				}
				finally { GUI.EndClip(); }
			}
		}
		private static void GuideLinks(GuideArticle article,int section)
		{
			foreach(var link in article.Links)
			{
				if(link.Section!=section || !guideIndex.Pages.TryGetValue(link.Target,out var page) || !VisibleArticle(page)) continue;
				GUILayout.Space(6);
				GUILayout.BeginHorizontal();
				GUILayout.Label(GuideSymbol(page),GUILayout.Width(24),GUILayout.Height(24));
				if(GuideButton(link.Label,rowStyle,true)) queuedAction=page.Select;
				GUILayout.EndHorizontal();
				GuideLabel(link.Description,labelStyle);
			}
		}
		private static void GuideLabel(string text,GUIStyle style)
		{
			GUILayout.Label(text,style);
			HighlightGuide(text,style);
		}
		private static bool GuideButton(string text,GUIStyle style,bool tooltip=false)
		{
			bookMeasure.text=text;
			bookMeasure.tooltip=tooltip?text:"";
			bool clicked=GUILayout.Button(bookMeasure,style);
			bookMeasure.tooltip="";
			HighlightGuide(text,style);
			return clicked;
		}
		private static void DrawCompendium(float width)
		{
			GUILayout.BeginHorizontal(Grow);
			GUILayout.BeginVertical(GUILayout.Width(Mathf.Clamp(width*.28f,165,325)),Grow);
			GUILayout.Label("Search articles",sectionStyle);
			const string searchName="KC.Guide.Search";
			GUI.SetNextControlName(searchName);
			string query=GUILayout.TextField(guideQuery,100);
			if(Event.current.type!=EventType.Layout)
				guideTyping=!showBookmarks && GUI.GetNameOfFocusedControl()==searchName;
			if(query!=guideQuery){guideQuery=query;guideRail=guideBody=Vector2.zero;}
			guideRail=GUILayout.BeginScrollView(guideRail,Grow);
			guideCategory ??= Handbook.Articles[0].Category;
			bool searching=guideQuery.Length>0;
			string previous=null;bool any=false;
			foreach(var a in guideIndex.Rail())
			{
				any=true;
				if(previous!=a.Category)
				{
					if(previous!=null) GUILayout.Space(4);
					previous=a.Category;
					if(searching) GuideLabel(a.Category,sectionStyle);
					else
					{
						bool expanded=guideCategory==a.Category;
						if(GUILayout.Button((expanded ? "−   " : "+   ")+a.Category,guideSectionStyle))
							QueueGuideCategory(expanded ? "" : a.Category);
					}
				}
				if(!searching && guideCategory!=a.Category) continue;
				GUILayout.BeginHorizontal();
				GUILayout.Space(20);
				if(GuideButton(a.Title,guideArticle==a ? activeRowStyle : rowStyle,true))
					queuedAction=a.Select;
				GUILayout.EndHorizontal();
			}
			if(!any) GUILayout.Label("No matching articles.",labelStyle);
			GUILayout.EndScrollView();GUILayout.EndVertical();GUILayout.Space(12);
			guideBody=GUILayout.BeginScrollView(guideBody,Grow);
			var article=guideArticle;
			GUILayout.BeginHorizontal();
            GUILayout.Label(GuideSymbol(article),GUILayout.Width(32),GUILayout.Height(32));
            GuideLabel(article?.Title??"Compendium",titleStyle);
            GUILayout.EndHorizontal();
			if(article==null)
			{
				GUILayout.Label("Choose a guide",sectionStyle);
				foreach(var a in guideIndex.Home)
					if(GuideButton(a.Title,buttonStyle)) queuedAction=a.Select;
			}
			else
			{
				int branch=article.Id switch { "class.summoner"=>0,"class.beastmaster"=>1,"class.warden"=>2,"class.artificer"=>3,"class.leadership"=>4,_=>-1 };
				var banner=GUILayoutUtility.GetRect(1,6,GUILayout.ExpandWidth(true));
				FillChronicle(banner,branch==4?new Color(.94f,.91f,.82f):branch>=0?creaturePageStyles[branch].Accent:metals[2]);
				if(article.Id.StartsWith("species.",StringComparison.Ordinal)) DrawSpecies(article);
				else {
				GuideLabel(article.FirstHeading,sectionStyle);
				GuideBodyText(article.FirstBody,article.ColoredBody);
				if(article.Id=="ride.ground") DrawMountLegend();
				if(article.Id=="chronicle.points") DrawGuideMedals();
				DrawGuidePictures(article.Id,1);
				GuideLinks(article,1);GUILayout.Space(12);
				GuideLabel(article.SecondHeading,sectionStyle);GuideBodyText(article.SecondBody,article.ColoredSecond);DrawGuidePictures(article.Id,2);
				if(article.Id=="chronicle.honors") DrawHonorGuide();
				if(article.Id=="chronicle.points" || article.Id=="creature.training") DrawGuideCurrencies();
				GuideLinks(article,2);GUILayout.Space(16);
				}
				if(article.Id=="field.index")
					foreach(var entry in guideIndex.Species)
						if(GuideButton(entry.Title,rowStyle)) queuedAction=entry.Select;
				if(article.Id is "traits.index" or "aspects.index" or "attr.index")
				{
					foreach(var entry in guideIndex.Categories[article.Category])
					{
						if(entry==article || entry.Category!=article.Category) continue;
						GUILayout.BeginHorizontal();
						GUILayout.Label(GuideSymbol(entry),GUILayout.Width(24),GUILayout.Height(24));
						if(GuideButton(entry.Title,rowStyle,true)) queuedAction=entry.Select;
						GUILayout.EndHorizontal();
						GuideLabel(entry.Summary??entry.FirstBody,labelStyle);
						GUILayout.Space(10);
					}
				}
				if(article.Id=="admin.start") DrawCommandGuide();
				if(article.Id!="admin.start" || commandsVisible) GuideLabel("Related articles",sectionStyle);
				foreach(string id in article.Related)
				{
					guideIndex.Pages.TryGetValue(id,out var related);
					if(related!=null && VisibleArticle(related) && GuideButton(related.Title,buttonStyle)) queuedAction=related.Select;
				}
			}
			GUILayout.EndScrollView();GUILayout.EndHorizontal();
		}
	}
}
