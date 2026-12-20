using System;

namespace Kratyr.Companions
{
    // Use the game's item serializer so third-party custom data and crafter identity travel with the part.
    internal static class GolemComponentSnapshot
    {
        internal static string Key(ConstructPart part) => "KC.Golem.Item." + (int)part;
        internal static string Module(int slot) => "KC.Golem.ModuleItem." + slot;
        internal static string Capture(ItemDrop.ItemData item)
        {
            if (item == null) return "";
            var inventory = new Inventory("Component",null,1,1);
            var copy = item.Clone();
            copy.m_stack = 1;
            copy.m_gridPos = new Vector2i(0,0);
            inventory.GetAllItems().Add(copy);
            var packet = new ZPackage();
            inventory.Save(packet);
            return Convert.ToBase64String(packet.GetArray());
        }
        internal static ItemDrop.ItemData Read(string snapshot)
        {
            if (string.IsNullOrEmpty(snapshot)) return null;
            var inventory = new Inventory("Component",null,1,1);
            try { inventory.Load(new ZPackage(Convert.FromBase64String(snapshot))); }
            catch (Exception ex) { Plugin.ReportFault("Golem component snapshot",ex); return null; }
            return inventory.GetItemAt(0,0);
        }
        internal static void Restore(string snapshot, ref ItemDrop.ItemData item)
        {
            if (item == null) return;
            var copy = Read(snapshot);
            if (copy == null || copy.m_dropPrefab != item.m_dropPrefab) return;
            // These values can change during service. The reconstructed item contains the current values.
            foreach (string key in new[]{"KC_Construct.PartCondition",AugmentIntegrity.ItemKey,GolemAugments.Key})
                copy.m_customData.Remove(key);
            foreach (var field in item.m_customData) copy.m_customData[field.Key] = field.Value;
            item = copy;
        }
    }
}
