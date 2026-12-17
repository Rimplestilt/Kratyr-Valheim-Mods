using System;
using System.IO;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Taming
{
    // The only live inventory is on the animal's owning peer. The inactive Container
    // is an InventoryGui adapter, never a world prefab or a second network view.
    internal static class CreatureCargo
    {
        internal const string Packed="KT.CargoItems.v2", Count="KT.CargoCount.v2", Height="KT.CargoHeight.v2";
        private static readonly int Key=Packed.GetStableHashCode();
        private static readonly AccessTools.FieldRef<Container,Inventory> Items=AccessTools.FieldRefAccess<Container,Inventory>("m_inventory");
        private static readonly AccessTools.FieldRef<Container,ZNetView> View=AccessTools.FieldRefAccess<Container,ZNetView>("m_nview");
        private static readonly AccessTools.FieldRef<InventoryGui,Container> Current=AccessTools.FieldRefAccess<InventoryGui,Container>("m_currentContainer");
        private static GroundMount active,book;
        internal static void BeginBook(GroundMount m) => book=m;
        internal static void CancelBook(GroundMount m)
        {
            if (book==null) return;
            if (active!=null && active==book) Close();
            book=null;
        }
        internal static Inventory ForBook(Character body)
        {
            Tick();
            return active!=null && active==book && active.Body==body ? inventory : null;
        }
        private static Container proxy;
        private static Inventory inventory;
        private static long revision;
        internal static bool Busy(ZDO d) => d!=null && active!=null && active.Data==d;
        internal static byte[] Bytes(ZDO d) => d.GetByteArray(Key);
        internal static int Rows(ZDO d) => MountCargo.SavedRows(d.GetInt(Height,0)>0 ? d.GetInt(Height) : RidingItems.Rows(d.GetString(GroundMount.Bags)));
        internal static int StackCount(byte[] bytes)
        {
            if (bytes==null || bytes.Length==0) return 0;
            var pack=new ZPackage(bytes);
            return pack.ReadInt()>=108 ? pack.ReadUShort() : pack.ReadInt();
        }
        internal static Inventory Decode(byte[] bytes,int rows)
        {
            var inv=new Inventory("Saddlebags",null,MountCargo.Columns,rows);
            if (bytes==null || bytes.Length==0) return inv;
            var pack=new ZPackage(bytes);
            inv.Load(pack);
            if (pack.GetPos()!=pack.Size() || inv.NrOfItems()!=StackCount(bytes))
                throw new InvalidDataException("Missing items or unreadable saddlebag data. Original contents retained.");
            return inv;
        }
        internal static void Save(ZDO d,Inventory inv)
        {
            var pack=new ZPackage();
            inv.Save(pack);
            d.Set(Key,pack.GetArray());
            d.Set(Count,inv.NrOfItems());
            d.Set(Height,inv.GetHeight());
            CargoMass.Store(d,"inline",inv.GetTotalWeight());
        }
        internal static void Clear(ZDO d)
        {
            d.Set(Key,Array.Empty<byte>());
            d.Set(Count,0);
            d.Set(Height,0);
            CargoMass.Store(d,"inline",0);
        }
        private static void Changed()
        {
            if (active?.Data is ZDO d && d.IsOwner() && d.GetLong(GroundMount.EquipmentRevision)==revision)
                Save(d,inventory);
        }
        internal static void Show(GroundMount m)
        {
            var d=m.Data;
            if (active!=null || !InventoryGui.instance || !d.IsOwner() || !m.CargoAllowed(Player.m_localPlayer)) return;
            if (!PrivateArea.CheckAccess(m.Body.transform.position,0,true,false)) return;
            try
            {
                Cancel();
                inventory=Decode(Bytes(d),Rows(d));
                revision=d.GetLong(GroundMount.EquipmentRevision);
                active=m;
                inventory.m_onChanged+=Changed;
                if (book==m) return;
                var go=new GameObject("Kratyr fitted saddlebags");
                go.SetActive(false);
                proxy=go.AddComponent<Container>();
                proxy.m_name="Saddlebags";
                proxy.m_width=inventory.GetWidth();
                proxy.m_height=inventory.GetHeight();
                Items(proxy)=inventory;
                View(proxy)=m.View;
                go.transform.position=Player.m_localPlayer.transform.position;
                InventoryGui.instance.Show(proxy,1);
            }
            catch(Exception e) { Close(); MountRuntime.Message("Cannot open saddlebags. Original items retained."); Plugin.Log.LogWarning(e.Message); }
        }
        internal static void Tick()
        {
            if (active==null) return;
            var d=active.Data;
            if (active!=book && (!proxy || !InventoryGui.instance || Current(InventoryGui.instance)!=proxy) ||
                d==null || !d.IsOwner() || d.GetLong(GroundMount.EquipmentRevision)!=revision ||
                !active.CargoAllowed(Player.m_localPlayer)) Close();
        }
        internal static void Close()
        {
            if (inventory!=null) inventory.m_onChanged-=Changed;
            if (proxy)
            {
                if (InventoryGui.instance && Current(InventoryGui.instance)==proxy) InventoryGui.instance.Hide();
                UnityEngine.Object.Destroy(proxy.gameObject);
            }
            book=active=null; inventory=null; proxy=null;
        }
        [HarmonyPatch(typeof(InventoryGui),"UpdateContainer",typeof(Player))]
        internal static class Range
        {
            static void Prefix(InventoryGui __instance,Player __0)
            {
                if (proxy && Current(__instance)==proxy && __0)
                {
                    Tick();
                    if (proxy) proxy.transform.position=__0.transform.position;
                }
            }
        }
        [HarmonyPatch(typeof(Container),nameof(Container.SetInUse),typeof(bool))]
        internal static class Use
        {
            static bool Prefix(Container __instance,bool __0,ref bool ___m_inUse)
            {
                if (!proxy || __instance!=proxy) return true;
                ___m_inUse=__0;
                return false;
            }
        }
        [HarmonyPatch(typeof(Container),"StackAll")]
        internal static class Stack
        {
            static bool Prefix(Container __instance) => !proxy || __instance!=proxy;
        }

        private static ZDO warned;
        private static byte[] snapshot;
        private static long warnedRevision;
        private static float until;
        internal static bool Same(byte[] a,byte[] b)
        {
            if (ReferenceEquals(a,b)) return true;
            if (a==null || b==null || a.Length!=b.Length) return false;
            for (int i=0;i<a.Length;i++) if (a[i]!=b[i]) return false;
            return true;
        }
        internal static bool Confirmed(bool sameMount,bool sameContents,bool sameGear,float remaining) =>
            sameMount && sameContents && sameGear && remaining>0;
        internal static void Cancel() { warned=null; snapshot=null; }
        internal static string EmptyBook(GroundMount mount)
        {
            var inv=ForBook(mount.Body);
            if (inv==null || active!=mount || !mount.Data.IsOwner()) return "Open the bags first.";
            if (inv.NrOfItems()==0) return "Bags are already empty.";
            Cancel();
            return DropStacks(mount.Data,inv,mount.Body.transform.position) ?? "Contents dropped at the mount's feet.";
        }

        private static string DropStacks(ZDO d,Inventory inv,Vector3 point)
        {
            var list=inv.GetAllItems();
                for(int i=list.Count-1;i>=0;i--)
                {
                    var item=list[i];
                    if (!item.m_dropPrefab || !ItemDrop.DropItem(item.Clone(),item.m_stack,point+Vector3.up*.6f+new Vector3((i%4-1.5f)*.25f,0,(i/4-2)*.25f),Quaternion.identity))
                        return "Could not drop an item. Remaining items are still in the bags.";
                    inv.RemoveItem(item);
                    if (inv!=inventory) Save(d,inv);
                }
                return null;
        }

        internal static string Spill(ZDO d,Vector3 point,bool death)
        {
            if (Busy(d))
            {
                if (!death) return "Close the saddlebags first.";
                Close();
            }
            var bytes=Bytes(d);
            if (bytes==null || bytes.Length==0) return null;
            try
            {
                var inv=Decode(bytes,Rows(d));
                int count=inv.NrOfItems();
                if (count==0) return null;
                if (!death && !Confirmed(warned==d,Same(snapshot,bytes),warnedRevision==d.GetLong(GroundMount.EquipmentRevision),until-Time.unscaledTime))
                {
                    warned=d; snapshot=bytes; warnedRevision=d.GetLong(GroundMount.EquipmentRevision); until=Time.unscaledTime+12;
                    return $"Remove again within 12s to drop {count} item stack(s) on the ground.";
                }
                Cancel();
                return DropStacks(d,inv,point);
            }
            catch(Exception e) { Plugin.Log.LogWarning("Cargo retained: "+e.Message); return "Check saddlebag contents before removing."; }
        }
    }
}
