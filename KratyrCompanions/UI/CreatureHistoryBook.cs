using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionMenu
	{
		private static readonly string[] HistoryTabs={"Life","Combat","Service","Relationships","Memories"};
		private const string VictoryHelp="A verified boss defeat can lift Happiness by up to 15 for eight minutes. Each creature can receive this benefit once every 30 minutes.";
		private static int historySheet;
		private static ZDOID historyReturn;
		private static bool historyTargeted, previousChronicle;
		private static Tab historyTab;
		private sealed class HistoryPage
		{
			internal int Sheet;
			internal string Title;
			internal readonly List<(string Label,string Value,string Tip)> Rows=new();
			internal void Add(string label,string value,string tip=null)
			{
				if(!string.IsNullOrWhiteSpace(value)) Rows.Add((label,value,tip));
			}
		}
		// Detached history takes only a saved value. It has no command target or world lookup.
		private static HistoryPage ArchivedHistory(HallSnapshot h,int sheet)
		{
			float? Known(float n)=>n<0?null:n;
			var d=new Inspection {Name=h.Name,Species=h.Species,Origin=h.Origin,Kind=(CompanionKind)h.Branch,
				Ownership=h.Status.ToString(),Trust=Known(h.Trust),Bond=Known(h.Bond),Reliability=Known(h.Reliability)};
			return ReadHistory(d,null,null,null,h,sheet);
		}
		private static HistoryPage ReadHistory(Inspection d,ZDO data,Character creature,CreatureTrainingRecord record,HallSnapshot saved=null,int sheet=-1)
		{
			if(sheet<0) sheet=historySheet;
			var page=new HistoryPage { Sheet=sheet,Title=HistoryTabs[sheet] };
			string Number(int value)=>value<0?null:value.ToString("N0");
			string xp=record?.TotalTrainingXP(CreatureTraining.Settings.LevelCurve).ToString("N1");
			if(saved!=null && saved[HallStat.TrainingXP]>=0) xp=saved[HallStat.TrainingXP].ToString("N1");
			int kills=saved!=null?(int)saved[HallStat.BossKills]:data.GetInt(CreatureHistory.BossKills);
			int assists=saved!=null?(int)saved[HallStat.BossAssists]:data.GetInt(CreatureHistory.BossAssists);
			int children=saved!=null?(int)saved[HallStat.Offspring]:data.GetInt(CreatureHistory.Children);
			int revivals=saved?.Revivals??data.GetInt(CreatureHistory.Revivals);
			void Travel()
			{
				double metres=saved?[HallStat.Metres]??record?.Travel??-1;
				if(metres>=0) page.Add("Training travel",metres.ToString("N0")+" m","Distance accepted by individual training while under control. This can include other movement.");
			}
			void Moment(string label,long stamp)
			{
				if(stamp>0) page.Add(label,$"World clock {stamp/3600:N0} h {stamp%3600/60} m","Elapsed time on this world's clock when the event was recorded.");
			}
			switch(sheet)
			{
				case 0:
					page.Title="Life of "+d.Name;
					page.Add("Origin",d.Origin);
					page.Add("Sex",d.Sex);
					if(saved!=null)
					{
						page.Add("Species",HallSpecies(saved));
						page.Add("Stars",Number(saved.Stars));
						page.Add("Last recorded state",saved.Status.ToString());
						if(saved.Status==HallStatus.Fallen) MemorialLoss.Read(saved).Describe((label,value)=>page.Add(label,value));
						if(saved.Acquired>0 && saved.Acquired<=DateTime.MaxValue.Ticks)
							page.Add(saved.Transferred?"Transferred to you":"Claimed",new DateTime(saved.Acquired,DateTimeKind.Utc).ToLocalTime().ToShortDateString());
						page.Add("Training level",Number((int)saved[HallStat.Level]));
					}
					if(creature && creature.GetComponent<Growup>()) page.Add("Life stage","Growing");
					if(creature) page.Add("Distance from you",Vector3.Distance(creature.transform.position,Player.m_localPlayer.transform.position).ToString("N0")+" m","Current straight-line distance between you and this creature.");
					page.Add("Total Training XP",xp,"Lifetime individual training experience, including completed levels.");
					if(children>0) page.Add("Offspring produced",Number(children),"Confirmed live births attributed to this parent since tracking began.");
					long wins=(long)Math.Max(0,kills)+Math.Max(0,assists);
					if(wins>0) page.Add("Verified boss victories",wins.ToString("N0"));
					Moment("Born",saved?.Born??data.GetLong(CreatureHistory.Born));
					break;
				case 1:
					page.Title="Battle record";
					page.Add("Boss kills",Number(kills),"Verified boss defeats where this companion received killing credit since individual boss tracking began.");
					page.Add("Boss assists",Number(assists),"Verified boss defeats with an eligible surviving contribution and kill credit assigned elsewhere.");
					if(record!=null || saved!=null)
					{
						page.Add("Kills",Number(saved!=null?(int)saved[HallStat.Kills]:record.Kills),"Kills accepted by individual combat training.");
						page.Add("Assists",Number(saved?.Assists??record.Assists),"Assists accepted by individual combat training.");
						page.Add("Boss encounters",Number(saved?.Encounters??record.Bosses),"Historical combat training credits involving bosses. Earlier credits cannot identify a killer.");
					}
					if(d.Victorious) page.Add("Morale","Victorious",VictoryHelp);
					break;
				case 2:
					page.Title="Service record";
					page.Add("Current assignment",d.Movement);
					page.Add("Specialization",d.Kind.ToString());
					Travel();
					if(saved!=null && saved[HallStat.Seconds]>=0) page.Add("Active service",TimeSpan.FromSeconds(saved[HallStat.Seconds]).ToString());
					page.Add("Total Training XP",xp,"Lifetime individual training experience, including completed levels.");
					if(revivals>0) page.Add("Revivals",Number(revivals),"Completed restorations recorded since individual revival tracking began.");
					break;
				case 3:
					page.Title="Relationships";
					page.Add("Current claim",d.Ownership);
					page.Add("Trust",d.Trust?.ToString("0.#"), "Current trust shown in the Creature Book, on a scale of 0 to 100.");
					page.Add("Your bond",d.Bond.HasValue ? d.Bond.Value.ToString("0.#")+"%" : null,"This creature's current bond with you.");
					page.Add("Reliability",d.Reliability?.ToString("0.#"),"Current reliability on a scale of 0 to 100.");
					if(children>0) page.Add("Offspring produced",Number(children));
					break;
				case 4:
					page.Title="Memories and honors";
					var moments=new List<(long Stamp,string Name)>();
					void Remember(string key,string name,long? archived) { long stamp=archived??data.GetLong(key); if(stamp>0) moments.Add((stamp,name)); }
					Remember(CreatureHistory.Born,"Born",saved?.Born);
					Remember(CreatureHistory.FirstBirth,"First offspring",saved?.FirstBirth);
					Remember(CreatureHistory.FirstKill,"First boss kill",saved?.FirstKill);
					Remember(CreatureHistory.FirstAssist,"First boss assist",saved?.FirstAssist);
					moments.Sort((a,b)=>a.Stamp.CompareTo(b.Stamp));
					foreach(var entry in moments) Moment(entry.Name,entry.Stamp);
					if(saved==null && kills>0) page.Add("Honor","Boss slayer","A cosmetic honor for a verified boss kill.");
					if(saved==null && children>0) page.Add("Honor","Progenitor","A cosmetic honor for a confirmed live birth.");
					if(saved==null && ExperienceRing.TryRead(CompanionInspection.RecentExperiences(data),out var ring))
					{
						int shown=0;
						for(int i=0;i<ring.Count && shown<3;i++)
							if(ring[i].Live(Loyalty.Now)) { page.Add("Recent experience",PresentationText.Get(ImmersionRules.Label(ring[i].Kind))); shown++; }
					}
					if(page.Rows.Count==0) page.Add("Significant moments","None recorded yet");
					break;
			}
			return page;
		}
		private static void DrawHistory(Inspection detail,CreaturePageStyle theme)
		{
			DrawHistoryPage(detail.History,theme,false);
			var data=GameAccess.Data(selected);
			var player=Player.m_localPlayer;
			if(data==null || !player || !Chronicle.Enabled || CompanionNetwork.ReadHandlingState(data).Owner!=player.GetPlayerID()) return;
			var id=data.m_uid;
			bool treasured=Chronicle.LiveEntry(player,data)?.Treasured==true;
			if(GUI.Button(BookLine(28),treasured?"Remove from Treasured":"Treasure in Hall",theme.Button))
				queuedAction=()=>Chronicle.ToggleLiveTreasure(id);
		}
		private static void DrawArchivedHistory(HallSnapshot snapshot,CreaturePageStyle theme)
			=> DrawHistoryPage(ArchivedHistory(snapshot,historySheet),theme,true);
		private static void DrawHistoryPage(HistoryPage page,CreaturePageStyle theme,bool archived)
		{
			var bar=BookLine(28);
			for(int i=0;i<HistoryTabs.Length;i++)
			{
				int target=i;
				var cell=GridCell(bar,i,HistoryTabs.Length);
				if(GUI.Button(cell,GUIContent.none,i==historySheet ? theme.ActiveTab : theme.Tab))
					queuedAction=()=>{ historySheet=target; nextDetailRefresh=0; detailScroll=Vector2.zero; };
				BookText(cell,HistoryTabs[i],theme.Caption);
			}

			if(page==null || page.Sheet!=historySheet) return;
			var header=BookLine(29);
			var link=new Rect(header.xMax-112,header.y,112,header.height);
			if(archived) BookText(link,"Read only",theme.Caption);
			else
			{
				if(GUI.Button(link,GUIContent.none,theme.Button)) queuedAction=OpenHistoryChronicle;
				DrawBookGlyph(new Rect(link.x+5,link.y+6,16,16),TemperamentIcons.Glyph.Book,theme.Accent);
				BookText(new Rect(link.x+24,link.y,86,link.height),"Chronicle",theme.Caption);
			}
			BookText(new Rect(header.x,header.y,Mathf.Max(1,header.width-117),header.height),page.Title,theme.Title);
			int columns=window.width*(targeted?1f:.61f)<500 ? 1 : 2;
			for(int start=0;start<page.Rows.Count;start+=columns)
			{
				var row=BookLine(45);
				for(int j=0;j<columns && start+j<page.Rows.Count;j++)
				{
					var entry=page.Rows[start+j];
					var cell=GridCell(row,j,columns);
					CompanionPalette.Fill(cell,Color.Lerp(theme.Tile,Color.black,.53f));
					var label=new Rect(cell.x+6,cell.y,cell.width-12,20);
					var value=new Rect(label.x,label.yMax,label.width,23);
					string tip=entry.Label+" · "+entry.Value+(entry.Tip==null?"":"\n"+entry.Tip);
					BookText(label,entry.Label,theme.Note,tip);
					BookText(value,entry.Value,theme.Caption,tip);
				}
			}
		}
		private static void OpenHistoryChronicle()
		{
			var data=GameAccess.Data(selected);
			if(data==null) return;
			historyReturn=data.m_uid; historyTargeted=targeted; historyTab=tab;
			previousChronicle=AbilityUi.ChroniclePage;
			targeted=false; tab=Tab.Player; AbilityUi.ChroniclePage=true; Go(1); SizeMenu(false);
		}
		private static void ReturnToHistory()
		{
			var id=historyReturn;
			historyReturn=ZDOID.None;
			var data=GameAccess.Data(selected);
			if(!CanInspectTarget(selected) || data==null || data.m_uid!=id || !Player.m_localPlayer || !(GameAccess.Tamed(data) || Construct.Valid(data))) return;
			targeted=historyTargeted; tab=historyTab; AbilityUi.ChroniclePage=previousChronicle;
			nextDetailRefresh=0; SizeMenu(false);
		}
	}
}
