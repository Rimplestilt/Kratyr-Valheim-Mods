namespace Kratyr.Companions
{
	internal static class TemperamentStorage
	{
		internal static readonly int Key = "KratyrCompanions.Temperament".GetStableHashCode();

		internal static readonly int EmotionKey = "KratyrCompanions.ShadowEmotions".GetStableHashCode();
		internal static readonly int HistoryKey = "KratyrCompanions.ExperienceRefV1".GetStableHashCode();

		// Native growth replaces the ZDO. Carry the existing record even while simulation is paused.
		internal static void Inherit(ZDO source,ZDO target)
		{
			if (source?.IsOwner()!=true || target?.IsOwner()!=true) return;
			var identity=Read(source);
			if (identity==null) return;
			if (!StoreIfMissing(target,identity) && !Same(identity,Read(target))) return;
			if (target.GetByteArray(EmotionKey,(byte[])null)==null)
			{
				var checkpoint=source.GetByteArray(EmotionKey,(byte[])null);
				if (checkpoint!=null) target.Set(EmotionKey,checkpoint);
			}
			long token=source.GetLong(HistoryKey,0L);
			if (token!=0 && target.GetLong(HistoryKey,0L)==0) target.Set(HistoryKey,token);
		}

		internal static bool Same(byte[] a, byte[] b)
		{
			if (ReferenceEquals(a,b)) return true;
			if (a == null || b == null || a.Length != b.Length) return false;
			for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
			return true;
		}

		internal static byte[] Read(ZDO data) => data.GetByteArray(Key, (byte[])null);

		internal static bool StoreIfMissing(ZDO data, byte[] bytes)
		{
			if (data == null || !data.IsOwner() || bytes == null || Read(data) != null) return false;
			data.Set(Key, bytes);
			return true;
		}
	}
}
