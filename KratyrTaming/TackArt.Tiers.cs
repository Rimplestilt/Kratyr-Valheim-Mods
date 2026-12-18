using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Kratyr.Taming
{
	internal static partial class TackArt
	{
		private static readonly Dictionary<string, Mesh> tierMeshes = new();
		private static Material tierMaterial;
		private static Texture2D tierAtlas;

		internal static string TierName(string id)
		{
			var item = RidingGear.Get(id);
			if (item == null) return null;
			return (item.Shape, item.Tier) switch
			{
				(MountEquipment.Makeshift, RidingGear.Grade.Wayfarer) => "KT_WayfarerSaddle",
				(MountEquipment.Makeshift, RidingGear.Grade.Mistbound) => "KT_MistboundSaddle",
				(MountEquipment.Carrier, RidingGear.Grade.Wayfarer) => "KT_WayfarerBackCarrier",
				(MountEquipment.Carrier, RidingGear.Grade.Mistbound) => "KT_MistboundBackCarrier",
				_ => null
			};
		}

		private static void LoadTierArt()
		{
			if (!hide) return;
			try
			{
				tierAtlas = EmbeddedArt.Texture("KT_TierTack.png", true);
				if (tierAtlas.width != 512 || tierAtlas.height != 256) throw new InvalidDataException("Unexpected atlas dimensions.");
				tierMaterial = new Material(hide) { name = "KT_TierTack" };
				tierMaterial.SetTexture(hide.HasProperty("_MainTex") ? "_MainTex" : "_BaseMap", tierAtlas);
			}
			catch (Exception e)
			{
				UnloadTierArt();
				Plugin.Log.LogWarning("Using original tack material and models. " + e.Message);
				return;
			}
			foreach (var item in RidingGear.All)
			{
				var name = TierName(item.Id);
				if (name == null || item.Legacy) continue;
				try
				{
					using var reader = new BinaryReader(EmbeddedArt.Resource(name + ".meshes"));
					tierMeshes.Add(name, EmbeddedArt.ReadMesh(reader, name));
				}
				catch (Exception e) { Plugin.Log.LogWarning("Using original model for " + name + ". " + e.Message); }
			}
		}

		private static void UnloadTierArt()
		{
			foreach (var mesh in tierMeshes.Values) if (mesh) Object.Destroy(mesh);
			tierMeshes.Clear();
			if (tierMaterial) Object.Destroy(tierMaterial);
			if (tierAtlas) Object.Destroy(tierAtlas);
			tierMaterial = null;
			tierAtlas = null;
		}
	}
}
