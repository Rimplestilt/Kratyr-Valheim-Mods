using System;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionMenu
	{
		private static bool payoutOpen;
		private static int payoutFilter, payoutPage;
		private static float payoutRequested;
		private const int PayoutPageSize = 10;

		private static void OpenPayouts(int currency)
		{
			payoutOpen = true;
			payoutFilter = currency;
			payoutPage = 0;
			payoutRequested = Time.unscaledTime;
			SoulEssence.RequestPayouts();
		}

		private static void DrawPayoutOverlay()
		{
			GUI.ModalWindow(912642, new Rect(window.center.x-350,window.center.y-296,700,592), DrawPayoutDialog, "", windowStyle);
		}

		private static void DrawPayoutDialog(int id)
		{
			var palette = CompanionPalette.Menu;
			CompanionPalette.Fill(new Rect(2,2,696,588),palette.Dark);
			CompanionPalette.Outline(new Rect(3,3,694,586),Gold);
			BookText(new Rect(22,12,500,34),"Currency history",wideName);
			if (WideButton(new Rect(546,14,90,30),"Refresh",false,Time.unscaledTime-payoutRequested>1f))
				queuedAction = () => OpenPayouts(payoutFilter);
			if (WideButton(new Rect(646,14,32,30),"×")) queuedAction = () => payoutOpen=false;
			var rows = SoulEssence.Payouts;
			for (int i=0;i<2;i++)
			{
				int filter=i;
				long total=0;
				if (rows!=null) foreach (var row in rows) if (row.Dust==(i==1)) total+=row.Amount;
				var tabRect=new Rect(22+i*332,58,324,38);
				if (WideButton(tabRect,"",payoutFilter==i))
					queuedAction=()=>{ payoutFilter=filter; payoutPage=0; };
				DrawCurrency(new Rect(tabRect.x+8,65,306,24),i,currencyNames[i]+(rows==null?"":$"   +{total:N0}"));
			}
			BookText(new Rect(22,101,658,25),"Last 64 gains in this world. Share shows your portion of the reward after rounding.",wideMeta);
			CompanionPalette.Fill(new Rect(22,135,656,30),palette.Normal);
			BookText(new Rect(32,136,180,28),"Local time",wideGold);
			BookText(new Rect(226,136,208,28),"Source",wideGold);
			BookText(new Rect(436,136,86,28),"Share",wideRight);
			BookText(new Rect(532,136,134,28),"Received",wideRight);
			int count=0;
			if (rows!=null)
			{
				foreach (var row in rows)
				{
					if (row.Dust!=(payoutFilter==1)) continue;
					int slot=count++-payoutPage*PayoutPageSize;
					if (slot<0 || slot>=PayoutPageSize) continue;
					float y=169+slot*36;
					if ((slot&1)==0) CompanionPalette.Fill(new Rect(22,y,656,34),palette.Inactive);
					if (Event.current.type!=EventType.Repaint) continue;
					var local=new DateTime(row.Time,DateTimeKind.Utc).ToLocalTime();
					BookText(new Rect(32,y,190,34),local.ToString("yyyy-MM-dd  HH:mm"),wideMeta);
					var name=row.Name.StartsWith("$",StringComparison.Ordinal)?Localization.instance?.Localize(row.Name) ?? row.Name:row.Name;
					BookText(new Rect(226,y,208,34),name,wideStrong);
					BookText(new Rect(436,y,86,34),row.Share,wideRight);
					GUI.DrawTexture(new Rect(538,y+7,20,20),CurrencyIcon(payoutFilter));
					var ink=wideRight.normal.textColor;
					wideRight.normal.textColor=currencyColors[payoutFilter];
					BookText(new Rect(562,y,104,34),$"+{row.Amount:N0}",wideRight);
					wideRight.normal.textColor=ink;
				}
			}
			if (count==0)
			{
				string empty=rows!=null ? "No recorded "+currencyNames[payoutFilter]+" gains." :
					Time.unscaledTime-payoutRequested<5f ? "Loading rewards…" : "No response from host. Refresh or check the host version.";
				BookText(new Rect(32,310,636,38),empty,wideButton);
			}
			int pages=Mathf.Max(1,(count+PayoutPageSize-1)/PayoutPageSize);
			if (WideButton(new Rect(22,542,120,32),"Newer",false,payoutPage>0)) queuedAction=()=>payoutPage--;
			BookText(new Rect(144,542,412,32),$"{count} gains    ·    Page {payoutPage+1} of {pages}",wideButton);
			if (WideButton(new Rect(558,542,120,32),"Older",false,payoutPage+1<pages)) queuedAction=()=>payoutPage++;
		}
	}
}
