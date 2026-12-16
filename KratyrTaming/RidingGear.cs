using System;
using System.Collections.Generic;
using Jotunn.Configs;
using Jotunn.Managers;
using UnityEngine;

namespace Kratyr.Taming
{
	internal sealed class RidingGear
	{
		internal readonly string Id,Title,Station,Shape,Description;
		internal readonly int Level;
		internal readonly float Guard,Drag,Drain,Speed,Accel,Turn,Response,Brake;
		internal readonly (string Id,int Count)[] Materials;
		private static readonly Dictionary<string,RidingGear> items=new(StringComparer.Ordinal);
		internal static RidingGear Get(string id) => id!=null && items.TryGetValue(id,out var item) ? item : null;
		internal static bool IsGuard(string id) => Get(id)?.Guard>0;
		internal enum Grade { Makeshift, Wayfarer, Mistbound, Guard }
		internal readonly Grade Tier;
		internal bool Legacy=>Station==null;
		internal static bool Accessory(string id)=>RidingItems.Bags(id) || IsGuard(id);
		internal static string Geometry(string id)=>Get(id)?.Shape ?? id;
		internal static bool RequiresV3(string id)=>Get(id)!=null && id is not
			(MountEquipment.Riding or MountEquipment.Makeshift or MountEquipment.Carrier or MountEquipment.Bags);
		internal static string DefaultSeat(string posture)=>posture=="Vertical"?MountEquipment.Carrier:MountEquipment.Makeshift;
		private RidingGear(string id,string title,Grade grade,string shape,string station,int level,
			int guard,int drag,int drain,params (string Id,int Count)[] materials)
		{
			Id=id; Title=title; Tier=grade; Station=station; Level=level; Materials=materials; Shape=shape;
			Guard=guard/100f; Drag=drag/100f; Drain=drain/100f;
			if (guard>0)
				Description=$"Reduces remaining rider damage by {guard}% after natural cover. Land speed -{drag}%, sprint and swim drain +{drain}%. Replaces bags.";
			else if (RidingItems.Bags(id))
				Description=$"One pair with {RidingItems.Rows(id)*MountCargo.Columns} slots. Replaces a rider guard.";
			else if (grade==Grade.Makeshift)
			{
				Speed=Turn=-.07f; Accel=-.08f; Response=-.12f;
				Description="Land speed and turn -7%, acceleration -8%, response -12%.";
			}
			else if (grade==Grade.Mistbound)
			{
				Speed=.04f; Accel=.06f; Turn=Brake=.05f; Response=.08f;
				Description="Land speed +4%, acceleration +6%, turn and braking +5%, response +8%.";
			}
			else Description="Standard handling. No speed or control penalty.";
			items.Add(Id,this);
		}
		static RidingGear()
		{
			new RidingGear("Kratyr_MakeshiftSaddle","Makeshift Saddle",Grade.Makeshift,MountEquipment.Makeshift,"piece_workbench",2,0,0,0,
				("DeerHide",4),("LeatherScraps",6),("Wood",4),("Copper",1));
			new RidingGear("Kratyr_BackCarrier","Makeshift Back Carrier",Grade.Makeshift,MountEquipment.Carrier,"piece_workbench",2,0,0,0,
				("DeerHide",4),("LeatherScraps",6),("Wood",8),("Copper",1));
			new RidingGear("Kratyr_Saddlebags","Makeshift Saddlebags",Grade.Makeshift,MountEquipment.Bags,"piece_workbench",2,0,0,0,
				("DeerHide",4),("LeatherScraps",8),("Wood",2));
			new RidingGear("Kratyr_RidingSaddle","Wayfarer Saddle",Grade.Wayfarer,MountEquipment.Makeshift,"forge",2,0,0,0,
				("TrollHide",4),("FineWood",6),("ElderBark",4),("Iron",3));
			new RidingGear("Kratyr_WayfarerBackCarrier","Wayfarer Back Carrier",Grade.Wayfarer,MountEquipment.Carrier,"forge",2,0,0,0,
				("TrollHide",4),("FineWood",8),("ElderBark",6),("Iron",3));
			new RidingGear("Kratyr_WayfarerSaddlebags","Wayfarer Saddlebags",Grade.Wayfarer,MountEquipment.Bags,"forge",2,0,0,0,
				("TrollHide",6),("DeerHide",4),("ElderBark",2),("Iron",2));
			new RidingGear("Kratyr_MistboundSaddle","Mistbound Saddle",Grade.Mistbound,MountEquipment.Makeshift,"blackforge",1,0,0,0,
				("ScaleHide",6),("YggdrasilWood",6),("BlackMetal",4),("Eitr",2));
			new RidingGear("Kratyr_MistboundBackCarrier","Mistbound Back Carrier",Grade.Mistbound,MountEquipment.Carrier,"blackforge",1,0,0,0,
				("ScaleHide",6),("YggdrasilWood",10),("BlackMetal",4),("Eitr",2));
			new RidingGear("Kratyr_MistboundSaddlebags","Mistbound Saddlebags",Grade.Mistbound,MountEquipment.Bags,"blackforge",1,0,0,0,
				("ScaleHide",8),("LinenThread",10),("BlackMetal",4),("Eitr",2));
			new RidingGear("Kratyr_RiderGuard_Hide","Hide Rider Guard",Grade.Guard,null,"piece_workbench",2,10,0,0,
				("LeatherScraps",8),("Wood",4),("DeerHide",2));
			new RidingGear("Kratyr_RiderGuard_Bronze","Bronze Rider Guard",Grade.Guard,null,"forge",1,20,1,2,
				("Bronze",4),("DeerHide",4),("FineWood",4));
			new RidingGear("Kratyr_RiderGuard_Iron","Iron Rider Guard",Grade.Guard,null,"forge",2,30,2,4,
				("Iron",6),("ElderBark",4),("LeatherScraps",4));
			new RidingGear("Kratyr_RiderGuard_Silver","Silver Rider Guard",Grade.Guard,null,"forge",3,40,2,5,
				("Silver",6),("WolfPelt",4),("Iron",2));
			new RidingGear("Kratyr_RiderGuard_BlackMetal","Black Metal Rider Guard",Grade.Guard,null,"forge",4,60,3,7,
				("BlackMetal",8),("LinenThread",6),("LoxPelt",4));
			new RidingGear("Kratyr_RiderGuard_Carapace","Carapace Rider Guard",Grade.Guard,null,"blackforge",1,75,4,9,
				("Carapace",12),("ScaleHide",4),("Eitr",4));
			// Restore old drops and mounted saves under their original stable hashes.
			foreach(bool carrier in new[]{false,true})
			foreach(bool master in new[]{false,true})
			{
				string name=(master?"Masterwork":"Trail")+(carrier?" Back Carrier":" Saddle");
				new RidingGear("Kratyr_"+name.Replace(" ",""),name,master?Grade.Mistbound:Grade.Wayfarer,
					carrier?MountEquipment.Carrier:MountEquipment.Makeshift,null,0,0,0,0);
			}
		}
		internal static IEnumerable<RidingGear> All => items.Values;
		internal RequirementConfig[] Recipe()
		{
			if (Legacy || Materials.Length==0 || Level<1) throw new InvalidOperationException("No crafting recipe");
			var pm=PrefabManager.Instance;
			if (!pm.GetPrefab(Station)?.GetComponent<CraftingStation>()) throw new InvalidOperationException("Missing station "+Station);
			var requirements=new RequirementConfig[Materials.Length];
			for (int i=0;i<Materials.Length;i++)
			{
				var mat=Materials[i];
				if (mat.Count<=0 || !pm.GetPrefab(mat.Id)?.GetComponent<ItemDrop>()) throw new InvalidOperationException("Missing material "+mat.Id);
				requirements[i]=new RequirementConfig(mat.Id,mat.Count);
			}
			return requirements;
		}

		// Matched side plates only. No attached item scripts, colliders or cargo object.
		internal static GameObject FallbackPlates(Transform parent,bool upright,string id)
		{
			var root=new GameObject(id+" visual") { layer=parent.gameObject.layer };
			root.transform.SetParent(parent,false);
			if (SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null) return root;
			var donor=PrefabManager.Instance.GetPrefab(Get(id).Materials[0].Id);
			var material=donor ? donor.GetComponentInChildren<MeshRenderer>(true)?.sharedMaterial : null;
			foreach (int side in new[]{-1,1})
			{
				float x=side*(upright?.335f:.37f);
				var panel=new GameObject("Plate") { layer=root.layer };
				panel.transform.SetParent(root.transform,false);
				panel.transform.localPosition=new Vector3(x,upright?.12f:-.06f,upright?-.04f:0);
				panel.transform.localRotation=Quaternion.Euler(0,0,side*9);
				MountEquipment.Block(panel.transform,Vector3.zero,new Vector3(.045f,.31f,.36f),false);
				MountEquipment.Block(panel.transform,new Vector3(side*.027f,0,0),new Vector3(.03f,.25f,.30f),true);
				if (material) panel.transform.GetChild(1).GetComponent<MeshRenderer>().sharedMaterial=material;
			}
			return root;
		}
	}
}
