using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace Kratyr.Companions
{
	// A passive screen-space canvas lets the game's inventory, map and other canvases draw above the roster.
	internal static class FollowerHudCanvas
	{
		private static Canvas canvas;
		internal static bool Visible => canvas && canvas.enabled;
		private static RectTransform clip, shapes, labels;
		private static readonly List<RawImage> images=new();
		private static readonly List<Text> texts=new();
		private static readonly List<GUIStyle> textStyles=new();
		private static int imageCount,textCount;
		private static Font defaultFont;
		private static Rect viewport;

		// Sample after a few rendered frames, once Unity has updated the mask and canvas.
		internal static string Diagnostic()
		{
			if (!canvas) return "canvas absent";
			var first = imageCount > 0 ? images[0] : null;
			string card = first ? $"first={first.rectTransform.anchoredPosition} size={first.rectTransform.rect.size} culled={first.canvasRenderer.cull} alpha={first.canvasRenderer.GetInheritedAlpha():0.##}" : "no background";
			return $"active={canvas.isActiveAndEnabled} display={canvas.targetDisplay} order={canvas.sortingOrder} canvas={canvas.pixelRect} images={imageCount} labels={textCount} {card}";
		}

		internal static void Begin(Rect bounds)
		{
			if(!canvas)
			{
				images.Clear(); texts.Clear();textStyles.Clear();
				var go=new GameObject("Kratyr follower HUD",typeof(RectTransform),typeof(Canvas));
				canvas=go.GetComponent<Canvas>(); canvas.renderMode=RenderMode.ScreenSpaceOverlay;
				canvas.sortingOrder=short.MinValue;
				clip=Group("Viewport",go.transform);
				clip.gameObject.AddComponent<RectMask2D>();
				shapes=Group("Bars and marks",clip); labels=Group("Labels",clip);
				defaultFont=Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
			}
			if(!canvas.enabled) canvas.enabled=true;
			viewport=bounds;
			Place(clip,bounds); imageCount=textCount=0;
		}
		private static RectTransform Group(string name,Transform parent)
		{
			var rt=(RectTransform)new GameObject(name,typeof(RectTransform)).transform;
			rt.SetParent(parent,false);rt.anchorMin=rt.anchorMax=rt.pivot=new Vector2(0,1);rt.anchoredPosition=Vector2.zero;
			return rt;
		}
		private static void Place(RectTransform rt,Rect r)
		{
			var xy=new Vector2(r.x,-r.y); var size=new Vector2(r.width,r.height);
			if(rt.anchoredPosition!=xy) rt.anchoredPosition=xy;
			if(rt.sizeDelta!=size) rt.sizeDelta=size;
		}
		private static T Next<T>(List<T> pool,ref int index,RectTransform parent,Rect r) where T:MaskableGraphic
		{
			if(index==pool.Count)
			{
				var rt=Group(typeof(T).Name,parent);
				var item=rt.gameObject.AddComponent<T>(); item.raycastTarget=false; pool.Add(item);
			}
			var g=pool[index++];
			if(!g.enabled) g.enabled=true;
			r.x-=viewport.x;r.y-=viewport.y;Place(g.rectTransform,r);
			return g;
		}
		internal static void Image(Rect r,Texture tex,Color color)
		{
			var g=Next(images,ref imageCount,shapes,r);
			if(g.texture!=tex) g.texture=tex;
			if(g.color!=color) g.color=color;
		}
		internal static void Label(Rect r,string value,GUIStyle style,Color color)
		{
			int index=textCount;
			var g=Next(texts,ref textCount,labels,r);
			if(index==textStyles.Count) textStyles.Add(null);
			if(!ReferenceEquals(textStyles[index],style))
			{
				textStyles[index]=style;
				g.font=style.font ? style.font : GUI.skin.font ? GUI.skin.font : defaultFont;
				g.fontSize=style.fontSize;g.fontStyle=style.fontStyle;g.alignment=style.alignment;
				g.supportRichText=style.richText;g.horizontalOverflow=style.wordWrap ? HorizontalWrapMode.Wrap : HorizontalWrapMode.Overflow;
				g.verticalOverflow=VerticalWrapMode.Overflow;
			}
			g.color=color;g.text=value;
		}
		internal static void End()
		{
			for(int i=imageCount;i<images.Count && images[i].enabled;i++) images[i].enabled=false;
			for(int i=textCount;i<texts.Count && texts[i].enabled;i++) texts[i].enabled=false;
		}
		internal static void Hide() { if(canvas) canvas.enabled=false; }
		internal static void Reset()
		{
			if(canvas) Object.Destroy(canvas.gameObject);
			canvas=null;images.Clear();texts.Clear();textStyles.Clear();defaultFont=null;
		}
	}
}
