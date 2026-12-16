using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionMenu
	{
		private sealed class GuideArticle
		{
			internal readonly string Id, Category, Title, FirstHeading, FirstBody, SecondHeading, SecondBody, SearchText;
			internal readonly string[] Related;
			internal GuideArticle(string id,string category,string title,string firstHeading,string firstBody,string secondHeading,string secondBody,string keywords,string related)
			{
				Id=id;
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
				SearchText=string.Join(" ",Category,Title,FirstHeading,FirstBody,SecondHeading,SecondBody,keywords);
			}
		}
		private static class Handbook
		{
			internal static readonly GuideArticle[] Articles={
			new GuideArticle("start.first", "Getting started", "Your First Companion", "Recruiting", "A domesticated creature, a summon and a claimed follower have different permissions. Open Nearby, select a creature, then open its Creature Book to see whether Claim or Follow is available.", "Travelling together", "Following tames, summons and borrowed companions share follower slots. Hold parks a follower. If a summon arrives while your slots are full, check Summons for it.", "tame recruit slots stay", "start.ownership start.staff"),
			new GuideArticle("start.ownership", "Getting started", "Ownership and Loans", "Lend a companion", "Open the claimed creature’s book and choose Make loanable. This parks it and lets another player borrow it. The borrower can issue orders during the loan.", "Get it back", "Use Return loan as the borrower or Recall loan as the owner. Unfollowing frees a follower slot and keeps the loan active. Each handler builds a personal Bond.", "transfer release permissions owner borrower", "care.trust_bond start.first"),
			new GuideArticle("start.staff", "Getting started", "Command Staff", "Choose recipients", "Equip the staff and left-click followers in range to mark or unmark them. Right-click to open the staff command menu to review the selected names, available abilities and costs.", "Choose a target", "A yellow plus marks a friendly, an orange-red crosshair marks an enemy and aqua marks an item or resource. For Guardian, select the acting follower and mark the ally to protect. For Haul, mark a dropped item.", "marks aim range guardian focus fire friendly aggression", "class.warden start.hud"),
			new GuideArticle("start.hud", "Getting started", "Reading the Follower HUD", "Read a follower card", "The letter shows combat mode: A is Aggressive, D Defensive and P Passive. A red crossed marker means the follower is unavailable for normal commands. Check its roster entry for its last reported state.", "Adjust the display", "Open Settings → Follower HUD to change layout, placement and scale. Simple mode hides combat-mode letters. Mood and activity indicators describe the companion’s current condition.", "simple compact detailed range lost combat mode", "start.staff care.moods"),
			new GuideArticle("care.trust_bond", "Wellbeing", "Trust, Bond and Reliability", "Who shares each value?", "Trust is the creature’s familiarity with its keepers. Bond belongs to a particular handler. A borrower can have a different Bond with the same creature. Inspect Relationships on its Temperament page to see your own value.", "Reliability", "Reliability belongs to the creature and helps it respond consistently. Higher Trust, Bond and Reliability reduce misbehavior risk. Check its available training actions before spending points.", "conditioning handling trust party loyalty", "care.behavior start.ownership"),
			new GuideArticle("care.moods", "Wellbeing", "Moods and Personality", "Read the mood line", "The first word rates overall wellbeing. The next names a prominent feeling, such as Tense when stress stands out. An owner sample comes from the peer simulating the creature; a checkpoint is its last saved reading.", "Choose care", "Read the observation under the mood, then hover the emotion bars for details. Hunger, injury, rest and familiar company can affect the current sample. Personality bars describe lasting tendencies. A surviving companion credited in a verified boss defeat can gain up to 15 Happiness for eight minutes, once per 30 minutes.", "happiness stress emotions temperament traits mood", "care.rest_sleep care.behavior"),
			new GuideArticle("care.behavior", "Wellbeing", "Misbehavior and Recovery", "When an order fails", "Inspect the creature’s mood and episode in Temperament. Nearby players get a warning at Severe and Extreme, for hostile or destructive behavior, and when a bond breaks. A frightened creature may flee; a tired one may pause.", "Help it settle", "Move an injured companion to safety. Offer suitable food when hungry, allow rest, or use Console when available. Watch the next sample and episode state before issuing another order.", "episode disobey recovery console guidance", "care.moods care.trust_bond"),
			new GuideArticle("care.rest_sleep", "Wellbeing", "Rest, Sleep and Recovery", "Sleep", "Use Sleep in the Creature Book to settle a companion or wake it. Danger interrupts sleep. Summons can go dormant and golems can enter standby. Check the creature’s sleep settings to control automatic sleep.", "Rest and feeding", "Rest is a Beastmaster ability. Select the beast and inspect the ability tile for range, availability and cooldown. Feed a hungry creature appropriate food and watch actual health and fatigue changes.", "recovery fatigue wake dormant healing", "class.beastmaster care.moods"),
			new GuideArticle("creature.training", "Companions", "Training and Attributes", "Combat and care", "Fortitude protects against physical hits. Resilience protects against elemental damage. Strength helps melee attacks and Precision helps ordinary projectiles. Combat trains Vitality and Agility. Healing and revival train Recovery.", "Travel, Rest and work", "Use Soul Essence or golem Anima Dust to gain training XP. Spend TP to add ranks. Reset allocations returns all invested attribute TP for 100 Soul Essence or 100 Anima Dust for golems. Travel trains Agility, Endurance and Discipline. Potency improves Rest healing. Focus shortens the next Rest cooldown. Ingenuity speeds up harvesting strikes without changing yield or player cooldowns. Tree damage can train it. Hover over an attribute for details.", "training attributes TP damage healing harvesting", "creature.stars care.rest_sleep"),
			new GuideArticle("creature.stars" , "Companions", "Stars, Modifiers and Traits", "Inspect the individual", "The Creature Book header shows stars. Traits/Modifiers lists the traits and modifiers available on that creature. Show modifiers changes the displayed names. The available star range and modifiers depend on the host’s setup.", "Size and constructs", "Shrink and Resize control the companion’s displayed size. Returning to true size restores that creature’s size. Golems use forms, cores and modules; inspect their Modifications page for available operations.", "star limit shrink resize training modifiers", "class.artificer care.moods"),
			new GuideArticle("class.leadership", "Classes", "Leadership and Progression", "Choose a class", "Open Player → Classes to see current skill levels, available points and requirements for selecting a specialization. Open Abilities to preview each rank and its cost before confirming changes.", "Read your history", "Leadership and the four specializations keep separate progression records. Chronicle shows lifetime awarded XP and the highest recorded level. Purchased points and extra points earned through practice have separate totals.", "points xp practice respec rank", "chronicle.records class.summoner"),
			new GuideArticle("class.summoner", "Classes", "Summoner and Soul Essence", "Manage summons", "Open Summons to find your existing summons, including ones outside the loaded area. A living summon still occupies staff capacity for its caster while parked or loaned.", "Recall or Subsume", "Spirit Recall previews the Soul Essence recoverable when dismissing a summon permanently. Subsume is a separate paid ability. Review its targets and cost before confirming. Chronicle keeps recovered and spent Essence separate.", "currency soul ward bind circle lifetime dismissal", "chronicle.records start.staff"),
			new GuideArticle("class.beastmaster", "Classes", "Beastmaster", "Care for your pack", "Use the Creature Book to check a tamed beast’s Bond, Rest and available skills. Prevent Breeding pauses mating and birth for designated beasts. Existing pregnancies can resume once the toggle is off.", "Field orders", "Forage gathers wild food between fights; open the beast’s pack for its harvest. For Pack Hunt, select two ready beasts and mark a hostile target. Inspect ability tiles for current requirements.", "treasure hunting pack taming forage babies", "care.rest_sleep start.staff"),
			new GuideArticle("class.warden", "Classes", "Warden", "Assign work", "Select eligible tamed workers with the staff. Aim at or mark a tree, log, mineral deposit or damageable boulder for Work Detail. Mark dropped items for Haul and a chest for Stockpile.", "Support orders", "Rations consumes suitable food from inventory or cargo. Revival Duty uses health mead and an eligible casualty. Inspect its targeting settings before sending a medic. Hauled and deposited units are separate stages of the same cargo.", "rations revive logistics chest deposit wood ore", "start.staff chronicle.records"),
			new GuideArticle("class.artificer", "Classes", "Artificer", "Build and service a golem", "Prepare a form and the required components at the construct workbench, then assemble and animate the kit. The golem’s book shows its current mode, condition and modification options.", "Track your work", "Inspect the core and module requirements before spending Anima Dust. Repair restores missing health. Reclaim recovers the construct as a kit; waking or redeploying the same recorded construct does not earn another Stonewright animation.", "construct kit infuse reclaim dust repair modules", "chronicle.milestones start.staff"),
			new GuideArticle("chronicle.hall", "Chronicle", "Hall of Companions", "Compare records", "Player → Chronicle → Hall of Companions compares retained personal snapshots. All Records shows minimums and the top three. Stable companion IDs break ties.", "Read History", "Open a portrait or leaderboard entry for the read-only Book. Select a badge to see its ranks. Use Edit to review duplicate records only when certain they belong to one creature. Names can change. Treasure an owned companion from its live History. Edit its card to pick a title or write a private note. Memorial keeps confirmed permanent losses. The same note follows the companion there. Back returns to your page.", "gallery records history", "chronicle.records"),
			new GuideArticle("chronicle.records", "Chronicle", "Your Chronicle", "Find a record", "Open Player → Chronicle. Overview links to Companions, Combat, Progression, Resources and Milestones. Use the named choices at the top of a section to change the view.", "Interpret totals", "History travels with the character. Recording dates depend on when the underlying metric was introduced. Boss, starred and elite kills can overlap. A resource can be hauled and deposited, so adding both totals would count it twice.", "statistics since world source unavailable", "chronicle.milestones class.leadership"),
			new GuideArticle("chronicle.milestones", "Chronicle", "Milestones and Deeds", "Read your medals", "Deeds grant a single medal. Short tracks only grant their listed rarities. A Gold-only award does not give Bronze or Silver. Some completed five-stage tracks offer an extra Mythic challenge.", "Find a goal", "Combine topic, class and award filters. Mythic shows standalone awards and bonus stages. Select a card for its requirements, actual rewards and recorded dates. Archived medals stay in your collection.", "medal cabinet reward achievement", "chronicle.points chronicle.records"),
			new GuideArticle("chronicle.points", "Chronicle", "Medal Points", "Read the collection", "Medal Points (MP) come from Milestones and Deeds. Each rarity shows earned medals out of the available collection and its usual MP reward. Bronze 20, Silver 50, Gold 100, Platinum 200, Legendary 500, Mythic 1,000. Open a card for exact values. Each medal pays once.", "Claim Rewards", "Earned MP is your lifetime total. Unclaimed MP is your remaining balance. In your world or on a host accepting portable saves, open Milestones and select Claim Rewards. Enter an amount or choose Claim all, select Soul Essence or Anima Dust, then confirm. Each MP gives one unit. You keep your medals and cannot withdraw the same points twice.", "medal currency claim achievement soul essence anima dust", "chronicle.milestones chronicle.records"),
			};
		}
		private static bool compendiumOpen;
		private static string guideQuery="",guideCategory;
		private static GUIStyle guideSectionStyle;
		private static GuideArticle guideArticle;
		private static Vector2 guideRail,guideBody;
		private static void GuideBack()
		{
			if(guideArticle!=null) { guideArticle=null;guideBody=Vector2.zero; }
			else compendiumOpen=false;
		}
		private static void SelectArticle(GuideArticle article)
		{
			guideArticle=article; guideCategory=article.Category;guideBody=Vector2.zero;
		}
		private static int GuideMatch(string text,int start) => text.IndexOf(guideQuery,start,StringComparison.OrdinalIgnoreCase);
		private static bool MatchesGuideSearch(GuideArticle article) => guideQuery.Length==0 || GuideMatch(article.SearchText,0)>=0;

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
				if(guideMarks.Count>=128) guideMarks.Clear();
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
		private static void GuideLabel(string text,GUIStyle style)
		{
			GUILayout.Label(text,style);
			HighlightGuide(text,style);
		}
		private static bool GuideButton(string text,GUIStyle style,bool tooltip=false)
		{
			bool clicked=GUILayout.Button(new GUIContent(text,tooltip?text:null),style);
			HighlightGuide(text,style);
			return clicked;
		}
		private static void DrawCompendium(float width)
		{
			GUILayout.BeginHorizontal(Grow);
			GUILayout.BeginVertical(GUILayout.Width(Mathf.Clamp(width*.28f,165,325)),Grow);
			GUILayout.Label("Search articles",sectionStyle);
			string query=GUILayout.TextField(guideQuery,100);
			if(query!=guideQuery){guideQuery=query;guideRail=Vector2.zero;}
			guideRail=GUILayout.BeginScrollView(guideRail,Grow);
			guideCategory ??= Handbook.Articles[0].Category;
			bool searching=guideQuery.Length>0;
			string previous=null;bool any=false;
			foreach(var a in Handbook.Articles)
			{
				if(!MatchesGuideSearch(a)) continue;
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
							queuedAction=()=>guideCategory=expanded ? "" : a.Category;
					}
				}
				if(!searching && guideCategory!=a.Category) continue;
				GUILayout.BeginHorizontal();
				GUILayout.Space(20);
				if(GuideButton(a.Title,guideArticle==a ? activeRowStyle : rowStyle,true))
					queuedAction=()=>SelectArticle(a);
				GUILayout.EndHorizontal();
			}
			if(!any) GUILayout.Label("No matching articles.",labelStyle);
			GUILayout.EndScrollView();GUILayout.EndVertical();GUILayout.Space(12);
			guideBody=GUILayout.BeginScrollView(guideBody,Grow);
			var article=guideArticle;
			GuideLabel(article?.Title??"Compendium",titleStyle);
			if(article==null)
			{
				GUILayout.Label("Choose a guide",sectionStyle);
				foreach(var a in Handbook.Articles)
					if((a.Id=="start.first" || a.Id=="start.staff" || a.Id=="care.moods" || a.Id=="chronicle.records") && GuideButton(a.Title,buttonStyle)) queuedAction=()=>SelectArticle(a);
			}
			else
			{
				int branch=article.Id switch { "class.summoner"=>0,"class.beastmaster"=>1,"class.warden"=>2,"class.artificer"=>3,"class.leadership"=>4,_=>-1 };
				var banner=GUILayoutUtility.GetRect(1,6,GUILayout.ExpandWidth(true));
				FillChronicle(banner,branch==4?new Color(.94f,.91f,.82f):branch>=0?creaturePageStyles[branch].Accent:metals[2]);
				GuideLabel(article.FirstHeading,sectionStyle);GuideLabel(article.FirstBody,labelStyle);GUILayout.Space(12);
				GuideLabel(article.SecondHeading,sectionStyle);GuideLabel(article.SecondBody,labelStyle);GUILayout.Space(16);
				GuideLabel("Related articles",sectionStyle);
				foreach(string id in article.Related)
				{
					var related=Array.Find(Handbook.Articles,a=>a.Id==id);
					if(related!=null && GuideButton(related.Title,buttonStyle)) queuedAction=()=>SelectArticle(related);
				}
			}
			GUILayout.EndScrollView();GUILayout.EndHorizontal();
		}
	}
}
