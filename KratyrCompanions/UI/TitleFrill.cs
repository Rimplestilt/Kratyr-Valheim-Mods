using UnityEngine;

namespace Kratyr.Companions
{
	internal static class TitleFrill
	{
		private const int Width=84, Height=10, Samples=4;
		private static Texture2D strip;
		private static Texture2D Strip()
		{
			if(strip) return strip;
			int w=Width*Samples,h=Height*Samples;
			var pixels=new Color32[w*h];
			float start=0;
			// Seven connected diamonds, 9 to 15 logical pixels wide and 8 high.
			for(int span=9;span<=15;span++)
			{
				var edge=new Vector2(span*.5f,4);
				for(int x=(int)start*Samples;x<(start+span)*Samples;x++)
				for(int y=0;y<h;y++)
				{
					float dx=(x+.5f)/Samples-start;
					var p=new Vector2(Mathf.Min(dx,span-dx),Mathf.Abs((y+.5f)/Samples-Height*.5f));
					float distance=(p-edge*Mathf.Clamp01(Vector2.Dot(p,edge)/edge.sqrMagnitude)).magnitude;
					pixels[y*w+x]=new Color32(255,255,255,(byte)(255*Mathf.Clamp01((.65f-distance)*Samples)));
				}
				start+=span;
			}
			strip=new Texture2D(w,h,TextureFormat.RGBA32,true){name="Kratyr title diamonds",hideFlags=HideFlags.HideAndDontSave,
				wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear};
			strip.SetPixels32(pixels);strip.Apply(true,true);return strip;
		}
		internal static void Draw(Vector2 center,float halfTitle,float leftLimit,float rightLimit,float? tabOpacity=null)
		{
			if(Event.current.type!=EventType.Repaint) return;
			float inner=halfTitle+10;
			float room=Mathf.Min(center.x-leftLimit,rightLimit-center.x)-inner;
			int length=0;
			for(int span=9;span<=(tabOpacity.HasValue?13:15) && length+span<=room;span++) length+=span;
			if(length==0) return;
			var old=GUI.color;
			Color ink=CompanionPalette.Highlight;
			if(tabOpacity.HasValue) ink.a=tabOpacity.Value;
			GUI.color=ink;
			float fraction=(float)length/Width,y=center.y-Height*.5f;
			GUI.DrawTextureWithTexCoords(new Rect(center.x-inner-length,y,length,Height),Strip(),new Rect(fraction,0,-fraction,1));
			GUI.DrawTextureWithTexCoords(new Rect(center.x+inner,y,length,Height),strip,new Rect(0,0,fraction,1));
			GUI.color=old;
		}
		internal static void Clear() { if(strip) Object.Destroy(strip);strip=null; }
	}
}
