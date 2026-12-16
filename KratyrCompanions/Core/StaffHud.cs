using UnityEngine;
using UnityEngine.UI;

namespace Kratyr.Companions
{
    internal static partial class StaffSocket
    {
        private static RectTransform hudTile;
        private static Canvas hudCanvas;
        private static Image hudIcon;
        private static UnityEngine.UI.Text hudKey;
        private static readonly Image[] borders=new Image[4];
        private static float hudScale;
        private static bool movingHud;
        private static Vector2 grabOffset,screenBounds;
        private static void PositionHud()
        {
            float pixels=Mathf.Min(1f,Screen.height/720f);
            float scale=pixels/Mathf.Max(.01f,hudCanvas.scaleFactor);
            var bounds=new Vector2(Mathf.Max(1,Screen.width-78*pixels),Mathf.Max(1,Screen.height-78*pixels));
            var settings=Plugin.Settings;
            if(scale!=hudScale || screenBounds!=bounds)
            {
                hudScale=scale;
                screenBounds=bounds;
                hudTile.localScale=Vector3.one*scale;
                float x=settings.StaffHudX.Value,y=settings.StaffHudY.Value;
                var pos=new Vector2(x<0?42*pixels:x*bounds.x,y<0?490*pixels:y*bounds.y);
                hudTile.anchoredPosition=Vector2.Min(bounds,pos)/hudCanvas.scaleFactor;
            }
            if(!movingHud && !InventoryGui.IsVisible()) return;
            var input=BepInEx.UnityInput.Current;
            Vector2 mouse=Input.mousePosition;
            bool canMove=InventoryGui.IsVisible() && InventoryGui.instance && !CompanionMenu.IsOpen &&
                !Menu.IsVisible() && !global::Console.IsVisible() && PersonalGolemStorage.Drag(InventoryGui.instance)==null;
            if(!movingHud && canMove && input.GetKeyDown(KeyCode.Mouse0) &&
                !tile.Contains(new Vector2(mouse.x,Screen.height-mouse.y)) &&
                RectTransformUtility.RectangleContainsScreenPoint(hudTile,mouse))
            {
                grabOffset=mouse-hudTile.anchoredPosition*hudCanvas.scaleFactor;
                movingHud=true;
            }
            if(!movingHud) return;
            if(canMove)
                hudTile.anchoredPosition=Vector2.Min(bounds,Vector2.Max(Vector2.zero,mouse-grabOffset))/hudCanvas.scaleFactor;
            if(canMove && input.GetKey(KeyCode.Mouse0)) return;
            movingHud=false;
            var position=hudTile.anchoredPosition*hudCanvas.scaleFactor;
            settings.StaffHudX.Value=position.x/bounds.x;
            settings.StaffHudY.Value=position.y/bounds.y;
        }
        private static float retryHud;

        private static void ClearStaffHud()
        {
            if(hudTile) Object.Destroy(hudTile.gameObject);
            hudTile=null;
            hudCanvas=null;
            hudScale=retryHud=0;
            movingHud=false;
            System.Array.Clear(borders,0,4);
            hudIcon=null;
            hudKey=null;
        }

        private static void UpdateStaffHud()
        {
            bool show=Plugin.Settings.StaffHud.Value && slot!=null && Hud.instance && !owner.IsDead() && !Hud.IsUserHidden();
            if(!show)
            {
                movingHud=false;
                if(hudTile && hudTile.gameObject.activeSelf) hudTile.gameObject.SetActive(false);
                return;
            }
            if(!hudTile)
            {
                if(Time.unscaledTime<retryHud) return;
                retryHud=Time.unscaledTime+1;
                var bar=Hud.instance.GetComponentInChildren<HotkeyBar>(true);
                hudCanvas=bar?bar.GetComponentInParent<Canvas>(true)?.rootCanvas:null;
                if(!hudCanvas) return;
                RectTransform Child(string name,Transform parent,Vector2 offset,Vector2 size)
                {
                    var rect=new GameObject(name,typeof(RectTransform)).GetComponent<RectTransform>();
                    rect.SetParent(parent,false);
                    rect.anchorMin=rect.anchorMax=rect.pivot=Vector2.zero;
                    rect.anchoredPosition=offset;
                    rect.sizeDelta=size;
                    return rect;
                }
                hudTile=Child("Kratyr Staff",hudCanvas.transform,new Vector2(42,490),new Vector2(78,78));
                hudTile.SetAsFirstSibling();
                for(int i=0;i<4;i++)
                {
                    var pos=i==1?new Vector2(0,76):i==3?new Vector2(76,0):Vector2.zero;
                    var size=i<2?new Vector2(78,2):new Vector2(2,78);
                    borders[i]=Child("Edge",hudTile,pos,size).gameObject.AddComponent<Image>();
                    borders[i].raycastTarget=false;
                }
                hudIcon=Child("Staff",hudTile,new Vector2(4,5),new Vector2(69,69)).gameObject.AddComponent<Image>();
                hudIcon.raycastTarget=false;
                hudIcon.preserveAspect=true;
                var label=Child("Shortcut",hudTile,new Vector2(3,5),new Vector2(69,25)).gameObject;
                hudKey=label.AddComponent<UnityEngine.UI.Text>();
                hudKey.font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
                hudKey.raycastTarget=false;
                hudKey.alignment=TextAnchor.LowerRight;
                hudKey.fontStyle=FontStyle.Bold;
                hudKey.horizontalOverflow=HorizontalWrapMode.Overflow;
                hudKey.verticalOverflow=VerticalWrapMode.Overflow;
                hudKey.color=Color.white;
                hudScale=0;
            }
            if(!hudTile.gameObject.activeSelf) hudTile.gameObject.SetActive(true);
            PositionHud();
            var icon=staff?.GetIcon();
            if(hudIcon.sprite!=icon) hudIcon.sprite=icon;
            hudIcon.enabled=icon!=null;
            var edge=staff!=null && Right(owner)==staff?new Color(.63f,.91f,.62f):new Color(.95f,.82f,.55f,.82f);
            if(borders[0].color!=edge) foreach(var border in borders) border.color=edge;
            string key=KeyLabel();
            if(hudKey.text!=key) {hudKey.fontSize=ShortcutSize(key);hudKey.text=key;}
        }
    }
}
