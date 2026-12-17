using System;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using Object=UnityEngine.Object;

namespace Kratyr.Taming
{
	// Never instantiate a Character, ZNetView, inventory, collider or mod component.
	internal sealed class LabRig : IDisposable
	{
		internal readonly GameObject Source,Root;
		internal readonly int Index;
		internal readonly Transform[] BodyBones;
		internal readonly Vector3 Home;
		internal readonly Bounds Bounds;
		internal MountFit Fit;
		internal GameObject Rider;
		private readonly Quaternion facing;
		private string equipment;
		private Vector3 anchor,scale;
		private Quaternion orientation;
		internal void Trim(string trim)
		{
			var accessory=Fit.Accessory;
			if (!accessory) return;
			var p=string.IsNullOrEmpty(trim)?null:MountDocument.Decode(trim);
			accessory.localPosition=anchor;
			accessory.localRotation=orientation;
			accessory.localScale=scale;
			if (p==null) return;
			var root=Root.transform.rotation;
			accessory.position+=root*MountPlacement.Vec(p.Saddle);
			accessory.rotation=root*Quaternion.Euler(MountPlacement.Vec(p.Rotation))*Quaternion.Inverse(root)*accessory.rotation;
			accessory.localScale=Vector3.Scale(scale,MountPlacement.Vec(p.Scale));
		}
		private readonly Animator animator;
		private readonly string[] speeds;
		internal static int Floor => LayerMask.GetMask("terrain");
		internal static int Solid => LayerMask.GetMask("Default","static_solid","piece","vehicle","character","character_net");
		internal static float Factor(GameObject source,int stars)
		{
			if (stars==0) return 1;
			var levels=source.GetComponent<LevelEffects>()?.m_levelSetups;
			if (stars<0 || levels==null || stars>levels.Count || !(levels[stars-1].m_scale>0))
				throw new FormatException(source.name+" has no registered visual for "+stars+" stars.");
			return levels[stars-1].m_scale;
		}
		internal static Bounds Size(GameObject source,int stars)
		{
			var c=source.GetComponent<CapsuleCollider>();
			if (!c) throw new FormatException("No body capsule.");
			var scale=stars==0?source.transform.localScale:Vector3.one*Factor(source,stars);
			var size=Vector3.one*(2*c.radius);
			size[c.direction]=Mathf.Max(c.height,2*c.radius);
			return new Bounds(Vector3.Scale(c.center,scale),Vector3.Scale(size,scale));
		}
		internal static Vector3 FindGround(Vector3 at,Bounds box,Vector3 forward,bool single)
		{
			if (!single) return Ground(at,box);
			// Try nearby clearings once at spawn. Do not move or probe the live character.
			Vector3 right=Vector3.Cross(Vector3.up,forward);
			foreach(var offset in new[]{Vector3.zero,right*3,-right*3,forward*3,forward*3+right*4,forward*3-right*4})
				try { return Ground(at+offset,box); } catch(FormatException) { }
			throw new FormatException("No clear level ground nearby. Move to open space and press Retry.");
		}
		internal static Vector3 Ground(Vector3 at,Bounds box)
		{
			if (!Physics.Raycast(at+Vector3.up*5,Vector3.down,out var hit,12,Floor) ||
				hit.normal.y<.9f || hit.point.y<=ZoneSystem.instance.m_waterLevel+.1f)
				throw new FormatException("Needs dry, level ground.");
			var pos=hit.point-Vector3.up*box.min.y;
			float r=Mathf.Max(box.extents.x,box.extents.z);
			if (Physics.CheckBox(pos+Vector3.up*box.center.y,new Vector3(r+.6f,box.extents.y+.1f,r+.6f),Quaternion.identity,Solid,QueryTriggerInteraction.Ignore))
				throw new FormatException("Space occupied.");
			return pos;
		}
		private static Animator Visual(GameObject source,GameObject copy)
		{
			var map=new Dictionary<Transform,Transform>{{source.transform,copy.transform}};
			Transform Bone(Transform t)
			{
				if (!t) return null;
				if (map.TryGetValue(t,out var dest)) return dest;
				if (!t.IsChildOf(source.transform)) throw new FormatException("External rig.");
				var parent=Bone(t.parent);
				dest=new GameObject(t.name).transform;
				dest.SetParent(parent,false);
				dest.localPosition=t.localPosition;
				dest.localRotation=t.localRotation;
				dest.localScale=t.localScale;
				map.Add(t,dest);
				return dest;
			}
			int meshes=0;
			var skins=source.GetComponentsInChildren<SkinnedMeshRenderer>(true);
			// Some modded prefabs activate their body skin in Start. Preview only the largest rigged mesh.
			var fallback=source.name=="TrollFrost" && !skins.Any(s=>s.enabled && s.sharedMesh && s.gameObject.activeSelf)
				?skins.Where(s=>s.sharedMesh && s.bones.Length>0).OrderByDescending(s=>s.sharedMesh.vertexCount).FirstOrDefault():null;
			foreach(var skin in skins)
			{
				if (skin!=fallback && (!skin.enabled || !skin.sharedMesh || !skin.gameObject.activeSelf)) continue;
				var renderer=Bone(skin.transform).gameObject.AddComponent<SkinnedMeshRenderer>();
				renderer.sharedMesh=skin.sharedMesh;
				renderer.bones=skin.bones.Select(Bone).ToArray();
				renderer.rootBone=Bone(skin.rootBone);
				renderer.sharedMaterials=skin.sharedMaterials;
				renderer.localBounds=skin.localBounds;
				renderer.updateWhenOffscreen=true;
				meshes++;
			}
			if (meshes==0) throw new FormatException("No supported visible skin.");
			var src=source.GetComponentInChildren<Animator>(true);
			if (source.TryGetComponent<Player>(out _))
				src=source.GetComponentsInChildren<Animator>(true).FirstOrDefault(a=>a.runtimeAnimatorController && a.isHuman) ?? src;
			if (!src || !src.runtimeAnimatorController) return null;
			var anim=Bone(src.transform).gameObject.AddComponent<Animator>();
			anim.fireEvents=false;
			anim.avatar=src.avatar;
			anim.runtimeAnimatorController=src.runtimeAnimatorController;
			anim.applyRootMotion=false;
			// The visual clone has no Character.UpdateFlying to drive the hover state.
			if (source.name=="Hatchling" && anim.parameters.Any(p=>p.type==AnimatorControllerParameterType.Bool && p.name=="flying"))
				anim.SetBool("flying",true);
			return anim;
		}

		internal LabRig(GameObject source,int index,int stars,Vector3 position,Quaternion rotation)
		{
			Index=index; Source=source; Home=position; facing=rotation;
			Bounds=Size(source,stars);
			Root=new GameObject("KT fitting preview "+index){hideFlags=HideFlags.DontSave};
			try
			{
				Root.transform.SetPositionAndRotation(position,rotation);
				Root.transform.localScale=stars==0?source.transform.localScale:Vector3.one*Factor(source,stars);
				animator=Visual(source,Root);
				// Capture the animal before adding tack or the rider mannequin.
				BodyBones=Root.GetComponentsInChildren<SkinnedMeshRenderer>(true).SelectMany(s=>s.bones).Distinct().ToArray();
				speeds=animator?animator.parameters.Where(p=>p.type==AnimatorControllerParameterType.Float &&
					(p.name=="forward_speed" || p.name=="speed")).Select(p=>p.name).ToArray():Array.Empty<string>();
			}
			catch { Dispose(); throw; }
		}

		internal void Preview(MountPlacement p,string gear,string addon,int color)
		{
			p.Validate();
			MountFit.ValidateReference(Source,p);
			string key=p.Bone+"|"+p.Posture+"|"+gear+"|"+addon+"|"+color;
			bool replace=Fit==null || key!=equipment;
			var candidate=replace?new MountFit(Root.transform,Source,p,true):Fit;
			try
			{
				if (replace && gear!="")
				{
					if (!MountEquipment.Item(gear) || !MountEquipment.Fits(gear,p.Posture) ||
						addon!="" && !MountEquipment.Item(addon)) throw new FormatException("Gear unavailable for this fit.");
					candidate.Show(gear,addon,color);
					if (!candidate.Gear || !candidate.Gear.GetComponentInChildren<MeshRenderer>() ||
						addon!="" && !candidate.Accessory) throw new FormatException("Missing gear model.");
				}
				var frame=candidate.Frame;
				var world=frame.localToWorldMatrix;
				if (!candidate.HasBone || !MountFit.LiveAxes(world.MultiplyVector(Vector3.right),
					world.MultiplyVector(Vector3.up),world.MultiplyVector(Vector3.forward),Source.name==MountIdentity.BearSummon))
					throw new FormatException("Invalid attachment axes.");
				candidate.Apply(p);
				var point=candidate.Seat.position;
				var local=Quaternion.Inverse(Root.transform.rotation)*(point-Root.transform.position);
				if (Bounds.SqrDistance(local)>Mathf.Pow(Mathf.Max(1.5f,Bounds.size.y*.65f),2) ||
					Physics.CheckCapsule(point+Vector3.up*.3f,point+Vector3.up*1.55f,.29f,Solid|Floor,QueryTriggerInteraction.Ignore))
					throw new FormatException("Seat outside body reach or obstructed.");
				if (replace)
				{
					Fit?.Dispose(); Fit=candidate; equipment=key;
					if (candidate.Accessory)
					{
						anchor=candidate.Accessory.localPosition;
						orientation=candidate.Accessory.localRotation;
						scale=candidate.Accessory.localScale;
					}
				}
			}
			catch { if (replace) candidate.Dispose(); throw; }
		}
		// Match the game rider: follow the world pose without inheriting a scaled skeleton.
		internal void SyncRider()
		{
			if (Rider && Fit?.Seat)
				Rider.transform.SetPositionAndRotation(Fit.Seat.position,Fit.Seat.rotation);
		}
		internal void Sit(string pose)
		{
			Off();
			Rider=new GameObject("KT rider mannequin");
			Rider.hideFlags=HideFlags.DontSave;
			SyncRider();
			try
			{
				var anim=Visual(Player.m_localPlayer.gameObject,Rider);
				string state=pose=="native"?MountEquipment.NativePose:pose;
				if (!anim || !anim.parameters.Any(p=>p.name==state && p.type==AnimatorControllerParameterType.Bool))
					throw new FormatException("Rider animator has no "+state+" pose.");
				anim.SetBool(state,true);
			}
			catch { Off(); throw; }
		}
		internal void Move(float step,float turn)
		{
			var t=Root.transform;
			t.Rotate(Vector3.up,turn);
			if (step!=0)
			{
				var pos=Ground(t.position+t.forward*step,Bounds);
				if (Vector3.Distance(pos,Home)>24 || Mathf.Abs(pos.y-t.position.y)>.45f) throw new FormatException("Preview circuit limit.");
				t.position=pos;
			}
			if (animator) foreach(var s in speeds) animator.SetFloat(s,Mathf.Abs(step)/Mathf.Max(.001f,Time.deltaTime));
		}
		internal void Park() { Off(); Root.transform.SetPositionAndRotation(Home,facing); }
		internal void Off()
		{
			if (Rider) { Rider.SetActive(false); Object.Destroy(Rider); Rider=null; }
			if (Root) Move(0,0);
		}
		public void Dispose()
		{
			Off();
			if (Root) { Root.SetActive(false); Object.Destroy(Root); }
		}
	}
}
