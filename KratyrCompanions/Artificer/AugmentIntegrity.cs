using System.Globalization;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class AugmentIntegrity
	{
		internal const string ItemKey = "KC.Augment.Integrity";
		internal static string PartKey(ConstructPart part) => ItemKey + ".Part" + (int)part;
		internal static string ModuleKey(int slot) => ItemKey + ".Module" + slot;
		internal static int Read(ItemDrop.ItemData item, string key = ItemKey)
		{
			if (item == null || !item.m_customData.TryGetValue(key, out string value)) return 100;
			return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int amount)
				? Mathf.Clamp(amount, 0, 100) : 0;
		}

		internal static void Write(ItemDrop.ItemData item, int amount, string key = ItemKey)
		{
			amount = Mathf.Clamp(amount, 0, 100);
			if (amount == 100) item.m_customData.Remove(key);
			else item.m_customData[key] = amount.ToString(CultureInfo.InvariantCulture);
		}
	}
}
