using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionMenu
	{
		private static readonly string[][] hallViews={new[]{"Record Holders","All Records"},new[]{"All","Treasured","Earned"},new[]{"Fallen"}};
		private static readonly string[] hallTabs={"Hall of Fame","Honored Companions","Memorial"};
		private static readonly int[] hallFilters=new int[3],hallPages=new int[6];
		private static readonly Dictionary<(string Species,bool Fallen),RenderTexture> hallIcons=new();
		private static void ClearHallIcons()
		{
			foreach(var texture in hallIcons.Values)
				if(texture){ texture.Release(); UnityEngine.Object.Destroy(texture); }
			hallIcons.Clear(); hallSpeciesNames.Clear();
		}
		private static HallArchive.Entry reviewPair;
		private static int reviewIndex;
		private static int hallTab,hallView=-1,hallRevision=-1,hallSheet;
		private static HallArchive.Entry hallSelection;
		private static HallArchive.Entry[] hallCards;
		private static readonly Dictionary<HallArchive.Entry,(string Name,string Value)[]> hallRecords=new();
		private static Vector2 hallScroll;
		private static HistoryPage hallHistory;
		private static GUIStyle hallInput;
		private static readonly Dictionary<HallArchive.Entry,HallRank[]> badgeCache=new();
		private static string HallSummary(HallArchive.Entry entry)
			=>string.Join(" · ",HallRank.Highest(entry.Awards).Select(rank=>rank.Caption));
		private static HallSnapshot hallSource;
		private static void ResetHall()
		{
			hallFocus=-1;hallSubmit=false;hallTargets=0;
			hallTab=0; hallRevision=hallView=-1;
			Array.Clear(hallFilters,0,3); Array.Clear(hallPages,0,6);
			ClearHallIcons(); hallRecords.Clear(); badgeCache.Clear(); hallCards=null;
			HallBack();
		}
		private static bool hallEditing,hallTreasure;
		private static bool HallEditing=>IsOpen && ShowsPlayer && AbilityUi.ChroniclePage && section==6 && hallEditing;
		private static HallHonor hallTitle;
		private static string hallNote,hallError;
		private static void StopHallEdit()
		{
			if(hallEditing) renameClosedFrame=Time.frameCount;
			hallEditing=false; hallNote=hallError=null;
		}
		private static readonly string[] hallBookTabs={"Summary","Stats","Training","Personality","Equipment","History","Honors","Mount"};
		private static string focusFamily;
		private static int hallFocus=-1,hallTargets;
		private static bool hallSubmit;
		private static bool HallTarget(Rect r,HallArchive.Entry e,HallRank rank)
		{
			if(Event.current.type!=EventType.Repaint || hallTargets++!=hallFocus) return false;
			FillChronicle(new Rect(r.x,r.y,r.width,2),metals[2]);
			if(rank!=null) bookHint=rank.Tip(e.History);
			if(!hallSubmit) return false;
			hallSubmit=false;return true;
		}
		private static bool HallKeys()
		{
			var input=BepInEx.UnityInput.Current;
			bool back=input.GetKeyDown(KeyCode.JoystickButton1);
			if(back && hallSelection!=null){HallBack();return true;}
			if(hallEditing || reviewPair!=null) return false;
			int move=(input.GetKeyDown(KeyCode.DownArrow)||input.GetKeyDown(KeyCode.JoystickButton5)?1:0)
				-(input.GetKeyDown(KeyCode.UpArrow)||input.GetKeyDown(KeyCode.JoystickButton4)?1:0);
			if(hallSelection!=null)
			{
				int step=(input.GetKeyDown(KeyCode.RightArrow)||input.GetKeyDown(KeyCode.JoystickButton0)?1:0)
					-(input.GetKeyDown(KeyCode.LeftArrow)?1:0);
				if(step!=0){bookTab=(bookTab+step+hallBookTabs.Length)%hallBookTabs.Length;hallScroll=Vector2.zero;}
				hallScroll.y=Math.Max(0,hallScroll.y+move*37);
				return step!=0 || move!=0;
			}
			if(hallTargets==0) return false;
			if(move!=0){hallFocus=hallFocus<0?0:(hallFocus+hallTargets+move)%hallTargets;return true;}
			if(input.GetKeyDown(KeyCode.Return)||input.GetKeyDown(KeyCode.JoystickButton0))
			{
				if(hallFocus<0 || hallFocus>=hallTargets) hallFocus=0;
				hallSubmit=true;return true;
			}
			return false;
		}
		private static int bookTab,drawnTab=-1;
		private static bool fromPreview;
		private static Character bookBody;
		private static HallFacts bookFacts;
		private static void OpenHallBook(HallArchive.Entry e,int target=0,bool overview=false)
		{
			focusFamily=null;hallSubmit=false;hallSelection=e;bookTab=target;hallSheet=0;drawnTab=-1;fromPreview=overview;
			hallSource=null;bookBody=null;bookFacts=null;hallScroll=Vector2.zero;
		}
		private static void HallBack()
		{
			StopHallEdit();
			if(fromPreview && section==6) Go(0);
			fromPreview=false;bookBody=null;bookFacts=null;drawnTab=-1;
			reviewPair=null;reviewIndex=0;
			hallSelection=null; hallSource=null; hallHistory=null;
			hallSheet=0; hallScroll=Vector2.zero;
		}
		private static readonly Dictionary<string,string> hallSpeciesNames=new();
		private static string HallSpecies(HallSnapshot h)
		{
			if(hallSpeciesNames.TryGetValue(h.Species,out string label)) return label;
			return hallSpeciesNames[h.Species]=ResolveHallSpecies(h);
		}
		private static string ResolveHallSpecies(HallSnapshot h)
		{
			var form=HallForm(h);
			if(form!=null) return form.Name;
			var prefab=ZNetScene.instance?ZNetScene.instance.GetPrefab(h.Species):null;
			var character=prefab?prefab.GetComponent<Character>():null;
			string label=character?character.m_name:h.Species;
			if(!string.IsNullOrEmpty(label) && label[0]=='$' && Localization.instance!=null)
			{
				string local=Localization.instance.Localize(label);
				if(!string.IsNullOrEmpty(local) && !local.StartsWith("[") && !local.StartsWith("$")) return local;
			}
			if(character && !string.IsNullOrEmpty(label) && !label.StartsWith("$")) return label;
			return string.IsNullOrEmpty(h.Species) || h.Species.StartsWith("#")?"Unknown species":h.Species.Replace('_',' ');
		}
		private static string HallName(HallSnapshot h)
		{
			if(string.IsNullOrWhiteSpace(h.Name) || h.Name==h.Species) return HallSpecies(h);
			if(h.Name.StartsWith("$enemy_",StringComparison.Ordinal) && Localization.instance!=null && !h.Name.Contains(" "))
			{
				string local=Localization.instance.Localize(h.Name);
				return local.StartsWith("[") || local.StartsWith("$")?HallSpecies(h):local;
			}
			return h.Name;
		}
		private static string HallStamp(HallSnapshot h)=>h.Observed>0 && h.Observed<=DateTime.MaxValue.Ticks
			? new DateTime(h.Observed,DateTimeKind.Utc).ToLocalTime().ToString("g"):"date unknown";
		private static string HallState(HallSnapshot h)=>h.Status==HallStatus.LastKnown?"Last known":h.Status.ToString();
		private static void HallText(Rect r,string text,GUIStyle style,string tip=null)
		{
			BookText(r,text?.Replace('<','‹').Replace('>','›'),style,tip?.Replace('<','‹').Replace('>','›'));
		}
		private static string HallIdentity(HallSnapshot h)=>HallSpecies(h)+" · "+classes[Mathf.Clamp(h.Branch,0,3)]+(h.Stars>0?" · "+h.Stars+"★":"");
		private static void HallPortrait(Rect rect,HallSnapshot h,int branch)
		{
			FillChronicle(rect,creaturePageStyles[branch].Accent);
			FillChronicle(new Rect(rect.x+1,rect.y+1,rect.width-2,rect.height-2),Color.Lerp(new Color(.21f,.19f,.16f),creaturePageStyles[branch].Accent,.09f));
			HallIcon(new Rect(rect.x+4,rect.y+4,rect.width-8,rect.height-8),h,branch);
		}
		private static ConstructChassis HallForm(HallSnapshot h)
		{
			if(h.Branch!=(int)CompanionKind.Construct) return null;
			foreach(var shape in ConstructChassis.All) if(shape.Prefab==h.Species) return shape;
			return null;
		}
		private static void HallIcon(Rect rect,HallSnapshot h,int branch)
		{
			if(Event.current.type!=EventType.Repaint) return;
			var key=(h.Species,h.Status==HallStatus.Fallen);
			if(!hallIcons.TryGetValue(key,out var surface) && ZNetScene.instance && ObjectDB.instance)
			{
				Sprite icon=ConstructPatches.FormIcon(HallForm(h));
				var prefab=ZNetScene.instance.GetPrefab(h.Species);
				var drops=prefab?prefab.GetComponent<CharacterDrop>():null;
				if(!icon && drops && drops.m_drops!=null) foreach(var drop in drops.m_drops)
				{
					var item=drop.m_prefab?drop.m_prefab.GetComponent<ItemDrop>():null;
					if(item && item.m_itemData?.m_shared?.m_itemType==ItemDrop.ItemData.ItemType.Trophy &&
						item.m_itemData.m_shared.m_icons?.Length>0 && (icon=item.m_itemData.GetIcon())) break;
				}
				if(icon && icon.texture)
				{
					var gray=key.Item2?ConstructAppearance.GrayscaleIcon(icon):null;
					if(gray) icon=gray;
					var material=new Material(Canvas.GetDefaultCanvasMaterial()){hideFlags=HideFlags.HideAndDontSave,mainTexture=icon.texture};
					surface=new RenderTexture(64,64,0,RenderTextureFormat.ARGB32){hideFlags=HideFlags.HideAndDontSave};
					try { SpriteSurface.Render(icon,surface,material); }
					finally
					{
						UnityEngine.Object.Destroy(material);
						if(gray){ UnityEngine.Object.Destroy(gray.texture); UnityEngine.Object.Destroy(gray); }
					}
				}
				hallIcons[key]=surface;
			}
			if(surface) GUI.DrawTexture(rect,surface);
			else GUI.DrawTexture(rect,TemperamentIcons.Get(classGlyphs[branch]));
		}
		private static void HallChoices(Rect row,string[] choices,ref int current)
		{
			for(int i=0;i<choices.Length;i++)
			{
				var cell=GridCell(row,i,choices.Length);
				var style=current==i?activeNavigationTab:navigationTab;
				int original=style.fontSize;
				var text=new GUIContent(choices[i]);
				while(style.fontSize>11 && style.CalcSize(text).x>cell.width) style.fontSize--;
				if(GUI.Button(cell,text,style)) current=i;
				style.fontSize=original;
				if(cell.Contains(Event.current.mousePosition)) bookHint=choices[i];
			}
		}
		private static void DrawHall(Rect r,Player player)
		{
			var hall=Chronicle.Hall(player);
			if(hall==null){ BookText(Slice(r,0,36),"Hall unavailable. Check Chronicle recording or archive compatibility.",labelStyle); return; }
			if(hallSelection!=null && hall.Find(hallSelection.History.Key)!=hallSelection) HallBack();
			if(reviewPair!=null && hallSelection!=null){DrawLinkReview(r,player,hall);return;}
			if(hallEditing && hallSelection!=null){ DrawHallEdit(r,player,hall,hallSelection); return; }
			if(hallSelection!=null)
			{
				if(hallRevision!=hall.Revision)
				{
					hallSource=null;
					RebuildHallRecords(hall);
					hallRevision=hall.Revision;
					hallView=-1;
				}
				DrawHallHistory(r,hallSelection); return;
			}
			if(Event.current.type==EventType.Repaint) hallTargets=0;
			HallChoices(Slice(r,0,29),hallTabs,ref hallTab);
			HallChoices(Slice(r,33,27),hallViews[hallTab],ref hallFilters[hallTab]);
			int view=(hallTab==0?0:hallTab==1?2:5)+hallFilters[hallTab];
			if(hallRevision!=hall.Revision || hallView!=view)
			{
				hallRevision=hall.Revision; hallView=view;
				RebuildHallRecords(hall);
				hallCards=view==0?HallBoard.Holders(hall).ToArray():view==5?hall.Memorial().ToArray():view>=2 && view<=4?hall.Honored(view-2).ToArray():Array.Empty<HallArchive.Entry>();
			}
			int count=view==1?HallBoard.All.Length:hallCards.Length;
			string coverage=hall.Full || hall.Count>=HallArchive.Capacity?"Archive full · New entries cannot be saved":"Partial history · "+hall.Count+" retained";
			BookText(Slice(r,61,22),coverage+(hallTab==0?"   ·   Ranking info (i)":hallTab==2?"   ·   Fallen · "+count:"   ·   "+hall.FreeTreasures+" treasure slots free"),labelStyle);
			if(hallTab==0) PlayerHint(Slice(r,61,22),"Only retained snapshots qualify. Higher values lead. Equal values use the same permanent companion key order every time. The first entry holds the record.");
			float height=Math.Max(1,r.height-119);
			int cols=r.width>=580?2:1, rows=Mathf.Clamp((int)(height/191),1,3);
			int size=cols*rows, last=Math.Max(0,(count-1)/size);
			int index=hallPages[view]=Mathf.Clamp(hallPages[view],0,last);
			if(count==0) BookText(Slice(r,95,40),view==0?"No qualifying leaders yet. See All Records for minimums.":view==4?"No significant honors recorded yet.":view==5?"No confirmed permanent losses.":"Treasure a companion from its History to remember it here.",labelStyle);
			for(int i=0;i<size && index*size+i<count;i++)
			{
				int at=index*size+i;
				var tile=GridCell(Slice(r,85+i/cols*height/rows,height/rows-4),i%cols,cols);
				FillChronicle(tile,new Color(.21f,.19f,.16f,.96f));
				var inner=new Rect(tile.x+7,tile.y+3,tile.width-14,tile.height-6);
				if(view==1) DrawHallBoard(inner,HallBoard.All[at],hall);
				else DrawHallCard(inner,hallCards[at]);
			}
			var footer=Slice(r,r.height-30,28);
			if(index>0 && GUI.Button(GridCell(footer,0,3),"Previous",buttonStyle)) hallPages[view]--;
			BookText(GridCell(footer,1,3),$"{index+1} / {last+1}",creaturePageStyles[0].Caption);
			if(index<last && GUI.Button(GridCell(footer,2,3),"Next",buttonStyle)) hallPages[view]++;
		}
		private static void RebuildHallRecords(HallArchive hall)
		{
			hallRecords.Clear(); badgeCache.Clear();
			foreach(var group in HallBoard.All.SelectMany(b=>b.Winners(hall),(b,e)=>(Board:b,Entry:e)).GroupBy(x=>x.Entry))
				hallRecords[group.Key]=group.Select(x=>(x.Board.Name,x.Board.Format(group.Key.History[x.Board.Stat]))).ToArray();
		}
		private static void DrawHallBoard(Rect r,HallBoard b,HallArchive hall)
		{
			InkIcon(new Rect(r.x+3,r.y+4,21,21),ChronicleArt.Symbol(4),metals[2]);
			BookText(new Rect(r.x+32,r.y,r.width-33,28),b.Name,milestoneTitle);
			var leaders=hall.Leaders(b.Stat);
			bool qualifies=leaders.Count>0 && leaders[0].History[b.Stat]>=b.Minimum;
			string threshold=b.Format(b.Minimum);
			BookText(Slice(r,29,22),qualifies?"Minimum · "+threshold:"Qualify with "+threshold,labelStyle);
			if(!qualifies)
			{
				BookText(Slice(r,60,26),leaders.Count==0?"No recorded value":"No qualifying result yet",labelStyle); return;
			}
			float step=Math.Min(43,(r.height-54)/3);
			for(int i=0;i<leaders.Count;i++)
			{
				var e=leaders[i]; var h=e.History; double value=h[b.Stat];
				if(value<b.Minimum) break;
				bool tie=i>0 && leaders[i-1].History[b.Stat]==value || i+1<leaders.Count && leaders[i+1].History[b.Stat]==value;
				var row=Slice(r,53+i*step,step-3);
				if(HallTarget(row,e,null) || ChronicleTile(row)) OpenHallBook(e);
				Color metal=i==0?metals[2]:i==1?metals[1]:metals[0];
				InkIcon(new Rect(row.x+4,row.center.y-13,26,26),ChronicleArt.Symbol(3),metal);
				BookText(new Rect(row.x+4,row.center.y-10,26,20),(i+1).ToString(),overviewCenter);
				string name=HallName(h);
				bool same=false;
				for(int j=0;j<leaders.Count;j++)
					if(j!=i && string.Equals(HallName(leaders[j].History),name,StringComparison.CurrentCultureIgnoreCase)) same=true;
				float valueWidth=row.width*.32f;
				var label=new Rect(row.x+36,row.y,row.width-valueWidth-40,19);
				HallText(label,name+(tie?"  ·  tied":""),milestoneTitle);
				HallText(Slice(label,18,row.height-17),same?HallSpecies(h)+(h.Stars>0?" "+h.Stars+"★":"")+" · "+HallStamp(h):HallState(h)+" · "+HallSpecies(h),overviewLeft);
				BookText(new Rect(row.xMax-valueWidth,row.y,valueWidth-7,row.height),b.Format(value),overviewRight);
				if(row.Contains(Event.current.mousePosition)) bookHint=(name+" · "+HallIdentity(h)+" · "+HallState(h)+"\nVerified "+HallStamp(h)+" · "+b.Format(value)).Replace('<','‹').Replace('>','›');
			}
		}
		private static readonly Dictionary<int,HallRank> hallHonorRows=new();
		private static readonly Dictionary<int,int> hallRecordRows=new();
		private static void DrawHonorBadge(Rect hit, HallRank rank)
		{
			var glyph=rank.Family switch{
			"Odds"=>TemperamentIcons.Glyph.Shield,
			"Travel"=>TemperamentIcons.Glyph.Compass,
			"Angel"=>TemperamentIcons.Glyph.Feather,
			"Keeper"=>TemperamentIcons.Glyph.Flame,
			"Cargo"=>TemperamentIcons.Glyph.Group,
			"Defier"=>TemperamentIcons.Glyph.Spirit,
			"Streak"=>TemperamentIcons.Glyph.Blades,
			"Beloved"=>TemperamentIcons.Glyph.Happy,"Renown"=>TemperamentIcons.Glyph.Star,
				"Combat"=>TemperamentIcons.Glyph.Blades,"Support"=>TemperamentIcons.Glyph.Shield,
				"Bosses"=>TemperamentIcons.Glyph.Flame,"Training"=>TemperamentIcons.Glyph.Book,
				"Family"=>TemperamentIcons.Glyph.Group,"Bond"=>TemperamentIcons.Glyph.Spirit,
				"Trust"=>TemperamentIcons.Glyph.ShieldCheck,_=>TemperamentIcons.Glyph.Sun};
			var gold=rank.Family switch{ "Combat"=>new Color(.92f,.59f,.38f),"Support"=>new Color(.62f,.82f,.89f),
				"Family"=>new Color(.71f,.83f,.52f),"Training"=>new Color(.78f,.72f,.92f),_=>metals[2] };
			InkIcon(new Rect(hit.x+6,hit.y,17,17),TemperamentIcons.Get(glyph),gold);
			for(int p=0;p<rank.Rank;p++) FillChronicle(new Rect(hit.center.x-2*rank.Rank+p*4,hit.y+19,3,2),gold);
		}
		private static void DrawRecordBadge(Rect hit,int index,Color accent)
		{
			InkIcon(new Rect(hit.center.x-9,hit.center.y-9,18,18),ChronicleArt.Symbol(index==0?4:3),index==0?metals[2]:accent);
		}
		private static void DrawHallCard(Rect r,HallArchive.Entry e)
		{
			var h=e.History; int branch=Mathf.Clamp(h.Branch,0,3);
			var theme=creaturePageStyles[branch];
			var accent=hallTab==2?metals[2]:theme.Accent;
			FillChronicle(new Rect(r.x-7,r.y-3,3,r.height+6),accent);
			HallPortrait(new Rect(r.x+3,r.y+3,58,58),h,branch);
			if(e.Treasured) BookText(new Rect(r.x+43,r.y+39,21,23),"★",milestoneTitle);
			var header=new Rect(r.x+70,r.y,r.width-74,25);
			HallText(header,HallName(h)+(e.Title==0?"":" · "+HallRank.Label(e.Title)),theme.Title);
			HallText(Slice(header,24,20),HallIdentity(h),theme.Caption);
			HallText(Slice(header,43,20),HallState(h)+" · Verified "+HallStamp(h),overviewLeft);
			if(!hallRecords.TryGetValue(e,out var lines)) lines=Array.Empty<(string,string)>();
			float y=64;
			int shownRecords=Math.Min(3,lines.Length);
			if(hallTab==2)
			{
				var loss=MemorialLoss.Read(h);
				HallText(Slice(r,y,22),loss.Summary,labelStyle,loss.Tip);
				y+=23;
				shownRecords=Math.Min(shownRecords,Math.Max(0,(int)((r.height-33-y-(e.Awards!=0?22:0))/20)));
			}
			for(int i=0;i<shownRecords;i++)
			{
				var line=Slice(r,y,i==0?24:20);
				DrawRecordBadge(new Rect(r.x+4,line.center.y-9,18,18),i,accent);
				var record=lines[i];
				BookText(new Rect(r.x+28,line.y,r.width*.61f-28,line.height),record.Name,i==0?milestoneTitle:overviewLeft);
				BookText(new Rect(r.x+r.width*.61f,line.y,r.width*.39f-5,line.height),record.Value,overviewRight);
				PlayerHint(line,record.Name+" · "+record.Value); y+=line.height;
			}
			var actions=Slice(r,r.height-29,28);
			var body=Slice(r,0,lines.Length==0 && hallTab!=2?y+23:y);
			if(HallTarget(body,e,null) || GUI.Button(body,GUIContent.none,GUIStyle.none)) OpenHallBook(e);
			if(lines.Length==0 && hallTab!=2)
			{
				HallText(Slice(r,y,22),e.Treasured?"Treasured":"Earned honors",labelStyle);
				y+=23;
			}
			if(e.Awards!=0)
			{
				var honors=Slice(r,y,22);
				if(!badgeCache.TryGetValue(e,out var badges)) badgeCache[e]=badges=HallRank.Highest(e.Awards).OrderByDescending(b=>b.Rank).ToArray();
				int shown=Math.Min(4,badges.Length);
				for(int i=0;i<shown;i++)
				{
					var rank=badges[i];
					var hit=new Rect(r.x+i*32,honors.y,30,22);
					DrawHonorBadge(hit,rank);
					if(Event.current.type==EventType.Repaint && hit.Contains(Event.current.mousePosition)) PlayerHint(hit,rank.Tip(h));
					if(HallTarget(hit,e,rank) || GUI.Button(hit,GUIContent.none,GUIStyle.none)){ OpenHallBook(e,6);focusFamily=rank.Family; }
				}
				honors.xMin+=shown*32+3;
				BookText(honors,(badges.Length>shown?"+"+(badges.Length-shown)+"   ":"")+badges[0].Caption,overviewLeft,HallSummary(e));
				if(GUI.Button(honors,GUIContent.none,GUIStyle.none)) OpenHallBook(e,6);
				y+=22;
			}
			if(y<r.height-30 && GUI.Button(Slice(r,y,r.height-30-y),GUIContent.none,GUIStyle.none)) OpenHallBook(e);
			if(y+21<r.height-29) HallText(Slice(r,y,21),e.Tribute,labelStyle,e.Tribute);
			if(GUI.Button(GridCell(actions,0,2),"History"+(lines.Length>shownRecords?" +"+(lines.Length-shownRecords):lines.Length==0?"":" · "+lines.Length+(lines.Length==1?" record":" records")),buttonStyle)) OpenHallBook(e,5);
			if(GUI.Button(GridCell(actions,1,2),e.Treasured?"★ Edit":"Treasure / Edit",buttonStyle))
			{
				OpenHallBook(e); hallTreasure=e.Treasured; hallNote=e.Tribute; hallTitle=e.Title; hallEditing=true;
			}
		}
		private static void DrawLinkReview(Rect r,Player player,HallArchive hall)
		{

			var options=hall.Candidates(hallSelection).ToArray();
			if(options.Length==0){HallBack();return;}
			reviewIndex=Mathf.Clamp(reviewIndex,0,options.Length-1);
			var other=options[reviewIndex];
			bool match=HallArchive.MatchingHistory(hallSelection,other);
			BookText(Slice(r,0,30),match?"Matching kills, training XP and distance · verify identity":"Review possible duplicates",titleStyle);
			void Describe(HallArchive.Entry entry,int column)
			{
				var box=GridCell(Slice(r,44,196),column,2);
				FillChronicle(box,new Color(.21f,.19f,.16f));
				var h=entry.History;
				HallText(Slice(box,3,27),HallName(h),sectionStyle);
				HallText(Slice(box,32,25),HallIdentity(h),labelStyle);
				BookText(Slice(box,58,24),(h.Key.User==1?"Older ID":"Saved ID")+" · "+HallState(h)+" · "+HallStamp(h),labelStyle);
				BookText(Slice(box,84,24),"Kills "+(h[HallStat.Kills]<0?"?":h[HallStat.Kills].ToString())+" · Level "+(h[HallStat.Level]<0?"?":h[HallStat.Level].ToString()),labelStyle);
				HallText(Slice(box,111,24),(entry.Treasured?"★ ":"")+HallSummary(entry),labelStyle,HallSummary(entry));
				HallText(Slice(box,138,44),entry.Tribute,labelStyle,entry.Tribute);
			}
			Describe(hallSelection,0); Describe(other,1);
			if(GUI.Button(Slice(r,249,28),"Compare another · "+(reviewIndex+1)+" / "+options.Length,buttonStyle))
			{reviewIndex=(reviewIndex+1)%options.Length;reviewPair=options[reviewIndex];return;}
			WrappedMilestoneText(Slice(r,288,66),hallError??"Link only if you know these are the same companion across saves. This combines records permanently and keeps the latest explicit choices. A backup is kept.");
			var footer=Slice(r,r.height-35,30);
			if(GUI.Button(GridCell(footer,0,2),"Keep separate",buttonStyle)){ reviewPair=null; hallError=null; }
			if(GUI.Button(GridCell(footer,1,2),"I confirm this is one companion",buttonStyle))
			{
				if(reviewPair==other && Chronicle.LinkHall(player,hallSelection,other)){HallBack();hallView=hallRevision=-1;}
				else hallError="Could not link these records. Reopen the Hall and try again.";
			}
		}
		private static void DrawHallEdit(Rect r,Player player,HallArchive hall,HallArchive.Entry e)
		{
			HallText(Slice(r,0,28),HallName(e.History)+" · Personal choices",sectionStyle);
			if(GUI.Button(Slice(r,34,27),(hallTreasure?"★ Treasured":"Treasure")+" · "+hall.FreeTreasures+" slots free",hallTreasure?activeButtonStyle:buttonStyle))
				hallTreasure=!hallTreasure;
			if(GUI.Button(Slice(r,66,27),"Title · "+(hallTitle==0?"None":HallRank.Label(hallTitle))+"   ›",buttonStyle))
			{
				var titles=new[]{HallHonor.None}.Concat(HallRank.Ranks(e.Awards).Select(rank=>rank.Id)).ToArray();
				hallTitle=titles[(Array.IndexOf(titles,hallTitle)+1)%titles.Length];
			}
			BookText(Slice(r,101,25),$"Private dedication / epitaph · {hallNote.Length} / {HallArchive.TributeLimit}",labelStyle);
			hallInput??=new GUIStyle(GUI.skin.textArea){richText=false,wordWrap=true};
			hallNote=GUI.TextArea(Slice(r,129,Mathf.Clamp(r.height-208,45,110)),hallNote,HallArchive.TributeLimit,hallInput);
			if(r.height>360 && GUI.Button(Slice(r,251,28),"Review same-species records",buttonStyle))
			{
				if(hallTreasure!=e.Treasured || hallNote!=e.Tribute || hallTitle!=e.Title) hallError="Save your edits before reviewing records.";
				else {
				reviewIndex=0; reviewPair=hall.Candidates(e).FirstOrDefault();
				if(reviewPair==null) hallError="No other matching records in this world.";
				else StopHallEdit();
				}
			}
			BookText(Slice(r,r.height-68,28),hallError??"One shared note follows this companion into Memorial.",labelStyle);
			var footer=Slice(r,r.height-32,30);
			if(GUI.Button(GridCell(footer,0,2),"Save",buttonStyle))
			{
				hallError=Chronicle.EditHall(player,e.History,hallTreasure,hallTitle,hallNote);
				if(hallError==null){ GUI.FocusControl(null); HallBack(); }
			}
			if(GUI.Button(GridCell(footer,1,2),"Cancel",buttonStyle)){ GUI.FocusControl(null); HallBack(); }
		}
		private static void DrawHallHistory(Rect r,HallArchive.Entry e)
		{
			var h=e.History;
			if(GUI.Button(new Rect(r.xMax-78,r.y,78,28),"Edit",buttonStyle))
			{
				hallTreasure=e.Treasured; hallNote=e.Tribute; hallTitle=e.Title; hallEditing=true;
			}
			if(GUI.Button(new Rect(r.x,r.y,85,28),"Back",buttonStyle)){ HallBack(); return; }
			var player=Player.m_localPlayer;
			var available=Chronicle.AvailableBody(h,player);
			int branch=Mathf.Clamp(h.Branch,0,3);
			HallPortrait(new Rect(r.x+94,r.y,55,55),h,branch);
			string state=available?"Current":h.Status==HallStatus.Former?"Former companion":HallState(h);
			if(bookTab==6) GuideShortcut(new Rect(r.xMax-238,r.y,30,27),"chronicle.honors");
			var title=new Rect(r.x+159,r.y,r.width-(bookTab==6?402:368),26);
			HallText(title,HallName(h)+(e.Title!=0?" · "+HallRank.Label(e.Title):""),creaturePageStyles[branch].Title);
			HallText(new Rect(title.x,r.y+27,r.width-160,25),HallIdentity(h)+" · "+state+" · Partial record · "+HallStamp(h),labelStyle);
			if(available && CanInspectTarget(available) && GUI.Button(new Rect(r.xMax-204,r.y,122,27),"Open live Book",buttonStyle))
				queuedAction=()=>{
					var live=Chronicle.AvailableBody(h,Player.m_localPlayer);
					if(!CanInspectTarget(live)) return;
					HallBack();targeted=true;Select(live);bookNavigation.Choose(CreatureTab.Overview);SizeMenu(false);nextDetailRefresh=0;
				};
			HallChoices(Slice(r,62,28),hallBookTabs,ref bookTab);
			if(bookTab==5) HallChoices(Slice(r,94,27),HistoryTabs,ref hallSheet);
			if(hallSource!=h || drawnTab!=bookTab || hallHistory.Sheet!=hallSheet || !ReferenceEquals(bookBody,available))
			{
				bool refresh=hallSource!=h || !ReferenceEquals(bookBody,available);
				hallSource=h;drawnTab=bookTab;bookBody=available;hallScroll=Vector2.zero;
				if(refresh) bookFacts=available?HallFacts.Read(GameAccess.Data(available),available,player.GetPlayerID()):HallFacts.Restore(h.Details);
				hallHonorRows.Clear(); hallRecordRows.Clear();
				hallHistory=bookTab==5?ArchivedHistory(h,hallSheet):new HistoryPage{Sheet=hallSheet};
				void Add(string label,string value,string tip=null)=>hallHistory.Add(label,value??"Not recorded",tip);
				if(bookTab==0)
				{
					Add("Origin",h.Origin);
					Add("Record",available?"Current inspection · saved history":"Last verified "+HallStamp(h));
					if(h.Acquired>0 && h.Acquired<=DateTime.MaxValue.Ticks) Add("Recorded since",new DateTime(h.Acquired,DateTimeKind.Utc).ToLocalTime().ToString("g"));
					if(h.Status==HallStatus.Fallen)
					{
						Add("Loss recorded",HallStamp(h));
						MemorialLoss.Read(h).Describe((label,value)=>Add(label,value));
						Add("Final profile",h.DeathEvent==0?"Legacy summary only":"Confirmed loss · partial observations");
						if(h.PreviousObservation>0 && h.PreviousObservation<=DateTime.MaxValue.Ticks)
							Add("Previous checkpoint",new DateTime(h.PreviousObservation,DateTimeKind.Utc).ToLocalTime().ToString("g"));
					}
					if(e.Title!=0) Add("Title",HallRank.Label(e.Title));
					if(e.Tribute.Length>0) Add("Dedication / epitaph",e.Tribute);
					if(hallRecords.TryGetValue(e,out var records)) foreach(var record in records) Add(record.Name,record.Value);
					if(e.Awards!=0) Add("Honors",HallSummary(e));
				}
				if(bookTab==2)
				{
					Add("Peak Training level",h[HallStat.Level]<0?null:h[HallStat.Level].ToString());
					Add("Total Training XP",h[HallStat.TrainingXP]<0?null:h[HallStat.TrainingXP].ToString("N2"));
				}
				if(bookTab==3)
				{
					Add("Trust",h.Trust<0?null:h.Trust.ToString("0.#"));
					Add("Your Bond",h.Bond<0?null:h.Bond.ToString("0.#"));
					Add("Reliability",h.Reliability<0?null:h.Reliability.ToString("0.#"));
				}
				if(bookFacts!=null) foreach(var row in bookFacts.Rows) if(row.Tab==bookTab && !(bookTab==0 && h.Status==HallStatus.Fallen && row.Label is "Cause of death" or "Killed by" or "Fatal hit" or "Final moments")) Add(row.Label,row.Value);
				if(bookTab==6)
				{
					foreach(var rank in HallRank.Highest(e.Awards).OrderByDescending(x=>x.Family==focusFamily))
					{
						hallHonorRows[hallHistory.Rows.Count]=rank;
						Add($"{rank.Caption}   ·   {rank.Points} MP",rank.Progress(h),rank.Tip(h));
						foreach(var prior in HallRank.Ranks(e.Awards).Where(p=>p.Family==rank.Family && p!=rank))
							{
							hallHonorRows[hallHistory.Rows.Count]=prior;
							Add($"{prior.Caption}   ·   {prior.Points} MP","Earlier rank · "+prior.Requirement,prior.Tip(h));
						}
					}
					if(hallRecords.TryGetValue(e,out var titles))
						for(int n=0;n<titles.Length;n++)
						{
							hallRecordRows[hallHistory.Rows.Count]=n;
							Add(titles[n].Name,titles[n].Value,"Hall of Fame record");
						}
					if(e.Awards==0 && hallRecordRows.Count==0) Add("Honors","None recorded");
				}
				if(bookTab==5 && hallSheet==4 && e.Tribute.Length>0) Add("Dedication / epitaph",e.Tribute);
				if(hallHistory.Rows.Count==0 || bookFacts==null && bookTab<=4)
					Add("Detailed observations","Not recorded","Older summaries do not include detailed inspection data.");
			}
			float top=bookTab==5?127:96;
			var box=Slice(r,top,r.height-top-4);
			var content=new Rect(0,0,box.width-21,hallHistory.Rows.Count*37);
			hallScroll=GUI.BeginScrollView(box,hallScroll,content);
			int i=0;
			foreach(var line in hallHistory.Rows)
			{
				var row=Slice(content,i++*37,34);
				FillChronicle(row,new Color(.21f,.19f,.16f,.96f));
				var label=GridCell(row,0,2);
				if(bookTab==6)
				{
					var badge=new Rect(label.x+3,row.center.y-11,30,22);
					if(hallHonorRows.TryGetValue(i-1,out var honor))
					{
						DrawHonorBadge(badge,honor);
						PlayerHint(badge,line.Tip);
						label.xMin+=38;
					}
					else if(hallRecordRows.TryGetValue(i-1,out int recordIndex))
					{
						DrawRecordBadge(badge,recordIndex,hallTab==2?metals[2]:creaturePageStyles[branch].Accent);
						PlayerHint(badge,line.Tip);
						label.xMin+=38;
					}
				}
				HallText(label,line.Label,labelStyle,line.Label+"\n"+line.Tip);
				HallText(GridCell(row,1,2),line.Value,labelStyle,line.Value+"\n"+line.Tip);
			}
			GUI.EndScrollView();
		}
	}
}
