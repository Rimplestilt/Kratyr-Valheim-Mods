using System;
using BepInEx;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionMenu
	{
		private static int gearCell;
		private static long heldRevision;
		private static Vector2i heldPos;
		private static bool OnMountPage => IsOpen && !ShowsPlayer && !ShowsSettings && !compendiumOpen && !commanding &&
			selected && details!=null && mountVisible && creatureTab==CreatureTab.Mount;

		private static string GearAction(string verb,ItemDrop.ItemData item=null)
		{
			try
			{
				return KratyrTamingIntegration.MountAction?.Invoke(selected,verb,item,mountRevision,mountTicket) ?? "Provider unavailable.";
			}
			catch(Exception e) { Plugin.ReportFault("Riding gear",e); return "Review current equipment."; }
		}
		private static void ToggleSeatColors()
		{
			if (showColors && mountPending) { showColors=false; return; }
			bool open=!showColors;
			CancelMountAction();
			if (!open || seatColors==null || !OnMountPage) return;
			showColors=true;
			colorChoice=equipment[0].m_variant;
			detailScroll=Vector2.zero;
			mountPin=null;
		}
		private static void ApplySeatColor()
		{
			if (!OnMountPage || !showColors || mountPending || seatColors==null || colorChoice==equipment[0].m_variant) return;
			mountNotice=null;
			mountTicket=Guid.NewGuid().ToString("N");
			GearResult(GearAction("color:"+colorChoice));
		}
		private static void OpenPack(int slot)
		{
			CancelMountAction();
			requestedSlot=slot;
			showPack=true; gearCell=0;
			mountNotice="Ctrl-click to equip, or click gear and then its slot. Click your inventory to put it back.";
		}
		private static void OpenMountBags()
		{
			CancelMountAction();
			mountTicket=Guid.NewGuid().ToString("N");
			mountNotice=GearAction(KratyrTamingIntegration.BagView==null ? "open" : "openBook");
			MountInventory=string.IsNullOrEmpty(mountNotice);
			cargoUntil=Time.unscaledTime+14;
			if (MountInventory) mountNotice=null;
		}
		private static void GearResult(string result)
		{
			mountPending=result=="Pending";
			if (mountPending) return;
			mountNotice=result;
			mountTicket=mountPreview=null;
			mountCandidate=mountHeld=null; placeGear=false;
			requestedSlot=-1;
			nextDetailRefresh=0;
		}
		private static void RemoveGear(int index)
		{
			if (!OnMountPage || mountPending) return;
			mountTicket=Guid.NewGuid().ToString("N");
			GearResult(GearAction(index==0?"removeGear":"removeBags"));
		}
		private static void ConfirmGear()
		{
			if (!OnMountPage || mountPending || mountCandidate==null) return;
			GearResult(GearAction("confirm",mountCandidate));
		}
		private static bool GuardId(string id) => id!=null && id.StartsWith("Kratyr_RiderGuard_",StringComparison.Ordinal);
		private static bool Compatible(ItemDrop.ItemData item,int slot)
		{
			if (item==null || !item.m_dropPrefab || MountHeader==null) return false;
			string id=item.m_dropPrefab.name;
			bool bag=RidingItems.Bags(id) || GuardId(id);
			if (slot>=0 && slot!=(bag?1:0)) return false;
			return bag ? MountHeader[2].Length>0 : MountHeader[1]=="Vertical" ?
				RidingItems.Vertical(id) : RidingItems.Horizontal(id);
		}
		private static void PickGear(ItemDrop.ItemData item,int slot,bool quick)
		{
			if (!OnMountPage || mountPending || item==null || !showPack) return;
			if (mountTicket!=null) { GearAction("cancel"); mountTicket=null; mountCandidate=null; }
			if (!Compatible(item,slot))
			{
				mountNotice=(RidingItems.Bags(item.m_dropPrefab?.name) || GuardId(item.m_dropPrefab?.name)) && MountHeader[2].Length==0 ?
					"Fit a saddle or carrier first." : "Choose compatible "+MountHeader[1].ToLowerInvariant()+" gear for this slot.";
				return;
			}
			mountCandidate=null;
			mountTicket=Guid.NewGuid().ToString("N");
			string response=GearAction("select",item);
			if (!string.IsNullOrEmpty(response)) { GearResult(response); return; }
			mountCandidate=item;
			if (quick) { ConfirmGear(); return; }
			string id=item.m_dropPrefab.name;
			bool bag=RidingItems.Bags(id) || GuardId(id);
			var proposed=KratyrTamingIntegration.MountRows(selected,id);
			string Value(System.Collections.Generic.List<string[]> list,string key) => list?.Find(row=>row[0]==key)?[3] ?? "-";
			string Delta(string key) => key+" "+Value(mountRows,key)+" > "+Value(proposed,key);
			mountNotice="Replace "+MountHeader[bag?5:3]+" with "+Localization.instance.Localize(item.m_shared.m_name)+" Q"+item.m_quality;
			mountPreview=GuardId(id) ? "No cargo. "+Delta("Protection")+"   "+Delta("Sprint") :
				bag && Value(proposed,"Bag rating")!="-" ? Value(proposed,"Bag rating")+"  "+Delta("Sprint")+"  Empty bags first" :
				bag ? Value(proposed,"Cargo")+"   "+Delta("Protection") : Delta("Sprint")+"    "+Delta("Response");
		}

		private static bool UpdateMountPicker()
		{
			if (!OnMountPage)
			{
				if (showColors || showPack || MountInventory || mountTicket!=null) CancelMountAction();
				return false;
			}
			var input=UnityInput.Current;
			var gamepad=UnityEngine.InputSystem.Gamepad.current;
			bool back=input.GetKeyDown(KeyCode.Escape) || gamepad?.buttonEast.wasPressedThisFrame==true;
			if (MountInventory)
			{
				if (!NativeMountInventory)
                {
                    var bag=KratyrTamingIntegration.BagView(selected);
                    if (back || InventoryGui.IsVisible() || bag==null && (cargoSeen || Time.unscaledTime>=cargoUntil))
                    {
                        CancelMountAction(); nextDetailRefresh=0; closedFrame=Time.frameCount;
                        if (!back && bag==null) mountNotice="Bags closed. Check range and access.";
                    }
                    else if (bag!=null)
                    {
                        cargoSeen=true;
                        if (emptyRequested)
                        {
                            emptyRequested=false;
                            string result=GearAction("emptyBags");
                            if (closeAfterEmpty) CancelMountAction();
                            mountNotice=result;
                            nextDetailRefresh=0;
                            if (MountInventory) Plugin.Notify(result);
                        }
                    }
                    UnlockCursor();
                    return true;
                }
                if (InventoryGui.IsVisible()) cargoSeen=true;
				else if (back || cargoSeen || Time.unscaledTime>=cargoUntil)
				{
					CancelMountAction(); nextDetailRefresh=0; closedFrame=Time.frameCount;
				}
				UnlockCursor();
				return true;
			}
			if (mountPending) GearResult(GearAction("poll"));
			if ((showColors || showPack || mountPending) && CompanionFading.Blocking(GameAccess.Data(selected)))
			{
				CancelMountAction(); nextDetailRefresh=0; return false;
			}
			if (back && (showColors || showPack || mountPin!=null || mountPending))
			{
				CancelMountAction(); mountPin=mountNotice=null; queuedAction=null; return true;
			}
			if (gamepad?.buttonNorth.wasPressedThisFrame==true && MountHeader[6]=="1" && !mountPending)
			{
				if (showPack) CancelMountAction(); else OpenPack(-1);
				return true;
			}
			int horizontal=(input.GetKeyDown(KeyCode.RightArrow)?1:0)-(input.GetKeyDown(KeyCode.LeftArrow)?1:0);
			int vertical=(input.GetKeyDown(KeyCode.DownArrow)?1:0)-(input.GetKeyDown(KeyCode.UpArrow)?1:0);
			var pad=UnityEngine.InputSystem.Gamepad.current;
			if (pad!=null)
			{
				if (pad.dpad.right.wasPressedThisFrame) horizontal=1;
				if (pad.dpad.left.wasPressedThisFrame) horizontal=-1;
				if (pad.dpad.down.wasPressedThisFrame) vertical=1;
				if (pad.dpad.up.wasPressedThisFrame) vertical=-1;
			}
			bool accept=input.GetKeyDown(KeyCode.Return) || gamepad?.buttonSouth.wasPressedThisFrame==true;
			if (showColors && seatColors!=null)
			{
				colorChoice=Mathf.Clamp(colorChoice+horizontal+vertical*4,0,seatColors.Length-1);
				if (accept) ApplySeatColor();
				// Leave ordinary frames to the menu so queued clicks and gear refreshes run.
				return accept || horizontal!=0 || vertical!=0;
			}
			if (showPack)
			{
				var inv=Player.m_localPlayer.GetInventory();
				int w=inv.GetWidth();
				gearCell=Mathf.Clamp(gearCell+horizontal+vertical*w,0,w*inv.GetHeight()-1);
				if (accept && !mountPending)
				{
					if (mountHeld!=null) return true;
					if (mountCandidate!=null) ConfirmGear();
					else PickGear(inv.GetItemAt(gearCell%w,gearCell/w),requestedSlot,false);
				}
			}
			else if (horizontal!=0) SwitchMountGroup((mountGroup+horizontal+4)%4);
			else if (vertical!=0 || accept)
			{
				int group=-1,n=0;
				foreach(var row in mountRows)
				{
					if (row.Length==1) group++;
					if (group==mountGroup && row.Length==5 && n++==focusedRow && accept)
						mountPin=mountPin==row[0]?null:row[0];
				}
				focusedRow=Mathf.Clamp(focusedRow+vertical,0,Math.Max(0,n-1));
				detailScroll.y=Math.Max(0,focusedRow-3)*30;
			}
			return false;
		}

		// The same live inventory, cell geometry, icons and tooltip renderer as Haul and
		// Modifications. A carried icon never removes the item from the player's pack.
		private static ItemDrop.ItemData bagHeld;
        private static Inventory bagSource;
        private static bool emptyRequested,closeAfterEmpty;
        private static Vector2 bagStart;

        private static void DrawFittedBags(ref Rect parent,Inventory bags)
        {
            var pack=Player.m_localPlayer.GetInventory();
            var theme=CompanionPalette.Menu;
            var safe=WardenCargoUi.GuiSafeArea();
            float zoom=Math.Max(.01f,menuZoom);
            safe=new Rect(safe.position/zoom,safe.size/zoom);
            int w=Math.Max(pack.GetWidth(),bags.GetWidth()), rows=pack.GetHeight()+bags.GetHeight();
            parent.width=WardenCargoUi.FitParentWidth(safe,parent.width,w);
            const float header=32;
            float gap=WardenCargoUi.Gap;
            var space=safe;
            space.height-=header;
            float side=WardenCargoUi.FitCells(space,parent.width,w,rows);
            var panel=WardenCargoUi.InventoryBounds(parent,safe,w,rows,side);
            panel.height+=header;
            panel.y=Mathf.Clamp(panel.y,safe.yMin,Mathf.Max(safe.yMin,safe.yMax-panel.height));
            parent.x=Math.Min(safe.xMax-parent.width,Math.Max(parent.x,safe.xMin+panel.width+WardenCargoUi.PanelGap));
            panel.x=parent.x-WardenCargoUi.PanelGap-panel.width;
            CompanionPalette.Fill(panel,theme.Dark);
            CompanionPalette.Outline(panel,theme.Light);
            if (GUI.Button(new Rect(panel.xMax-33,panel.y+4,24,24),"x",closeHeaderStyle))
            {
                CancelMountAction();
                return;
            }

            gearCount ??= WardenCargoUi.InventoryCountStyle(labelStyle);
            var ev=Event.current;
            if (bagHeld!=null && (bagSource!=bags && bagSource!=pack || !bagSource.GetAllItems().Contains(bagHeld))) bagHeld=null;
            void Grid(Inventory source,Inventory destination,float y,string title)
            {
                GUI.Label(new Rect(panel.x+10,y,panel.width-46,header),title,sectionStyle);
                for (int j=0;j<source.GetHeight();j++)
                for (int i=0;i<source.GetWidth();i++)
                {
                    var cell=new Rect(panel.x+10+i*(side+gap),y+header+j*(side+gap),side,side);
                    var item=source.GetItemAt(i,j);
                    WardenCargoUi.DrawInventoryItem(cell,item,PackSlot,gearCount);
                    if (!cell.Contains(ev.mousePosition)) continue;
                    if (item!=null && bagHeld==null) BookItemHint(item);
                    bool press=ev.type==EventType.MouseDown && ev.button==0;
                    bool release=ev.type==EventType.MouseUp && ev.button==0 && (ev.mousePosition-bagStart).sqrMagnitude>16;
                    if (!press && !release) continue;
                    if (bagHeld!=null)
                    {
                        if (bagSource==source)
                        {
                            int width=source.GetWidth();
                            WardenCargo.MoveInventoryItem(source,bagHeld,bagHeld.m_gridPos.y*width+bagHeld.m_gridPos.x,j*width+i);
                        }
                        else if (!bagHeld.m_equipped)
                            source.MoveItemToThis(bagSource,bagHeld,bagHeld.m_stack,i,j);
                        bagHeld=null;
                    }
                    else if (press && item!=null)
                    {
                        if (ev.shift || ev.control) { if (!item.m_equipped) destination.MoveItemToThis(source,item); }
                        else { bagHeld=item; bagSource=source; bagStart=ev.mousePosition; }
                    }
                    ev.Use();
                }
            }
            Grid(pack,bags,panel.y,"Player inventory");
            Grid(bags,pack,panel.y+header+pack.GetHeight()*(side+gap),"Saddlebags");
            if (bagHeld!=null && ev.type==EventType.Repaint)
                WardenCargoUi.DrawInventoryItem(new Rect(ev.mousePosition.x+6,ev.mousePosition.y+6,side,side),bagHeld,PackSlot,gearCount);
        }

        private static void DrawMountInventory(ref Rect parent)
		{
			if (OnMountPage && MountInventory && !NativeMountInventory && !closeAfterEmpty)
            {
                if (KratyrTamingIntegration.BagView(selected) is Inventory bags) DrawFittedBags(ref parent,bags);
                return;
            }
            if (!OnMountPage || !showPack || MountInventory || GameAccess.Data(selected) is not ZDO data || CompanionFading.Blocking(data)) return;
            gearCount ??= WardenCargoUi.InventoryCountStyle(labelStyle);
			var pack=Player.m_localPlayer.GetInventory();
			int w=pack.GetWidth(),h=pack.GetHeight();
			if (w<1 || h<1) return;
			var safe=WardenCargoUi.GuiSafeArea();
			float zoom=Math.Max(.01f,menuZoom);
			safe=new Rect(safe.position/zoom,safe.size/zoom);
			parent.width=WardenCargoUi.FitParentWidth(safe,parent.width,w);
			float side=WardenCargoUi.FitCells(safe,parent.width,w,h);
			var panel=WardenCargoUi.InventoryBounds(parent,safe,w,h,side);
			parent.x=Math.Min(safe.xMax-parent.width,Math.Max(parent.x,safe.xMin+panel.width+WardenCargoUi.PanelGap));
			panel.x=parent.x-WardenCargoUi.PanelGap-panel.width;
			var theme=CompanionPalette.Menu;
			CompanionPalette.Fill(panel,theme.Dark);
			CompanionPalette.Outline(panel,theme.Light);
			GUI.Label(new Rect(panel.x+10,panel.y,panel.width-46,32),"Player inventory",sectionStyle);
			if (GUI.Button(new Rect(panel.xMax-33,panel.y+4,24,24),"x",closeHeaderStyle)) queuedAction=CancelMountAction;
			var ev=Event.current;
			var cursor=ev.mousePosition;
			var point=GUIUtility.GUIToScreenPoint(cursor);
			bool click=ev.type==EventType.MouseDown && ev.button==0 && !mountPending;
			bool release=ev.rawType==EventType.MouseUp && ev.button==0 ||
				ev.type==EventType.Repaint && mountDragFrame!=Time.frameCount && !UnityInput.Current.GetMouseButton(0);
			if (mountHeld!=null && (placeGear ? click : release) && panel.Contains(cursor) &&
                (placeGear || !dragCell.Contains(cursor)))
            {
                float pitch=side+WardenCargoUi.Gap;
                int x=Mathf.FloorToInt((cursor.x-panel.x-10)/pitch), y=Mathf.FloorToInt((cursor.y-panel.y-32)/pitch);
                if ((uint)x<w && (uint)y<h && pack.GetItemAt(heldPos.x,heldPos.y)==mountHeld)
                    WardenCargo.MovePlayerItem(mountHeld,heldPos.y*w+heldPos.x,y*w+x);
                mountHeld=null; placeGear=false; mountNotice=null;
                if (ev.type!=EventType.Repaint && ev.type!=EventType.Used) ev.Use();
                return;
            }
            for(int i=0;i<w*h;i++)
			{
				var cell=new Rect(panel.x+10+i%w*(side+WardenCargoUi.Gap),panel.y+32+i/w*(side+WardenCargoUi.Gap),side,side);
				var item=pack.GetItemAt(i%w,i/w);
				bool valid=Compatible(item,requestedSlot);
				Color saved=GUI.color;
				if (item!=null && item==mountHeld) GUI.color=saved*new Color(1,1,1,.4f);
				WardenCargoUi.DrawInventoryItem(cell,item,PackSlot,gearCount);
				GUI.color=saved;
				if (valid) CompanionPalette.Outline(cell,ConstructWorkbench.Eligible,1);
				if (i==gearCell && UnityEngine.InputSystem.Gamepad.current!=null || item!=null && item==mountCandidate)
					CompanionPalette.Outline(cell,theme.Light,2);
				if (!cell.Contains(cursor) || item==null) continue;
				if (mountHeld==null) BookItemHint(item);
				if (!click) continue;
				gearCell=i;
				bool ctrl=ev.control || UnityInput.Current.GetKey(KeyCode.LeftControl) || UnityInput.Current.GetKey(KeyCode.RightControl);
				if (ctrl || ev.shift || UnityInput.Current.GetKey(KeyCode.LeftShift) ||
					UnityInput.Current.GetKey(KeyCode.RightShift))
				{
					mountHeld=null;
					placeGear=false;
					int slot=ctrl ? -1 : requestedSlot;
					string id=item.m_dropPrefab?.name;
					bool quick=ctrl || (valid && !GuardId(id) && !GuardId(MountHeader[4]) && MountHeader[RidingItems.Bags(id)?4:2].Length==0);
					queuedAction=()=>PickGear(item,slot,quick);
				}
				else
				{
					if (mountTicket!=null) { GearAction("cancel"); mountTicket=mountPreview=null; mountCandidate=null; }
					mountHeld=item; heldPos=item.m_gridPos; heldRevision=mountRevision;
					mountDragFrame=Time.frameCount; dragCell=cell; placeGear=false;
					mountNotice=valid ? "Click the highlighted slot to equip, or another inventory slot to move." : "Choose another inventory slot.";
				}
				ev.Use();
				return;
			}
			if (mountHeld==null || !(placeGear?click:release)) return;
			var held=mountHeld;
			if (heldRevision!=mountRevision || pack.GetItemAt(heldPos.x,heldPos.y)!=held)
			{ mountHeld=null; placeGear=false; mountNotice="Item or mount changed. Select again."; return; }
			int target=mountTargets[0].Contains(point)?0:mountTargets[1].Contains(point)?1:-1;
			if (target>=0)
			{
				if (Compatible(held,target))
				{
					queuedAction=()=>PickGear(held,target,true);
					mountHeld=null; placeGear=false;
				}
				else { placeGear=true; mountNotice="Use the highlighted slot."; }
				if (ev.type!=EventType.Repaint && ev.type!=EventType.Used) ev.Use();
			}
			else if (!placeGear && panel.Contains(cursor) && !dragCell.Contains(cursor))
			{
				mountHeld=null; mountNotice="Returned to inventory.";
			}
			else placeGear=true;
		}

		private static void DrawHeldGear()
		{
			if (!OnMountPage || mountHeld==null || Event.current.type!=EventType.Repaint) return;
			var pointer=Event.current.mousePosition;
			WardenCargoUi.DrawInventoryItem(new Rect(pointer.x+8,pointer.y+8,44,44),mountHeld,PackSlot,gearCount);
		}
	}
}
