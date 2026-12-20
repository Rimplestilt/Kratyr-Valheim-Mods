using System;
using System.Globalization;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionMenu
	{
		private static bool bankOpen,bankHistory;
		private static readonly string[] pointFilters={"All","Companion Honors","Milestones"};
		private static int pointFilter;
		private static Vector2 pointScroll;
		private static System.Collections.Generic.List<PointAward> pointRows;
		private static void ShowPoints(ChronicleRecord record,int filter)
		{
			pointFilter=filter;
			pointScroll=Vector2.zero;
			pointRows=record.Timeline(filter);
			bankHistory=bankOpen=true;
		}
		private static void DrawPoints(float width,float height)
		{
			GUI.Label(new Rect(16,8,width-64,28),"Medal Point History",titleStyle);
			if(GUI.Button(new Rect(width-39,8,24,24),"×",buttonStyle)) queuedAction=()=>bankOpen=false;
			float tab=(width-40)/3;
			for(int i=0;i<3;i++)
			{
				int filter=i;
				if(GUI.Button(new Rect(16+i*(tab+4),44,tab,30),pointFilters[i],i==pointFilter?activeButtonStyle:buttonStyle))
					queuedAction=()=>ShowPoints(Chronicle.Record(Player.m_localPlayer),filter);
			}
			var view=new Rect(16,84,width-32,height-100);
			float inner=view.width-20;
			if(pointRows.Count==0) { GUI.Label(view,"No awards recorded yet.",labelStyle); return; }
			pointScroll=GUI.BeginScrollView(view,pointScroll,new Rect(0,0,inner,pointRows.Count*54));
			int start=Mathf.Max(0,(int)(pointScroll.y/54));
			for(int i=start;i<pointRows.Count && i<=start+1+view.height/54;i++)
			{
				var row=pointRows[i];
				float y=i*54;
				string date=row.When==0?"Imported":new DateTime(row.When,DateTimeKind.Utc).ToLocalTime().ToString("g");
				CompanionPalette.Fill(new Rect(0,y,inner,51),row.Honor?new Color(.25f,.52f,.46f,.18f):new Color(.68f,.48f,.2f,.16f));
				GUI.Label(new Rect(8,y,inner-110,25),row.Title,loyaltyStyle);
				GUI.Label(new Rect(inner-94,y,94,25),$"+{row.Points} MP",loyaltyStyle);
				GUI.Label(new Rect(8,y+24,inner-195,24),(row.Honor?"Honor · ":"Milestone · ")+row.Source,labelStyle);
				GUI.Label(new Rect(inner-180,y+24,180,24),date,labelStyle);
			}
			GUI.EndScrollView();
		}
		private static string bankAmount="", bankMessage="";
		private static int bankCurrency=-1;
		private static long shownWithdrawn;
		private static readonly string[] currencyNames={"Soul Essence","Anima Dust"};
		private static readonly Color32[] currencyColors={new(209,132,180,255),new(120,187,221,255)};
		private static readonly Texture2D[] currencyIcons=new Texture2D[2];

		private static void DrawBankFooter(Rect row)
		{
			var player=Player.m_localPlayer;
			Chronicle.Hall(player);
			var record=Chronicle.Record(player);
			string reason=SoulEssence.MedalBlock(player,record);
			string totals=record?.Milestones.BankKnown==true ? $"{record.Milestones.EarnedPoints:N0} medal + {record.HonorPoints:N0} honor MP   ·   {record.Available:N0} unclaimed MP" : "Medal Points unavailable";
			if(row.width<650 && record!=null && record.Milestones.BankKnown) totals=$"{record.Available:N0} unclaimed MP";
			long pending=SoulEssence.PendingRemoteMedals(record);
			if(pending>0) { totals+=$" · {pending:N0} pending"; reason="Awaiting server wallet credit. Leave room in the destination wallet."; }
			var button=new Rect(row.xMax-132,row.y,132,row.height);
			GUI.Label(new Rect(row.x,row.y,row.width-244,row.height),totals,loyaltyStyle);
			PlayerHint(row,reason ?? "Earn MP from medals and companion honors. Redeeming points keeps your honors and medals.");
			bool enabled=GUI.enabled;
			if(record!=null && GUI.Button(new Rect(row.xMax-234,row.y,96,row.height),"History",buttonStyle))
				queuedAction=()=>ShowPoints(record,0);
			GUI.enabled=enabled && reason==null && record.Available>0;
			if(GUI.Button(button,"Claim Rewards",buttonStyle))
				queuedAction=()=>{bankHistory=false; bankAmount=""; bankMessage=""; bankCurrency=-1; shownWithdrawn=record.Withdrawn; bankOpen=true;};
			GUI.enabled=enabled;
		}

		private static void DrawBankOverlay()
		{
			float width=Mathf.Min(bankHistory?680:420,window.width-16), height=Mathf.Min(bankHistory?540:256,window.height-12);
			GUI.ModalWindow(912638,new Rect(window.center.x-width/2,window.center.y-height/2,width,height),DrawBankDialog,"",windowStyle);
		}

		private static void DrawBankDialog(int id)
		{
			if(bankHistory) { DrawPoints(Mathf.Min(680,window.width-16),Mathf.Min(540,window.height-12)); return; }
			float width=Mathf.Min(420,window.width-16), inner=width-32;
			CompanionPalette.Fill(new Rect(2,2,width-4,Mathf.Min(256,window.height-12)-4),CompanionPalette.Menu.Dark);
			var player=Player.m_localPlayer;
			var record=Chronicle.Record(player);
			long available=record?.Available ?? 0;
			GUI.Label(new Rect(16,8,inner-40,28),"Claim Rewards",titleStyle);
			if(GUI.Button(new Rect(width-39,8,24,24),"×",buttonStyle)) queuedAction=()=>bankOpen=false;
			GUI.Label(new Rect(16,42,inner,24),$"{available:N0} unclaimed Medal Points",labelStyle);
			GUI.Label(new Rect(16,71,75,26),"Amount",labelStyle);
			bankAmount=GUI.TextField(new Rect(94,71,inner-178,26),bankAmount,10);
			if(GUI.Button(new Rect(width-108,71,92,26),"Claim all",buttonStyle))
				bankAmount=available.ToString(CultureInfo.InvariantCulture);
			float half=(inner-6)/2;
			for(int i=0;i<2;i++)
			{
				var choice=new Rect(16+i*(half+6),109,half,32);
				if(GUI.Button(choice,GUIContent.none,buttonStyle)) { bankCurrency=i; bankMessage=""; }
				if(i==bankCurrency) CompanionPalette.Outline(choice,currencyColors[i],2);
				DrawCurrency(choice,i,currencyNames[i]);
			}
			bool valid=int.TryParse(bankAmount,NumberStyles.None,CultureInfo.InvariantCulture,out int amount) && amount>0 && amount<=available;
			string reason=SoulEssence.MedalBlock(player,record);
			string preview=reason ?? (bankMessage.Length>0 ? bankMessage : valid && bankCurrency>=0 ?
				$"{amount:N0} MP → {amount:N0} {currencyNames[bankCurrency]}" : "Enter an available amount and choose a currency.");
			GUI.Label(new Rect(16,150,inner,47),preview,labelStyle);
			if(GUI.Button(new Rect(16,206,half,28),"Cancel",buttonStyle)) queuedAction=()=>bankOpen=false;
			bool enabled=GUI.enabled;
			GUI.enabled=enabled && reason==null && valid && bankCurrency>=0 && shownWithdrawn==record.Withdrawn;
			if(GUI.Button(new Rect(22+half,206,half,28),"Confirm",activeButtonStyle))
			{
				bool dust=bankCurrency==1;
				long receipt=shownWithdrawn;
				queuedAction=()=>{
					bankMessage=SoulEssence.WithdrawMedals(player,amount,dust,receipt) ?? "";
					if(bankMessage.Length==0) {bankOpen=false; rebuild=true;}
					else shownWithdrawn=Chronicle.Record(player)?.Withdrawn ?? -1;
				};
			}
			GUI.enabled=enabled;
		}
		// Lay out right-to-left from Party. Reserve the usual width so earning
		// a point doesn't shift the icons, and allow larger balances to grow.
		private static float DrawHeaderCurrency(float right, float centerY, int index, int value)
		{
			string label = currencyNames[index] + "  " + (value < 0 ? "—" : value.ToString("N0"));
			var size = labelStyle.CalcSize(new GUIContent(label));
			float width = Mathf.Max(index == 0 ? 170f : 155f, Mathf.Ceil(size.x) + 31f);
			var rect = new Rect(right - width, centerY - size.y / 2f, width, size.y);
			var hit = new Rect(rect.x,centerY-15,width,30);
			if (hit.Contains(Event.current.mousePosition))
			{
				CompanionPalette.Fill(hit, CompanionPalette.Menu.Normal);
				CompanionPalette.Fill(new Rect(hit.x,hit.yMax-2,width,2), currencyColors[index]);
			}
			if (GUI.Button(hit,new GUIContent("", "View currency history"),GUIStyle.none))
				queuedAction = () => OpenPayouts(index);
			DrawCurrency(rect, index, label);
			if (value < 0 && rect.Contains(Event.current.mousePosition))
				GUI.Label(rect, new GUIContent("", currencyNames[index] + " unavailable"));
			return rect.x;
		}
		internal static Texture2D CurrencyIcon(int currency)
		{
			if(!currencyIcons[currency]) currencyIcons[currency]=LoadChronicleIcon(currency==0?"SoulEssence":"AnimaDust");
			return currencyIcons[currency];
		}
		internal static void CurrencyLine(int currency,string text,GUIStyle style)
		{
			using (new GUILayout.HorizontalScope())
			{
				GUILayout.Label(CurrencyIcon(currency),GUILayout.Width(22),GUILayout.Height(22));
				GUILayout.Label(text,style);
			}
		}
		private static void DrawCurrency(Rect area,int currency,string label)
		{
			GUI.DrawTexture(new Rect(area.x+4,area.center.y-10,20,20),CurrencyIcon(currency));
			var old=labelStyle.normal.textColor;
			labelStyle.normal.textColor=currencyColors[currency];
			GUI.Label(new Rect(area.x+28,area.y,area.width-29,area.height),label,labelStyle);
			labelStyle.normal.textColor=old;
		}
	}
}
