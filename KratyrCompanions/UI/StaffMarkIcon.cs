using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal enum StaffMarkShape { Selection, Enemy, Friendly }

	internal static class StaffMarkIcon
	{
		// One cached image per faction and shape, shared by the world, preview and HUD canvas.
		private static readonly Dictionary<(Color32,StaffMarkShape,bool),Texture2D> icons=new();
		internal static float Scale=>Plugin.Settings.Presentation.MarkScale.Value/100f;

		internal static Rect Bounds(float x,float y,float size,StaffMarkShape shape = StaffMarkShape.Selection)
		{
			float width=size*(shape == StaffMarkShape.Selection ? 1.2f : 1.8f);
			return new Rect(x-width*.5f,y-width*.5f,width,width);
		}
		internal static Texture2D Get(Color32 ink,StaffMarkShape shape = StaffMarkShape.Selection)
		{
			ink.a=255;
			bool border=Plugin.Settings.Presentation.MarkOutline.Value;
			var key=(ink,shape,border);
			if(icons.TryGetValue(key,out var icon)) return icon;
			const int pixels=64;
			var data=new Color32[pixels*pixels];
			float extent=shape == StaffMarkShape.Selection ? 6f : 9f;
			for(int y=0;y<pixels;y++) for(int x=0;x<pixels;x++)
			{
				float dx=Mathf.Abs((x+.5f)/pixels*2-1)*extent;
				float dy=Mathf.Abs((y+.5f)/pixels*2-1)*extent;
				float outer=Mathf.Max(dx,dy),inner=Mathf.Min(dx,dy);
				float distance=Mathf.Min(Mathf.Abs(outer-4.3f)-.7f,outer-1.6f);
				if (shape == StaffMarkShape.Friendly) distance = Mathf.Max(inner - 2.1f, outer - 7f);
				else if(shape == StaffMarkShape.Enemy) distance=Mathf.Min(distance,Mathf.Max(inner-.95f,outer-8f));
				if(distance<=0) data[y*pixels+x]=ink;
				else if(border && distance<=1) data[y*pixels+x]=new Color32(15,15,18,255);
			}
			icon=new Texture2D(pixels,pixels,TextureFormat.RGBA32,false){name="Kratyr staff mark",hideFlags=HideFlags.HideAndDontSave,
				filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};
			icon.SetPixels32(data);icon.Apply(false,true);
			icons.Add(key,icon);return icon;
		}
		internal static void Clear()
		{
			foreach(var texture in icons.Values) Object.Destroy(texture);
			icons.Clear();
		}
	}
}
