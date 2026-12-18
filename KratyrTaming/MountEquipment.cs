using System;
using System.Collections.Generic;
using System.Linq;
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
		internal static ItemDrop Item(string id) => id != null && registered.TryGetValue(id, out var item) ? item : null;
		internal static bool Fits(string id,string posture)=>RidingGear.Accessory(id) ||
			(posture=="Vertical"?RidingItems.Vertical(id):RidingItems.Horizontal(id));
		internal static Sadle NativeSaddle => ZNetScene.instance.GetPrefab("Lox")?.GetComponent<Tameable>()?.m_saddle;
		internal static string NativePose => NativeSaddle?.m_attachAnimation ?? "attach_chair";
		internal static void Register()
		{
			try
			{
				foreach(var definition in RidingGear.All)
				{
					try { Add(definition); }
					catch(Exception e) { Plugin.Log.LogError(definition.Id+" unavailable: "+e.GetBaseException().Message); }
				}
				MountCargo.Register();

			}
			catch (Exception e) { Plugin.Log.LogError("Mount equipment registration: " + e.GetBaseException().Message); }
			finally { PrefabManager.OnVanillaPrefabsAvailable -= Register; }
		}
		internal static bool artLoaded;
		internal static void Audit(Action<string> output)
		{
			var db=ObjectDB.instance;
			if (!Plugin.Ready || !db) { output("Enter a world first."); return; }
			int checkedRecipes=0,issues=0;
			foreach(var g in RidingGear.All)
			{
				var item=Item(g.Id);
				var problems=new List<string>();
				if (!item || db.GetItemPrefab(g.Id)!=item.gameObject) problems.Add("missing or conflicting prefab");
				else
				{
					var data=item.m_itemData.m_shared;
					if (TackArt.Dyeable(g.Id) && (data.m_variants!=20 || data.m_icons.Length!=20)) problems.Add("variant mismatch");
					var recipes=db.m_recipes.Where(r=>r && r.m_item==item && r.m_enabled).ToArray();
					if (recipes.Length!=(g.Legacy?0:1)) problems.Add("active recipes "+recipes.Length);
					else if (!g.Legacy)
					{
						var recipe=recipes[0];
						if (recipe.m_amount!=1 || !recipe.m_craftingStation || recipe.m_craftingStation.name!=g.Station ||
							recipe.m_minStationLevel!=g.Level) problems.Add("station, level or output mismatch");
						if (recipe.m_resources.Length!=g.Materials.Length || g.Materials.Any(m=>
							!recipe.m_resources.Any(r=>r.m_resItem && r.m_resItem.name==m.Id && r.m_amount==m.Count)))
							problems.Add("ingredient mismatch");
						if (problems.Count==0) checkedRecipes++;
					}
				}
				if (problems.Count==0) continue;
				issues++; output(g.Id+" / "+string.Join(", ",problems));
			}
			output($"Riding gear: {checkedRecipes}/15 active recipes match. {issues} item issues.");
			var policy=MountSettings.Current;
			if (policy==null) return;
			output($"Balance {policy.Riding.BalanceVersion} / effects {policy.Riding.Effects}. V3 uses grade modifiers only.");
			foreach(var pair in policy.Riding.Equipment)
				output($"Legacy {pair.Key} response {pair.Value.Response:P1}, brake {pair.Value.Brake:P1}. Preserved.");
			foreach(var pair in policy.Species.Where(p=>p.Value.CargoRows>0 && p.Value.CargoRows!=2))
				output($"{pair.Key} cargoRows {pair.Value.CargoRows}. Existing containers keep their size. New bags use their grade.");
		}
		private static void Add(RidingGear definition)
		{
			string id=definition.Id;
			RequirementConfig[] requirements=null;
			if (!definition.Legacy)
			{
				try { requirements=definition.Recipe(); }
				catch(Exception e) { Plugin.Log.LogError(id+" recipe disabled, item retained for saves: "+e.Message); }
			}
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
			if (!artLoaded) { TackArt.Load(old.sharedMaterial); artLoaded=true; }
			old.enabled=false;
			var display=Model(attach,id,true);
			var shape=RidingGear.Geometry(id);
			var sprite=RidingGear.IsGuard(id)?TackArt.GuardIcon(id):TackArt.Icon(shape);
			var shared=item.m_itemData.m_shared;
			if (sprite) shared.m_icons=new[]{sprite};
			shared.m_name=definition.Title;
			shared.m_description=definition.Description;
			// The two-argument constructor registers an item without synthesizing a recipe.
			var custom=requirements==null ? new CustomItem(prefab,false) :
				new CustomItem(prefab,false,new ItemConfig {
					Name=definition.Title, Description=definition.Description,
					Amount=1, CraftingStation=definition.Station, MinStationLevel=definition.Level,
					Requirements=requirements
				});
			if (!ItemManager.Instance.AddItem(custom))
				throw new InvalidOperationException("Could not register " + id);
			item.m_itemData.m_shared.m_maxStackSize = 1;
			if (TackArt.Dyeable(id)) TackArt.SetVariants(item.m_itemData.m_shared,id,display);
			registered.Add(id, item);
			if (!TackArt.Dyeable(id) && !sprite && display && SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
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
			if (RidingGear.IsGuard(id)) return TackArt.GuardPair(parent,id,false);
			string equipped=id;
			id=RidingGear.Geometry(id);
			var root = new GameObject(id + " visual");
			root.layer = parent.gameObject.layer;
			root.transform.SetParent(parent, false);
			if (TackArt.Supports(id))
				TackArt.Attach(root, equipped, centered);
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
