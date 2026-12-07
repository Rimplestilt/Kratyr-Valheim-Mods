using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	[Flags]
	internal enum CareStatus : byte { Repairing = 1, Maintaining = 2, Rations = 4, SoulLink = 8, Reviving = 16 }

	internal struct CompanionContext
	{
		internal const string Blue = "#81CEFF";
		private const string Red = "#FF7B74", Green = "#89DC92", Sky = "#85DDFF", Cream = "#F9E9CA", Purple = "#E7D0FF";
		private List<string> lines;
		internal int Count => lines?.Count ?? 0;
		internal string this[int index] => lines[index];
		internal string Text => lines == null ? "" : string.Join("\n", lines);

		internal static CareStatus Care(ZDO data, long now)
		{
			if (Construct.IsPrefab(data)) return Construct.Repairing(data) ? CareStatus.Repairing : 0;
			CareStatus result = 0;
			if (GolemDuty.Maintaining(data, now)) result |= CareStatus.Maintaining;
			if (WardenRations.Healing(data)) result |= CareStatus.Rations;
			if (SummonActions.Healing(data)) result |= CareStatus.SoulLink;
			if (WardenRevivalDuty.Active(data)) result |= CareStatus.Reviving;
			return result;
		}

		private void Add(string text, string hex)
		{
			if (!string.IsNullOrEmpty(text)) (lines ??= new List<string>(4)).Add("<color=" + hex + ">" + text + "</color>");
		}
		private void Timed(string text, string hex, long end, long now)
		{
			if (end > now && text != null) Add($"{text} {((end - now) / 60)}:{(end - now) % 60:D2}", hex);
		}

		internal static CompanionContext Read(ZDOID id, Character creature, ZDO data, CompanionNetwork.FollowerEffects effects,
			CreatureMood mood, bool lost, bool construct)
		{
			var result = new CompanionContext();
			var fading = CompanionFading.Inspect(id);
			result.Add(fading.ShortLabel, Red);
			if (fading.Blocked) return result;
			long now = Loyalty.Now;
			if (lost) result.Add("Lost", Red);
			if (mood != CreatureMood.Normal) result.Add(mood switch
			{
				CreatureMood.Independent => "Disobeying · Independent", CreatureMood.Scared => "Scared · Fleeing", _ => mood.ToString()
			}, Red);
			result.Add(effects.Retreat switch { RetreatReason.Threat => "Retreating", RetreatReason.Fire => "Avoiding fire", RetreatReason.Lava => "Escaping lava", _ => null }, Red);
			if (construct && data != null)
			{
				var wear = Construct.ServiceStatus(data);
				result.Add(wear, wear switch { "Injured" => "#F7DC6E", "Hurt" => "#FFA044", _ => Red });
			}
			if ((effects.Care & CareStatus.Repairing) != 0) result.Add("Repairing", Blue);
			if ((effects.Care & CareStatus.Maintaining) != 0) result.Add("Maintaining", Blue);
			if ((effects.Care & CareStatus.Rations) != 0) result.Add("Rations", Green);
			if ((effects.Care & CareStatus.SoulLink) != 0) result.Add("Soul Link", Purple);
			if ((effects.Care & CareStatus.Reviving) != 0) result.Add("Revival Duty", Sky);
			result.Timed("Enraged", Red, effects.Enrage, now);
			result.Timed("Guardian", Sky, effects.Guardian, now);
			result.Timed("Soul Ward", Purple, effects.Ward, now);
			result.Timed("Trailblaze", Green, effects.Trailblaze, now);
			result.Timed("Iron Climb", Green, effects.IronClimb, now);
			result.Timed(FollowerHud.TaskName(effects.Task), effects.Task == TacticalOrder.Rest ? Green : Cream, effects.TaskEnds, now);
			string activity = creature ? BehaviorPatches.CombatLabel(creature, data) : null;
			if (effects.Holding) result.Add("Holding", "#F7A2CA");
			bool traveling = CompanionNetwork.TravelingToMark(data);
			if (traveling) result.Add("Traveling", Green);
			if (activity == "Attacking" || activity == "Pursuing") result.Add(activity, Red);
			else if (activity == "Following" && !traveling && !effects.Holding && (effects.Care & CareStatus.Maintaining) == 0)
				result.Add(activity, "#FFFFFF");
			if (SummonLifetime.View(id).Sustained) result.Add(SummonLifetime.SustainingLabel, SummonLifetime.SustainingHex);
			return result;
		}
	}
}
