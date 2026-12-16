using System;
using UnityEngine;

namespace Kratyr.Taming
{
	internal static class LabView
	{
		internal static float Distance(float last,float target,float minimum,float dt)
		{
			if (last<=0) return Math.Max(target,minimum);
			float maxStep=Math.Min(.25f,Math.Max(0,dt)*4);
			return Math.Max(minimum,last+Math.Max(-maxStep,Math.Min(maxStep,target-last)));
		}
		internal static bool NearerJoint(float distanceSquared,float depth,float bestSquared,float bestDepth)=>
			depth>0 && (distanceSquared<bestSquared || distanceSquared==bestSquared && depth<bestDepth);
		internal static bool TextOpen(bool ownLock,bool reported,bool actual)=>actual || (!ownLock && reported);
	}

	internal sealed partial class MountLab
	{
		private string view;
		private float yaw,pitch,zoom=1;
		private float lastDistance;
		private bool orbit,panning,playerView;
		private Vector2 pan;
		private Vector3 heldPosition;
		private Quaternion heldRotation;
		private bool havePose;
		private void ToggleCamera()
		{
			if (view==null) { View("side"); return; }
			playerView=!playerView;
			orbit=panning=false;
		}
		private Vector3 lastMouse;
		private void RestoreCamera()
		{
			// Stock update owns the next frame. Never replay a stale player transform.
			view=null; havePose=playerView=orbit=panning=false; lastDistance=0; pan=Vector2.zero;
		}
		private void View(string mode)
		{
			if (mode=="reset") { playerView=true; orbit=panning=false; return; }
			playerView=false;
			Require(mode is "rear" or "side" or "front" or "top" or "free");
			if (mode=="free" && view!=null) { view=mode; return; }
			view=mode; zoom=1; lastDistance=0; orbit=panning=false; pan=Vector2.zero;
			yaw=mode=="side"?90:mode=="front"?180:0;
			pitch=mode=="top"?89:mode=="rear"?10:0;
		}
		private void Zoom(float step)
		{
			if (view==null) View("side");
			zoom=Mathf.Clamp(zoom+step,.55f,4);
		}

		// Apply one final pose after the game has finished positioning the camera.
		// Dialogs pause orbit input only. They never relinquish the view for a frame.
		private static void AfterGameCamera(GameCamera __instance)
		{
			if (!lab || lab.playerView || lab.view==null || __instance!=GameCamera.instance || !Host || !Camera.main) return;
			try { lab.FrameCamera(Camera.main); }
			catch(Exception e)
			{
				lab.RestoreCamera();
				lab.notice="Preview camera stopped. "+e.GetBaseException().Message;
			}
		}
		private void FrameCamera(Camera cam)
		{
			var r=Rig;
			if (r==null || !r.Root)
			{
				if (havePose) cam.transform.SetPositionAndRotation(heldPosition,heldRotation);
				return;
			}
			var mouse=Input.mousePosition;
			bool outside=!window.Contains(new Vector2(mouse.x,Screen.height-mouse.y)/uiScale);
			if (!visible || suspended || report!=null || chooser || !Application.isFocused) orbit=panning=false;
			else
			{
				if (outside && Input.mouseScrollDelta.y!=0) Zoom(-Input.mouseScrollDelta.y*.1f);
				if (Input.GetMouseButtonDown(2) && outside) { panning=true; lastMouse=mouse; }
				if (!Input.GetMouseButton(2)) panning=false;
				if (panning)
				{
					var delta=mouse-lastMouse; lastMouse=mouse;
					pan=Vector2.ClampMagnitude(pan-new Vector2(delta.x,delta.y)*Mathf.Max(1,lastDistance)/Screen.height,Mathf.Max(2,r.Bounds.size.y));
				}
				if (Input.GetMouseButtonDown(1) && outside) { orbit=true; lastMouse=mouse; }
				if (!Input.GetMouseButton(1)) orbit=false;
				if (orbit)
				{
					Vector3 delta=mouse-lastMouse; lastMouse=mouse;
					yaw+=Mathf.Clamp(delta.x*.2f,-8,8);
					pitch=Mathf.Clamp(pitch-Mathf.Clamp(delta.y*.2f,-8,8),-70,89);
					view="free";
				}
			}
			var target=r.Root.transform.position+Vector3.up*(r.Bounds.center.y+r.Bounds.size.y*.34f);
			var q=r.Root.transform.rotation*Quaternion.Euler(pitch,yaw,0);
			target+=q*new Vector3(pan.x,pan.y,0);
			var direction=q*Vector3.back;
			float minimum=Mathf.Max(1.5f,r.Bounds.extents.magnitude+cam.nearClipPlane+.45f);
			float distance=Mathf.Max(minimum,Mathf.Max(3,r.Bounds.size.magnitude*1.5f)*zoom);
			if (Physics.SphereCast(target,.2f,direction,out var hit,distance,LabRig.Solid|LabRig.Floor,QueryTriggerInteraction.Ignore))
				distance=Mathf.Max(minimum,hit.distance-.2f);
			// A moving obstacle must never push the lens inside the preview body.
			lastDistance=LabView.Distance(lastDistance,distance,minimum,Time.unscaledDeltaTime);
			heldPosition=target+direction*lastDistance; heldRotation=q; havePose=true;
			cam.transform.SetPositionAndRotation(heldPosition,heldRotation);
		}
		private void Guides()
		{
			if (!Camera.main || Event.current.type!=EventType.Repaint) return;
			var cam=Camera.main;
			void Label(Vector3 point,string label,Color color)
			{
				var p=cam.WorldToScreenPoint(point);
				if (p.z<=0) return;
				var prior=GUI.color; GUI.color=color;
				GUI.Label(new Rect(p.x-4,Screen.height-p.y-8,190,26),label); GUI.color=prior;
			}
			void Axes(Transform t,string label)
			{
				if (!t) return;
				Label(t.position,label,Color.white);
				Label(t.position+t.right*.4f,"R",Color.red);
				Label(t.position+t.up*.4f,"U",Color.green);
				Label(t.position+t.forward*.4f,"F",Color.cyan);
			}
			foreach(var r in live.Values) Label(r.Root.transform.position+Vector3.up*(r.Bounds.max.y+.6f),
				(r.Index-PageStart+1)+" "+session.Queue[r.Index],Color.yellow);
			var f=Rig?.Fit;
			if (f==null) return;
			Axes(Rig.Root.transform,"Root"); Axes(f.Gear,"Gear"); Axes(f.Seat,"Seat");
			Label(f.Frame.position,"Joint",Color.yellow);
			Label(f.Interaction.position,"Use",Color.cyan); Label(f.ExitOrigin,"Exit",Color.green);
			if (f.Accessory) Label(f.Accessory.position,"Addon",Color.yellow);
		}
	}
}
