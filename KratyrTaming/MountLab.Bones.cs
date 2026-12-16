using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Kratyr.Taming
{
	internal sealed partial class MountLab
	{
		private bool skeleton;
		private sealed class Joint
		{
			internal Transform Node;
			internal string Path,Label;
			internal Joint Parent;
			internal Vector2 Point;
			internal float Depth;
		}
		private Joint[] joints=Array.Empty<Joint>();
		private void IndexSkeleton(LabRig rig)
		{
			var root=rig.Root.transform;
			var map=new Dictionary<Transform,Joint>();
			foreach (var t in rig.BodyBones)
			{
				if (!t || t==root || !t.IsChildOf(root)) continue;
				string path=t.name;
				for (var parent=t.parent;parent && parent!=root;parent=parent.parent)
					path=parent.name+"/"+path;
				if (path.Length>180 || root.Find(path)!=t || !rig.Source.transform.Find(path)) continue;
				map[t]=new Joint { Node=t,Path=path,Label=t.name+"\n"+path };
			}
			foreach (var j in map.Values)
				for (var t=j.Node.parent;t && t!=root;t=t.parent)
					if (map.TryGetValue(t,out var parent)) { j.Parent=parent; break; }
			joints=map.Values.OrderBy(j=>j.Path,StringComparer.Ordinal).ToArray();
			paths=joints.Select(j=>j.Path).ToArray();
		}
		private static void BoneLine(Vector2 a,Vector2 b,Color color)
		{
			var diff=b-a;
			float length=diff.magnitude;
			if (length<1) return;
			var matrix=GUI.matrix;
			try
			{
				GUI.matrix=matrix*Matrix4x4.TRS(new Vector3(a.x,a.y,0),
					Quaternion.Euler(0,0,Mathf.Atan2(diff.y,diff.x)*Mathf.Rad2Deg),Vector3.one);
				Fill(new Rect(0,-1,length,2),color);
			}
			finally { GUI.matrix=matrix; }
		}
		private void DrawSkeleton()
		{
			if (!skeleton || session==null || chooser || report!=null || playerView || Rig==null ||
				rigIndex!=Index || !session.Drafts.ContainsKey(Id)) return;
			var cam=Camera.main;
			if (!cam) return;
			float scale=uiScale;
			Vector2 cursor=pointer+window.position;
			bool pick=!window.Contains(cursor) && !movingWindow && !orbit && !panning && sliderAxis<0;
			Joint hover=null;
			float best=100f;
			foreach (var j in joints)
			{
				j.Depth=0;
				if (!j.Node) continue;
				var screen=cam.WorldToScreenPoint(j.Node.position);
				if (screen.z<=cam.nearClipPlane) continue;
				j.Depth=screen.z;
				j.Point=new Vector2(screen.x,Screen.height-screen.y)/scale;
				if (!pick) continue;
				float distance=(j.Point-cursor).sqrMagnitude;
				if (LabView.NearerJoint(distance,j.Depth,best,hover?.Depth??float.MaxValue))
				{ hover=j; best=distance; }
			}
			if (hover!=null)
			{
				hint=hover.Label+(Draft.Baseline?"\nReturn to Draft to select.":"\nClick to select, then press Bind.");
				if (press && !Draft.Baseline)
				{
					bone=hover.Path; press=false;
					notice="Selected "+hover.Node.name+". Press Bind to move the attachment.";
				}
			}
			var bound=Rig.Fit?.Frame?.parent;
			var line=new Color(.46f,.88f,1f,.8f);
			foreach (var j in joints)
				if (j.Depth>0 && j.Parent!=null && j.Parent.Depth>0)
					BoneLine(j.Parent.Point,j.Point,j==hover?Color.white:line);
			var gold=new Color(1,.76f,.17f);
			var green=new Color(.45f,1,.39f);
			void Dot(Joint joint,float r,Color color)
			{
				var p=joint.Point;
				Fill(new Rect(p.x-r-1,p.y-r-1,2*r+2,2*r+2),Color.black);
				Fill(new Rect(p.x-r,p.y-r,2*r,2*r),color);
			}
			Joint selectedJoint=null,boundJoint=null;
			foreach(var j in joints)
			{
				if (j.Depth<=0) continue;
				if (j.Node==bound) boundJoint=j;
				if (j.Path==bone) selectedJoint=j;
				Dot(j,2.5f,Color.cyan);
			}
			if (boundJoint!=null) Dot(boundJoint,5,green);
			if (selectedJoint!=null && selectedJoint!=boundJoint) Dot(selectedJoint,5,gold);
			if (hover!=null) Dot(hover,5,Color.white);
		}
	}
}
