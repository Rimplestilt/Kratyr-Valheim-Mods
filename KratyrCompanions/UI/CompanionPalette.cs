using UnityEngine;

namespace Kratyr.Companions
{
	internal readonly struct CompanionPalette
	{
		internal readonly Color32 Light, Medium, Dark, Inactive, Normal, Selected;
		internal Color32 HoverSurface => Color32.Lerp(Normal,Selected,.46f);
		internal Color32 Ink(bool selected=false) => Normal.Equals(LeadershipTab) ? LeadershipInk : selected ? SelectedInk : Primary;
		internal static readonly Color32 SelectedInk=Hex(0xFFF0D3);
		internal static readonly Color32 InnatePositive=Hex(0xADFAC1), InnateNegative=Hex(0xFFB9B7);
		private CompanionPalette(Color32 light, Color32 medium, Color32 dark, Color32 inactive, int normal,int selected)
		{ Light = light; Medium = medium; Dark = dark; Inactive = inactive; Normal=Hex(normal); Selected=Hex(selected); }

		internal static readonly Color32 Primary=Hex(0xF1E6CD), Secondary=Hex(0xBDB5A5), Highlight=Hex(0xCCB17C),
			Divider=Hex(0x504A3F);
		internal static readonly CompanionPalette Menu=new(Hex(0x766A54),Hex(0x423D35),Hex(0x292722),Hex(0x332F29),0x423D35,0x766A54);
		// Keep card backgrounds independent of interactive surfaces.
		internal static readonly CompanionPalette LeadershipCards=new(Hex(0xB69957),Hex(0xE2DCCD),Hex(0xBEB39B),Hex(0xBEB39B),0xB9A783,0xF1E6CA);
		internal static readonly Color32 LeadershipTab=LeadershipCards.Normal, LeadershipSelected=LeadershipCards.Selected,
			LeadershipInk=Hex(0x392C13), LeadershipMuted=Hex(0x7A6540), LeadershipHeading=Hex(0x8C6E2E), GoldAction=Hex(0x8C713B),
			GoldInk=Hex(0xFFF5DF), DisabledAction=Hex(0xD4CCBB);
		internal static readonly CompanionPalette Leadership=new(Hex(0xD3B06A),Hex(0x5A5141),Hex(0x4A4336),Hex(0x4A4336),0xB9A783,0xF1E6CA);
		private static readonly CompanionPalette Summoner=Class(0x3C304D,0x9874C2,0x46355A,0x765E91), Beastmaster=Class(0x2C4332,0x75A277,0x344A37,0x5B7559),
			Warden=Class(0x50312B,0xBC7060,0x5C352C,0x925E4D), Artificer=Class(0x2E4056,0x719AC4,0x344760,0x586D87);
		private static Color32 Hex(int rgb)=>new((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,255);
		private static CompanionPalette Class(int background,int accent,int normal,int selected)
		{
			Color32 dark=Hex(background),light=Hex(accent);
			return new CompanionPalette(light,Color32.Lerp(dark,light,.32f),dark,Color32.Lerp(dark,Menu.Inactive,.45f),normal,selected);
		}

		internal static CompanionPalette For(CompanionKind kind) => kind switch
		{
			CompanionKind.Summon => Summoner,
			CompanionKind.Beast => Beastmaster,
			CompanionKind.Construct => Artificer,
			_ => Warden
		};
		internal static CompanionPalette For(CompanionAbility ability) => CompanionAbilities.IsLeadership(ability)
			? Leadership : For(CompanionAbilities.Kind(ability));
		private static readonly Color FullHealth = new Color32(112, 218, 103, 255);
		private static readonly Color MidHealth = new Color32(226, 181, 79, 255);
		private static readonly Color LowHealth = new Color32(237, 89, 79, 255);
		internal static Color PositiveFill(float fraction) => Color.Lerp(MidHealth, FullHealth, fraction);
		internal static Color HealthFill(float fraction) => fraction < .5f
			? Color.Lerp(LowHealth, MidHealth, fraction * 2f) : PositiveFill((fraction - .5f) * 2f);

		internal static Color Text(bool enabled)=>enabled ? Primary : Secondary;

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
