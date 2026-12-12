using System;

namespace Kratyr.Companions
{
	internal static class GolemStatText
	{
		internal static string Color(string text, float change, bool lowerIsBetter = false)
		{
			if (Math.Abs(change) < .000001f) return text;
			string color = (change > 0f) != lowerIsBetter ? "#A3E394" : "#FF9E96";
			return $"<color={color}>{text}</color>";
		}

		internal static string Comparison(string label, float value, float previous, bool factor, bool lower = false)
		{
			string text = factor ? Factor(label,value,lower) : Percent(label,value,lower);
			float change = (value - previous) * (factor ? 1f : 100f);
			if (Math.Abs(change) < .0005f) return text;
			string unit = factor ? "×" : "%";
			return text + $" <color=#FFD45A>({change:+0.###;-0.###;0}{unit})</color>";
		}

		internal static string Factor(string label, float value, bool lowerIsBetter = false)
			=> Color($"{value:0.00#}× {label}", value - 1f, lowerIsBetter);

		internal static string Percent(string label, float change, bool lowerIsBetter = false)
			=> Color($"{change * 100f:+0.##;-0.##;0}% {label}", change, lowerIsBetter);
	}
}
