using UnityEngine;

namespace Kratyr.Companions
{
	internal readonly struct CompanionPalette
	{
		internal readonly Color32 Light, Medium, Dark, Inactive;
		private CompanionPalette(Color32 light, Color32 medium, Color32 dark, Color32 inactive)
		{ Light = light; Medium = medium; Dark = dark; Inactive = inactive; }

		internal static readonly Color32 Primary=Hex(0xF1E6CD), Secondary=Hex(0xBDB5A5), Highlight=Hex(0xCCB17C),
			Hover=Hex(0x5B5448), Divider=Hex(0x504A3F);
		internal static readonly CompanionPalette Menu=new(Hex(0x655B49),Hex(0x49443B),Hex(0x292722),Hex(0x332F29));
		// Player cards have light surfaces. The radial HUD and command menus retain their dark-surface palette.
		internal static readonly CompanionPalette LeadershipCards=new(Hex(0xB69957),Hex(0xF0EADB),Hex(0xBEB39B),Hex(0xBEB39B));
		internal static readonly Color32 LeadershipTab=Hex(0xE1D6BE), LeadershipSelected=Hex(0xD3B06A),
			LeadershipInk=Hex(0x5A4822), LeadershipMuted=Hex(0x7A6540), LeadershipHeading=Hex(0x8C6E2E), GoldAction=Hex(0x8C713B),
			GoldInk=Hex(0xFFF5DF), DisabledAction=Hex(0xD4CCBB);
		internal static readonly CompanionPalette Leadership=new(Hex(0xD3B06A),Hex(0x5A5141),Hex(0x4A4336),Hex(0x4A4336));
		private static readonly CompanionPalette Summoner=Class(0x3C304D,0x9874C2), Beastmaster=Class(0x2C4332,0x75A277),
			Warden=Class(0x50312B,0xBC7060), Artificer=Class(0x2E4056,0x719AC4);
		private static Color32 Hex(int rgb)=>new((byte)(rgb>>16),(byte)(rgb>>8),(byte)rgb,255);
		private static CompanionPalette Class(int background,int accent)
		{
			Color32 dark=Hex(background),light=Hex(accent);
			return new CompanionPalette(light,Color32.Lerp(dark,light,.32f),dark,Color32.Lerp(dark,Menu.Inactive,.45f));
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
