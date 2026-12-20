using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionMenu
	{
		private const string StaffLayoutKey = "KC.Staff.Custom.v1", StaffUseKey = "KC.Staff.LastFilter";
		private const int DismissOrder = -5;
		private static StaffLayout staffLayout, staffDraft;
		private static readonly Dictionary<string,int> staffIds = new();
		private static readonly Dictionary<int,int> staffPositions = new();
		private static string[] staffDefaults;
		private static Vector2 editorScroll;

		private static void LoadStaffLayout(Player player)
		{
			if (staffDefaults == null)
			{
				AbilityDisplayOrder.Refresh();
				foreach (var ability in CompanionAbilities.All)
				{
					if (ability is CompanionAbility.ReclaimGolem or CompanionAbility.PersonalGolemStorage or
						CompanionAbility.CoreInfusion or CompanionAbility.Tinker) continue;
					staffIds.Add(ability.ToString(), (int)ability);
				}
				staffIds.Add("Resize",AbilityMilestones.Resize);
				staffIds.Add("Shrink",AbilityMilestones.Shrink);
				staffIds.Add("Dismiss",DismissOrder);
				staffDefaults = staffIds.Keys.OrderBy(key => AbilityDisplayOrder.Position(staffIds[key])).ToArray();
			}
			player.m_customData.TryGetValue(StaffLayoutKey, out var text);
			staffLayout = new StaffLayout(staffDefaults,text);
			staffDraft = null;
			IndexStaffLayout();
			staffFilter = player.m_customData.TryGetValue(StaffUseKey, out string last) && Enum.TryParse(last, out StaffAbilityFilter filter)
				&& Enum.IsDefined(typeof(StaffAbilityFilter),filter) ? filter : StaffAbilityFilter.Custom;
		}

		private static void IndexStaffLayout()
		{
			staffPositions.Clear();
			foreach (var key in staffLayout.Order)
				staffPositions[staffIds[key]] = staffLayout.Hidden.Contains(key) ? -1 : staffPositions.Count;
		}

		internal static int StaffPosition(int id) => staffFilter == StaffAbilityFilter.Custom &&
			staffPositions.TryGetValue(id,out int position) ? position : AbilityDisplayOrder.Position(id);

		private static bool StaffUnlocked(int id) => id == DismissOrder || id == (int)CompanionAbility.StorageModule ||
			(id == AbilityMilestones.Resize ? LeadershipAbilities.ResizeUnlocked :
			 id == AbilityMilestones.Shrink ? LeadershipAbilities.ShrinkUnlocked :
			 (uint)id < CompanionAbilities.All.Length && CompanionAbilities.LocalRank((CompanionAbility)id) > 0);

		private static string[] editDefaults;
		private static void BeginStaffEdit()
		{
			editDefaults = staffDefaults.Where(key => StaffUnlocked(staffIds[key])).ToArray();
			staffDraft = new StaffLayout(editDefaults, staffLayout.Encode());
			editorScroll = Vector2.zero;
			CreatureAbilityUi.Reset();
		}

		private static string StaffLabel(int id) => id == AbilityMilestones.Resize ? "Resize" :
			id == AbilityMilestones.Shrink ? "Shrink" : id == DismissOrder ? "Dismiss summons" :
			(CompanionAbility)id switch {
				CompanionAbility.StorageModule => "Collect items",
				CompanionAbility.CallFollower => "Call Followers",
				CompanionAbility.Hold => "Hold / Release hold",
				CompanionAbility.Sleep => "Sleep / Wake",
				_ => CompanionAbilities.Name((CompanionAbility)id)
			};

		private static void DrawStaffEditor(Player player)
		{
			var draft = staffDraft;
			GUILayout.Label($"Custom abilities     ·     {draft.Order.Count - draft.Hidden.Count} shown", sectionStyle);
			GUILayout.Label("All unlocked staff abilities. Custom shows only those that apply to your selection.", labelStyle);
			var tools = GUILayoutUtility.GetRect(0f,buttonStyle.fixedHeight,SliderWidth);
			if (FixedButton(GridCell(tools,0,3),"Show all",true,buttonStyle)) staffAction = () => draft.Hidden.Clear();
			if (FixedButton(GridCell(tools,1,3),"Hide all",true,buttonStyle)) staffAction = () => draft.Hidden.UnionWith(draft.Order);
			if (FixedButton(GridCell(tools,2,3),"Restore defaults",true,buttonStyle))
				staffAction = () => { staffDraft = new StaffLayout(editDefaults,null); editorScroll = Vector2.zero; };
			DrawDivider(major:true);
			editorScroll = GUILayout.BeginScrollView(editorScroll,Grow);
			for (int i=0; i<draft.Order.Count; i++)
			{
				int index = i;
				string key = draft.Order[i];
				int id = staffIds[key];
				string branch = id == DismissOrder ? "Summoner" :
					id >= AbilityMilestones.Resize || CompanionAbilities.IsLeadership((CompanionAbility)id) ? "Leadership" :
					Specializations.Name(CompanionAbilities.Kind((CompanionAbility)id));
				var row = GUILayoutUtility.GetRect(0f,buttonStyle.fixedHeight + 4f,SliderWidth);
				float controls = Mathf.Min(184f,row.width * .36f);
				float category = row.width >= 490f ? 112f : 0f;
				var buttons = new Rect(row.xMax - controls,row.y,controls,buttonStyle.fixedHeight);
				bool shown = !draft.Hidden.Contains(key);
				if (GUI.Toggle(new Rect(row.x,row.y+3f,row.width-controls-category,row.height),shown,$"{i+1}.  {StaffLabel(id)}") != shown)
					staffAction = () => { if (shown) draft.Hidden.Add(key); else draft.Hidden.Remove(key); };
				if (category > 0) GUI.Label(new Rect(buttons.x-category,row.y,category,row.height),branch,insetStyle);
				if (FixedButton(GridCell(buttons,0,3),"Top",i>0,buttonStyle))
					staffAction = () => { draft.Move(index,0); editorScroll.y=0; };
				if (FixedButton(GridCell(buttons,1,3),"Up",i>0,buttonStyle)) staffAction = () => draft.Move(index,index-1);
				if (FixedButton(GridCell(buttons,2,3),"Down",i+1<draft.Order.Count,buttonStyle)) staffAction = () => draft.Move(index,index+1);
			}
			GUILayout.EndScrollView();
			DrawDivider(major:true);
			var footer = GUILayoutUtility.GetRect(0f,buttonStyle.fixedHeight,SliderWidth);
			if (FixedButton(GridCell(footer,0,2),"Cancel",true,buttonStyle)) staffAction = () => staffDraft = null;
			if (FixedButton(GridCell(footer,1,2),"Save custom layout",true,activeButtonStyle))
				staffAction = () => {
					staffLayout.Merge(draft);
					player.m_customData[StaffLayoutKey] = staffLayout.Encode();
					staffDraft = null;
					IndexStaffLayout();
					SetStaffFilter(StaffAbilityFilter.Custom);
				};
		}
	}
}