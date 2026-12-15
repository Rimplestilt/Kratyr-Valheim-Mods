using UnityEngine;

namespace Kratyr.Companions
{
	internal static class SpriteSurface
	{
		// Sprite.rect is in the source image. The mesh UVs address the actual atlas,
		// including tightly packed and rotated sprites with non-readable textures.
		internal static void Render(Sprite sprite, RenderTexture surface, Material material)
		{
			var points=sprite.vertices;
			var uv=sprite.uv;
			var indices=sprite.triangles;
			if (points.Length==0 || indices.Length==0) return;
			Vector2 low=points[0], high=points[0];
			foreach (var point in points) { low=Vector2.Min(low,point); high=Vector2.Max(high,point); }
			float extent=Mathf.Max(high.x-low.x,high.y-low.y);
			if (extent<=0f) return;
			var center=(low+high)*.5f;
			var previous=RenderTexture.active;
			GL.PushMatrix();
			try
			{
				RenderTexture.active=surface;
				GL.Clear(false,true,Color.clear);
				GL.LoadOrtho();
				if (!material.SetPass(0)) return;
				GL.Begin(GL.TRIANGLES);
				GL.Color(Color.white);
				foreach (int i in indices)
				{
					var point=(points[i]-center)*(.96f/extent);
					GL.TexCoord2(uv[i].x,uv[i].y);
					GL.Vertex3(.5f+point.x,.5f+point.y,0f);
				}
				GL.End();
			}
			finally { GL.PopMatrix(); RenderTexture.active=previous; }
		}
	}
}
