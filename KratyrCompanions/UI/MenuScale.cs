using System;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionMenu
	{
		private static bool Wide => !targeted && !commanding && monument == ZDOID.None;
		private static (bool Auto,int Percent,bool Protect) appliedScale, draftScale;
		private static float confirmUntil;
		private static string percentText;
		private static bool previewScale => confirmUntil > 0;
		private static (bool Auto,int Percent,bool Protect) RequestedScale
		{
			get
			{
				var s=Plugin.Settings.Presentation;
				return previewScale ? draftScale : (s.AutoMenuScale.Value,s.MenuScale.Value,s.ProtectMenu.Value);
			}
		}
		internal static void ResetMenuScale()
		{
			confirmUntil=0;
			percentText=null;
			var s=Plugin.Settings.Presentation;
			s.AutoMenuScale.Value=s.ProtectMenu.Value=true;
			s.MenuScale.Value=100;
		}
		private static void InitializeScale()
		{
			confirmUntil=0;
			draftScale=RequestedScale;
			percentText=draftScale.Percent.ToString();
		}
		private static void DrawScaleSettings()
		{
			if (percentText==null) InitializeScale();
			draftScale.Auto=GUILayout.Toggle(draftScale.Auto,"Auto scale by screen height");
			draftScale.Protect=GUILayout.Toggle(draftScale.Protect,"Prevent off-screen menus");
			var r=SettingsRow(36);
			if (GUI.Button(new Rect(r.x,r.y,55,34),"-5",buttonStyle)) percentText=Math.Max(50,draftScale.Percent-5).ToString();
			if (GUI.Button(new Rect(r.xMax-55,r.y,55,34),"+5",buttonStyle)) percentText=Math.Min(300,draftScale.Percent+5).ToString();
			percentText=GUI.TextField(new Rect(r.x+62,r.y,70,34),percentText,4);
			if (int.TryParse(percentText,out int value)) draftScale.Percent=MenuMetrics.Valid(value);
			int slide=Mathf.RoundToInt(GUI.HorizontalSlider(new Rect(r.x+145,r.y+10,r.width-215,18),draftScale.Percent,50,300));
			if (slide!=draftScale.Percent) { draftScale.Percent=slide; percentText=slide.ToString(); }
			double z=MenuMetrics.Scale(Screen.width,Screen.height,draftScale.Auto,draftScale.Percent,draftScale.Protect,menuZoom);
			GUILayout.Label($"Auto base {MenuMetrics.Auto(Screen.height):0.#}%    Preference {draftScale.Percent}%    Effective {z*100:0.##}%",labelStyle);
			GUILayout.Label(z+0.0001<MenuMetrics.Request(Screen.height,draftScale.Auto,draftScale.Percent)
				? "Limited to fit the screen. Your preference is retained." : "Preview before saving. Escape reverts the preview.",labelStyle);
			GUILayout.BeginHorizontal();
			if (GUILayout.Button("Preview scale",buttonStyle)) queuedAction=()=>
			{
				if (!int.TryParse(percentText,out var p) || MenuMetrics.Valid(p)!=p) { ResetMenuScale(); return; }
				confirmUntil=Time.realtimeSinceStartup+15;
			};
			if (GUILayout.Button("Reset scale",buttonStyle)) queuedAction=ResetMenuScale;
			GUILayout.EndHorizontal();
		}
		private static void ConfirmScale()
		{
			var s=Plugin.Settings.Presentation;
			s.MenuScale.Value=draftScale.Percent;
			s.AutoMenuScale.Value=draftScale.Auto;
			s.ProtectMenu.Value=draftScale.Protect;
			InitializeScale();
		}
		private static void DrawScalePrompt()
		{
			var box=new Rect((Screen.width/menuZoom-510)/2,(Screen.height/menuZoom-120)/2,510,120);
			GUI.ModalWindow(912639,box,DrawConfirmation,"",GUIStyle.none);
		}
		private static void DrawConfirmation(int id)
		{
			var box=new Rect(0,0,510,120);
			CompanionPalette.Fill(box,CompanionPalette.Menu.Dark);
			CompanionPalette.Outline(box,CompanionPalette.Highlight);
			GUI.Label(new Rect(box.x+16,box.y+12,478,40),$"Keep menu scale? Reverting in {Mathf.CeilToInt(confirmUntil-Time.realtimeSinceStartup)} s",headingStyle);
			if (GUI.Button(new Rect(box.x+16,box.y+62,230,36),"Keep",activeButtonStyle)) queuedAction=ConfirmScale;
			if (GUI.Button(new Rect(box.x+262,box.y+62,230,36),"Revert",buttonStyle)) queuedAction=InitializeScale;
		}
	}
}
