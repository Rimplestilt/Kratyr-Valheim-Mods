using System;
using BepInEx.Configuration;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionMenu
	{
		private static ConfigEntry<int> numberEdit, sliderSave;
		private static string numberText;
		private static Rect SettingsRow(float height)=>GUILayoutUtility.GetRect(0,height,SliderWidth);

		private static void FinishNumber(bool apply)
		{
			if(numberEdit==null) return;
			if(apply && int.TryParse(numberText,out int value)) numberEdit.Value=value;
			numberEdit=null;
			numberText=null;
		}
		private static void SaveSlider()
		{
			if(sliderSave==null) return;
			var config=sliderSave.ConfigFile;
			sliderSave=null;
			if(config.SaveOnConfigSet) config.Save();
		}
		private static void FinishSettingsInputs() { FinishNumber(true);SaveSlider(); }

		private static void NumericSetting(string title,ConfigEntry<int> entry)
		{
			var row=SettingsRow(32);
			var field=new Rect(row.xMax-44,row.y+1,44,row.height-2);
			float labelWidth=Mathf.Min(230,row.width*.41f);
			GUI.Label(new Rect(row.x,row.y,labelWidth,row.height),title,labelStyle);
			float start=row.x+labelWidth+3;
			var slider=new Rect(start,row.center.y-6,Mathf.Max(1,field.x-start-8),16);
			var range=(AcceptableValueRange<int>)entry.Description.AcceptableValues;
			var e=Event.current;
			bool editing=numberEdit==entry;
			if(editing && e.type==EventType.KeyDown && e.keyCode is KeyCode.Escape or KeyCode.Return or KeyCode.KeypadEnter)
			{
				FinishNumber(e.keyCode!=KeyCode.Escape);
				GUI.FocusControl(null);bindingFrame=Time.frameCount;e.Use();editing=false;
			}
			if(editing && e.rawType==EventType.MouseDown && !field.Contains(e.mousePosition))
			{
				FinishNumber(true);GUI.FocusControl(null);editing=false;
			}
			int value=Mathf.RoundToInt(GUI.HorizontalSlider(slider,entry.Value,range.MinValue,range.MaxValue));
			if(value!=entry.Value)
			{
				if(sliderSave!=entry) SaveSlider();
				var config=entry.ConfigFile;
				bool save=config.SaveOnConfigSet;
				try {config.SaveOnConfigSet=false;entry.Value=value;}
				finally {config.SaveOnConfigSet=save;}
				if(save) sliderSave=entry;
			}
			if(sliderSave==entry && (e.rawType==EventType.MouseUp || GUIUtility.hotControl==0 || !Application.isFocused)) SaveSlider();
			string name=entry.Definition.Key;
			GUI.SetNextControlName(name);
			string input=GUI.TextField(field,editing ? numberText : entry.Value.ToString(),12);
			if(GUI.GetNameOfFocusedControl()==name)
			{
				if(numberEdit!=entry) FinishNumber(true);
				numberEdit=entry;numberText=input;
			}
			else if(numberEdit==entry && e.type==EventType.Repaint) FinishNumber(true);
		}
		private static void DrawTogglePair(string first,ConfigEntry<bool> firstEntry,string second=null,ConfigEntry<bool> secondEntry=null,bool inverse=false)
		{
			var row=SettingsRow(21);
			void ToggleCell(int col,string text,ConfigEntry<bool> entry,bool invert)
			{
				bool value=GUI.Toggle(GridCell(row,col,2),entry.Value!=invert,text)!=invert;
				if(value!=entry.Value) entry.Value=value;
			}
			ToggleCell(0,first,firstEntry,false);
			if(secondEntry!=null) ToggleCell(1,second,secondEntry,inverse);
		}

		private static void DrawMilestoneSettings()
		{
			var row=SettingsRow(32);
			var settings=Plugin.Settings;
			void Setting(int column,string label,ConfigEntry<bool> entry,string hint,bool enabled)
			{
				var cell=GridCell(row,column,2);
				bool previous=GUI.enabled;
				GUI.enabled=previous && enabled;
				bool value=GUI.Toggle(cell,entry.Value,label);
				GUI.enabled=previous;
				if(enabled && value!=entry.Value) entry.Value=value;
				if(cell.Contains(Event.current.mousePosition)) bookHint=hint;
			}
			Setting(0,"Milestone notifications",settings.MilestoneNotifications,"Show newly earned milestones on your screen. Progress is always recorded while Chronicle recording is enabled.",true);
			Setting(1,"Notification sound",settings.MilestoneSound,"Play a local sound with milestone notifications.",settings.MilestoneNotifications.Value);
		}
		private static void DrawPreviewHeader()
		{
			var row=SettingsRow(25);
			float controls=Mathf.Min(92,row.width*.44f);
			GUI.Label(new Rect(row.x,row.y,row.width-controls,row.height),PresentationText.Get("Follower preview"),sectionStyle);
			float w=controls/3;
			var rect=new Rect(row.xMax-controls,row.y+2,w,20);
			if(GUI.Button(rect,"−",buttonStyle)) previewCount=Math.Max(0,previewCount-1);
			rect.x+=w;GUI.Label(rect,previewCount.ToString(),modeCountStyle ??= new GUIStyle(labelStyle){alignment=TextAnchor.MiddleCenter});
			rect.x+=w;
			if(GUI.Button(rect,"+",buttonStyle)) previewCount=Math.Min(FollowerHud.PreviewLimit,previewCount+1);
		}
		private static GUIStyle modeCountStyle;
		private static readonly Wellbeing[] legendFaces={Wellbeing.Unknown,Wellbeing.Distressed,Wellbeing.Unhappy,Wellbeing.Unsettled,
			Wellbeing.Neutral,Wellbeing.Happy,Wellbeing.Excellent};
		private static void DrawHudLegend()
		{
			var faces=SettingsRow(20);
			// Keep the row count stable across layout and repaint events.
			int columns=window.width>=1190 ? 7 : window.width>=770 ? 4 : 3;
			for(int i=0;i<legendFaces.Length;i++)
			{
				if(i>0 && i%columns==0) faces=SettingsRow(20);
				var cell=GridCell(faces,i%columns,columns);
				var tier=legendFaces[i];
				var icon=new Rect(cell.x,cell.center.y-8,16,16);
				if(Event.current.type==EventType.Repaint) DrawBookGlyph(icon,TemperamentIcons.FaceGlyph(tier),TemperamentIcons.FaceColor(tier));
				cell.xMin+=18;
				GUI.Label(cell,PresentationText.Get(tier.ToString()),labelStyle);
			}
			var ranges=SettingsRow(21);
			for(int i=0;i<2;i++)
			{
				var cell=GridCell(ranges,i,4);
				if(Event.current.type==EventType.Repaint)
				{
					Color old=GUI.color; GUI.color=i==0 ? FollowerHud.OutsideColor : FollowerHud.FarColor;
					GUI.DrawTexture(new Rect(cell.x,cell.center.y-8,16,16),FollowerHud.RangeIcon);GUI.color=old;
				}
				cell.xMin+=18;
				GUI.Label(cell,i==0 ? "Outside command range" : "Beyond loss distance",labelStyle);
			}
			var detail=ranges;
			var checkpoint=GridCell(detail,2,4);
			GUI.Label(checkpoint,"~ Last checkpoint",labelStyle);
			var lost=GridCell(detail,3,4);
			var previous=GUI.contentColor;
			GUI.contentColor=FollowerHud.LostColor;
			GUI.Label(new Rect(lost.x,lost.y,48,lost.height),FollowerHud.LostLabel,labelStyle);
			GUI.contentColor=previous;
			lost.xMin+=48;
			GUI.Label(lost,"Lost follower",labelStyle);
		}
	}
}
