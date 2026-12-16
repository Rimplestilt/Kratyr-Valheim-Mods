using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class ConstructAppearance
	{
		internal static Color KitGold => new Color32(250, 225, 160, 255);
		private const string FurRandomizer = "BalrondFurRandomizer.FurRandomizer";
		private static readonly int ColorId = Shader.PropertyToID("_Color"), BaseColorId = Shader.PropertyToID("_BaseColor");
		private static readonly string[] TextureSlots = { "_MainTex", "_BaseMap", "_EmissionMap" };
		private static readonly Dictionary<(Texture Source, bool Bright), Texture2D> grayTextures = new Dictionary<(Texture, bool), Texture2D>();
		private static Func<Character, Dictionary<string, int>> readModifiers;
		private static Func<Character, string, bool> removeModifier;
		private static bool cleanupWarned;

		internal static void ExcludeExternalColors(Harmony harmony)
		{
			var star = AccessTools.TypeByName("StarLevelSystem.modules.Colorization");
			if (star != null)
			{
				Guard(AccessTools.DeclaredMethod(star, "ApplyLevelVisual", new[] { typeof(Character) }), nameof(AllowCharacterColor));
				foreach (var method in star.GetMethods(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic))
				{
					var arguments = method.GetParameters();
					if (method.Name is "ApplyColorization" or "ApplyColorizationWithoutLevelEffects" && method.ReturnType == typeof(void)
						&& arguments.Length == 2 && arguments[0].ParameterType == typeof(GameObject))
						Guard(method, nameof(AllowObjectColor));
				}
			}
			var fur = AccessTools.TypeByName(FurRandomizer);
			if (fur != null && typeof(MonoBehaviour).IsAssignableFrom(fur))
				Guard(AccessTools.DeclaredMethod(fur, "Awake", Type.EmptyTypes), nameof(AllowFurColor));
			var elite = AccessTools.TypeByName("EliteCreaturesReborn.Patches.CharacterLifecyclePatch");
			if (elite != null)
			{
				Guard(AccessTools.DeclaredMethod(elite, "Postfix", new[] { typeof(Character) }), nameof(AllowCharacterColor));
				Guard(AccessTools.DeclaredMethod(elite, "Attach", new[] { typeof(Character) }), nameof(AllowCharacterColor));
				var look = elite.Assembly.GetType("EliteCreaturesReborn.Visuals.StarLook");
				if (look != null) Guard(AccessTools.DeclaredMethod(look, "Apply", new[] { typeof(Character), typeof(int) }), nameof(AllowCharacterColor));
			}
			var modifiers = AccessTools.TypeByName("StarLevelSystem.modules.Modifiers.CreatureModifiers");
			if (modifiers != null)
			{
				foreach (var method in modifiers.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
				{
					if (method.Name is not ("RunOnceModifierSetup" or "SetupModifiers" or "SetupRebuiltEntry" or "SetupCreatureVFX"
						or "AddCreatureModifier" or "TryRollEvolutionModifier")) continue;
					if (method.GetParameters().FirstOrDefault()?.ParameterType == typeof(Character)
						&& (method.ReturnType == typeof(void) || method.ReturnType == typeof(bool))) Guard(method, nameof(AllowCharacterColor));
				}
				var api = modifiers.Assembly.GetType("StarLevelSystem.API");
				var get = api?.GetMethod("GetCreaturesModifiers", new[] { typeof(Character) });
				var remove = api?.GetMethod("RemoveModifierFromTargetCreature", new[] { typeof(Character), typeof(string) });
				if (get?.ReturnType == typeof(Dictionary<string, int>) && remove?.ReturnType == typeof(bool))
				{
					readModifiers = AccessTools.MethodDelegate<Func<Character, Dictionary<string, int>>>(get);
					removeModifier = AccessTools.MethodDelegate<Func<Character, string, bool>>(remove);
				}
			}

			void Guard(System.Reflection.MethodInfo target, string patch)
			{
				if (target == null) return;
				try { harmony.Patch(target, prefix: new HarmonyMethod(typeof(ConstructAppearance), patch)); }
				catch (Exception error) { Plugin.Log.LogWarning($"Golem appearance guard skipped {target.DeclaringType?.Name}.{target.Name}. {error.Message}"); }
			}
		}

		private static bool AllowCharacterColor(Character __0) => !__0 || !__0.GetComponent<Construct>();
		private static bool AllowObjectColor(GameObject __0) => !__0 || !__0.GetComponentInParent<Construct>();
		private static bool AllowFurColor(MonoBehaviour __instance) => !__instance.GetComponentInParent<Construct>();

		internal static void RemoveInheritedModifiers(Character creature)
		{
			if (readModifiers == null || removeModifier == null) return;
			try
			{
				var found = readModifiers(creature);
				if (found == null || found.Count == 0) return;
				foreach (string name in found.Keys.ToArray()) removeModifier(creature, name);
			}
			catch (Exception error)
			{
				if (cleanupWarned) return;
				cleanupWarned = true;
				Plugin.Log.LogWarning($"Could not clear old StarLevelSystem golem modifiers. {error.Message}");
			}
		}

		internal static void PrepareConstruct(GameObject prefab)
		{
			foreach (var effects in prefab.GetComponentsInChildren<LevelEffects>(true)) UnityEngine.Object.DestroyImmediate(effects);
			var fur = AccessTools.TypeByName(FurRandomizer);
			if (fur != null)
				foreach (var behavior in prefab.GetComponentsInChildren(fur, true)) UnityEngine.Object.DestroyImmediate(behavior);
			MakeGrayscale(prefab);
		}

		internal static void Tint(Renderer[] renderers, ConstructMaterials materials)
		{
			string mix = materials.Legacy ? materials.Code : materials.Part(ConstructPart.Chassis);
			Color color = Color.clear;
			foreach (char value in mix)
			{
				uint rgb = ConstructMaterial.All[ConstructMaterial.Index(value)].Tint;
				color += (Color)new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255) / mix.Length;
			}
			var block = new MaterialPropertyBlock();
			foreach (var renderer in renderers)
			{
				if (!renderer || renderer is not (MeshRenderer or SkinnedMeshRenderer)) continue;
				renderer.GetPropertyBlock(block);
				block.SetColor(ColorId, color);
				block.SetColor(BaseColorId, color);
				renderer.SetPropertyBlock(block);
			}
		}

		internal static void MakeGrayscale(GameObject prefab, bool bright = false, Color? tint = null)
		{
			if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
			var materials = new Dictionary<Material, Material>();
			try
			{
				foreach (var renderer in prefab.GetComponentsInChildren<Renderer>(true))
				{
					if (renderer is not (MeshRenderer or SkinnedMeshRenderer)) continue;
					var slots = renderer.sharedMaterials;
					for (int i = 0; i < slots.Length; i++)
					{
						var original = slots[i];
						if (!original) continue;
						if (!materials.TryGetValue(original, out var neutral))
						{
							neutral = new Material(original);
							materials.Add(original, neutral);
							foreach (string slot in TextureSlots)
								if (neutral.HasProperty(slot) && neutral.GetTexture(slot) is Texture2D texture && texture)
									neutral.SetTexture(slot, Grayscale(texture, bright && slot != "_EmissionMap"));
							foreach (string slot in new[] { "_Color", "_BaseColor", "_EmissionColor" })
								if (neutral.HasProperty(slot))
								{
									Color current = neutral.GetColor(slot);
									float gray = bright && slot != "_EmissionColor" ? 1f : current.grayscale;
									neutral.SetColor(slot, new Color(gray, gray, gray, current.a) * (tint ?? Color.white));
								}
							foreach (string slot in new[] { "_Hue", "_Saturation", "_Value" })
								if (neutral.HasProperty(slot)) neutral.SetFloat(slot, 0f);
						}
						slots[i] = neutral;
					}
					renderer.sharedMaterials = slots;
				}
			}
			catch (Exception error)
			{
				Plugin.Log.LogWarning($"Could not neutralize materials for {prefab.name}. {error.Message}");
			}
		}

		internal static Sprite GrayscaleIcon(Sprite source, bool bright = false, bool solidWhite = false, Color? tint = null)
		{
			if (!source || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return null;
			try
			{
				// Packed sprites can be rotated or tightly cropped. Render their atlas mesh once.
				if (source.packed) return PackedIcon(source, bright, solidWhite, tint);
				var rect = source.textureRect;
				var texture = Grayscale(source.texture, bright: bright, crop: rect, tint: tint, solidWhite: solidWhite);
				var bounds = source.rect;
				var pivot = new Vector2(source.pivot.x / bounds.width, source.pivot.y / bounds.height);
				return Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), pivot, source.pixelsPerUnit);
			}
			catch (Exception error)
			{
				Plugin.Log.LogDebug($"Could not convert golem icon to grayscale. {error.Message}");
				return null;
			}
		}

		private static void Neutralize(Texture2D copy, bool bright, bool solidWhite, Color? tint)
		{
			var pixels = copy.GetPixels32();
			for (int i = 0; i < pixels.Length; i++)
			{
				var pixel = pixels[i];
				byte y = (byte)((54 * pixel.r + 183 * pixel.g + 19 * pixel.b + 128) >> 8);
				if (bright) y = (byte)(205 + y * 50 / 255);
				pixels[i] = solidWhite ? new Color32(255,255,255,pixel.a) : (Color32)((Color)new Color32(y,y,y,pixel.a) * (tint ?? Color.white));
			}
			copy.SetPixels32(pixels);
			copy.Apply(true, true);
		}

		private static Sprite PackedIcon(Sprite source, bool bright, bool solidWhite, Color? tint)
		{
			const int size = 128;
			var surface = RenderTexture.GetTemporary(size, size, 0, RenderTextureFormat.ARGB32);
			var previous = RenderTexture.active;
			Material material = null;
			Texture2D texture = null;
			try
			{
				material = new Material(Canvas.GetDefaultCanvasMaterial()) { mainTexture = source.texture };
				SpriteSurface.Render(source, surface, material);
				RenderTexture.active = surface;
				texture = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
				texture.ReadPixels(new Rect(0, 0, size, size), 0, 0, false);
				Neutralize(texture, bright, solidWhite, tint);
				return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(.5f, .5f), source.pixelsPerUnit);
			}
			catch
			{
				if (texture) UnityEngine.Object.Destroy(texture);
				throw;
			}
			finally
			{
				RenderTexture.active = previous;
				RenderTexture.ReleaseTemporary(surface);
				if (material) UnityEngine.Object.Destroy(material);
			}
		}

		private static Texture2D Grayscale(Texture2D source, bool bright = false, Rect? crop = null, Color? tint = null, bool solidWhite = false)
		{
			var key = ((Texture)source, bright);
			if (!crop.HasValue && grayTextures.TryGetValue(key, out var cached) && cached) return cached;
			var rect = crop ?? new Rect(0, 0, source.width, source.height);
			float scale = Mathf.Min(1f, 512f / Mathf.Max(rect.width, rect.height));
			int width = Mathf.Max(1, Mathf.RoundToInt(rect.width * scale)), height = Mathf.Max(1, Mathf.RoundToInt(rect.height * scale));
			var previous = RenderTexture.active;
			var surface = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
			Texture2D copy = null;
			try
			{
				if (crop.HasValue)
					Graphics.Blit(source, surface, new Vector2(rect.width / source.width, rect.height / source.height),
						new Vector2(rect.x / source.width, rect.y / source.height));
				else Graphics.Blit(source, surface);
				RenderTexture.active = surface;
				copy = new Texture2D(width, height, TextureFormat.RGBA32, true) { name = source.name + (bright ? " (Kratyr ivory)" : " (Kratyr grayscale)"),
					filterMode = source.filterMode, wrapModeU = source.wrapModeU, wrapModeV = source.wrapModeV, anisoLevel = source.anisoLevel };
				copy.ReadPixels(new Rect(0f, 0f, width, height), 0, 0, false);
				Neutralize(copy, bright, solidWhite, tint);
				if (!crop.HasValue) grayTextures[key] = copy;
				return copy;
			}
			catch
			{
				if (copy) UnityEngine.Object.Destroy(copy);
				throw;
			}
			finally
			{
				RenderTexture.active = previous;
				RenderTexture.ReleaseTemporary(surface);
			}
		}
	}
}
