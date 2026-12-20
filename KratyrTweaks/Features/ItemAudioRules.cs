namespace KratyrTweaks.Features
{
	internal static class ItemAudioRules
	{
		internal static string Destination(bool native, string mixer, string group, bool effect)
		{
			if (native) return null;
			if (group == null) return effect ? "SFX" : null;
			if (mixer != "MasterMixer") return null;
			return group == "SFX" || group == "SFX_LARGE" || group == "GUI" ? group : null;
		}
	}
}
