using System;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionMenu
	{
		private static ConfigEntry<KeyboardShortcut> binding;
		private static string bindingMessage="";
		private static int bindingFrame=-1;
		private static int settingsGroup,previewCount=5;
		private static ConfigEntry<KeyboardShortcut>[] Shortcuts(CompanionConfig cfg) => new[]{cfg.OpenMenu,cfg.Inspect,cfg.OpenCommands,cfg.QuickFollow,cfg.QuickClaim,cfg.AbilityWheel,cfg.DrawStaff};
		private static void CaptureBinding()
		{
			var e=Event.current;
			if(binding==null) return;
			if(binding==Plugin.Settings.DrawStaff && e.type==EventType.Layout && bindingFrame!=Time.frameCount)
			{
				for(int i=0;i<20;i++)
				{
					var button=KeyCode.JoystickButton0+i;
					if(!BepInEx.UnityInput.Current.GetKeyDown(button)) continue;
					bindingFrame=Time.frameCount;
					var choice=new KeyboardShortcut(button);
					if(Shortcuts(Plugin.Settings).Any(other=>other!=binding && other.Value.Equals(choice)))
						bindingMessage="That shortcut is already assigned.";
					else {binding.Value=choice;binding=null;bindingMessage="";}
					return;
				}
			}
			if(e.type!=EventType.KeyDown || e.keyCode==KeyCode.None) return;
			bindingFrame=Time.frameCount;
			var key=e.keyCode;
			if (key==KeyCode.Escape) {binding=null;bindingMessage="";e.Use();return;}
			if(key is KeyCode.LeftShift or KeyCode.RightShift or KeyCode.LeftAlt or KeyCode.RightAlt or KeyCode.LeftControl or KeyCode.RightControl) return;
			var mods=new System.Collections.Generic.List<KeyCode>(3);
			if(e.shift) mods.Add(KeyCode.LeftShift);
			if(e.control) mods.Add(KeyCode.LeftControl);
			if(e.alt) mods.Add(KeyCode.LeftAlt);
			var next=new KeyboardShortcut(key,mods.ToArray());
			foreach(var other in Shortcuts(Plugin.Settings)) if(other!=binding && other.Value.Equals(next))
			{ bindingMessage="That shortcut is already assigned.";e.Use();return; }
			binding.Value=next;binding=null;bindingMessage="";e.Use();
		}
		private static readonly string[] SettingsGroups={"Follower HUD","Menus","Notifications","Controls","Creature Books","Follower Colors","Advanced"};
		private static Vector2 settingsScroll;
		private static bool typingProfile;
		private static string profileName="", profileStatus="", confirmDelete;
		private static void DrawSavedProfiles(CompanionConfig cfg)
		{
			var s=cfg.Presentation;
			var profiles=s.Profiles;
			GUILayout.Label("Saved HUD presets",sectionStyle);
			if(typingProfile && Event.current.type==EventType.KeyDown && Event.current.keyCode is KeyCode.Escape or KeyCode.Return)
			{ GUI.FocusControl(null); typingProfile=false; bindingFrame=Time.frameCount; Event.current.Use(); }
			GUI.SetNextControlName("KratyrHudPresetName");
			profileName=GUILayout.TextField(profileName,48);
			typingProfile=GUI.GetNameOfFocusedControl()=="KratyrHudPresetName";
			System.Collections.Generic.IEnumerable<ConfigEntryBase> Entries()=>s.Hud.Concat(new ConfigEntryBase[]{cfg.ShowFollowerHud,cfg.SimpleFollowerHud});
			string name=profileName.Trim();
			if(GUILayout.Button(profiles.Contains(name) ? "Update named preset" : "Save named preset",buttonStyle))
				queuedAction=()=>profileStatus=profiles.Save(name,Entries()) ? "Saved "+name : "Enter a valid preset name or check the saved preset data.";
			string remove=null;
			foreach(string saved in profiles.Names)
			{
				using(new GUILayout.HorizontalScope())
				{
					GUILayout.Label(saved,labelStyle);
					if(GUILayout.Button("Load",buttonStyle,GUILayout.Width(55)))
					queuedAction=()=>{ profiles.Load(saved,Entries());profileName=saved;profileStatus="Loaded "+saved;confirmDelete=null; };
					if(GUILayout.Button(confirmDelete==saved ? "Confirm" : "Delete",buttonStyle,GUILayout.Width(65)))
					{ if(confirmDelete==saved) remove=saved; else confirmDelete=saved; }
				}
			}
			if(remove!=null) queuedAction=()=>{ profiles.Remove(remove); confirmDelete=null;profileStatus="Deleted "+remove; };
			if(profileStatus.Length!=0) GUILayout.Label(profileStatus,labelStyle);
		}
		private static void DrawPresentationSettings()
		{
			var cfg=Plugin.Settings;var s=cfg.Presentation;
			CaptureBinding();
			int group=settingsGroup;
			var tabs=SettingsRow(36);
			for(int i=0;i<SettingsGroups.Length;i++)
			{
				bool colors=i==5;
				if (!WideButton(GridCell(tabs,i,SettingsGroups.Length),SettingsGroups[i],colors?choosingFollowerColor:settingsGroup==i)) continue;
				if (!colors) { group=i; continue; }
				FinishSettingsInputs();
				GUI.FocusControl(null);
				binding=null;
				typingProfile=false;
				queuedAction=()=>choosingFollowerColor=!choosingFollowerColor;
			}
			GUILayout.Space(6f);
			if(group!=settingsGroup) {FinishSettingsInputs();typingProfile=false;settingsGroup=group;settingsScroll=Vector2.zero; binding=null;bindingMessage="";}
			using(new GUILayout.HorizontalScope(Grow))
			{
				using(new GUILayout.VerticalScope(GUILayout.Width(group==0?570:1050),Grow))
				{
					settingsScroll=GUILayout.BeginScrollView(settingsScroll,Grow);
					void Toggle(string title,ConfigEntry<bool> entry,bool inverse=false)
					{
						bool v=GUILayout.Toggle(inverse!=entry.Value,title);
						if((inverse!=v)!=entry.Value) entry.Value=inverse!=v;
					}
					void Choice<T>(string title,ConfigEntry<T> entry) where T:struct,Enum
					{
						GUILayout.BeginHorizontal();GUILayout.Label(title,labelStyle);
						string option=(object)entry.Value switch
						{
							TooltipPosition.Below=>"Below cursor",
							TooltipPosition.Above=>"Above cursor",
							TooltipPosition.BottomLeft=>"Bottom left",
							_=>entry.Value.ToString()
						};
						if(GUILayout.Button(PresentationText.Get(option),buttonStyle,GUILayout.Width(135)))
						{
							var options=(T[])Enum.GetValues(typeof(T));entry.Value=options[(Array.IndexOf(options,entry.Value)+1)%options.Length];
						}
						GUILayout.EndHorizontal();
					}
					if(group==0)
					{
						DrawTogglePair("Temperament presentation",s.Enabled,"Show follower HUD",cfg.ShowFollowerHud);
						Toggle(PresentationText.Get("HUD compatibility mode"),s.DirectHud);
						var moveRow=SettingsRow(24);
						if(s.Enabled.Value && GUI.Button(GridCell(moveRow,0,2),PresentationText.Get("Move HUD"),buttonStyle))
							queuedAction=()=>{ FinishSettingsInputs();typingProfile=false;FollowerHud.BeginMove(); };
						if(s.Enabled.Value && GUI.Button(GridCell(moveRow,1,2),PresentationText.Get("Reset HUD position"),buttonStyle))
							queuedAction=()=>{s.Corner.Value=HudCorner.BottomRight;s.PositionX.Value=-1;s.PositionY.Value=-1;};
						DrawSavedProfiles(cfg);
						var layouts=SettingsRow(26);
						for(int i=0;i<3;i++)
						{
							var preset=(HudPreset)i;
							if(GUI.Button(GridCell(layouts,i,3),PresentationText.Get(preset.ToString()),s.Preset.Value==preset ? activeButtonStyle : buttonStyle)) s.Preset.Value=preset;
						} Choice("Health numbers",s.Health);
						if(s.Preset.Value==HudPreset.Compact)
						{
							Choice("Column flow",s.Flow);NumericSetting("Split after",s.Threshold);
							Toggle("Always use two columns",s.AlwaysTwo);
						}
						NumericSetting("Rows per column",s.Limit);NumericSetting("Maximum visible",s.Maximum);
						bool left=s.Corner.Value is HudCorner.BottomLeft or HudCorner.TopLeft;
						bool top=s.Corner.Value is HudCorner.TopLeft or HudCorner.TopRight;
						var directionRow=SettingsRow(24);
						if(GUI.Button(GridCell(directionRow,0,2),PresentationText.Get(left ? "Align left" : "Align right"),buttonStyle))
							s.Corner.Value=top ? (left ? HudCorner.TopRight : HudCorner.TopLeft) : (left ? HudCorner.BottomRight : HudCorner.BottomLeft);
						if(GUI.Button(GridCell(directionRow,1,2),PresentationText.Get(s.GrowDown.Value ? "Fill from top" : "Fill from bottom"),buttonStyle))
							s.GrowDown.Value=!s.GrowDown.Value;
						NumericSetting("Width",s.Width);NumericSetting("Font size",s.FontSize);Choice("Border",s.Border);
						NumericSetting("Border thickness",s.BorderWidth);NumericSetting("Scale (%)",s.Scale);
						NumericSetting("Row height (%)",s.Density);NumericSetting("Row spacing",s.Gap);NumericSetting("Panel opacity (%)",s.Opacity);
						DrawTogglePair("Species in small layouts",s.Species,"Additional statuses",s.Secondary);
						DrawTogglePair("Wellbeing icons",s.Icons,"Effect timers",s.Timers);
						DrawTogglePair("Staff faction marks",s.Marks,"Aggression letters",cfg.SimpleFollowerHud,true);
						DrawTogglePair("Group by faction",s.GroupKind,"Outline staff marks",s.MarkOutline);
						NumericSetting("Staff mark scale (%)",s.MarkScale);
					}
					else if(group==1)
					{
						GUILayout.Label("Menu size and accessibility",wideSection);
						DrawScaleSettings();
						Toggle("Show Compendium button",cfg.ShowCompendium);
						DrawMilestoneSettings();
					}
					else if(group==4)
					{
						GUILayout.Label("Creature Books",wideSection);
						Choice("Default page",s.DefaultBook);
						Choice("Tooltip position",s.Placement);
						NumericSetting("Meter row height",s.BookDensity);
						GUILayout.Label("Height of emotion and personality rows in Temperament.",labelStyle);
						DrawTogglePair("Numeric axis values",s.Numbers,"Tooltips",s.Tips);
					}
					else if(group==6)
					{
						GUILayout.Label("Performance diagnostics",wideSection);
						Toggle("Log slow frames and companion timing samples",cfg.LogSlowFrames);
						GUILayout.Label("Reports include allocation and roster timing data when available.",labelStyle);
					}
					else if(group==2) { Choice("Shadow mood notices",s.Alerts);Toggle("Recovery notices",s.Recovery);Toggle("Ability notices",s.Effects);Toggle("Portal results",cfg.PortalNotices); }
					else
					{
						GUILayout.Label("Current shortcuts",sectionStyle);
						foreach(var entry in Shortcuts(cfg))
						{
							GUILayout.BeginHorizontal();GUILayout.Label(entry.Definition.Key,labelStyle);
							if(GUILayout.Button(binding==entry ? "Press shortcut…" : entry.Value.ToString(),buttonStyle,GUILayout.Width(150)))
							{binding=entry;bindingMessage=entry==cfg.DrawStaff?"Press keys or a controller button. Escape cancels.":"Press a key combination. Escape cancels.";}
							GUILayout.EndHorizontal();
						}
						if(bindingMessage.Length!=0) GUILayout.Label(bindingMessage,labelStyle);
					}
					if(GUILayout.Button("Reset this group",buttonStyle)) queuedAction=()=>
					{
						if(group==3) { binding=null; bindingMessage=""; foreach(var key in Shortcuts(cfg)) key.BoxedValue=key.DefaultValue; return; }
						if(group==4)
						{
							foreach(var entry in s.Book)
								if(entry!=s.AutoMenuScale && entry!=s.MenuScale && entry!=s.ProtectMenu) entry.BoxedValue=entry.DefaultValue;
							return;
						}
						if(group==6) {cfg.LogSlowFrames.Value=false;return;}
						if(group==1) ResetMenuScale();
						else PresentationSettings.Reset(group==0 ? s.Hud : s.Notices);
						if(group==0) {cfg.SimpleFollowerHud.Value=(bool)cfg.SimpleFollowerHud.DefaultValue;cfg.ShowFollowerHud.Value=(bool)cfg.ShowFollowerHud.DefaultValue;}
						if(group==1) {cfg.ShowCompendium.Value=true;cfg.MilestoneNotifications.Value=(bool)cfg.MilestoneNotifications.DefaultValue;cfg.MilestoneSound.Value=(bool)cfg.MilestoneSound.DefaultValue;}
						if(group==2) cfg.PortalNotices.Value=(bool)cfg.PortalNotices.DefaultValue;
					};
					GUILayout.EndScrollView();
				}
				if(group==0) using(new GUILayout.VerticalScope(Grow))
				{
					DrawPreviewHeader();
					DrawHudLegend();
					var area=GUILayoutUtility.GetRect(0,100,SliderWidth,Grow);
					CompanionPalette.Fill(area,CompanionPalette.Menu.Inactive);
					FollowerHud.Preview(new Rect(area.x+5,area.y+5,area.width-10,area.height-10),previewCount);
				}
			}
		}
	}
}
