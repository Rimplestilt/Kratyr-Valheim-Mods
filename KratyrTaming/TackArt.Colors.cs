using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Kratyr.Taming
{
	internal sealed class SeatVisual : MonoBehaviour
	{
		private void Start()
		{
			var drop=GetComponentInParent<ItemDrop>();
			if (drop) TackArt.ColorSeat(gameObject,drop.m_itemData.m_variant);
		}
	}

	internal static partial class TackArt
	{
		private readonly struct Dye
		{
			internal readonly string Name;
			internal readonly float R,G,B;
			internal Dye(string name,float r,float g,float b) { Name=name; R=r; G=g; B=b; }
		}
		// Linear cloth multipliers in the artist's palette ID order.
		private static readonly Dye[] palette={
			new Dye("Fjord Teal", 1f, 1f, 1f),
			new Dye("Royal Blue", 0.23f, 0.67f, 2.55f),
			new Dye("Oxblood", 2.45f, 0.225f, 0.146f),
			new Dye("Pine Green", 0.35f, 1.23f, 0.32f),
			new Dye("Heather Violet", 1.08f, 0.38f, 1.77f),
			new Dye("Charcoal", 0.187f, 0.202f, 0.244f),
			new Dye("Rowan Crimson", 5.5f, 0.06f, 0.24f),
			new Dye("Bog Olive", 1.02f, 1.04f, 0.165f),
			new Dye("Elderberry Burgundy", 1.05f, 0.075f, 0.33f),
			new Dye("Bone White", 5.6f, 4.45f, 2.84f),
			new Dye("Golden Ochre", 3.65f, 1.59f, 0.115f),
			new Dye("Walnut Brown", 0.855f, 0.349f, 0.143f),
			new Dye("Ember Orange", 6.6f, 1.01f, 0.025f),
			new Dye("Sunflower Yellow", 7.8f, 5.45f, 0.035f),
			new Dye("Snowdrift White", 7.25f, 8.1f, 9.25f),
			new Dye("Wildrose Pink", 6.65f, 1.28f, 2.95f),
			new Dye("Springbud Lime", 2.7f, 5.12f, 0.105f),
			new Dye("Granite Grey", 1.42f, 1.58f, 1.82f),
			new Dye("Glacier Blue", 0.55f, 3.52f, 5.95f),
			new Dye("Midnight Indigo", 0.205f, 0.152f, 0.83f)
		};
		// Persisted Valheim variant -> palette ID. Never reorder saved variants.
		private static readonly int[] ids={1,0,4,2,12,13,3,16,15,5,17,14,6,7,8,9,10,11,18,19};
		internal static readonly string[] Names=Array.ConvertAll(ids,id=>palette[id].Name);
		internal static readonly string Options=string.Join("|",Names);
		internal static bool Dyeable(string id) => RidingItems.Horizontal(id) || RidingItems.Vertical(id);
		internal static bool ValidVariant(int v) => (uint)v<ids.Length;
		internal static string IconFile(string id,int v) =>
			(RidingItems.Vertical(id)?"KT_BackCarrier_":"KT_MakeshiftSaddle_")+ids[v]+"_"+Names[v].Replace(" ","")+".png";
		private static readonly List<Object> colorAssets=new();
		private static readonly Dictionary<string,Sprite[]> styles=new();
		private static readonly Material[] colors=new Material[ids.Length];

		internal static void SetVariants(ItemDrop.ItemData.SharedData shared,string id,GameObject display)
		{
			string shape=RidingGear.Geometry(id);
			if (styles.TryGetValue(shape,out var cached))
			{
				shared.m_icons=cached; shared.m_variants=cached.Length;
				if (hide && display) { display.AddComponent<SeatVisual>(); ColorSeat(display,0); }
				return;
			}
			var icons=new Sprite[ids.Length];
			bool graphics=SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null;
			for (int v=0;v<icons.Length;v++)
			{
				icons[v]=shared.m_icons[0];
				if (!graphics) continue;
				try
				{
					var image=EmbeddedArt.Texture(IconFile(id,v),false);
					colorAssets.Add(image);
					var icon=Sprite.Create(image,new Rect(0,0,image.width,image.height),new Vector2(.5f,.5f));
					icon.name=Names[v];
					colorAssets.Add(icon);
					icons[v]=icon;
				}
				catch (Exception e) { Plugin.Log.LogWarning("Missing "+id+" icon "+Names[v]+": "+e.Message); }
			}
			styles.Add(shape,icons);
			shared.m_icons=icons;
			shared.m_variants=icons.Length;
			if (graphics && display) { display.AddComponent<SeatVisual>(); ColorSeat(display,0); }
		}

		internal static void ColorSeat(GameObject root,int variant)
		{
			if (!root || !hide || !atlas) return;
			if (!ValidVariant(variant)) variant=0;
			var renderer=root.GetComponentInChildren<MeshRenderer>(true);
			if (!renderer || (tierMaterial && renderer.sharedMaterial==tierMaterial)) return;
			if (ids[variant]==0) { renderer.sharedMaterial=hide; return; }
			if (!colors[variant])
			{
				try { colors[variant]=MakeColor(palette[ids[variant]]); }
				catch (Exception e)
				{
					colors[variant]=hide;
					Plugin.Log.LogWarning("Could not color "+Names[variant]+": "+e.Message);
				}
			}
			renderer.sharedMaterial=colors[variant];
		}

		private static byte Encode(float value) =>
			(byte)Mathf.RoundToInt(255f*Mathf.LinearToGammaSpace(Mathf.Clamp01(value)));
		private static Material MakeColor(Dye dye)
		{
			var pixels=atlas.GetPixels32();
			var linear=new float[256];
			var cloth=new Color32[256];
			for (int i=0;i<256;i++)
			{
				float g=linear[i]=Mathf.GammaToLinearSpace(i/255f);
				cloth[i]=new Color32(Encode(g*dye.R),Encode(g*dye.G),Encode(g*dye.B),255);
			}
			for (int i=0;i<pixels.Length;i++)
			{
				var p=pixels[i];
				if (linear[p.g]<=1.35f*linear[p.r]) continue;
				pixels[i]=cloth[p.g];
				pixels[i].a=p.a;
			}
			var texture=new Texture2D(atlas.width,atlas.height,TextureFormat.RGBA32,true,false)
				{ name=dye.Name,filterMode=atlas.filterMode,wrapMode=atlas.wrapMode };
			colorAssets.Add(texture);
			texture.SetPixels32(pixels);
			texture.Apply(true,true);
			var material=new Material(hide){name="KT Hide "+dye.Name};
			colorAssets.Add(material);
			material.SetTexture(hide.HasProperty("_MainTex")?"_MainTex":"_BaseMap",texture);
			return material;
		}

		private static void UnloadColors()
		{
			for (int i=colorAssets.Count-1;i>=0;i--) if (colorAssets[i]) Object.Destroy(colorAssets[i]);
			styles.Clear();
			colorAssets.Clear();
			Array.Clear(colors,0,colors.Length);
		}
	}
}
