using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	// Original line drawings on a 16 x 16 grid. Each hex pair is (x,y); -1 lifts the pen.
	internal static class TemperamentIcons
	{
		internal enum Glyph { Sun, Flame, Eye, Pulse, Bolt, Moon, Glass, Person, ShieldCheck,
			Blades, Shield, Search, Group, Compass, Feather, Unknown, Distressed, Unhappy, Unsettled, Neutral, Happy, Excellent, Spirit, Power }
		private static readonly int[][] paths={
			new[]{0x57,0x65,0x85,0xA7,0x98,0x89,0x69,0x57,-1,0x71,0x73,-1,0xB3,0xA4,-1,0xC7,0xE7,-1,0xAB,0xBC,-1,0x7C,0x7E,-1,0x4A,0x2C,-1,0x17,0x37,-1,0x33,0x44},
			new[]{0x81,0xA4,0x97,0xC5,0xDB,0xBC,0x9E,0x6E,0x3C,0x39,0x56,0x57,0x81},
			new[]{0x17,0x44,0x73,0xA4,0xE7,0xAA,0x7B,0x4A,0x17,-1,0x65,0x85,0x97,0x89,0x69,0x57,0x65},
			new[]{0x18,0x48,0x62,0x9D,0xB7,0xE7},
			new[]{0x92,0x37,0x78,0x5E,0xD6,0x86,0x92},
			new[]{0x82,0x54,0x46,0x48,0x6B,0x9C,0xCD,0xAE,0x6E,0x3C,0x29,0x25,0x42,0x82},
			new[]{0x32,0xC2,0xB5,0x78,0xBB,0xCD,0x3D,0x4B,0x78,0x45,0x32},
			new[]{0x63,0x83,0x95,0x87,0x67,0x55,0x63,-1,0x2D,0x3A,0x59,0x99,0xBA,0xCD},
			new[]{0x72,0xC4,0xBA,0x7E,0x3A,0x24,0x72,-1,0x57,0x79,0xA6},
			new[]{0x22,0x44,0xBC,0xCD,-1,0x9C,0xC9,-1,0xD2,0xB4,0x4B,0x2D,-1,0x39,0x6C},
			new[]{0x72,0xC4,0xBA,0x7E,0x3A,0x24,0x72},
			new[]{0x53,0x83,0xA5,0xA8,0x8A,0x5A,0x38,0x35,0x53,-1,0x99,0xDD},
			new[]{0x63,0x83,0x95,0x87,0x67,0x55,0x63,-1,0x3D,0x4A,0x69,0x89,0xAA,0xBD,-1,0x25,0x36,-1,0x1B,0x29,-1,0xC6,0xD5,-1,0xC9,0xEB},
			new[]{0xB3,0x9A,0x4C,0x67,0xB3,-1,0x67,0x9A},
			new[]{0x2D,0xA5,-1,0x4B,0x56,0x92,0xD2,0xD6,0x9A,0x4B,-1,0x79,0xB9},
			Face(0x54,0x74,0x95,0x96,0x78,0x79,-1,0x7B,0x7C),
			Face(0x4B,0x59,0x78,0x99,0xAB),Face(0x4B,0x69,0x89,0xAB),
			Face(0x4A,0x69,0x8A,0xAA),Face(0x4A,0xAA),Face(0x49,0x6B,0x8B,0xA9),
			Face(0x49,0xA9,0x9B,0x7C,0x5B,0x49),
			new[]{0x72,0x85,0xC7,0x89,0x7D,0x69,0x27,0x65,0x72,-1,0xC1,0xC4,-1,0xB2,0xD2},
			new[]{0x72,0x78,-1,0x44,0x26,0x29,0x4C,0x7D,0xAC,0xC9,0xC6,0xA4}
		};
		private static int[] Face(params int[] mouth)
		{
			var points=new List<int>();
			if(mouth[0]!=0x54) points.AddRange(new[]{-1,0x55,0x56,-1,0xA5,0xA6});
			points.Add(-1);
			// Shift only the mouth (or question mark) one column on the glyph grid.
			foreach(int point in mouth) points.Add(point<0 ? point : point+0x10);
			return points.ToArray();
		}
		internal static Color Ink(int rgb)=>new Color32((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,255);
		internal static readonly Color NeutralInk=Ink(0xA6A298);
		internal static readonly Color[] Emotion={Ink(0xD1C47C),Ink(0xD67D69),Ink(0xA99ACB),Ink(0xD7A373),
			Ink(0xDCC16F),Ink(0x91A6C5),Ink(0xABAFAE),Ink(0xBA9EBB),Ink(0x83B9A9)};
		private static readonly Color[] wellbeing={Ink(0xA9AAB0),Ink(0xE77A70),Ink(0xD99270),Ink(0xD8B36D),Ink(0xC1BDB1),Ink(0xBDCF9A),Ink(0x65ED76)};
		internal static Color FaceColor(Wellbeing value)=>wellbeing[(int)value];
		internal static Glyph FaceGlyph(Wellbeing value)=>(Glyph)((int)Glyph.Unknown+(int)value);
		private static readonly Texture2D[] textures=new Texture2D[paths.Length];
		internal static Texture2D Get(Glyph glyph)
		{
			int index=(int)glyph;
			if(textures[index]) return textures[index];
			const int size=32;
			var texture=new Texture2D(size,size,TextureFormat.RGBA32,false){hideFlags=HideFlags.HideAndDontSave,filterMode=FilterMode.Bilinear};
			var pixels=new Color32[size*size];
			if(index>=(int)Glyph.Unknown && index<=(int)Glyph.Excellent)
				for(int y=0;y<size;y++) for(int x=0;x<size;x++)
				{
					float radius=new Vector2(x-15.5f,y-15.5f).magnitude;
					pixels[y*size+x]=new Color32(255,255,255,(byte)(255*Mathf.Clamp01(1.9f-Mathf.Abs(radius-13.5f))));
				}
			var path=paths[index];
			for(int j=1;j<path.Length;j++)
			{
				int a=path[j-1],b=path[j];
				if(a<0 || b<0) continue;
				var start=new Vector2(a>>4,a&15);
				var delta=new Vector2(b>>4,b&15)-start;
				for(int y=0;y<size;y++) for(int x=0;x<size;x++)
				{
					var p=new Vector2(x*.5f,y*.5f)-start;
					float t=Mathf.Clamp01(Vector2.Dot(p,delta)/delta.sqrMagnitude);
					byte alpha=(byte)(255*Mathf.Clamp01(1.2f-(p-t*delta).magnitude));
					int i=(size-1-y)*size+x;
					if(alpha>pixels[i].a) pixels[i]=new Color32(255,255,255,alpha);
				}
			}
			texture.SetPixels32(pixels);texture.Apply(false,true);return textures[index]=texture;
		}
		internal static string ActivityName(CompanionKind kind) => kind == CompanionKind.Construct ? "Standby" : kind == CompanionKind.Summon ? "Dormant" : "Sleeping";
		internal static string ActivityColor(CompanionKind kind) => kind == CompanionKind.Construct ? "#93B5D4" : kind == CompanionKind.Summon ? "#C09BE3" : "#C6B8DC";
		internal static Texture ActivityIcon(CompanionKind kind) =>
			Get(kind == CompanionKind.Construct ? Glyph.Power : kind == CompanionKind.Summon ? Glyph.Spirit : Glyph.Moon);
		internal static Color ActivityInk(CompanionKind kind) =>
			kind == CompanionKind.Construct ? Ink(0x93B5D4) : kind == CompanionKind.Summon ? Ink(0xC09BE3) : Ink(0xC6B8DC);
		internal static void DrawActivity(Rect area, CompanionKind kind)
		{
			var tint = GUI.color;
			GUI.color = ActivityInk(kind);
			GUI.DrawTexture(area,ActivityIcon(kind),ScaleMode.ScaleToFit);
			GUI.color = tint;
		}
		internal static void Clear()
		{
			for(int i=0;i<textures.Length;i++) if(textures[i]) { Object.Destroy(textures[i]);textures[i]=null; }
		}
	}
}
