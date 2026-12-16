using System;
using System.Collections.Generic;
using System.Globalization;

namespace Kratyr.Companions
{
	// Sparse owner-written ZDO fields. Missing values on older creatures are never backfilled.
	internal static class CreatureHistory
	{
		internal const string BossKills="KC.Bio.BossKills", BossAssists="KC.Bio.BossAssists", Children="KC.Bio.Children",
			FirstKill="KC.Bio.FirstBossKill", FirstAssist="KC.Bio.FirstBossAssist", FirstBirth="KC.Bio.FirstBirth",
			VictoryStamp="KC.Bio.Victory", Born="KC.Bio.Born", Revivals="KC.Bio.Revivals";
		private const string CountedChild="KC.Bio.BirthCredited";

		private static readonly string[] counts={BossKills,BossAssists,Children,Revivals};
		private static readonly string[] times={FirstKill,FirstAssist,FirstBirth,VictoryStamp,Born};
		private static void Increment(ZDO data,string key) => data.Set(key,Math.Min(int.MaxValue-1,data.GetInt(key))+1);
		private static void First(ZDO data,string key,long now) { if(now>0 && data.GetLong(key)==0) data.Set(key,now); }
		internal static bool Victorious(long stamp,long now) => CreatureTrainingRules.VictoryActive(stamp,now);
		internal static void BossVictory(ZDO data,bool killer)
		{
			if(data?.IsOwner()!=true) return;
			var obj=GameAccess.Instance(data.m_uid);
			if(!obj || !obj.TryGetComponent<Character>(out var creature) || creature.IsDead() || creature.GetHealth()<=0 || CompanionFading.Blocking(data)) return;
			long now=Loyalty.Now;
			Increment(data,killer?BossKills:BossAssists);
			First(data,killer?FirstKill:FirstAssist,now);
			long last=data.GetLong(VictoryStamp);
			if(now>0 && !Construct.IsPrefab(data) && TamedProgression.ShadowEnabled && TemperamentStorage.Read(data)!=null &&
				CreatureTrainingRules.VictoryReady(last,now)) data.Set(VictoryStamp,now);
		}
		internal static void RecordBorn(ZDO child) { if(child?.IsOwner()==true) First(child,Born,Loyalty.Now); }
		internal static void RecordRevival(ZDO data) { if(data.IsOwner()) Increment(data,Revivals); }
		internal static void LiveBirth(ZDO parent,ZDO child)
		{
			if(parent?.IsOwner()!=true || child?.IsOwner()!=true || parent.m_uid==child.m_uid || child.GetBool(CountedChild)) return;
			child.Set(CountedChild,true);
			First(child,Born,Loyalty.Now); Increment(parent,Children); First(parent,FirstBirth,Loyalty.Now);
			Chronicle.HistoryChanged(parent);
		}
		internal static void CopyGrowth(ZDO from,ZDO to)
		{
			if(from==null || to?.IsOwner()!=true) return;
			foreach(string key in counts) if(from.GetInt(key)>0) to.Set(key,from.GetInt(key));
			foreach(string key in times) if(from.GetLong(key)>0) to.Set(key,from.GetLong(key));
		}
		internal static void Pack(ZDO data,Dictionary<string,string> kit)
		{
			foreach(string key in counts) if(data.GetInt(key)>0) kit[key]=data.GetInt(key).ToString(CultureInfo.InvariantCulture);
			foreach(string key in times) if(data.GetLong(key)>0) kit[key]=data.GetLong(key).ToString(CultureInfo.InvariantCulture);
		}
		internal static void Unpack(Dictionary<string,string> kit,ZDO data)
		{
			foreach(string key in counts) if(kit.TryGetValue(key,out var raw) && int.TryParse(raw,out var value) && value>0) data.Set(key,value);
			foreach(string key in times) if(kit.TryGetValue(key,out var raw) && long.TryParse(raw,out var value) && value>0) data.Set(key,value);
		}
	}
}
