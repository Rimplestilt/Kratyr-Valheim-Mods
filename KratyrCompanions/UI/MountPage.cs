using System;
using System.Collections.Generic;
using BepInEx;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionMenu
	{
		private static readonly CreatureTab[] ridingTabs={CreatureTab.Overview,CreatureTab.Details,CreatureTab.Ability,
			CreatureTab.Temperament,CreatureTab.Attributes,CreatureTab.Traits,CreatureTab.History,CreatureTab.Mount};
		private static CreatureTab[] BookOrder(Inspection detail) => detail.Construct ?
			ConstructTabs : mountVisible ? ridingTabs : BiologicalTabs;
		private static string seatOptions;
		private static string[] seatColors;
		private static int colorChoice;
		private static bool showColors;
		private static bool mountVisible,showPack,mountPending,cargoSeen;
		internal static bool MountInventory {get;private set;}
        internal static bool NativeMountInventory => MountInventory && KratyrTamingIntegration.BagView==null;
		private static float cargoUntil;
		private static long mountRevision;
		private static string saddleIconId,bagsIconId;
		private static string mountNotice,mountPin,mountTicket,mountPreview,ridingProgress;
		private static float ridingFill;
		private static int mountGroup,requestedSlot,focusedRow=-1;
		private static List<string[]> mountRows;
		private static string[] jumpSource,jumpCostRow;
		private static readonly string[] mountGroups={"Ground","Jump & swim","Stamina & load","Bonuses","Flight"};
		private static readonly Rect[] mountTargets=new Rect[2];
		private static readonly ItemDrop.ItemData[] equipment=new ItemDrop.ItemData[2];
		private static GUIStyle gearStyle,gearCount;
		private static ItemDrop.ItemData mountHeld,mountCandidate;
		private static int mountDragFrame;
		private static bool placeGear;
		private static Rect dragCell;
		private static string[] MountHeader => mountRows?.Count>0 ? mountRows[0] : null;

		private static Texture2D carrierBagsPreview;
		private static bool checkedCarrierBags;
		private static Texture2D CarrierBagsPreview()
		{
			if (!checkedCarrierBags)
			{
				checkedCarrierBags=true;
				try { carrierBagsPreview=LoadChronicleIcon("KT_CarrierBags_Icon"); }
				catch (Exception) { Plugin.Log.LogWarning("Carrier bags preview unavailable."); }
			}
			return carrierBagsPreview;
		}

		private static Texture2D SaddleArt()
		{
			string[] pattern={
				"................","................","..xx............","..xox.......xx..",
				"..xooxxxxxxxox..",".xoooooooooooox.",".xxxxxxxxxxxxxx.","..xoooooxxxxox..",
				"..xoooxx....xx..","...xxx.x........",".......x........","......xxx.......",
				".....x...x......",".....xxxxx......","................","................"};
			var texture=new Texture2D(16,16,TextureFormat.RGBA32,false){filterMode=FilterMode.Point};
			for (int y=0;y<16;y++) for(int x=0;x<16;x++)
				texture.SetPixel(x,15-y,pattern[y][x] switch { 'x'=>new Color32(249,220,158,255),'o'=>new Color32(155,91,48,255),_=>Color.clear });
			texture.Apply(false,true);
			return texture;
		}

		private static void CancelMountAction()
		{
			if (mountTicket!=null || MountInventory)
				KratyrTamingIntegration.MountAction?.Invoke(selected,"cancel",null,mountRevision,mountTicket);
			mountTicket=mountPreview=null;
			mountHeld=mountCandidate=null;
			emptyRequested=closeAfterEmpty=false;
            bagHeld=null; bagSource=null;
            showColors=mountPending=showPack=MountInventory=cargoSeen=placeGear=false;
			mountNotice=null;
			requestedSlot=-1;
		}
		private static int response = -1;
		private static readonly string[] responses = { "Defensive Assist", "Strict Manual", "Reactive Auto", "Always Reactive" };
		private static readonly string[] responseHelp = {
			"Defend against the attacker in place while idle. Rider input ends assistance.",
			"Hits never change Manual mode.",
			"Switch to Auto after a hostile hit while idle.",
			"Switch to Auto on a hostile hit even during rider input."
		};
		private static bool? guestRiding;
		private static float guestRequestUntil;
		private static void ResetMount()
		{
			CancelMountAction();
			mountVisible=false;
			guestRiding=null; response=-1;
			guestRequestUntil=0;
			mountRows=null;
			jumpSource=jumpCostRow=null;
			mountHighlights.Clear();
			mountNotice=mountPin=null;
			focusedRow=-1;
			equipment[0]=equipment[1]=null;
			saddleIconId=bagsIconId=null;
		}

		private static void RefreshMount(bool construct,ZDO data)
		{
			mountVisible=false;
			if (selected && data!=null && (!construct || Construct.Valid(data)) && !CompanionFading.Blocking(data))
			{
				try
				{
					bool eligible=KratyrTamingIntegration.MountPolicy?.Invoke(data,7)==1;
					if (creatureTab!=CreatureTab.Mount && creatureTab!=CreatureTab.Overview)
					{
						mountVisible=eligible || selected.TryGetComponent<Tameable>(out var provider) && provider.m_saddle;
						return;
					}
					mountRows=KratyrTamingIntegration.MountRows?.Invoke(selected,creatureTab==CreatureTab.Overview?"overview":null);
					if (mountRows==null && selected.TryGetComponent<Tameable>(out var native) && native.m_saddle)
					{
						var s=native.m_saddle;
						mountRows=new List<string[]> {
							new[]{"Native / external gear","Native","","Use native controls","","Unavailable","0","0","Read only","Provider managed","0",""},
							new[]{"Ground"},new[]{"Native speed",selected.m_speed.ToString("0.##"),"-","Provider","Native base before controller modifiers."},
							new[]{"Jump"},new[]{"Swim",selected.m_swimSpeed.ToString("0.##"),"-","Native","Native base swim speed."},
							new[]{"Stamina"},new[]{"Stamina","-","-",$"{s.GetStamina():0.#} / {s.GetMaxStamina():0.#}","Native saddle stamina"},
							new[]{"Bonuses"},new[]{"Provider","-","-","Native","Kratyr Taming 0.7 enables supported gear and training."} };
					}
					if (mountRows?.Count>0)
					{
						mountHighlights.Clear();
						if (creatureTab==CreatureTab.Mount)
							foreach (var stat in mountRows)
							{
								if (stat.Length!=5) continue;
								if (stat[0]=="Jump stamina" && stat!=jumpSource)
								{
									jumpCostRow=MountHighlight.JumpCostRow(stat);
									jumpSource=stat;
								}
								var display=stat==jumpSource ? jumpCostRow : stat;
								int tier=MountHighlight.Tier(display[0],display[2]);
								if (tier!=0) mountHighlights[display]=tier;
							}
						var h=MountHeader;
						response=creatureTab==CreatureTab.Mount ? KratyrTamingIntegration.RideResponse?.Invoke(selected,-1) ?? -1 : -1;
						guestRiding=creatureTab==CreatureTab.Mount ? KratyrTamingIntegration.GuestRiding?.Invoke(selected,null) : null;
						long rev=long.Parse(h[7]);
						bool ownDye=showColors && h.Length>14 && h[2]==saddleIconId && h[4]==bagsIconId &&
							rev==mountRevision+1 && int.TryParse(h[13],out int applied) && applied==colorChoice;
						if (!mountPending && (mountTicket!=null || showPack || showColors) && (rev!=mountRevision && !ownDye || (MountInventory ? h[10] : h[6])!="1"))
						{
							CancelMountAction();
							mountNotice="Mount changed. Review equipment.";
						}
						int variant=-1;
						string options=h.Length>14 && int.TryParse(h[13],out variant) ? h[14] : null;
						if (rev!=mountRevision || saddleIconId!=h[2] || bagsIconId!=h[4] || options!=seatOptions ||
							(options!=null && equipment[0]?.m_variant!=variant))
						{
							ItemDrop.ItemData Item(string id) => id.Length==0 ? null : ObjectDB.instance?.GetItemPrefab(id)?.GetComponent<ItemDrop>()?.m_itemData;
							equipment[0]=Item(saddleIconId=h[2]); equipment[1]=Item(bagsIconId=h[4]);
							seatOptions=options;
							seatColors=options?.Split('|');
							if (seatColors!=null && variant>=0 && variant<seatColors.Length &&
								equipment[0]?.m_shared.m_icons?.Length==seatColors.Length)
							{
								equipment[0]=equipment[0].Clone();
								equipment[0].m_variant=variant;
							}
							else { seatColors=null; showColors=false; }
						}
						mountRevision=rev;
						mountVisible=true;
						ridingProgress=null;
						if (creatureTab==CreatureTab.Mount && (construct || GameAccess.Tamed(data)) && !selected.GetComponent<Growup>() &&
							CreatureTraining.Read(data) is CreatureTrainingRecord record)
						{
							var row=record.Attributes[(int)CreatureAttribute.Riding];
							int draft=trainingDraft[(int)CreatureAttribute.Riding];
							int cost=CreatureTraining.RidingCost(row.Natural);
							bool max=row.Natural>=CreatureTraining.RidingCap;
							ridingFill=max?1:Mathf.Clamp01(row.XP/cost);
							string next=max ? "Max" : !CreatureTraining.Settings.Natural || CreatureTraining.RidingSetting(2)==0 ? "XP off" :
								showAttributePercent ? $"{ridingFill:0.#%}" : $"{row.XP:0.##} / {cost} XP";
							ridingProgress=$"Creature Riding {CreatureTraining.RidingLevel(row,draft)}   /   {row.Natural} natural + {row.Allocated} TP"+
								(draft>0?$" (+{draft} draft)":"")+"   /   "+next+"     Attributes >";
						}
					}
				}
				catch(Exception ex) { Plugin.ReportFault("Mount inspection",ex); mountRows=null; }
			}
			if (!mountVisible)
			{
				ResetMount();
				if (!construct && creatureTab==CreatureTab.Mount) { creatureTab=CreatureTab.Overview;
					if (!Wide) bookNavigation.Choose(creatureTab);
					else if (shownPage.Item1!=selectedRosterId) Status="Mount unavailable for this creature. Showing Overview.";
				 }
			}
		}

		private static readonly Color[] mountBorders={
			Color.clear, new Color32(99,220,122,255), new Color32(63,228,227,255),
			new Color32(189,128,255,255), new Color32(255,207,71,255), new Color32(220,248,255,255)
		};
		private static readonly Color[] mountPenaltyBorders={
			Color.clear, new Color32(255,171,171,255), new Color32(255,105,97,255),
			new Color32(237,43,54,255), new Color32(151,9,44,255), Color.black
		};
		private static readonly Dictionary<string[],int> mountHighlights=new();

		private static void DrawMountHeader(CreaturePageStyle theme)
		{
			var h=MountHeader;
			if (h==null) return;
			bool edit=h[6]=="1" && !mountPending && !MountInventory;
			gearStyle ??= WardenCargoUi.InventorySlotStyle(theme.Button);
			gearCount ??= WardenCargoUi.InventoryCountStyle(labelStyle);
			var bar=BookLine(27);
			CompanionPalette.Fill(bar,theme.Base);
			BookText(new Rect(bar.x,bar.y,bar.width-155,27),"Riding gear    /    "+h[0],theme.Caption);
			if (FixedButton(new Rect(bar.xMax-150,bar.y,150,26),showPack?"Hide inventory":"Player inventory",edit,theme.Button))
				queuedAction=()=>{ if (showPack) CancelMountAction(); else OpenPack(-1); };
			if (response>=0 && response<responses.Length)
			{
				var row=BookLine(28);
				float width=row.width/4f;
				for(int i=0;i<4;i++)
				{
					int option=i;
					if (!FixedButton(new Rect(row.x+i*width,row.y,width-3,26),responses[i],
						edit && i!=response && !showPack && !showColors && mountCandidate==null && Time.unscaledTime>=guestRequestUntil,
						i==response?theme.Selected:theme.Button,responseHelp[i]+" Change beside an unoccupied mount.")) continue;
					var body=selected;
					queuedAction=()=>{
						if (!body || body!=selected || creatureTab!=CreatureTab.Mount) return;
						KratyrTamingIntegration.RideResponse?.Invoke(body,option);
						guestRequestUntil=Time.unscaledTime+.75f;
						nextDetailRefresh=0;
					};
				}
				BookText(BookLine(21),response==0 || response==2 ? "Idle after 5s without movement and 10s without attacking or selecting Manual." : responseHelp[response],theme.Note);
			}
			if (guestRiding is bool shared)
			{
				var sharing=BookLine(28);
				bool ready=edit && !showPack && !showColors && mountCandidate==null && Time.unscaledTime>=guestRequestUntil;
				if (FixedButton(sharing,shared?"Allow other players to ride: On":"Allow other players to ride: Off",
					ready,shared?theme.Selected:theme.Button,"Gear and bags stay private. With weighted slots, keep this mount following you. Change beside an unoccupied mount."))
				{
					var targetMount=selected;
					queuedAction=()=>
					{
						if (!targetMount || targetMount!=selected || creatureTab!=CreatureTab.Mount) return;
						KratyrTamingIntegration.GuestRiding?.Invoke(targetMount,!shared);
						guestRequestUntil=Time.unscaledTime+.75f;
						nextDetailRefresh=0;
					};
				}
			}
			for(int slot=0;slot<2;slot++)
			{
				int index=slot;
				bool bag=slot==1,filled=h[bag?4:2].Length>0;
				var row=BookLine(50);
				CompanionPalette.Fill(row,theme.Tile);
				var image=new Rect(row.x+2,row.y+2,46,46);
				if (bag && h[1]=="Vertical" && h[2].EndsWith("BackCarrier",StringComparison.Ordinal) && RidingItems.Bags(h[4]) && CarrierBagsPreview())
				{
					GUI.Box(image,GUIContent.none,gearStyle);
					GUI.DrawTexture(new Rect(image.x+6,image.y+6,34,34),carrierBagsPreview,ScaleMode.ScaleToFit);
				}
				else WardenCargoUi.DrawInventoryItem(image,equipment[slot],gearStyle,gearCount);
				bool hasBags=bag && RidingItems.Bags(h[4]);
                bool canEmpty=hasBags && KratyrTamingIntegration.BagView!=null;
                var target=new Rect(row.x,row.y,row.width-(canEmpty ? 341 : 245),50);
				if (Event.current.type==EventType.Repaint)
				{
					mountTargets[index]=WardenCargoUi.ToScreen(target);
					if (mountHeld==null && target.Contains(Event.current.mousePosition)) BookItemHint(equipment[slot]);
				}
				if (mountHeld==null && edit && filled && Event.current.type==EventType.MouseDown && Event.current.button==0 && Event.current.shift && target.Contains(Event.current.mousePosition))
				{
					queuedAction=()=>RemoveGear(index);
					Event.current.Use();
				}
				if (mountHeld!=null && Compatible(mountHeld,index)) CompanionPalette.Outline(target,theme.Accent,2);
				string name=bag?(GuardId(h[4])?"Rider guard":filled?(equipment[1]!=null ? Localization.instance.Localize(equipment[1].m_shared.m_name) : "Saddlebags"):"Accessory / bags or guard"):h[1]=="Vertical"?"Back carrier":"Saddle";
				BookText(new Rect(row.x+55,row.y,target.width-56,24),name+(bag?"":"   /   "+h[1]),theme.Caption);
				string description=bag ? h[5] : seatColors==null ? h[3] : h[3]+"   /   "+seatColors[equipment[0].m_variant];
				BookText(new Rect(row.x+55,row.y+23,target.width-56,24),description,theme.Note);
				if (!bag && seatColors!=null && FixedButton(new Rect(row.xMax-242,row.y+12,86,26),"Colors",edit || showColors,showColors?theme.Selected:theme.Button))
					queuedAction=ToggleSeatColors;
				if (canEmpty && FixedButton(new Rect(row.xMax-338,row.y+12,92,26),"Empty bags",
                    h[10]=="1" && !mountPending && !emptyRequested && bagHeld==null && (!MountInventory || cargoSeen),theme.Button,"Drop all contents at the mount\u2019s feet. The bags stay equipped."))
                {
                    if (MountInventory) emptyRequested=true;
                    else queuedAction=()=>{ OpenMountBags(); emptyRequested=closeAfterEmpty=MountInventory; };
                }
                if (hasBags && FixedButton(new Rect(row.xMax-242,row.y+12,86,26),MountInventory?"Close bags":"Open bags",
                    MountInventory || h[10]=="1" && !mountPending,MountInventory?theme.Selected:theme.Button))
                {
                    if (MountInventory) CancelMountAction();
                    else queuedAction=OpenMountBags;
                }
				if (FixedButton(new Rect(row.xMax-152,row.y+12,72,26),filled?"Swap":"Equip",edit && (!bag || h[2].Length>0),theme.Button))
					queuedAction=()=>OpenPack(index);
				if (FixedButton(new Rect(row.xMax-76,row.y+12,74,26),bag && mountNotice?.StartsWith("Remove again")==true ? "Confirm" : "Remove",edit && filled || !bag && h.Length>12 && h[12]=="1" && !mountPending && !MountInventory,theme.Button))
					queuedAction=()=>RemoveGear(index);
			}
			if (showColors && seatColors!=null)
			{
				BookText(BookLine(26),mountPending?"Applying color...":mountNotice??("Color    /    "+seatColors[colorChoice]),theme.Caption);
				return;
			}
			if (mountCandidate!=null && !mountPending)
			{
				var preview=BookLine(29);
				BookText(new Rect(preview.x,preview.y,preview.width-161,29),mountPreview,theme.Note,mountPreview);
				if (FixedButton(new Rect(preview.xMax-158,preview.y,78,26),"Confirm",edit,theme.Button)) queuedAction=ConfirmGear;
				if (FixedButton(new Rect(preview.xMax-76,preview.y,76,26),"Cancel",true,theme.Button)) queuedAction=CancelMountAction;
			}
			var notice=mountPending?"Waiting for equipment ownership...":MountInventory ? (cargoSeen ? "Shift-click to transfer, or drag an item to a slot. Esc closes bags." : "Opening bags...") : mountNotice;
			if (!string.IsNullOrEmpty(notice)) BookText(BookLine(20),notice,theme.Note);
			if (ridingProgress!=null)
			{
				var progress=BookLine(33);
				if (GUI.Button(progress,ridingProgress,theme.Button)) queuedAction=GoToRiding;
				CompanionPalette.Fill(new Rect(progress.x,progress.yMax-7,progress.width*ridingFill,7),theme.Accent);
			}
			var tabs=BookLine(27);
            int count=mountRows!=null && mountRows.Count>0 && mountRows.Exists(IsFlightGroup)?5:4;
            if(mountGroup>=count) SwitchMountGroup(0);
            for(int i=0;i<count;i++)
			{
				int index=i;
				if (GUI.Button(GridCell(tabs,i,count),mountGroups[i],mountGroup==i?theme.Selected:theme.Button))
					queuedAction=()=>SwitchMountGroup(index);
			}
		}
		private static void GoToRiding() { ChooseBookPage(CreatureTab.Attributes); detailScroll.y=10000; }
		private static bool IsFlightGroup(string[] row)=>row?.Length==1 && row[0]=="Flight";
        private static void SwitchMountGroup(int index)
		{
			mountGroup=index; mountPin=null; focusedRow=-1; detailScroll=Vector2.zero;
		}
		private static void DrawMountRows(CreaturePageStyle theme)
		{
			if (MountHeader==null) return;
			if (showColors && seatColors!=null)
			{
				for (int i=0;i<seatColors.Length;i+=4)
				{
					var row=BookLine(56);
					for (int j=0;j<4 && i+j<seatColors.Length;j++)
					{
						int index=i+j;
						var cell=GridCell(row,j,4);
						if (GUI.Button(cell,GUIContent.none,index==colorChoice?theme.Selected:theme.Button) && !mountPending)
						{
							colorChoice=index;
							queuedAction=ApplySeatColor;
						}
						var icon=equipment[0].m_shared.m_icons[index];
						if (icon) GUI.DrawTexture(new Rect(cell.x+2,cell.y+2,52,52),icon.texture,ScaleMode.ScaleToFit);
						BookText(new Rect(cell.x+56,cell.y,cell.width-59,cell.height),seatColors[index],theme.Note,seatColors[index]);
						if (index==colorChoice) CompanionPalette.Outline(cell,theme.Accent,2);
					}
				}
				return;
			}
			int group=-1,line=0;
			BookText(BookLine(22),MountHeader[8],theme.Note);
			if (mountGroup==3)
			{
				var links=BookLine(27);
				if (GUI.Button(GridCell(links,0,2),"Attributes",theme.Button)) queuedAction=GoToRiding;
				if (GUI.Button(GridCell(links,1,2),"Traits / Modifiers",theme.Button)) queuedAction=()=>ChooseBookPage(CreatureTab.Traits);
			}
			else Columns(BookLine(23),"Stat","Species","Innate","Effective",theme.Caption,null);
			foreach(var source in mountRows)
			{
				var row=source==jumpSource ? jumpCostRow : source;
				if (row.Length==1) { group++; continue; }
				if (group!=mountGroup || row.Length!=5) continue;
				var rect=BookLine(26);
				bool pin=mountPin==row[0],focus=line++==focusedRow;
				if (GUI.Button(rect,GUIContent.none,pin || focus ? theme.Selected : theme.Button))
					queuedAction=()=>mountPin=pin?null:row[0];
				if (mountGroup==3) BookText(rect,row[0]+"   "+row[3],theme.Note,row[4]);
				else Columns(rect,row[0],row[1],row[2],row[3],theme.Note,row[4]);
				if (mountGroup!=3 && Event.current.type==EventType.Repaint && mountHighlights.TryGetValue(row,out int tier))
					CompanionPalette.Outline(rect,tier<0 ? mountPenaltyBorders[-tier] : mountBorders[tier],2);
				PlayerHint(rect,row[4]);
				if (pin)
				{
					var hint=BookLine(32);
					BookText(new Rect(hint.x,hint.y,hint.width-35,32),row[4],theme.Note,row[4]);
					if (GUI.Button(new Rect(hint.xMax-28,hint.y,28,26),"x",theme.Button)) queuedAction=()=>mountPin=null;
				}
			}
			void Columns(Rect r,string label,string basis,string innate,string value,GUIStyle style,string tip)
			{
				void Cell(float x,float width,string s,GUIStyle ink=null) =>
					BookText(new Rect(r.x+r.width*x+4,r.y,r.width*width-6,r.height),s,ink ?? style,tip);
				GUIStyle signed = MountHighlight.Direction(label,innate) switch {
					1 => theme.InnatePositive, -1 => theme.InnateNegative, _ => null
				};
				Cell(0,.34f,label);Cell(.34f,.18f,basis);Cell(.52f,.18f,innate,signed);Cell(.70f,.30f,value);
			}
		}
	}
}
