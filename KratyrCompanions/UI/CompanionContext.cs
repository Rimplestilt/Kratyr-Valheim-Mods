using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	[Flags]
	internal enum CareStatus : byte { Repairing = 1, Maintaining = 2, Rations = 4, SoulLink = 8, Reviving = 16, Soulbond = 32, Conduit = 64 }

	internal struct CompanionContext
	{
		internal const string Blue = "#81CEFF";
		private const string Red = "#FF7B74", Green = "#89DC92", Sky = "#85DDFF", Cream = "#F9E9CA", Purple = "#E7D0FF";
		private List<string> lines;
		internal bool Asleep;
		internal int Count => lines?.Count ?? 0;
		internal string this[int index] => lines[index];
		internal string Text => lines == null ? "" : string.Join("\n", lines);

		internal static CareStatus Care(ZDO data, long now)
		{
			if (Construct.IsPrefab(data)) return Construct.Repairing(data) ? CareStatus.Repairing : 0;
			CareStatus result = 0;
			if (data.GetLong(SummonAuras.BondEnd) > now || SoulbondPartners.Bonus(data).x > 0f) result |= CareStatus.Soulbond;
			if (data.GetLong(SummonAuras.ConduitEnd) > now) result |= CareStatus.Conduit;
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
			CreatureMood mood, bool lost, CompanionKind kind, EpisodeStage stage = EpisodeStage.Normal, long exceptional = 0)
		{
			var result = new CompanionContext();
			var fading = CompanionFading.Inspect(id);
			result.Add(fading.ShortLabel, Red);
			if (fading.Blocked) return result;
			result.Asleep = CompanionActivity.Started(data)>0;
			if (result.Asleep) result.Add(TemperamentIcons.ActivityName(kind),TemperamentIcons.ActivityColor(kind));
			if (kind == CompanionKind.Summon && SummonLifetime.View(id).Anchored) result.Add("Soul Anchor", Purple);
			long now = Loyalty.Now;
			if (lost) result.Add("Lost", Red);
			if (stage == EpisodeStage.Normal && data != null) stage = DynamicEpisodes.Stage(data);
			if (stage != EpisodeStage.Normal) result.Add(EpisodeRules.Label(stage,mood),stage == EpisodeStage.Recovery ? Green : Red);
			else if (mood != CreatureMood.Normal) result.Add(mood switch
			{
				CreatureMood.Independent => "Disobeying · Independent", CreatureMood.Scared => "Scared · Fleeing", _ => mood.ToString()
			}, Red);
			if (exceptional == 0 && data != null) exceptional = CompanionCare.Published(data);
			var benefit = CareRules.Active(exceptional,now);
			if (benefit != ExceptionalState.None) result.Timed(PresentationText.Get("Benefit")+" · "+PresentationText.Get(benefit.ToString()),Green,exceptional >> 4,now);
			result.Add(effects.Retreat switch { RetreatReason.Threat => "Retreating", RetreatReason.Fire => "Avoiding fire", RetreatReason.Lava => "Escaping lava", _ => null }, Red);
			if (kind == CompanionKind.Construct && data != null)
			{
				if (SummonLifetime.Charging(data)) result.Add("Recharging summons", Sky);
				else if (Construct.HasEscort(data, Construct.State(data).Handler)) result.Add("Recharge escort", Sky);
				var wear = Construct.ServiceStatus(data);
				result.Add(wear, wear switch { "Slightly damaged" => "#F7DC6E", "Damaged" => "#FFAB43", "Very Damaged" => "#FF803D", "Critical" => "#FF6048", _ => "#FF4545" });
			}
			if ((effects.Care & CareStatus.Repairing) != 0) result.Add("Repairing", Blue);
			if (kind == CompanionKind.Enemy && (effects.Care & CareStatus.Maintaining) != 0) result.Add("Maintaining", Blue);
			if ((effects.Care & CareStatus.Rations) != 0) result.Add("Rations", Green);
			if ((effects.Care & CareStatus.SoulLink) != 0) result.Add("Soul Link", Purple);
			if ((effects.Care & CareStatus.Reviving) != 0) result.Add("Revival Duty", Sky);
			result.Timed("Enraged", Red, effects.Enrage, now);
			result.Timed("Guardian", Sky, effects.Guardian, now);
			if (kind == CompanionKind.Summon) result.Timed("Soul Ward", Purple, effects.Ward, now);
			if (kind == CompanionKind.Beast) result.Timed("Trailblaze", Green, effects.Trailblaze, now);
			if (kind == CompanionKind.Beast) result.Timed("Conditioned", Green, BeastConditioning.ConditionedUntil(data), now);
			result.Timed("Rallied", Sky, Warden.RallyEnd(data), now);
			if (kind == CompanionKind.Beast) result.Timed("Blood Scent", Red, Beastmaster.ScentUntil(data), now);
			if (kind == CompanionKind.Beast) result.Timed("Iron Climb", Green, effects.IronClimb, now);
			string task = effects.TaskEnds > now && CompanionNetwork.TaskApplies(effects.Task, kind) ? FollowerHud.TaskName(effects.Task) : null;
			result.Timed(task, effects.Task == TacticalOrder.Rest ? Green : Cream, effects.TaskEnds, now);
			string activity = result.Asleep ? null : creature ? BehaviorPatches.CombatLabel(creature, data) : effects.Activity switch
			{ 1 => "Moving", 2 => "Following", 3 => "Attacking", 4 => "Pursuing", 5 => "Traveling", _ => null };
			if (effects.Holding) result.Add("Holding", "#F7A2CA");
			bool traveling = activity == "Traveling" || CompanionNetwork.TravelingToMark(data);
			if (traveling) result.Add("Traveling", Green);
			if (activity == "Attacking" || activity == "Pursuing") result.Add(activity, Red);
			else if (activity == "Following" && !traveling && !effects.Holding && (effects.Care & CareStatus.Maintaining) == 0)
				result.Add(activity, "#FFFFFF");
			bool busy = kind == CompanionKind.Construct && SummonLifetime.Charging(data) || result.Asleep || effects.Holding || traveling || (effects.Care & (CareStatus.Maintaining | CareStatus.Reviving)) != 0
				|| task != null || effects.Retreat != RetreatReason.None;
			if ((activity == null || activity == "Moving") && !busy)
				result.Add(activity ?? (!creature ? "Activity unknown" : creature.GetVelocity().sqrMagnitude > .04f ? "Moving" : "Idle"), "#FFFFFF");
			if ((effects.Care & CareStatus.Soulbond) != 0 || SummonAuras.Bond(data).x > 0f) result.Add("Soul-bonded", Purple);
			if ((effects.Care & CareStatus.Conduit) != 0) result.Add("Conduit", Sky);
			var lifetime = SummonLifetime.View(id);
			if (lifetime.Sustained) result.Add(SummonLifetime.SustainingLabel, SummonLifetime.SustainingHex);
			if (lifetime.OfflinePaused) result.Add("Handler offline", Cream);
			return result;
		}
	}
}
