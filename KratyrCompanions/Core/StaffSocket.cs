using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using Item=ItemDrop.ItemData;

namespace Kratyr.Companions
{
    internal static partial class StaffSocket
    {
        private const string Key="Kratyr.StaffSocket.v1";
        private static Player owner;
        private static Inventory slot;
        private static Item staff,left,right,last;
        private static bool picker,editing,link;
        private static int lastDye=-1;
        private static string status="";
        private static Rect tile,customPanel;
        private static GUIStyle tileLabel;
        private static BepInEx.Configuration.KeyboardShortcut lastShortcut;
        private static string shortcutLabel;
        private static int tileClickFrame=-1;
        private static bool ShiftHeld => BepInEx.UnityInput.Current.GetKey(KeyCode.LeftShift) || BepInEx.UnityInput.Current.GetKey(KeyCode.RightShift);
        private static bool ShowSocket => InventoryGui.instance && InventoryGui.IsVisible() && !InventoryGui.instance.IsContainerOpen();
        private static bool AllowDrop(InventoryGui __instance)
        {
            if(!owner || slot==null || !ShowSocket || CompanionMenu.IsOpen) return true;
            var mouse=Input.mousePosition;
            var point=new Vector2(mouse.x,Screen.height-mouse.y);
            // The underlying inventory receives pointer-up too. Only the world
            // outside our controls may complete a drop.
            return !tile.Contains(point) && !new Rect(tile.x+92,tile.y,108,64).Contains(point) &&
                !(editing && customPanel.Contains(point));
        }
        private static readonly AccessTools.FieldRef<Humanoid,Item> Right=AccessTools.FieldRefAccess<Humanoid,Item>("m_rightItem");
        private static readonly AccessTools.FieldRef<Humanoid,Item> Left=AccessTools.FieldRefAccess<Humanoid,Item>("m_leftItem");
        private static readonly AccessTools.FieldRef<InventoryGui,InventoryGrid> Grid=AccessTools.FieldRefAccess<InventoryGui,InventoryGrid>("m_playerGrid");

        internal static void Install(Harmony h)
        {
            h.Patch(AccessTools.Method(typeof(Humanoid),"EquipItem",new[]{typeof(Item),typeof(bool)}),
                transpiler:new HarmonyMethod(typeof(StaffSocket),nameof(AllowSocket)));
            h.Patch(AccessTools.Method(typeof(InventoryGui),"OnSelectedItem"),prefix:new HarmonyMethod(typeof(StaffSocket),nameof(SelectStaff)){priority=Priority.First});
            foreach(string method in new[]{"UpdateContainer","CloseContainer"})
                h.Patch(AccessTools.Method(typeof(InventoryGui),method),
                    transpiler:new HarmonyMethod(typeof(StaffSocket),nameof(KeepStaffDrag)));
            h.Patch(AccessTools.Method(typeof(InventoryGui),"OnDropOutside"),prefix:new HarmonyMethod(typeof(StaffSocket),nameof(AllowDrop)));
            h.Patch(AccessTools.Method(typeof(Player),"CreateTombStone"),prefix:new HarmonyMethod(typeof(StaffSocket),nameof(BeforeDeath)));
        }
        // With no chest open Valheim clears any drag not sourced from the backpack.
        // Only replace that container cleanup. Hide, right-click and explicit
        // cancellation must still clear the native cursor normally.
        private static IEnumerable<CodeInstruction> KeepStaffDrag(IEnumerable<CodeInstruction> codes)
        {
            var original=AccessTools.Method(typeof(InventoryGui),"SetupDragItem",new[]{typeof(Item),typeof(Inventory),typeof(int)});
            var target=AccessTools.Method(typeof(StaffSocket),nameof(ContainerCleanup));
            foreach(var code in codes)
            {
                if(code.Calls(original)) {code.opcode=OpCodes.Call;code.operand=target;}
                yield return code;
            }
        }
        private static void ContainerCleanup(InventoryGui gui,Item item,Inventory bag,int amount)
        {
            if(item==null && bag==null && PersonalGolemStorage.KeepDrag(gui)) return;
            if(item==null && bag==null && slot!=null && staff!=null && owner && owner==Player.m_localPlayer &&
                PersonalGolemStorage.Source(gui)==slot && PersonalGolemStorage.Drag(gui)==staff &&
                slot.ContainsItem(staff) && !owner.IsDead()) return;
            PersonalGolemStorage.Hand(gui,item,bag,amount);
        }
        private static IEnumerable<CodeInstruction> AllowSocket(IEnumerable<CodeInstruction> codes)
        {
            var contains=AccessTools.Method(typeof(Inventory),"ContainsItem",new[]{typeof(Item)});
            foreach(var code in codes)
            {
                if(code.Calls(contains)) {code.opcode=OpCodes.Call;code.operand=AccessTools.Method(typeof(StaffSocket),nameof(Owned));}
                yield return code;
            }
        }
        private static bool Owned(Inventory bag,Item item)=>bag.ContainsItem(item) ||
            (item!=null && item==staff && owner && owner==Player.m_localPlayer && bag==owner.GetInventory() && slot.ContainsItem(item));
        private static void BeforeDeath(Player __instance)
        {
            if(owner && __instance==owner) { Stow(false); picker=editing=false; }
        }
        internal static void Reset()
        {
            ClearStaffHud();
            owner=null;slot=null;staff=left=right=last=null;lastDye=-1;
            picker=editing=false;status="";
        }
        private static void Load(Player p)
        {
            Reset();
            owner=p;
            foreach(var carried in p.GetInventory().GetAllItems())
                if(!carried.m_dropPrefab) CommandStaff.RepairStaff(carried);
            var bag=new Inventory("Command Staff",null,1,1);
            if(p.m_customData.TryGetValue(Key,out var data))
            {
                try
                {
                    bag.Load(new ZPackage(Convert.FromBase64String(data)));
                    if(bag.NrOfItems()!=1 || !CommandStaff.IsCommandStaff(bag.GetAllItems()[0])) throw new FormatException("Unknown staff");
                    staff=bag.GetAllItems()[0];
                    staff.m_equipped=false;
                }
                catch(Exception ex){ Plugin.Log.LogWarning("Saved staff unavailable. Keeping original data. "+ex.Message);return; }
            }
            slot=bag;
            // Native drag operations remove the source only on success. Cancellation
            // leaves the item and its persisted slot untouched.
            bag.m_onChanged+=()=>{
                if(slot!=bag) return;
                var next=bag.GetItemAt(0,0);
                if(next==staff) return;
                if(next==null) owner.m_customData.Remove(Key);
                else Save();
                staff=next;
                editing=false;
                status="";
            };
        }
        private static void Save()
        {
            var packet=new ZPackage();
            slot.Save(packet);
            owner.m_customData[Key]=packet.GetBase64();
        }
        private static bool Ready()=>owner && !owner.IsDead() && !owner.IsTeleporting() && !PlayerResurrection.Downed(owner)
            && !owner.InAttack() && !owner.IsStaggering() && !owner.InDodge() && (!owner.IsAttached() || owner.GetDoodadController() is Sadle);
        private static bool SelectStaff(InventoryGui __instance,InventoryGrid __0,Item __1)
        {
            if(slot!=null && PersonalGolemStorage.Source(__instance)==slot && PersonalGolemStorage.Drag(__instance)!=null)
            {
                // Never allow a swap to put ordinary inventory items in the retained slot.
                return owner && owner==Player.m_localPlayer && __0==Grid(__instance) &&
                    (__1==null || (__1.m_stack==1 && CommandStaff.IsCommandStaff(__1))) &&
                    staff!=null && PersonalGolemStorage.Drag(__instance)==staff && slot.ContainsItem(staff);
            }
            if(!CommandStaff.IsCommandStaff(__1) || !owner || owner!=Player.m_localPlayer || slot==null ||
                __0!=Grid(__instance) || __instance.IsContainerOpen() || CompanionMenu.IsOpen ||
                PersonalGolemStorage.Drag(__instance)!=null ||
                !ShiftHeld) return true;
            if(staff!=null) status="Staff slot occupied";
            else if(Ready()) Store(__1);
            else status="Cannot store right now";
            return false;
        }
        private static void Store(Item item)
        {
            var bag=owner.GetInventory();
            if(staff!=null || !CommandStaff.IsCommandStaff(item) || item.m_stack!=1 || !bag.ContainsItem(item)) return;
            if(item.m_equipped) owner.UnequipItem(item,false);
            if(item.m_equipped || !bag.RemoveItem(item)) return;
            try
            {
                if(!slot.AddItem(item)) {bag.AddItem(item);return;}
                // The inventory callback persists the successful insertion.
            }
            catch
            {
                if(slot.ContainsItem(item)) slot.RemoveItem(item);
                if(!bag.ContainsItem(item)) bag.AddItem(item);
                throw;
            }
            picker=false;status="";
        }
        private static void Remove()
        {
            if(staff==null) return;
            var bag=owner.GetInventory();
            if(!bag.HaveEmptySlot()) { status="Inventory full";return; }
            Stow(true);
            var item=staff;
            if(item.m_equipped || !slot.RemoveItem(item)) return;
            if(!bag.AddItem(item))
            {
                slot.AddItem(item);
                status="Inventory full";
            }
        }
        private static void Restore()
        {
            var bag=owner.GetInventory();
            if(right!=null && bag.ContainsItem(right)) owner.EquipItem(right,false);
            if(left!=null && bag.ContainsItem(left)) owner.EquipItem(left,false);
            left=right=null;
        }
        private static void Stow(bool restore)
        {
            if(staff!=null && Right(owner)==staff)
            {
                owner.UnequipItem(staff,false);
                if(restore) Restore();
            }
            left=right=null;
        }
        private static void Toggle()
        {
            if(staff==null || !Ready()) return;
            if(Right(owner)==staff) {Stow(true);return;}
            right=Right(owner);left=Left(owner);
            if(!owner.EquipItem(staff,true)) { Restore(); owner.Message(MessageHud.MessageType.Center,"Cannot draw the command staff right now."); }
        }
        internal static void Tick()
        {
            var p=Player.m_localPlayer;
            if(!p || !ObjectDB.instance || !CompanionNetwork.IsReady) return;
            if(owner!=p) Load(p);
            UpdateStaffHud();
            if(slot==null) return;
            if(!ShowSocket) {editing=picker=false;status="";tile=default;}
            else if(!CompanionMenu.IsOpen && !Menu.IsVisible() && !global::Console.IsVisible() &&
                BepInEx.UnityInput.Current.GetKeyDown(KeyCode.Mouse0))
            {
                var mouse=Input.mousePosition;
                if(tile.Contains(new Vector2(mouse.x,Screen.height-mouse.y))) ClickTile(InventoryGui.instance,0,ShiftHeld);
            }
            var current=Right(p);
            if(current!=staff || p.IsDead()) left=right=null;
            if(staff!=null && !CompanionMenu.IsOpen && !CompanionMenu.BlockInput && !CompanionMenu.NativeUiOpen() &&
                CompanionMenu.ShortcutMatch(Plugin.Settings.DrawStaff.Value)>=0) Toggle();
            current=Right(p);
            if(current!=last || lastDye<0)
            {
                var data=GameAccess.Data(p);
                if(data==null || !data.IsOwner()) return;
                if(CommandStaff.IsCommandStaff(current))
                {
                    int dye=StaffArt.Read(current);
                    if(data.GetInt(StaffArt.Sync,0)!=dye) data.Set(StaffArt.Sync,dye);
                    lastDye=dye;
                }
                last=current;
                if(lastDye<0) lastDye=0;
            }
        }
        private static readonly Vector3[] corners=new Vector3[4];
        internal static void Draw()
        {
            if(!owner || owner!=Player.m_localPlayer || slot==null || owner.IsDead() || CompanionMenu.IsOpen || global::Console.IsVisible() || Menu.IsVisible()) return;
            bool inventory=ShowSocket;
            if(!inventory) return;
            float x=12,y=Screen.height-290;
            var gui=InventoryGui.instance;
            if(inventory)
            {
                var rect=Grid(gui).transform as RectTransform;
                if(rect) {rect.GetWorldCorners(corners);x=Mathf.Max(8,corners[0].x);y=Mathf.Clamp(Screen.height-corners[0].y+8,8,Screen.height-118);}
            }
            var box=tile=new Rect(x,y,80,80);
            if(Event.current.type==EventType.Repaint) DrawTile(box);
            if(!inventory || !Ready()) return;
            var e=Event.current;
            if(box.Contains(e.mousePosition) && e.type==EventType.MouseDown)
            {
                ClickTile(gui,e.button,e.shift || ShiftHeld);
                e.Use();
            }
            if(staff!=null)
            {
                if(GUI.Button(new Rect(x+92,y,108,30),"Customize")) {link=false;editing=!editing;}
            }
            var visible=Plugin.Settings.StaffHud;
            if(GUI.Button(new Rect(x+92,y+34,108,30),visible.Value?"HUD: ON":"HUD: OFF"))
                visible.Value=!visible.Value;
            if(status!="") GUI.Label(new Rect(x,y+85,200,24),status);
            if(picker && staff==null)
            {
                GUILayout.BeginArea(new Rect(x+94,Mathf.Min(y,Screen.height-230),270,220),GUI.skin.box);
                GUILayout.Label("Move a staff into the retained slot?");
                Item selected=null;
                foreach(var item in owner.GetInventory().GetAllItems())
                    if(CommandStaff.IsCommandStaff(item) && GUILayout.Button(Localization.instance.Localize(item.m_shared.m_name))) selected=item;
                if(GUILayout.Button("Cancel")) picker=false;
                if(selected!=null) Store(selected);
                GUILayout.EndArea();
            }
            if(editing && staff!=null) Customize(x+205,y);
        }
        // Unity inventory events and OnGUI can arrive in either order for one click.
        private static void ClickTile(InventoryGui gui,int button,bool shift)
        {
            if(tileClickFrame==Time.frameCount || !Ready() || !gui || owner!=Player.m_localPlayer) return;
            tileClickFrame=Time.frameCount;
            var dragged=PersonalGolemStorage.Drag(gui);
            if(dragged!=null)
            {
                if(button==0 && dragged==staff && PersonalGolemStorage.Source(gui)==slot)
                {
                    PersonalGolemStorage.Hand(gui,null,null,0);
                    return;
                }
                if(button!=0 || PersonalGolemStorage.Source(gui)!=owner.GetInventory() || !CommandStaff.IsCommandStaff(dragged)) return;
                if(staff!=null)
                {
                    // Let the native grid swap the two staffs even with a full pack.
                    if(dragged.m_stack!=1 || !owner.GetInventory().ContainsItem(dragged)) return;
                    Stow(false);
                    if(dragged.m_equipped) owner.UnequipItem(dragged,false);
                    if(staff.m_equipped || dragged.m_equipped || !Grid(gui).DropItem(slot,staff,1,dragged.m_gridPos)) return;
                }
                else Store(dragged);
                if(staff!=null) PersonalGolemStorage.Hand(gui,null,null,0);
                return;
            }
            if(staff==null) picker=!picker;
            else if(button==1) Toggle();
            else if(button==0)
            {
                if(shift) {Remove();return;}
                Stow(true);
                if(!staff.m_equipped && slot.ContainsItem(staff))
                {
                    editing=false;
                    PersonalGolemStorage.Hand(gui,staff,slot,1);
                }
            }
        }

        private static int ShortcutSize(string key)=>key.Length>9?10:key.Length>5?12:19;
        private static string KeyLabel()
        {
            var key=Plugin.Settings.DrawStaff.Value;
            if(shortcutLabel==null || !lastShortcut.Equals(key))
            {
                lastShortcut=key;
                shortcutLabel=key.ToString().Replace("JoystickButton","Pad ").Replace("Left","L").Replace("Right","R").Replace(" + ","+");
            }
            return shortcutLabel;
        }
        private static void DrawTile(Rect box)
        {
            var old=GUI.color;
            try
            {
                GUI.color=staff!=null && Right(owner)==staff ? new Color(.63f,.91f,.62f) :
                    box.Contains(Event.current.mousePosition) ? new Color(1f,.87f,.56f) : new Color(.73f,.59f,.35f);
                GUI.DrawTexture(box,Texture2D.whiteTexture);
                GUI.color=new Color(.20f,.18f,.15f);
                GUI.DrawTexture(new Rect(box.x+2,box.y+2,76,76),Texture2D.whiteTexture);
                GUI.color=Color.white;
                tileLabel??=new GUIStyle(GUI.skin.label){padding=new RectOffset(),fontStyle=FontStyle.Bold,wordWrap=false,clipping=TextClipping.Clip};
                tileLabel.normal.textColor=Color.white;
                if(staff!=null)
                {
                    if(PersonalGolemStorage.Drag(InventoryGui.instance)!=staff && staff.GetIcon())
                        GUI.DrawTexture(new Rect(box.x+4,box.y+3,68,68),staff.GetIcon().texture,ScaleMode.ScaleToFit);
                }
                else
                {
                    tileLabel.alignment=TextAnchor.MiddleCenter;
                    tileLabel.fontSize=15;
                    GUI.Label(box,"Staff +",tileLabel);
                }
                string key=KeyLabel();
                tileLabel.alignment=TextAnchor.LowerRight;
                tileLabel.fontSize=ShortcutSize(key);
                if(hudKey && hudKey.font) tileLabel.font=hudKey.font;
                GUI.Label(new Rect(box.x+4,box.y+50,70,25),key,tileLabel);
            }
            finally {GUI.color=old;}
        }
        private static void SetDye(int value)
        {
            if(owner!=Player.m_localPlayer || staff==null || !slot.ContainsItem(staff) ||
                value<0 || value>=441 || StaffArt.Read(staff)==value) return;
            if(value==0) staff.m_customData.Remove(StaffArt.Dye);
            else staff.m_customData[StaffArt.Dye]=value.ToString();
            Save();
            lastDye=-1;
        }
        private static void Customize(float x,float y)
        {
            const int side=25,gap=4,pad=10,width=2*pad+20*(side+gap)-gap,height=154;
            bool oath=staff.m_dropPrefab.name==CommandStaff.Oath;
            GUI.BeginGroup(customPanel=new Rect(Mathf.Clamp(x,0,Mathf.Max(0,Screen.width-width-5)),
                Mathf.Clamp(y,0,Mathf.Max(0,Screen.height-height-5)),width,height));
            var old=GUI.color;
            try
            {
                GUI.Box(new Rect(0,0,width,height),GUIContent.none);
                GUI.Label(new Rect(pad,6,130,24),oath?"Oathmark":"Shepherd");
                bool linked=GUI.Toggle(new Rect(145,6,150,24),link,"Link colors");
                if(linked && !link) SetDye(StaffArt.Read(staff)%21*22);
                link=linked;
                if(GUI.Button(new Rect(width-pad-84,5,84,24),"Reset")) SetDye(0);
                for(int part=0;part<2;part++)
                {
                    int dye=StaffArt.Read(staff);
                    int color=part==0?dye%21:dye/21;
                    int top=32+56*part;
                    GUI.Label(new Rect(pad,top,width-2*pad,22),(part==0?"Grip":oath?"Crystal":"Upper binding")+"   "+StaffArt.Colors[color]);
                    for(int i=1;i<=20;i++)
                    {
                        var rect=new Rect(pad+(i-1)*(side+gap),top+23,side,side);
                        if(GUI.Button(rect,GUIContent.none,GUIStyle.none))
                            SetDye(link?i*22:part==0?dye/21*21+i:dye%21+i*21);
                        if(Event.current.type!=EventType.Repaint) continue;
                        bool hover=rect.Contains(Event.current.mousePosition);
                        GUI.color=color==i?Color.white:hover?new Color(1,.82f,.5f):Color.black;
                        GUI.DrawTexture(rect,Texture2D.whiteTexture);
                        int inset=color==i?3:hover?2:1;
                        GUI.color=StaffArt.Swatches[i-1];
                        GUI.DrawTexture(new Rect(rect.x+inset,rect.y+inset,side-2*inset,side-2*inset),Texture2D.whiteTexture);
                        GUI.color=old;
                        if(hover) GUI.Label(new Rect(300,6,190,24),StaffArt.Colors[i]);
                    }
                }
            }
            finally {GUI.color=old;GUI.EndGroup();}
        }
    }
}
