using UnityEngine;

namespace Kratyr.Companions
{
	internal static class ArtificerPalette
	{
		internal const string Title = "#ADCAE3", Text = "#ECEEEF";
		internal static readonly Color32 Slate = CompanionPalette.For(CompanionKind.Construct).Dark;
		private static readonly Color32 Steel = CompanionPalette.For(CompanionKind.Construct).Light;
		internal static readonly Color32 Ice = new Color32(173, 202, 227, 255);
		internal static readonly Color32 Silver = CompanionPalette.Primary;
		private static Sprite badge;

		internal static Sprite Badge()
		{
			if (badge) return badge;
			const int size = 64;
			var pixels = new Color32[size * size];
			for (int y = 0; y < size; y++)
			for (int x = 0; x < size; x++)
			{
				float dx = x + 0.5f - size / 2f, dy = y + 0.5f - size / 2f;
				float radius = Mathf.Sqrt(dx * dx + dy * dy);
				if (radius > 29f) continue;
				float angle = Mathf.Atan2(dy, dx);
				float gearEdge = Mathf.Cos(angle * 8f) > 0f ? 21f : 16f;
				float facet = Mathf.Abs(dx) + Mathf.Abs(dy);
				pixels[y * size + x] = radius > 26f ? Steel : radius > gearEdge ? Slate
					: facet < 9f ? Silver : radius < 11f ? Slate : Ice;
			}
			var texture = new Texture2D(size, size, TextureFormat.RGBA32, false) { name = "KC_Artificer_Badge" };
			texture.SetPixels32(pixels);
			texture.Apply(false, true);
			badge = Sprite.Create(texture, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f));
			return badge;
		}
	}
}
