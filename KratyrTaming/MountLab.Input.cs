using System;
using System.Globalization;
using UnityEngine;

namespace Kratyr.Taming
{
	internal static class LabInput
	{
		internal static string Edit(string text,string keys,ref bool select,bool number,int max)
		{
			foreach (char key in keys)
			{
				if (key=='\b')
				{
					text=select || text.Length==0?"":text.Substring(0,text.Length-1);
					select=false;
					continue;
				}
				if (char.IsControl(key) || number && !("0123456789.,-+".Contains(key.ToString()))) continue;
				if (select) text="";
				select=false;
				if (text.Length<max) text+=number && key==','?'.':key;
			}
			return text;
		}
		internal static float Slide(float start,float pixels,float step,int group)=>
			Math.Max(MountPlacement.Low(group),Math.Min(MountPlacement.High(group),
				start+(float)Math.Round(pixels/2)*step));
	}

	internal sealed partial class MountLab
	{
		private Vector2 pointer,grab;
		private bool press,movingWindow,selectText;
		private int sliderAxis=-1,editAxis=-1;
		private float startValue,startX;
		private string hint,buffer="";
		private GUIStyle buttonLabel,helpLabel;
		private bool typing=>editAxis!=-1;
		private float Increment=> (group==1 || group==4?1f:.01f)*(step==0?.5f:step==1?1:5);
		private void CancelEdit()
		{
			editAxis=-1; selectText=false; invalidField=null;
		}
		private void Focus(int axis,string text)
		{
			editAxis=axis; buffer=text; selectText=true; invalidField=null;
		}
		private bool CommitField()
		{
			if (!typing) return true;
			if (editAxis>=0 && buffer!=inputs[editAxis])
			{
				try { SetAxis(editAxis,LabDraft.Number(buffer)); }
				catch(Exception e) { invalidField=e.GetBaseException().Message+"  Esc cancels."; return false; }
			}
			CancelEdit();
			return true;
		}
		private void SetAxis(int axis,float value)
		{
			var p=MountDocument.Decode(Draft.Draft);
			LabDraft.Set(p,group,axis,value,linked,linkRotation);
			Draft.Edit(MountDocument.Encode(p));
			panelSource=null;
			inputs[axis]=F(value);
			needsRefresh=true;
			invalidField=null;
		}
		private void ReleaseSlider()
		{
			if (sliderAxis<0) return;
			int axis=sliderAxis; sliderAxis=-1;
			try { SetAxis(axis,panelDraft.Vectors[group][axis]); }
			finally { panelSource=null; needsRefresh=true; }
		}
		private void ReadPointer()
		{
			var mouse=Input.mousePosition;
			var screen=new Vector2(mouse.x,Screen.height-mouse.y)/uiScale;
			if (!Input.GetMouseButton(0) || Input.GetMouseButtonDown(0))
			{
				movingWindow=false;
				ReleaseSlider();
			}
			if (movingWindow) window.position=screen-grab;
			pointer=screen-window.position;
			press=Input.GetMouseButtonDown(0) && !movingWindow && sliderAxis<0;
			if (press && typing && !CommitField())
			{
				// Do not trap navigation on a half-typed sign or an empty number.
				CancelEdit();
				notice="Incomplete value reverted.";
			}
			if (press && new Rect(0,0,435,25).Contains(pointer))
			{
				movingWindow=true; grab=pointer; press=false;
			}
			if (sliderAxis>=0 && Rig?.Fit!=null)
			{
				int axis=sliderAxis;
				float next=LabInput.Slide(startValue,pointer.x-startX,Increment,group);
				if (next==panelDraft.Vectors[group][axis]) return;
				float previous=panelDraft.Vectors[group][axis];
				try
				{
					LabDraft.Set(panelDraft,group,axis,next,linked,linkRotation);
					Rig.Fit.Apply(panelDraft);
					inputs[axis]=F(next);
					invalidField=null;
				}
				catch(FormatException ex)
				{
					LabDraft.Set(panelDraft,group,axis,previous,linked,linkRotation);
					invalidField=ex.Message;
				}
			}
			if (!typing) return;
			bool ctrl=Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl);
			if (ctrl && Input.GetKeyDown(KeyCode.A)) selectText=true;
			if (Input.GetKeyDown(KeyCode.Delete)) { buffer=""; selectText=false; }
			string keys=ctrl?(Input.GetKeyDown(KeyCode.V)?GUIUtility.systemCopyBuffer:""):Input.inputString;
			if (Input.GetKeyDown(KeyCode.Backspace) && !keys.Contains("\b")) keys+="\b";
			if (keys.Length>0)
			{
				buffer=LabInput.Edit(buffer,keys,ref selectText,editAxis>=0,editAxis>=0?14:180);
				if (editAxis==-2) { filter=buffer; choices=Vector2.zero; }
				if (editAxis==-3) bone=buffer;
				invalidField=null;
			}
			bool tab=Input.GetKeyDown(KeyCode.Tab);
			if (tab || Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter))
			{
				int prior=editAxis;
				if (CommitField() && tab && prior>=0) Focus((prior+1)%3,inputs[(prior+1)%3]);
			}
		}
		private static void Fill(Rect rect,Color color)
		{
			var old=GUI.color; GUI.color=color;
			GUI.DrawTexture(rect,Texture2D.whiteTexture);
			GUI.color=old;
		}
		private bool Press(Rect rect,string title,string tip=null,bool selected=false)
		{
			bool hover=rect.Contains(pointer) && GUI.enabled;
			if (hover && sliderAxis<0 && !movingWindow) hint=tip??Help(title);
			Fill(rect,hover?new Color(.52f,.45f,.33f):selected?new Color(.40f,.47f,.33f):new Color(.28f,.26f,.23f));
			GUI.Label(rect,title,buttonLabel);
			if (!hover || !press) return false;
			press=false; return true;
		}
		private void TextBox(Rect rect,int axis,string text)
		{
			bool focused=editAxis==axis;
			if (focused) text=buffer;
			int count=Math.Max(5,(int)(rect.width/8));
			if (text.Length>count) text=text.Substring(text.Length-count);
			if (Press(rect,text+(focused && !selectText?"|":""),axis==-2?"Type part of a prefab name. Scroll or page through the matches.":
				axis==-3?bone+"\nUse Bones to pick a joint, then Bind.":
				"Type a number. Enter commits, Tab advances, Esc cancels. Backspace deletes. Ctrl+V pastes.",focused))
				Focus(axis,axis==-2?filter:axis==-3?bone:inputs[axis]);
		}
		private static string Help(string title)=>title switch {
			"Choose"=>"Search and switch creatures. Unsaved edits can be staged or kept as drafts.",
			"Rideable"=>"Open the full rideable lineup, one creature at a time. Numpad 0 saves and advances.",
			"Review"=>"Inspect changes before applying staged placements to this host.",
			"Apply staged"=>"Review and confirm a host configuration change. Export does not require applying.",
			"Export"=>"Write all saved species fits to one staged YAML file. Unsaved drafts stay separate.",
			"Save fit" or "Stage"=>"Save to this world. Native and unconfigured fits are export only.",
			"Save & Next"=>"Save and return to your list, or advance in a lineup. Use Next without saving to keep inheritance. Numpad 0.",
			"Saved fit"=>"Restore this species' saved placement. Undo returns to the current draft.",
			"Config"=>"Load the host placement into the draft. Your saved fit remains available.",
			"Undo" or "Redo"=>"One click, numeric edit or slider drag is one undo step.",
			"Rider"=>"Seat the preview mannequin and leave the controls open.",
			"Off"=>"Remove the mannequin without changing its saved position.",
			"Park"=>"Return the preview to its starting position and remove the mannequin.",
			"Keep"=>"Leave this draft in the session without replacing the saved fit.",
			"History"=>"Cycle through earlier saves for this species. Save fit keeps the selected one.",
			"Clear"=>"Clear the search box.",
			"All"=>"Browse all known previews. Only supported mounts can be staged.",
			"Bind"=>"Move the selected joint while preserving the approximate seat location.",
			"native" or "attach_chair"=>"Switch between the native saddle pose and a seated pose.",
			"rear" or "front" or "top" or "side"=>"Snap to the "+title+" camera angle and reset framing.",
			"free"=>"Orbit with right drag, pan with middle drag and zoom with the wheel.",
			"Auto"=>"Return to the posture specified by your host configuration.",
			"Stay"=>"Cancel navigation and keep editing this creature.",
			"Discard"=>"Restore the last staged or configured position and continue.",
			"Rollback"=>"Review the previous host configuration and confirm before restoring it.",
			"Hide"=>"Hide the editor. Numpad 7 reopens it.",
			"End"=>"Export and close the session. Resume reopens it later.",
			"Player" or "Lab cam"=>"Switch camera without losing your framing. Numpad 5.",
			"Axes"=>"Toggle joint, seat and gear markers. Numpad 9.",
			"A / B" or "Draft"=>"Compare the original config with your draft. The original is read-only.",
			"Equipment"=>"Pick a guard, bag grade or cloth color. These are visual previews.",
			"Compare"=>"Preview this species at 0, 1 and 2 stars. Prompts before replacing the lineup.",
			"Drive"=>"Drive the preview with WASD. Numpad 8 returns to editing.",
			"Link on" or "Link off"=>"Keep the seat attached when moving, rotating or scaling the gear. Rider angles remain independent.",
			"Fine" or "Normal" or "Coarse"=>"Change the size of each button step and the sensitivity of slider drags.",
			"Resume"=>"Load your latest working session in this world.",
			"Horizontal" or "Vertical"=>"Change gear style. Save fit remembers it. Review and Apply staged update configured live mounts.",
			"Prev" or "Next"=>"Next returns to the list after a manual selection. Otherwise move within the lineup.",
			"Retry"=>"Rebuild the preview in front of your character.",
			"Center"=>"Reset pan and zoom while keeping the current angle.",
			"Skip"=>"Move past this species without exporting unsaved edits.",
			_=>"Select "+title
		};
	}
}
