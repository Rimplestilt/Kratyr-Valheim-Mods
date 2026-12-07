using System.Text;

namespace Kratyr.Companions
{
	internal static class StatPreviewText
	{
		internal static string Amount(float value) => value > 0f && value < 0.01f ? "<0.01" : value.ToString("0.##");

		internal static void AppendBonus(StringBuilder text, string label, StatBonus bonus)
		{
			int before = text.Length;
			text.Append('\n').Append(label);
			int valuesAt = text.Length;
			AppendAmount(text, bonus.Health, "HP", valuesAt);
			AppendAmount(text, bonus.Damage, "attack", valuesAt);
			AppendAmount(text, bonus.Movement, "move speed", valuesAt);
			AppendAmount(text, bonus.AttackSpeed, "attack speed", valuesAt);
			if (text.Length == valuesAt) text.Length = before;
		}

		private static void AppendAmount(StringBuilder text, float value, string stat, int valuesAt)
		{
			if (value == 0f || !TamedStatRules.Finite(value)) return;
			text.Append(text.Length == valuesAt ? "  " : " · ");
			float percent = System.Math.Abs(value) * 100f;
			if (value < 0f) text.Append('−');
			else if (percent >= 0.01f) text.Append('+');
			text.Append(Amount(percent)).Append("% ").Append(stat);
		}
	}
}
