using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace Kratyr.Taming
{
	// Client visual only. Call from the existing container refresh and destruction paths.
	internal sealed class TroughFoodDisplay : IDisposable
	{
		internal enum Kind : byte { Empty, Meat, RedBerry, BlueBerry, Root, Fish, Mushroom, Mixed }

		private readonly byte[] cells = new byte[8];
		private readonly System.Collections.Generic.Dictionary<GameObject,Kind> categories = new();

		internal static Kind Category(string prefab) => prefab switch
		{
			"RawMeat" or "NeckTail" or "DeerMeat" or "WolfMeat" or "LoxMeat" or "ChickenMeat" or "HareMeat"
				or "CookedMeat" or "NeckTailGrilled" or "CookedDeerMeat" or "WolfMeatCooked" or "LoxMeatCooked" or "Sausages" => Kind.Meat,
			"Raspberry" => Kind.RedBerry,
			"Blueberries" => Kind.BlueBerry,
			"Carrot" or "Turnip" or "Onion" => Kind.Root,
			"FishRaw" or "FishCooked" => Kind.Fish,
			"Mushroom" or "MushroomYellow" or "MushroomBlue" or "MushroomMagecap" or "MushroomJotunPuffs" => Kind.Mushroom,
			_ => Kind.Mixed
		};

		// Lite piles have different local origins. Place the scaled bottom on the floor.
		internal static float PileY(float bottom, float scale) => .19f - bottom * scale;

		internal void Show(Inventory inventory)
		{
			Array.Clear(cells, 0, cells.Length);
			foreach (var item in inventory.GetAllItems())
			{
				var slot = item.m_gridPos;
				if ((uint)slot.x >= FeedingTrough.Columns || (uint)slot.y >= FeedingTrough.Rows || item.m_shared == null) continue;
				var prefab = item.m_dropPrefab;
				Kind kind = Kind.Mixed;
				if (prefab && !categories.TryGetValue(prefab, out kind))
					categories[prefab] = kind = Category(prefab.name);
				cells[slot.x + FeedingTrough.Columns * slot.y] = Encode(kind, item.m_stack, item.m_shared.m_maxStackSize);
			}
			Refresh(cells);
		}

		private readonly Mesh[] sources;
		private readonly Mesh combined;
		private readonly MeshRenderer renderer;
		private readonly CombineInstance[] parts = new CombineInstance[8];
		private ulong previous = ulong.MaxValue;

		// Index 0 unused. Supply shared, readable Y-up meshes in Kind order.
		internal TroughFoodDisplay(Transform pivot, Material atlas, Mesh[] meshes)
		{
			if (!pivot || !atlas || meshes == null || meshes.Length != 8)
				throw new ArgumentException("Missing pivot, atlas or seven sample meshes.");
			for (int i = 1; i <= 7; i++)
			{
				if (!meshes[i] || !meshes[i].isReadable || meshes[i].bounds.size.y <= 0f)
					throw new ArgumentException("Invalid food sample at index " + i);
			}
			sources = meshes;
			var child = new GameObject("KT_FoodDisplay");
			child.layer = pivot.gameObject.layer;
			child.transform.SetParent(pivot, false);
			combined = new Mesh { name = "KT_VisibleFeed" };
			child.transform.localScale = Vector3.one * FeedingTrough.ScaleFactor;
			child.AddComponent<MeshFilter>().sharedMesh = combined;
			renderer = child.AddComponent<MeshRenderer>();
			renderer.sharedMaterial = atlas;
			renderer.shadowCastingMode = ShadowCastingMode.Off;
			renderer.enabled = false;
		}

		// One byte per inventory cell. Zero means empty. Pass a reused byte[8].
		internal static byte Encode(Kind kind, int count, int maximum)
		{
			if (count <= 0 || maximum <= 0 || kind == Kind.Empty)
				return 0;
			float ratio = count / (float)maximum;
			int tier = ratio <= .25f ? 0 : ratio <= .5f ? 1 : ratio <= .75f ? 2 : 3;
			return (byte)(((int)kind << 2) | tier);
		}

		internal void Refresh(byte[] cells)
		{
			if (cells == null || cells.Length != 8)
				throw new ArgumentException("Expected eight inventory cells.");
			ulong key = 0;
			for (int i = 0; i < 8; i++)
			{
				if (cells[i] > 31 || (cells[i] > 0 && cells[i] < 4))
					throw new ArgumentException("Invalid cell code.");
				key |= (ulong)cells[i] << (8 * i);
			}
			if (previous == key)
				return;
			if (key == 0)
			{
				renderer.enabled = false;
				combined.Clear();
				previous = key;
				return;
			}
			int used = 0;
			for (int i = 0; i < 8; i++)
			{
				int code = cells[i];
				if (code == 0)
					continue;
				Mesh sample = sources[code >> 2];
				int tier = code & 3;
				float width = .55f + .15f * tier;
				float height = .125f + .08f * tier;
				var bounds = sample.bounds;
				Vector3 scale = new Vector3(width, height / bounds.size.y, width);
				Vector3 pos = new Vector3(((i % 4) - 1.5f) * .446f, PileY(bounds.min.y,scale.y), (.5f - i / 4) * .344f);
				parts[used++] = new CombineInstance {
					mesh = sample, subMeshIndex = 0,
					transform = Matrix4x4.TRS(pos, Quaternion.identity, scale)
				};
			}
			// Reuse exact-length shared scratch buffers, only on main-thread changes.
			var batch = batches[used];
			Array.Copy(parts, batch, used);
			combined.Clear();
			combined.CombineMeshes(batch, true, true, false);
			combined.RecalculateBounds();
			renderer.enabled = true;
			previous = key;
		}

		private static readonly CombineInstance[][] batches = CreateBatches();
		private static CombineInstance[][] CreateBatches()
		{
			var result = new CombineInstance[9][];
			for (int i = 1; i <= 8; i++)
				result[i] = new CombineInstance[i];
			return result;
		}

		public void Dispose()
		{
			if (renderer)
				UnityEngine.Object.Destroy(renderer.gameObject);
			if (combined)
				UnityEngine.Object.Destroy(combined);
		}
	}
}
