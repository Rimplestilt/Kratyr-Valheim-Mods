using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal enum SwitchState { None, Unavailable, Off, Mixed, On }
	internal enum SwitchSurface { Player, Creature, Staff, Wheel, Hotbar }

	internal static class AbilitySwitch
	{
		private static readonly Dictionary<(SwitchSurface, int), (float Position, float Time)> motion = new();

		internal static SwitchState State(bool enabled) => enabled ? SwitchState.On : SwitchState.Off;

		internal static SwitchState For(CompanionAbility ability, ZDO data)
		{
			switch (ability)
			{
				case CompanionAbility.SoulAnchor:
					var timer = data == null ? default : SummonLifetime.View(data.m_uid);
					return timer.Managed ? State(timer.Anchored) : SwitchState.Unavailable;
				case CompanionAbility.PreventBreeding:
					return data == null ? SwitchState.Unavailable : State(Beastmaster.BreedingPaused(data));
				case CompanionAbility.Forage:
					return data == null ? SwitchState.Unavailable : State(CompanionNetwork.Foraging(data));
				case CompanionAbility.Sleep:
					return data == null ? SwitchState.Unavailable : State(CompanionActivity.SleepRequested(data));
				case CompanionAbility.Hold:
					return data == null ? SwitchState.Unavailable : State(LeadershipAbilities.Holding(data));
				case CompanionAbility.MaintainGolem:
					return data != null && Specializations.Classify(data) == CompanionKind.Enemy
						? State(GolemDuty.MaintenanceEnabled(data)) : SwitchState.Unavailable;
				case CompanionAbility.Overdrive:
				case CompanionAbility.SpeedMode:
				case CompanionAbility.AttackMode:
				case CompanionAbility.DefenseMode:
					return Construct.Valid(data) ? State(Construct.ModeFor(data) == ability) : SwitchState.Unavailable;
				default:
					return SwitchState.None;
			}
		}

		internal static (string Title,string Action,LeadershipAbilities.SizeMode Target,SwitchState State) Sizing(
			LeadershipAbilities.SizeMode mode,int enabled,int count)
		{
			var state=FromCounts(enabled,count);
			bool half=mode==LeadershipAbilities.SizeMode.Half;
			bool restore=state==SwitchState.On;
			return (half ? "Shrink" : "Resize",
				restore ? "Restore true size" : half ? "Set to half normal size" : "Set to normal size",
				restore ? LeadershipAbilities.SizeMode.True : mode,state);
		}

		internal static string BreedingAction(SwitchState state) => state == SwitchState.On ? "Allow breeding" : "Prevent breeding";

		internal static SwitchState FromCounts(int enabled, int count)
			=> count == 0 ? SwitchState.Unavailable : enabled == 0 ? SwitchState.Off : enabled == count ? SwitchState.On : SwitchState.Mixed;

		internal static SwitchState Group(CompanionAbility ability, IEnumerable<ZDO> targets)
		{
			var state = For(ability, null);
			if (state == SwitchState.None) return state;
			foreach (var target in targets)
			{
				var next = For(ability, target);
				if (next == SwitchState.Unavailable) continue;
				if (state != SwitchState.Unavailable && state != next) return SwitchState.Mixed;
				state = next;
			}
			return state;
		}

		// Drawing only. Each surface keeps its existing click target, keyboard input and permission checks.
		internal static void Draw(Rect area, float height, SwitchState state, SwitchSurface surface, int key)
		{
			if (state == SwitchState.None || Event.current.type != EventType.Repaint) return;
			height = Mathf.Min(height, Mathf.Min(area.height, area.width / 2.4f));
			if (height < 3f) return;
			var track = new Rect(area.center.x - height * 1.2f, area.center.y - height * .5f, height * 2.4f, height);
			float destination = state == SwitchState.Mixed ? .5f : state == SwitchState.On ? 1f : 0f;
			float now = Time.unscaledTime;
			float position = destination;
			if (motion.TryGetValue((surface, key), out var previous) && now - previous.Time < .25f && now >= previous.Time)
				position = Mathf.MoveTowards(previous.Position, destination, (now - previous.Time) * 8f);
			motion[(surface, key)] = (position, now);
			Color trackColor = state switch
			{
				SwitchState.On => new Color32(42, 155, 86, 255),
				SwitchState.Mixed => new Color32(152, 113, 52, 255),
				SwitchState.Unavailable => new Color32(57, 58, 58, 255),
				_ => new Color32(85, 88, 90, 255)
			};
			GUI.DrawTexture(track, Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f, trackColor, 0f, height / 2f);
			float inset = Mathf.Max(1f, height * .16f);
			float side = height - 2f * inset;
			if (state == SwitchState.Unavailable)
			{
				CompanionPalette.Fill(new Rect(track.center.x - side / 2f, track.center.y - .5f, side, 1f), Color.gray);
				return;
			}
			float x = Mathf.Lerp(track.x + inset, track.xMax - inset - side, position);
			GUI.DrawTexture(new Rect(x, track.y + inset, side, side), Texture2D.whiteTexture, ScaleMode.StretchToFill, true, 0f,
				state == SwitchState.On ? new Color32(213, 255, 217, 255) : new Color32(211, 211, 206, 255), 0f, side * .25f);
		}
	}
}
