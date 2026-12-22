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

		// Only the open book requests descriptions. Keep the HUD and overhead path lightweight.
		private List<string> hints;
		internal string Hint(int i) => hints?[i];

		private void Add(string text, string hex, string hint=null, string key=null)
		{
			if (string.IsNullOrEmpty(text)) return;
			(lines ??= new List<string>(4)).Add("<color=" + hex + ">" + text + "</color>");
			hints?.Add(hint ?? StatusHint(key ?? text));
		}
		private void Timed(string text, string hex, long end, long now, string hint=null)
		{
			if (end > now && text != null) Add($"{text} {((end - now) / 60)}:{(end - now) % 60:D2}", hex, hint, text);
		}

		private static string StatusHint(string status) => status switch
		{
			"Idle" => "Standing by with no current task.",
			"Moving" => "Moving without a specific order.",
			"Activity unknown" => "Move closer to see what this companion is doing.",
			"Following" => "Moving toward the current handler.",
			"Holding" => "Stays here until released, even when you travel through a portal.",
			"Traveling" => "Moving toward a marked destination.",
			"Attacking" => "Performing an attack.",
			"Pursuing" => "Tracking a combat target.",
			"Retreating" => "Moving away from a threat.",
			"Avoiding fire" => "Moving away from nearby flames.",
			"Escaping lava" => "Trying to reach safe ground.",
			"Lost" => "Separated from the handler.",
			"Sleeping" or "Standby" or "Dormant" => "Resting instead of carrying out normal activities.",
			"Resting" => "Recovering health while resting.",
			"Repairing" => "Repairs are restoring this golem’s health.",
			"Maintaining" => "Servicing a nearby golem with available supplies.",
			"Rations" => "Recovering health over time from rations.",
			"Soul Link" => "Soul Link is restoring health over time.",
			"Revival Duty" => "Helping revive a fallen companion.",
			"Enraged" => "Can attack allies and players while berserk.",
			"Guardian" => "Draws enemy attention and gains defense at the cost of speed and damage.",
			"Soul Ward" => "A temporary shield protects this summon from damage.",
			"Trailblaze" => "Moves faster and uses less stamina while mounted.",
			"Rallied" => "Rally makes this companion harder to stagger.",
			"Blood Scent" => "Pursues one enemy faster and deals more damage to it.",
			"Iron Climb" => "Improves uphill speed and grip on steep slopes, even while ridden.",
			"Work Detail" => "Working on a marked resource.",
			"Pack Hunt" => "The first beast’s hit sets up a stronger hit by another beast.",
			"Crippling" => "Trying to slow the target’s movement and attacks.",
			"Gathering" => "Searching for resources to gather.",
			"Haul" => "Carrying out a hauling order.",
			"Stockpile" => "Moving supplies into storage.",
			"Attack" => "Ordered to attack a marked target.",
			"Retreat" => "Ordered to withdraw from combat.",
			"Searching" => "Searching for buried treasure. Faster pings mean it’s closer.",
			"Soul-bonded" => "The linked tame gains spirit damage and protection. The summon assists in combat.",
			"Conduit" => "Increases Eitr regeneration for nearby players.",
			"Soul Anchor" => "Slows Fading for nearby fallen companions but spends summon time twice as fast.",
			"Recharging summons" => "Charging to extend nearby summons’ remaining time.",
			"Recharge escort" => "Stays near a designated companion to recharge summons.",
			"Sustaining" => "Pauses the summon timer while resting conditions hold.",
			"Handler offline" => "The summon timer is paused until the handler returns.",
			"Emboldened" => "Deals more damage.",
			"Invigorated" => "Moves faster.",
			"Focused" => "Attacks faster.",
			"Restored" => "Recovers health faster outside combat.",
			"Inspired" => "Gains more training XP.",
			"Determined" => "Resists stagger.",
			"Independent" or "Disobeying · Independent" => "May ignore orders and act on its own.",
			"Scared" or "Scared · Fleeing" => "Trying to flee from danger.",
			_ => "Check Temperament for details about this companion’s current mood."
		};

		internal static CompanionContext Read(ZDOID id, Character creature, ZDO data, CompanionNetwork.FollowerEffects effects,
			CreatureMood mood, bool lost, CompanionKind kind, EpisodeStage stage = EpisodeStage.Normal, long exceptional = 0, bool describe=false)
		{
			var result = new CompanionContext();
			var fading = CompanionFading.Inspect(id);
			if (describe) result.hints=new List<string>(4);
			result.Add(fading.ShortLabel, Red, fading.Stage switch
			{
				FadingStage.Cooldown => "Cannot be revived again until this timer expires.",
				FadingStage.Fading => "Revive this companion before the countdown ends.",
				FadingStage.Restoring => "Revival is in progress.",
				_ => "This companion can no longer be revived."
			});
			if (fading.Blocked) return result;
			result.Asleep = CompanionActivity.Started(data)>0;
			if (result.Asleep) result.Add(TemperamentIcons.ActivityName(kind),TemperamentIcons.ActivityColor(kind));
			if (kind == CompanionKind.Summon && SummonLifetime.View(id).Anchored) result.Add("Soul Anchor", Purple);
			long now = Loyalty.Now;
			if (lost) result.Add("Lost", Red);
			if (stage == EpisodeStage.Normal && data != null) stage = DynamicEpisodes.Stage(data);
			if (stage != EpisodeStage.Normal) result.Add(EpisodeRules.Label(stage,mood),stage == EpisodeStage.Recovery ? Green : Red,
				stage==EpisodeStage.Recovery ? "Settling down after a mood episode." :
				stage==EpisodeStage.Developing ? "A mood episode is developing. Check Temperament for the cause." : StatusHint(mood.ToString()));
			else if (mood != CreatureMood.Normal) result.Add(mood switch
			{
				CreatureMood.Independent => "Disobeying · Independent", CreatureMood.Scared => "Scared · Fleeing", _ => mood.ToString()
			}, Red);
			if (exceptional == 0 && data != null) exceptional = CompanionCare.Published(data);
			var benefit = CareRules.Active(exceptional,now);
			if (benefit != ExceptionalState.None) result.Timed(PresentationText.Get("Benefit")+" · "+PresentationText.Get(benefit.ToString()),Green,exceptional >> 4,now,describe ? StatusHint(benefit.ToString()) : null);
			result.Add(effects.Retreat switch { RetreatReason.Threat => "Retreating", RetreatReason.Fire => "Avoiding fire", RetreatReason.Lava => "Escaping lava", _ => null }, Red);
			if (kind == CompanionKind.Construct && data != null)
			{
				if (SummonLifetime.Charging(data)) result.Add("Recharging summons", Sky);
				else if (Construct.HasEscort(data, Construct.State(data).Handler)) result.Add("Recharge escort", Sky);
				var wear = Construct.ServiceStatus(data);
				result.Add(wear, wear switch { "Slightly damaged" => "#F7DC6E", "Damaged" => "#FFAB43", "Very Damaged" => "#FF803D", "Critical" => "#FF6048", _ => "#FF4545" }, "Golem parts are worn. Check their condition and repair damaged components.");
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
			if (kind == CompanionKind.Beast) result.Timed("Conditioned", Green, BeastConditioning.ConditionedUntil(data), now,
				describe && BeastConditioning.ConditionedUntil(data)>now ?
					$"Gains {(BeastConditioning.AttributeXpFactor(data)-1f)*100f:0.##}% more natural attribute XP until the timer expires. Training XP is unchanged." : null);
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
