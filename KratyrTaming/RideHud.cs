using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;

namespace Kratyr.Taming
{
    // Passive canvas below the inventory and IMGUI. Only mounted players create one.
    internal sealed class RideHud
    {
        internal readonly Canvas Canvas;
        private readonly RectTransform root,shapes;
        private readonly Font font;
        private readonly List<RawImage> images=new();
        private readonly List<Text> labels=new();
        private int imageCount,labelCount;
        private float cover=-1;
        private string protection,hitText;
        private int previousHit=-1;
        private Texture2D sword;
        private readonly int[] values={-1,-1}, maxima={-1,-1};
        private readonly string[] numbers=new string[2];
        private int bar;

        // Keep the same layout and measured player-bar offsets for both renderers.
        // Cache the completed frame so OnGUI never samples mount state or runs portrait rendering.
        internal readonly bool Direct;
        private readonly List<(Rect Bounds,Color Tint,Texture Texture)> pictures;
        private readonly List<(Rect Bounds,string Text,int Size,Color Tint,TextAnchor Align,bool Fit)> captions;
        private GUIStyle style;
        private GUIContent content;
        private float zoom;
        private Vector2 corner;
        private int readyFrame=-1;

        internal RideHud(bool direct)
        {
            Direct=direct;
            if (direct)
            {
                pictures=new(24);
                captions=new(16);
                return;
            }
            var go=new GameObject("Kratyr mount HUD",typeof(RectTransform),typeof(Canvas));
            Canvas=go.GetComponent<Canvas>();
            Canvas.renderMode=RenderMode.ScreenSpaceOverlay;
            Canvas.sortingOrder=short.MinValue+1;
            root=(RectTransform)new GameObject("Mount",typeof(RectTransform)).transform;
            root.SetParent(go.transform,false);
            root.anchorMin=root.anchorMax=new Vector2(.5f,0);
            root.pivot=new Vector2(0,1);
            // Optional flight and combat hints change label counts. Keep all
            // bars behind all labels regardless of the order they were pooled.
            shapes=(RectTransform)new GameObject("Shapes",typeof(RectTransform)).transform;
            shapes.SetParent(root,false);
            shapes.pivot=shapes.anchorMin=shapes.anchorMax=new Vector2(0,1);
            font=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        }

        internal void Hide() { readyFrame=-1; stamina.Restore(); eitr.Restore(); if (Canvas && Canvas.enabled) Canvas.enabled=false; }
        internal void Dispose()
        {
            Hide();
            if (sword) Object.Destroy(sword);
            if (Canvas) Object.Destroy(Canvas.gameObject);
        }

        private readonly Vector3[] corners=new Vector3[4];
        private RectTransform barRoot;
        private Canvas barCanvas;

        // Measure the game's HUD in screen pixels, independently of its canvas scaler.
        private void Include(RectTransform rect,float offset,float halfWidth,ref float low,ref float high)
        {
            if (!rect || !rect.gameObject.activeInHierarchy) return;
            var cam=barCanvas && barCanvas.renderMode!=RenderMode.ScreenSpaceOverlay ? barCanvas.worldCamera : null;
            rect.GetWorldCorners(corners);
            var a=RectTransformUtility.WorldToScreenPoint(cam,corners[0]);
            var b=RectTransformUtility.WorldToScreenPoint(cam,corners[2]);
            if (b.x<Screen.width*.5f-halfWidth || a.x>Screen.width*.5f+halfWidth ||
                b.y<=0 || a.y>=Screen.height || b.y<=a.y) return;
            low=Mathf.Min(low,a.y-offset);
            high=Mathf.Max(high,b.y-offset);
        }

        // Keep the bottom edge fixed. Move only overlapping vanilla bars and undo
        // our offset when the rider dismounts or the underlying HUD moves.
        private sealed class Lift
        {
            private RectTransform rect;
            private float delta,last,pixelOffset;
            private Vector2 screen;
            private float canvasScale;
            internal float Measure(RectTransform target,float scale)
            {
                if (rect && (rect!=target || screen.x!=Screen.width || screen.y!=Screen.height ||
                    canvasScale!=scale || Mathf.Abs(rect.anchoredPosition.y-last)>=.01f)) Restore();
                return rect ? pixelOffset : 0;
            }
            internal void Restore()
            {
                if (rect && delta!=0 && Mathf.Abs(rect.anchoredPosition.y-last)<.01f)
                    rect.anchoredPosition-=Vector2.up*delta;
                rect=null;
                delta=0;
            }
            internal void Apply(RectTransform target,float pixels,Camera camera,float scale)
            {
                if (rect && rect==target && Mathf.Abs(pixelOffset-pixels)<.1f) return;
                Restore();
                if (!target || pixels<=0 || !(target.parent is RectTransform parent)) return;
                var anchor=RectTransformUtility.WorldToScreenPoint(camera,target.position);
                if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(parent,anchor,camera,out var start) ||
                    !RectTransformUtility.ScreenPointToLocalPointInRectangle(parent,anchor+Vector2.up*pixels,camera,out var end)) return;
                rect=target;
                pixelOffset=pixels;
                screen=new Vector2(Screen.width,Screen.height);
                canvasScale=scale;
                delta=end.y-start.y;
                rect.anchoredPosition+=Vector2.up*delta;
                last=rect.anchoredPosition.y;
            }
        }
        private readonly Lift stamina=new(),eitr=new();
        internal static float BarLift(float scale,float height,float low,float high,float screen) =>
            high<=0 ? 0 : Mathf.Clamp((height+40)*scale-low,0,Mathf.Max(0,screen-high));

        internal void Begin(float scale,float height)
        {
            readyFrame=-1;
            if (!Direct && !Canvas.enabled) Canvas.enabled=true;
            var hud=Hud.instance;
            if (barRoot!=hud.m_staminaBar2Root || !barCanvas)
            {
                barRoot=hud.m_staminaBar2Root;
                barCanvas=barRoot ? barRoot.GetComponentInParent<Canvas>() : null;
            }
            float canvasScale=barCanvas ? barCanvas.scaleFactor : 1f;
            float low=Screen.height,high=0;
            var magic=hud.m_eitrBarRoot;
            bool nested=barRoot && magic && magic.IsChildOf(barRoot);
            float shift=stamina.Measure(barRoot,canvasScale);
            Include(barRoot,shift,250*scale,ref low,ref high);
            Include(magic,nested ? shift : eitr.Measure(magic,canvasScale),250*scale,ref low,ref high);
            float lift=BarLift(scale,height,low,high,Screen.height);
            var camera=barCanvas && barCanvas.renderMode!=RenderMode.ScreenSpaceOverlay ? barCanvas.worldCamera : null;
            stamina.Apply(barRoot,lift,camera,canvasScale);
            if (!nested) eitr.Apply(magic,lift,camera,canvasScale);
            float top=(height+24)*scale;
            bar=0;
            if (Direct)
            {
                zoom=scale;
                corner=new Vector2(Screen.width*.5f-250*scale,Screen.height-Mathf.Round(top));
                pictures.Clear();
                captions.Clear();
                return;
            }
            var origin=new Vector2(-250*scale,Mathf.Round(top));
            if (root.anchoredPosition!=origin) root.anchoredPosition=origin;
            if (root.localScale.x!=scale) root.localScale=Vector3.one*scale;
            imageCount=labelCount=0;
        }

        private T Next<T>(List<T> pool,ref int index,Rect bounds,Color tint) where T:MaskableGraphic
        {
            if (index==pool.Count)
            {
                var go=new GameObject(typeof(T).Name,typeof(RectTransform));
                var child=(RectTransform)go.transform;
                child.SetParent(typeof(T)==typeof(RawImage) ? shapes : root,false);
                child.pivot=child.anchorMin=child.anchorMax=new Vector2(0,1);
                var item=go.AddComponent<T>();
                item.raycastTarget=false;
                if (item is Text text)
                {
                    text.font=font;
                    text.fontStyle=FontStyle.Bold;
                    text.horizontalOverflow=HorizontalWrapMode.Wrap;
                    text.verticalOverflow=VerticalWrapMode.Truncate;
                    text.supportRichText=false;
                }
                pool.Add(item);
            }
            var g=pool[index++];
            if (!g.enabled) g.enabled=true;
            var pos=new Vector2(bounds.x,-bounds.y);
            var rt=g.rectTransform;
            if (rt.anchoredPosition!=pos) rt.anchoredPosition=pos;
            if (rt.sizeDelta!=bounds.size) rt.sizeDelta=bounds.size;
            g.color=tint;
            return g;
        }

        internal void Image(Rect r,Color tint,Texture texture=null)
        {
            if (Direct) pictures.Add((r,tint,texture ?? Texture2D.whiteTexture));
            else Next(images,ref imageCount,r,tint).texture=texture ?? Texture2D.whiteTexture;
        }

        internal void Label(Rect r,string value,int size,Color tint,TextAnchor align=TextAnchor.MiddleLeft,bool fit=false)
        {
            if (Direct) { captions.Add((r,value,size,tint,align,fit)); return; }
            var label=Next(labels,ref labelCount,r,tint);
            label.alignment=align;
            label.fontSize=size;
            label.resizeTextForBestFit=fit;
            if (fit) { label.resizeTextMinSize=9; label.resizeTextMaxSize=size; }
            label.text=value;
        }

        internal void Bar(float y,string title,float value,float max,Color tint,Color gold,Color dark,Color cream)
        {
            Label(new Rect(92,y,76,20),title,12,gold);
            Image(new Rect(165,y,319,20),dark);
            Image(new Rect(167,y+2,315*Mathf.Clamp01(value/Mathf.Max(1,max)),16),tint);
            int v=Mathf.CeilToInt(value), limit=Mathf.CeilToInt(max);
            if (values[bar]!=v || maxima[bar]!=limit)
            {
                values[bar]=v;
                maxima[bar]=limit;
                numbers[bar]=$"{v} / {limit}";
            }
            Label(new Rect(165,y,319,20),numbers[bar++],13,cream,TextAnchor.MiddleCenter);
        }

        private float lastPrice=-1;
        private int lastPower=-1;
        private string priceText;
        internal void Price(float quote,float power,Color tint)
        {
            int percent=Mathf.RoundToInt(power*100);
            if (percent!=lastPower || lastPrice!=quote)
            {
                lastPower=percent; lastPrice=quote;
                priceText=quote<0?"Price unavailable":$"{quote:0.##} SP   /   {percent}% power";
            }
            Label(new Rect(6,45,488,18),priceText,12,tint,TextAnchor.MiddleCenter);
        }

        internal void Hit(int amount,Color tint)
        {
            if (!sword)
            {
                sword=new Texture2D(16,16,TextureFormat.RGBA32,false) { filterMode=FilterMode.Point };
                var pixels=new Color32[256];
                Color32 light=new Color32(255,250,224,255), shade=new Color32(184,199,213,255);
                for (int i=5;i<16;i++)
                {
                    pixels[i*16+i]=light;
                    pixels[i*16+i-1]=light;
                    pixels[(i-1)*16+i]=shade;
                    if (i<15) pixels[(i-2)*16+i]=shade;
                }
                for (int i=0;i<5;i++)
                    pixels[i*16+i]=pixels[i*16+i+1]=pixels[(i+1)*16+i]=i<2 ? tint : new Color32(177,119,61,255);
                for (int i=1;i<=7;i++)
                    pixels[i*16+8-i]=pixels[i*16+9-i]=tint;
                sword.SetPixels32(pixels);
                sword.Apply(false,true);
            }
            if (amount!=previousHit) { previousHit=amount; hitText=amount.ToString(); }
            Image(new Rect(9,27,16,16),Color.white,sword);
            Label(new Rect(29,25,51,20),hitText,13,tint,TextAnchor.MiddleLeft,true);
        }

        internal void Protection(float y,float fraction,Color tint)
        {
            if (cover!=fraction)
            {
                cover=fraction;
                protection=$"{fraction*100:0.##}%";
            }
            // Pixel shield, drawn with the HUD's pooled images even on fonts without symbols.
            Image(new Rect(417,y+4,13,8),tint);
            Image(new Rect(419,y+12,9,2),tint);
            Image(new Rect(421,y+14,5,2),tint);
            Image(new Rect(423,y+16,1,1),tint);
            Image(new Rect(420,y+6,2,5),new Color32(255,246,205,255));
            Label(new Rect(434,y,64,20),protection,13,tint);
        }

        internal static Rect ScreenRect(Rect r,Vector2 origin,float scale) =>
            new Rect(origin.x+r.x*scale,origin.y+r.y*scale,r.width*scale,r.height*scale);

        internal void PaintDirect()
        {
            if (!Direct || readyFrame!=Time.frameCount) return;
            var oldMatrix=GUI.matrix;
            var oldColor=GUI.color;
            var oldContent=GUI.contentColor;
            try
            {
                GUI.matrix=Matrix4x4.identity;
                GUI.contentColor=Color.white;
                foreach (var p in pictures)
                {
                    GUI.color=p.Tint;
                    GUI.DrawTexture(ScreenRect(p.Bounds,corner,zoom),p.Texture);
                }
                GUI.color=Color.white;
                style??=new GUIStyle { fontStyle=FontStyle.Bold, clipping=TextClipping.Clip, richText=false };
                content??=new GUIContent();
                foreach (var c in captions)
                {
                    var rect=ScreenRect(c.Bounds,corner,zoom);
                    content.text=c.Text;
                    style.alignment=c.Align;
                    style.normal.textColor=c.Tint;
                    style.fontSize=Mathf.Max(1,Mathf.RoundToInt(c.Size*zoom));
                    if (c.Fit)
                    {
                        float width=style.CalcSize(content).x;
                        if (width>rect.width)
                            style.fontSize=Mathf.Max(Mathf.RoundToInt(9*zoom),Mathf.FloorToInt(style.fontSize*rect.width/width));
                    }
                    style.Draw(rect,content,false,false,false,false);
                }
            }
            finally { GUI.matrix=oldMatrix; GUI.color=oldColor; GUI.contentColor=oldContent; }
        }

        internal void End()
        {
            if (Direct) { readyFrame=Time.frameCount; return; }
            for(int i=imageCount;i<images.Count;i++) images[i].enabled=false;
            for(int i=labelCount;i<labels.Count;i++) labels[i].enabled=false;
        }
    }
}
