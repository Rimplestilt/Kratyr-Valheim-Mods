using System;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace Kratyr.Taming
{
    internal static class EmbeddedArt
    {
        internal static Stream Resource(string name) =>
            typeof(EmbeddedArt).Assembly.GetManifestResourceStream("KratyrTaming." + name)
                ?? throw new InvalidDataException(name);

        internal static Texture2D Texture(string file, bool mipmaps, bool readable = false)
        {
            using var stream = Resource(file);
            using var reader = new BinaryReader(stream);
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, mipmaps, false)
                { name = file, wrapMode = TextureWrapMode.Clamp, filterMode = mipmaps ? FilterMode.Point : FilterMode.Bilinear };
            // Resolve the game's netstandard 2.1 overload only at registration (plugin targets net48).
            var decoder = Type.GetType("UnityEngine.ImageConversion, UnityEngine.ImageConversionModule")
                ?.GetMethod("LoadImage", new[] { typeof(Texture2D), typeof(byte[]), typeof(bool) });
            if (decoder?.Invoke(null, new object[] { texture, reader.ReadBytes((int)stream.Length), !readable }) is not true)
                throw new InvalidDataException(file);
            return texture;
        }

        internal static Mesh ReadMesh(BinaryReader reader, string name)
        {
            int count = reader.ReadUInt16();
            var indices = new int[reader.ReadUInt16()];
            var points = new Vector3[count];
            var normals = new Vector3[count];
            var uv = new Vector2[count];
            for (int i = 0; i < count; i++)
            {
                points[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                normals[i] = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
                uv[i] = new Vector2(reader.ReadSingle(), reader.ReadSingle());
            }
            for (int i = 0; i < indices.Length; i++) indices[i] = reader.ReadUInt16();
            var mesh = new Mesh { name = name, vertices = points, normals = normals, uv = uv, triangles = indices };
            mesh.RecalculateTangents();
            return mesh;
        }
    }

    internal static class TroughArt
    {
        private static readonly Mesh[] samples = new Mesh[8];
        private static Material material;
        private static Mesh body;
        private static Sprite icon;
        internal static bool IsWood(string name) =>
            string.Equals(name,"woodchest",StringComparison.OrdinalIgnoreCase) ||
            string.Equals(name,"woodchest (Instance)",StringComparison.OrdinalIgnoreCase);

        internal static void Attach(GameObject root, Material wood)
        {
            if (SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null) return;
            if (!material)
            {
                if (!wood || !wood.HasProperty("_MainTex"))
                    throw new InvalidDataException("Missing chest wood material.");
                using var reader = new BinaryReader(EmbeddedArt.Resource("Trough.meshes"));
                body = EmbeddedArt.ReadMesh(reader, "KT_TroughBody");
                for (int i = 1; i < samples.Length; i++)
                    samples[i] = EmbeddedArt.ReadMesh(reader, "KT_Feed_" + (TroughFoodDisplay.Kind)i);
                var image = EmbeddedArt.Texture("KT_Icon.png", false);
                icon = Sprite.Create(image, new Rect(0, 0, image.width, image.height), new Vector2(.5f, .5f));
                icon.name = "KT_FeedingTrough";
                var atlas = EmbeddedArt.Texture("KT_Atlas.png", true);
                material = new Material(wood) { name = "KT_TroughWood" };
                material.SetTexture("_MainTex", atlas);
                material.SetTextureOffset("_MainTex", Vector2.zero);
                material.SetTextureScale("_MainTex", Vector2.one);
                foreach (var prop in new[]{"_Color","_MetalColor"})
                    if (material.HasProperty(prop)) material.SetColor(prop,Color.white);
                foreach (var prop in new[]{"_BumpMap","_MetallicGlossMap"})
                    if (material.HasProperty(prop)) material.SetTexture(prop,null);
                foreach (var prop in new[]{"_Metallic","_MetalGloss","_MetallicAlphaGloss","_GlossMapScale","_RippleDistance"})
                    if (material.HasProperty(prop)) material.SetFloat(prop,0f);
                if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness",.1f);
                material.DisableKeyword("_NORMALMAP");
                material.DisableKeyword("_METALLICGLOSSMAP");
            }
            root.GetComponent<Piece>().m_icon = icon;
            var child = new GameObject("KT_TroughBody") { layer = root.layer };
            child.transform.SetParent(root.transform, false);
            child.transform.localScale = Vector3.one * FeedingTrough.ScaleFactor;
            child.AddComponent<MeshFilter>().sharedMesh = body;
            child.AddComponent<MeshRenderer>().sharedMaterial = material;
        }

        internal static TroughFoodDisplay Display(Transform pivot) =>
            material ? new TroughFoodDisplay(pivot, material, samples) : null;
    }
}
