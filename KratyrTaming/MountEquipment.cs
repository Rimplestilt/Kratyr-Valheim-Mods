using System;
using System.Collections.Generic;
using HarmonyLib;
using Jotunn.Configs;
using Jotunn.Entities;
using Jotunn.Managers;
using UnityEngine;

namespace Kratyr.Taming
{
	internal static class MountEquipment
	{
		internal const string Makeshift = "Kratyr_MakeshiftSaddle", Riding = "Kratyr_RidingSaddle", Carrier = "Kratyr_BackCarrier", Bags = "Kratyr_Saddlebags";
		private static readonly Dictionary<string, ItemDrop> registered = new(StringComparer.Ordinal);
		private static Material leather, wood;
		private static Mesh ridingMesh;
		private static Material[] ridingMaterials;
		private static Quaternion ridingRotation;
		private static Vector3 ridingScale;
		internal static ItemDrop Item(string id) => id != null && registered.TryGetValue(id, out var item) ? item : null;
		internal static bool Fits(string id, string posture) => id == Bags || (posture == "Vertical" ? id == Carrier : id == Makeshift || id == Riding);

		internal static Sadle NativeSaddle => ZNetScene.instance.GetPrefab("Lox")?.GetComponent<Tameable>()?.m_saddle;
		internal static string NativePose => NativeSaddle?.m_attachAnimation ?? "attach_chair";
		internal static void Register()
		{
			try
			{
				Add(Makeshift, "Makeshift Saddle", "A simple pad for a ground mount.", 6, 2);
				Add(Riding, "Riding Saddle", "A braced saddle for a ground mount.", 10, 4);
				Add(Carrier, "Back Carrier", "A framed seat for an upright mount.", 8, 8);
				Add(Bags, "Saddlebags", "Fitted cargo for a ground mount. Open with the riding shortcut or kt_cargo.", 8, 2);
				MountCargo.Register();
			}
			catch (Exception e) { Plugin.Log.LogError("Mount equipment registration: " + e.GetBaseException().Message); }
			finally { PrefabManager.OnVanillaPrefabsAvailable -= Register; }
		}
		private static void Add(string id, string name, string description, int hide, int timber)
		{
			var pm = PrefabManager.Instance;
			if (pm.GetPrefab(id))
				throw new InvalidOperationException("Equipment ID already registered: " + id);
			var prefab = pm.CreateClonedPrefab(id, pm.GetPrefab("SaddleLox"));
			if (!prefab)
				throw new InvalidOperationException("Missing native SaddleLox item.");
			var item = prefab.GetComponent<ItemDrop>();
			item.m_itemData.m_shared = (ItemDrop.ItemData.SharedData)AccessTools.Method(typeof(object), "MemberwiseClone").Invoke(item.m_itemData.m_shared, null);
			var attach = prefab.transform.Find("attach");
			var old = attach ? attach.Find("Cube")?.GetComponent<MeshRenderer>() : null;
			if (!old)
				throw new InvalidOperationException("SaddleLox item mesh changed.");
			if (id == Makeshift) TackArt.Load(old.sharedMaterial);
			GameObject display;
			if (id == Riding && old.TryGetComponent<MeshFilter>(out var filter) && filter.sharedMesh &&
				filter.sharedMesh.bounds.size.sqrMagnitude > .00001f)
			{
				// Leave the cloned item's visual and icon intact. Mounted gear shares only
				// render assets, never item scripts, rigidbodies or network components.
				ridingMesh = filter.sharedMesh;
				ridingMaterials = old.sharedMaterials;
				ridingRotation = old.transform.localRotation;
				ridingScale = old.transform.localScale;
				display = null;
			}
			else
			{
				old.enabled = false;
				display = Model(attach, id, true);
			}
			if (TackArt.Supports(id))
			{
				var sprite = TackArt.Icon(id);
				if (sprite) item.m_itemData.m_shared.m_icons = new[] { sprite };
			}
			var config = new ItemConfig
			{
				Name = name,
				Description = description,
				CraftingStation = "piece_workbench",
				MinStationLevel = 1,
				Requirements = new[] { new RequirementConfig("LeatherScraps", hide), new RequirementConfig("Wood", timber) }
			};
			if (!ItemManager.Instance.AddItem(new CustomItem(prefab, false, config)))
				throw new InvalidOperationException("Could not register " + id);
			item.m_itemData.m_shared.m_maxStackSize = 1;
			registered.Add(id, item);
			if (!TackArt.Supports(id) && display && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
			{
				try
				{
					var icon = RenderManager.Instance.Render(display);
					if (icon)
						item.m_itemData.m_shared.m_icons = new[] { icon };
				}
				catch (Exception e) { Plugin.Log.LogWarning("Using native saddle icon for " + id + ": " + e.Message); }
			}
		}

		internal static GameObject Model(Transform parent, string id, bool centered = false)
		{
			var root = new GameObject(id + " visual");
			root.layer = parent.gameObject.layer;
			root.transform.SetParent(parent, false);
			if (TackArt.Supports(id))
				TackArt.Attach(root, id, centered);
			else if (id == Riding && ridingMesh)
			{
				var visual = new GameObject("Riding saddle mesh");
				visual.layer = root.layer;
				visual.transform.SetParent(root.transform, false);
				var bounds = ridingMesh.bounds;
				Vector3 size = Vector3.Scale(bounds.size, ridingScale);
				float span = Mathf.Max(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z));
				var scale = ridingScale * (.65f / Mathf.Max(.001f, span));
				visual.transform.localRotation = ridingRotation;
				visual.transform.localScale = scale;
				visual.transform.localPosition = -(ridingRotation * Vector3.Scale(bounds.center,scale));
				visual.AddComponent<MeshFilter>().sharedMesh = ridingMesh;
				visual.AddComponent<MeshRenderer>().sharedMaterials = ridingMaterials;
			}
			else
			{
				Block(root.transform, Vector3.zero, new Vector3(.55f, .12f, .57f), false);
				Block(root.transform, new Vector3(0, .11f, -.24f), new Vector3(.50f, id == Carrier ? .46f : .20f, .09f), true);
			}
			return root;
		}
		internal static void Block(Transform parent, Vector3 pos, Vector3 size, bool frame)
		{
			var g = GameObject.CreatePrimitive(PrimitiveType.Cube);
			g.layer = parent.gameObject.layer;
			UnityEngine.Object.DestroyImmediate(g.GetComponent<Collider>());
			g.transform.SetParent(parent, false);
			g.transform.localPosition = pos;
			g.transform.localScale = size;
			var renderer = g.GetComponent<MeshRenderer>();
			ref Material shared = ref (frame ? ref wood : ref leather);
			if (!shared)
			{
				var donor=PrefabManager.Instance.GetPrefab("LeatherScraps")?.GetComponentInChildren<MeshRenderer>(true)?.sharedMaterial;
				shared = new Material(donor && donor.shader && donor.shader.isSupported ? donor : renderer.sharedMaterial);
				if (shared.HasProperty("_Metallic")) shared.SetFloat("_Metallic",0);
				if (shared.HasProperty("_MetalGloss")) shared.SetFloat("_MetalGloss",0);
				if (shared.HasProperty("_Glossiness")) shared.SetFloat("_Glossiness",.08f);
				if (shared.HasProperty("_Color")) shared.color = frame ? new Color(.82f,.64f,.43f) : new Color(.58f,.39f,.23f);
			}
			renderer.sharedMaterial = shared;
		}
	}
}
