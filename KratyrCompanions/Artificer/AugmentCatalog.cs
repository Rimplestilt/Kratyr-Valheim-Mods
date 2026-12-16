using System;
using System.Linq;
using System.Text;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class ConstructWorkbench
	{
		private static bool seeAugments;
		private static GolemAugment lastHover;
		private static int hoverGeneration;
		private static double hoverRank;
		private static string hoverDetails;

		private static void DrawAugmentCatalog()
		{
			GUILayout.Label("Hover for effects and odds. Groups show affinities. Some augments can also roll on other parts.", label);
			foreach (var group in AugmentCatalog.Groups)
			{
				GUILayout.Space(Gap);
				GUILayout.Label(group.Key == Affinity.Elemental ? "Elemental  ·  Form and Core" : group.Key.ToString(), heading);
				Rect row = default;
				int index = 0;
				foreach (var def in group)
				{
					int col = index++ % 4;
					if (col == 0) { GUILayout.Space(Gap); row = ButtonRow(); }
					var cell = GridCell(row, col, 4);
					bool hover = cell.Contains(Event.current.mousePosition);
					GUI.Label(cell, def.Name, hover ? activeButton : button);
					if (!hover || Event.current.type != EventType.Repaint) continue;
					double rank = PlayerClasses.RuneRank(GameAccess.Data(Player.m_localPlayer));
					if (lastHover != def || hoverGeneration != AugmentBalance.Generation || rank != hoverRank)
					{
						hoverDetails = AugmentCatalog.Describe(def, rank);
						lastHover = def;
						hoverRank = rank;
						hoverGeneration = AugmentBalance.Generation;
					}
					hoveredIngredient = hoverDetails;
				}
			}
			GUILayout.Space(Gap);
			GUILayout.Label("Modules use crafting tiers and Gilded variants. They cannot be augmented.", label);
		}
	}

	internal static class AugmentCatalog
	{
		private static readonly Affinity[] Order = { Affinity.Form, Affinity.Joints, Affinity.Core, Affinity.Elemental };
		internal static readonly IGrouping<Affinity, GolemAugment>[] Groups = GolemAugments.All
			.OrderBy(d => d.Name, StringComparer.Ordinal).GroupBy(d => d.Pool)
			.OrderBy(g => Array.IndexOf(Order, g.Key)).ToArray();

		// Later slots exclude earlier rolls and can change which pools are available.
		internal static double FirstChance(GolemAugment def, ConstructPart part)
		{
			var eligible = GolemAugments.Eligible(part, Array.Empty<AugmentRoll>());
			if (!eligible.Contains(def)) return 0;
			bool native = def.Native(part);
			double chance = native ? AugmentBalance.Native : 1 - AugmentBalance.Native;
			if (eligible.All(d => d.Native(part) == native)) chance = 1;
			return chance * def.Weight / eligible.Where(d => d.Native(part) == native).Sum(d => d.Weight);
		}

		private static string Odds(double fraction) => fraction > 0 && fraction < .00001 ? "under 0.001%" : $"{fraction * 100:0.###}%";

		internal static string Describe(GolemAugment def, double rank)
		{
			var text = new StringBuilder($"<b>{def.Name}</b>\n{Effect(def)}\nFirst slot");
			foreach (var part in new[] { ConstructPart.Chassis, ConstructPart.Joints, ConstructPart.Core })
				text.Append($"  ·  {(part == ConstructPart.Chassis ? "Form" : part.ToString())} {Odds(FirstChance(def, part))}");
			if (def.Id == "wellknit") return text.Append("\nSingle effect. Cannot be refined.").ToString();
			if (def.Id == "extramodule")
				return text.Append($"\nOrdinary  ·  <color=#A3E394>+1 slot</color>  ·  {Odds(1-GolemAugments.GildedChance)}")
					.Append($"\n<color=#FFD700>Gilded</color>  ·  <color=#A3E394>+2 slots</color>  ·  {Odds(GolemAugments.GildedChance)}").ToString();

			var weights = GolemAugments.TierWeights(rank);
			double total = weights.Sum();
			text.Append("\n\n<b>Tier odds for this augment</b>");
			if (rank >= 1) text.Append("  ·  Runesmith included");
			for (int i = 0; i < weights.Length; i++)
			{
				text.Append($"\n<color=#{GolemAugments.Colors[i]}>Tier {i+1}</color>  ·  {Odds(weights[i]/total)}  ·  ");
				if (def.ChangesSize)
				{
					var build = new AugmentRoll(def, i+1).Build;
					text.Append($"{build.Size*100:+0;-0}% size · {GolemStatText.Percent("speed", build.Speed)} · {GolemStatText.Percent("HP", build.Health)}");
				}
				else
				{
					string unit = def.Id == "attuned" ? " ranks" : "%";
					text.Append($"<color=#A3E394>+{def.Values[i]:0.###}{unit}</color>");
				}
			}
			return text.ToString();
		}

		private static string Effect(GolemAugment def) => def.Id switch
		{
			"compact" or "massive" => "Size changes only in True size. Speed and max HP apply at every size. Compact and Massive cannot combine.",
			"wellknit" => "<color=#A3E394>Retains training in a kit on death.</color> Core explosions scatter surviving parts instead.",
			"extramodule" => "Adds module slots to the Form.",
			"attuned" => "Adds effective ranks to learned Discharge or Defense Mode (50% each, max rank 64). Refining keeps the chosen ability.",
			"regroup" => "Increases speed when returning after combat beyond the handler’s command range.",
			"surefooted" => "Increases climbable grade and restores a share of speed lost uphill.",
			"tidewalker" => "Increases swimming speed while the Form works. Stacks with Agility and Seal Pelt joints.",
			"powerful" => "Damage Bonuses\nIncreases blunt, slash and pierce damage.",
			"vampiric" => "Heals the golem for a share of HP lost by the target. Total life steal caps at 50%.",
			"precise" => "Adds critical hit chance to the base 5%, up to 95%.",
			"lethal" => "Adds to the critical hit multiplier, up to 10×. Every +10% adds 0.1×.",
			"evasive" => $"Chance to avoid a direct hit. Total dodge caps at {Odds(AugmentBalance.DodgeCap)}.",
			"anchored" => "Resists knockback from direct hits, up to 95%.",
			"resilient" or "fluid" or "stabilized" => $"{def.Effect}. Total reduction caps at {Odds(AugmentBalance.WearCap)}.",
			"accelerated" => $"{def.Effect}. Total reduction caps at {Odds(AugmentBalance.CooldownCap)}.",
			_ when def.Pool == Affinity.Elemental && def.Id.EndsWith("ward", StringComparison.Ordinal)
				=> $"Damage Resistances\nIncreases {def.Effect}, up to {Odds(AugmentBalance.ResistCap)}.",
			_ when def.Pool == Affinity.Elemental => $"Damage Bonuses\nAdds {def.Effect} based on the hit’s original total damage.",
			_ => $"Increases {def.Effect}."
		};
	}
}
