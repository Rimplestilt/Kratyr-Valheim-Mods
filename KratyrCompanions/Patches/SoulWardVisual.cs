using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace Kratyr.Companions
{
	internal static class SoulWardVisual
	{
		private static readonly Dictionary<Character, GameObject> active = new Dictionary<Character, GameObject>();
		private static Material material;
		private static bool triedMaterial;

		internal static void Install(Harmony harmony)
		{
			var visual = new HarmonyMethod(typeof(SoulWardVisual), nameof(UpdateVisual));
			var tick = AccessTools.DeclaredMethod(typeof(Character), "CustomFixedUpdate", new[] { typeof(float) });
			// Humanoid calls the Character base tick. Only its outer postfix should update the shell.
			if (tick != null) harmony.Patch(tick, postfix: new HarmonyMethod(typeof(SoulWardVisual), nameof(CharacterVisual)));
			var humanoid = AccessTools.DeclaredMethod(typeof(Humanoid), "CustomFixedUpdate", new[] { typeof(float) });
			if (humanoid != null) harmony.Patch(humanoid, postfix: visual);
			var destroy = AccessTools.DeclaredMethod(typeof(Character), "OnDestroy", System.Type.EmptyTypes);
			if (destroy != null) harmony.Patch(destroy, postfix: new HarmonyMethod(typeof(SoulWardVisual), nameof(RemoveVisual)));
		}

		internal static void Dispose()
		{
			foreach (var visual in active)
				if (visual.Value) Object.Destroy(visual.Value);
			active.Clear();
			if (material) Object.Destroy(material);
			material = null;
			triedMaterial = false;
		}

		private static void RemoveVisual(Character __instance)
		{
			if (!active.TryGetValue(__instance, out var shell)) return;
			if (shell) Object.Destroy(shell);
			active.Remove(__instance);
		}

		private static void CharacterVisual(Character __instance)
		{
			if (!(__instance is Humanoid)) UpdateVisual(__instance);
		}

		private static void UpdateVisual(Character __instance)
		{
			if (!Plugin.Active || __instance.IsPlayer()) return;
			bool visible = __instance.IsTamed() && !__instance.IsDead() && SummonActions.WardVisible(GameAccess.Data(__instance));
			if (active.TryGetValue(__instance, out var existing))
			{
				if (visible && existing) return;
				if (existing) Object.Destroy(existing);
				active.Remove(__instance);
			}
			if (!visible) return;
			if (!triedMaterial)
			{
				triedMaterial = true;
				var shader = Shader.Find("Sprites/Default");
				if (shader) material = new Material(shader);
			}
			if (!material) return;

			var shell = new GameObject("Kratyr Soul Ward");
			shell.transform.SetParent(__instance.transform, worldPositionStays: false);
			float radius = Mathf.Max(0.55f, Mathf.Max(__instance.GetRadius() + 0.25f, __instance.GetHeight() * 0.58f));
			shell.transform.position = __instance.GetCenterPoint();
			active.Add(__instance, shell);
			AddRing(shell.transform, radius, Quaternion.Euler(18f, 0f, 15f));
			AddRing(shell.transform, radius, Quaternion.Euler(84f, 0f, 45f));
			AddRing(shell.transform, radius, Quaternion.Euler(155f, 0f, 62f));
		}

		private static void AddRing(Transform parent, float radius, Quaternion angle)
		{
			var ring = new GameObject("Ward ring");
			ring.transform.SetParent(parent, worldPositionStays: false);
			var line = ring.AddComponent<LineRenderer>();
			line.sharedMaterial = material;
			line.loop = true;
			line.shadowCastingMode = ShadowCastingMode.Off;
			line.receiveShadows = false;
			line.startColor = line.endColor = new Color32(178, 113, 255, 174);
			line.startWidth = line.endWidth = Mathf.Clamp(radius * 0.04f, 0.026f, 0.10f);
			const int segments = 32;
			line.positionCount = segments;
			var points = new Vector3[segments];
			for (int i = 0; i < segments; i++)
			{
				float phase = i * (2f * Mathf.PI / segments);
				points[i] = angle * new Vector3(Mathf.Cos(phase), 0f, Mathf.Sin(phase)) * radius;
			}
			// Put metre-sized rings in local space so they move and turn with the summon.
			line.useWorldSpace = false;
			var scale = parent.lossyScale;
			ring.transform.localScale = new Vector3(Inverse(scale.x), Inverse(scale.y), Inverse(scale.z));
			line.SetPositions(points);

			float Inverse(float value) => Mathf.Abs(value) > 0.001f ? 1f / value : 1f;
		}
	}
}
