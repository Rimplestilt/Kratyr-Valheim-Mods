using System;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace Kratyr.Taming
{
	internal static partial class TackArt
	{
		private static Mesh pad, bags, carrier, carrierBags;
		private static Material hide;
		private static Texture2D atlas, padTexture, bagTexture, carrierTexture;
		private static Sprite padIcon, bagIcon, carrierIcon;

		internal static bool Supports(string id) => id == MountEquipment.Makeshift || id == MountEquipment.Bags || id == MountEquipment.Carrier;
		internal static Sprite Icon(string id) => id == MountEquipment.Makeshift ? padIcon : id == MountEquipment.Carrier ? carrierIcon : bagIcon;

		private static Sprite LoadIcon(string name, out Texture2D image)
		{
			image = EmbeddedArt.Texture(name + "_Icon.png", false);
			var sprite = Sprite.Create(image, new Rect(0, 0, image.width, image.height), new Vector2(.5f, .5f));
			sprite.name = name;
			return sprite;
		}

		internal static void Load(Material saddle)
		{
			if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
			try
			{
				using var reader = new BinaryReader(EmbeddedArt.Resource("BackCarrier.meshes"));
				carrier = EmbeddedArt.ReadMesh(reader, "KT_BackCarrier");
				carrierIcon = LoadIcon("KT_BackCarrier", out carrierTexture);
			}
			catch (Exception e) { Plugin.Log.LogWarning("KT_BackCarrier art unavailable. " + e.Message); }
			try
			{
				using var reader = new BinaryReader(EmbeddedArt.Resource("CarrierBags.meshes"));
				carrierBags = EmbeddedArt.ReadMesh(reader, "KT_CarrierBags");
			}
			catch (Exception e) { Plugin.Log.LogWarning("Carrier bags unavailable, using standard bags. " + e.Message); }
			try { padIcon = LoadIcon("KT_MakeshiftSaddle", out padTexture); }
			catch (Exception e) { Plugin.Log.LogWarning("KT_MakeshiftSaddle icon unavailable. " + e.Message); }
			try { bagIcon = LoadIcon("KT_Saddlebags", out bagTexture); }
			catch (Exception e) { Plugin.Log.LogWarning("KT_Saddlebags icon unavailable. " + e.Message); }
			try
			{
				using var reader = new BinaryReader(EmbeddedArt.Resource("Tack.meshes"));
				pad = EmbeddedArt.ReadMesh(reader, "KT_MakeshiftSaddle");
				bags = EmbeddedArt.ReadMesh(reader, "KT_Saddlebags");
				atlas = EmbeddedArt.Texture("KT_Hide.png", true, true);
				// Clone an opaque game material once. Primitive defaults can be pink in Valheim.
				if (!Usable(saddle))
				{
					var leather = Jotunn.Managers.PrefabManager.Instance.GetPrefab("LeatherScraps");
					if (leather)
						foreach (var renderer in leather.GetComponentsInChildren<MeshRenderer>(true))
							if (Usable(renderer.sharedMaterial)) { saddle = renderer.sharedMaterial; break; }
				}
				if (!Usable(saddle)) throw new InvalidDataException("No supported opaque saddle or leather material.");
				var albedo = saddle.HasProperty("_MainTex") ? "_MainTex" : "_BaseMap";
				hide = new Material(saddle) { name = "KT_Hide" };
				hide.SetTexture(albedo, atlas);
				hide.SetTextureOffset(albedo, Vector2.zero);
				hide.SetTextureScale(albedo, Vector2.one);
				// Custom/Creature still multiplies by the Lox metal tint and scalar
				// after removing its mask. Use the game's LeatherScraps response.
				foreach (var key in new[] { "_Color", "_BaseColor", "_MetalColor" })
					if (hide.HasProperty(key)) hide.SetColor(key, Color.white);
				foreach (var key in new[] { "_BumpMap", "_EmissionMap", "_MetallicGlossMap", "_DetailAlbedoMap", "_DetailNormalMap", "_OcclusionMap" })
					if (hide.HasProperty(key)) hide.SetTexture(key, null);
				foreach (var keyword in new[] { "_NORMALMAP", "_EMISSION", "_METALLICGLOSSMAP", "_DETAIL_MULX2" })
					hide.DisableKeyword(keyword);
				if (hide.HasProperty("_EmissionColor")) hide.SetColor("_EmissionColor", Color.black);
				foreach (var key in new[] { "_Metallic", "_MetalGloss", "_UseGlossmap", "_GlossMapScale" })
					if (hide.HasProperty(key)) hide.SetFloat(key, 0f);
				foreach (var key in new[] { "_Glossiness", "_Smoothness" })
					if (hide.HasProperty(key)) hide.SetFloat(key, .10f);
			}
			catch (Exception e)
			{
				if (hide) Object.Destroy(hide);
				hide = null;
				var shader = saddle ? saddle.shader : null;
				Plugin.Log.LogWarning($"KT_Hide visuals unavailable, shader {shader?.name}, supported {shader && shader.isSupported}. {e.Message}");
			}
			LoadTierArt();
			LoadGuards();
		}

		private static bool Usable(Material donor) => donor && donor.shader && donor.shader.isSupported &&
			donor.shader.name != "Hidden/InternalErrorShader" && donor.renderQueue <= 2500 &&
			(donor.HasProperty("_MainTex") || donor.HasProperty("_BaseMap"));

		internal static void Attach(GameObject root, string id, bool centered)
		{
			var shape = RidingGear.Geometry(id);
			var original = shape == MountEquipment.Makeshift ? pad : shape == MountEquipment.Carrier ? carrier : bags;
			var name = TierName(id);
			var mesh = name != null && tierMaterial && tierMeshes.TryGetValue(name, out var tier) && tier ? tier : original;
			if (!mesh || !hide) return;
			if (centered && shape != MountEquipment.Carrier)
			{
				var child = new GameObject(mesh.name) { layer = root.layer };
				child.transform.SetParent(root.transform, false);
				// Keep the original dropped-item anchor even when the bolsters are taller.
				child.transform.localPosition = -original.bounds.center;
				root = child;
			}
			root.AddComponent<MeshFilter>().sharedMesh = mesh;
			root.AddComponent<MeshRenderer>().sharedMaterial = mesh == original ? hide : tierMaterial;
		}

		internal static GameObject CarrierPair(Transform parent)
		{
			if (!carrier || !carrierBags || !hide) return null;
			var pair = new GameObject(carrierBags.name) { layer = parent.gameObject.layer };
			// The mesh is authored in the carrier's local space, including both offsets.
			pair.transform.SetParent(parent, false);
			pair.AddComponent<MeshFilter>().sharedMesh = carrierBags;
			pair.AddComponent<MeshRenderer>().sharedMaterial = hide;
			return pair;
		}

		internal static void Unload()
		{
			MountEquipment.artLoaded=false;
			UnloadColors();
			UnloadTierArt();
			UnloadGuards();
			foreach (var asset in new Object[] { padIcon, bagIcon, padTexture, bagTexture, pad, bags, carrier, carrierBags, carrierIcon, carrierTexture, hide, atlas })
				if (asset) Object.Destroy(asset);
			padIcon = bagIcon = carrierIcon = null;
			padTexture = bagTexture = carrierTexture = atlas = null;
			pad = bags = carrier = carrierBags = null;
			hide = null;
		}
	}
}
