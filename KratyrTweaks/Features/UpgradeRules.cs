using System;

namespace KratyrTweaks.Features
{
	internal static class UpgradeRules
	{
		internal static float Reach(float original, float minimum) => Math.Max(original, minimum);
		internal static float Gap(float original, float percent) => original * (percent / 100f);
	}
}
