using System;

namespace KratyrTweaks.Features
{
	internal static class ContainerReachRules
	{
		// Both distances are measured between transform origins, like UpdateContainer.
		internal static float Limit(float original, float atClick)
			=> atClick > 0f && !float.IsInfinity(atClick) ? Math.Max(original, atClick + 0.25f) : original;
	}
}
