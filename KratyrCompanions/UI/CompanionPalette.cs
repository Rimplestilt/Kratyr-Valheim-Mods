using UnityEngine;

namespace Kratyr.Companions
{
	internal readonly struct CompanionPalette
	{
		internal readonly Color32 Light, Medium, Dark, Inactive;
		private CompanionPalette(Color32 light, Color32 medium, Color32 dark, Color32 inactive)
		{ Light = light; Medium = medium; Dark = dark; Inactive = inactive; }

		internal static readonly Color32 Highlight = new Color32(255, 248, 232, 255);
		internal static readonly CompanionPalette Menu = new CompanionPalette(Rgb(116, 82, 49), Rgb(78, 56, 38), Rgb(40, 30, 23), Rgb(53, 47, 42));
		internal static readonly CompanionPalette Leadership = new CompanionPalette(Rgb(149, 125, 91), Rgb(91, 77, 60), Rgb(49, 44, 36), Rgb(57, 54, 50));
		private static readonly CompanionPalette Beastmaster = new CompanionPalette(Rgb(59, 103, 65), Rgb(43, 70, 47), Rgb(34, 42, 31), Rgb(46, 53, 46));
		private static readonly CompanionPalette Summoner = new CompanionPalette(Rgb(105, 70, 145), Rgb(71, 50, 94), Rgb(43, 34, 51), Rgb(53, 48, 59));
		private static readonly CompanionPalette Warden = new CompanionPalette(Rgb(151, 83, 45), Rgb(103, 62, 39), Rgb(52, 36, 28), Rgb(57, 50, 46));
		private static readonly CompanionPalette Artificer = new CompanionPalette(Rgb(83, 116, 147), Rgb(61, 85, 119), Rgb(31, 45, 62), Rgb(45, 53, 64));

		internal static CompanionPalette For(CompanionKind kind) => kind switch
		{
			CompanionKind.Summon => Summoner,
			CompanionKind.Beast => Beastmaster,
			CompanionKind.Construct => Artificer,
			_ => Warden
		};
		internal static CompanionPalette For(CompanionAbility ability) => CompanionAbilities.IsLeadership(ability)
			? Leadership : For(CompanionAbilities.Kind(ability));
		private static Color32 Rgb(byte r, byte g, byte b) => new Color32(r, g, b, 255);

		internal static Color Text(bool enabled)
		{
			Color color = Highlight;
			if (!enabled) color.a = 0.70f;
			return color;
		}

		internal static void Fill(Rect rect, Color color)
		{
			if (Event.current.type != EventType.Repaint) return;
			var previous = GUI.color;
			GUI.color = color;
			GUI.DrawTexture(rect, Texture2D.whiteTexture);
			GUI.color = previous;
		}

		internal static void Outline(Rect rect, Color color, float width = 1f)
		{
			if (Event.current.type != EventType.Repaint || rect.width < 2f * width || rect.height < 2f * width) return;
			Fill(new Rect(rect.x, rect.y, rect.width, width), color);
			Fill(new Rect(rect.x, rect.yMax - width, rect.width, width), color);
			Fill(new Rect(rect.x, rect.y + width, width, rect.height - 2f * width), color);
			Fill(new Rect(rect.xMax - width, rect.y + width, width, rect.height - 2f * width), color);
		}
	}
}
