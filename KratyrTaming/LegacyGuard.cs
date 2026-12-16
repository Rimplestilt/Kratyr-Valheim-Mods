namespace Kratyr.Taming
{
	// Read-only holds. A missing provider is never evidence of completed recovery.
	internal static class LegacyGuard
	{
		internal static readonly int EquippedSaddleItem = "zf_equipped_saddle_item_v1".GetStableHashCode();
		internal static readonly int EquippedSaddlePrefab = "zf_equipped_saddle_prefab_v1".GetStableHashCode();
		internal static readonly int MountPackHeight = "zf_mount_pack_height_v1".GetStableHashCode();
		internal static readonly int MountPackItem2 = "zf_mount_pack_item2_v1".GetStableHashCode();
		internal static readonly int MountPackItem = "zf_mount_pack_item_v1".GetStableHashCode();
		internal static readonly int MountPackItems2 = "zf_mount_pack_items2_v1".GetStableHashCode();
		internal static readonly int MountPackItems = "zf_mount_pack_items_v1".GetStableHashCode();
		internal static readonly int MountPackPairs = "zf_mount_pack_pairs_v1".GetStableHashCode();
		internal static readonly int MountPackWidth = "zf_mount_pack_width_v1".GetStableHashCode();
		internal static readonly int MountPacks = "zf_mount_packs_v1".GetStableHashCode();
		internal static readonly int PregnancySigned = "zf_pregnancy_signed_v1".GetStableHashCode();
		internal static readonly int PregnancyStart = "zf_pregnancy_start_v1".GetStableHashCode();
		internal static readonly int RiderPreset = "zf_rider_preset_v2".GetStableHashCode();
		internal static readonly int Sex = "zf_sex_v1".GetStableHashCode();

		internal static bool Pending(long start,bool signed) => start>=0 || signed;
		internal static bool Pregnancy(ZDO d) => Pending(d.GetLong(PregnancyStart,-1),d.GetBool(PregnancySigned));

		internal static bool Gear(ZDO d) =>
			d.GetString(EquippedSaddlePrefab).Length!=0 ||
			d.GetString(EquippedSaddleItem).Length!=0 ||
			d.GetBool(MountPacks) || d.GetInt(MountPackPairs)>0 ||
			d.GetString(MountPackItem).Length!=0 || d.GetString(MountPackItem2).Length!=0 ||
			d.GetByteArray(MountPackItems)?.Length>0 || d.GetByteArray(MountPackItems2)?.Length>0;
	}
}
