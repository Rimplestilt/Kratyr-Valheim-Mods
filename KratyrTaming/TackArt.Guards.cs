using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Kratyr.Taming
{
	internal static partial class TackArt
	{
		private sealed class GuardArt
		{
			internal Mesh Horizontal, Vertical;
			internal Texture2D Image;
			internal Sprite Icon;
		}
		private static readonly Dictionary<string,GuardArt> guards = new(StringComparer.Ordinal);
		private static Material guardMaterial;
		private static Texture2D guardAtlas;

		internal static string GuardName(string id) => "KT_Guard_" + id.Substring("Kratyr_RiderGuard_".Length);
		internal static Sprite GuardIcon(string id) => guards.TryGetValue(id,out var art) ? art.Icon : null;

		// Called after ordinary tack has been loaded on a graphical client.
		private static void LoadGuards()
		{
			if (guards.Count != 0) return;
			if (hide)
			{
				try
				{
					guardAtlas = EmbeddedArt.Texture("KT_Guards.png",true);
					var albedo = hide.HasProperty("_MainTex") ? "_MainTex" : "_BaseMap";
					guardMaterial = new Material(hide) { name = "KT_Guards" };
					guardMaterial.SetTexture(albedo,guardAtlas);
					guardMaterial.SetTextureOffset(albedo,Vector2.zero);
					guardMaterial.SetTextureScale(albedo,Vector2.one);
				}
				catch (Exception ex)
				{
					if (guardMaterial) Object.Destroy(guardMaterial);
					guardMaterial = null;
					Plugin.Log.LogWarning("Rider guard material unavailable. " + ex.Message);
				}
			}
			foreach (var item in RidingGear.All)
			{
				if (item.Guard <= 0) continue;
				string name = GuardName(item.Id);
				var art = new GuardArt();
				guards.Add(item.Id,art);
				try { art.Icon = LoadIcon(name,out art.Image); }
				catch (Exception ex) { Plugin.Log.LogWarning(name + " icon unavailable. " + ex.Message); }
				if (!guardMaterial) continue;
				art.Horizontal = GuardMesh(name + "_H");
				art.Vertical = GuardMesh(name + "_V");
			}
		}

		private static Mesh GuardMesh(string name)
		{
			try
			{
				using var reader = new BinaryReader(EmbeddedArt.Resource(name + ".meshes"));
				return EmbeddedArt.ReadMesh(reader,name);
			}
			catch (Exception ex)
			{
				Plugin.Log.LogWarning(name + " mesh unavailable. " + ex.Message);
				return null;
			}
		}

		internal static GameObject GuardPair(Transform parent,string id,bool vertical)
		{
			if (!guards.TryGetValue(id,out var art)) return null;
			var mesh = vertical ? art.Vertical : art.Horizontal;
			if (!mesh || !guardMaterial) return RidingGear.FallbackPlates(parent,vertical,id);
			var pair = new GameObject(mesh.name) { layer = parent.gameObject.layer };
			// Both sides and their brackets are authored in seat-local coordinates.
			pair.transform.SetParent(parent,false);
			pair.AddComponent<MeshFilter>().sharedMesh = mesh;
			pair.AddComponent<MeshRenderer>().sharedMaterial = guardMaterial;
			return pair;
		}

		private static void UnloadGuards()
		{
			foreach (var art in guards.Values)
			{
				if (art.Horizontal) Object.Destroy(art.Horizontal);
				if (art.Vertical) Object.Destroy(art.Vertical);
				if (art.Icon) Object.Destroy(art.Icon);
				if (art.Image) Object.Destroy(art.Image);
			}
			guards.Clear();
			if (guardMaterial) Object.Destroy(guardMaterial);
			if (guardAtlas) Object.Destroy(guardAtlas);
			guardMaterial = null;
			guardAtlas = null;
		}
	}
}
