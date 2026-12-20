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

		internal const string Angels="KC.Bio.Angel", Cargo="KC.Bio.Cargo", Fuel="KC.Bio.RestoredMs";
		private const string Biomes="KC.Bio.Ridden", Peak="KC.Bio.Unbroken", Run="KC.Bio.Run",
			Odds="KC.Bio.Odds", Partner="KC.Bio.Partner", SecondPartner="KC.Bio.SecondPartner";
		private static readonly string[] counts={BossKills,BossAssists,Children,Revivals,Angels,Cargo,Fuel,Biomes,Peak,Run,Odds};
		internal static void Add(ZDO data,string key,int amount)
		{
			if(data.IsOwner() && amount>0) data.Set(key,(int)Math.Min(int.MaxValue,(long)data.GetInt(key)+amount));
		}
		internal static void Kill(ZDO data)
		{
			if(CompanionFading.Blocking(data)) return;
			Increment(data,Run);
			if(data.GetInt(Run)>data.GetInt(Peak)) data.Set(Peak,data.GetInt(Run));
		}
		internal static void PartnerReached(ZDO data,long player)
		{
			if(player==0 || !data.IsOwner()) return;
			var pair=DevotedPair(data);
			if(pair.First==0) data.Set(Partner,player);
			else
			{
				data.Set(Partner,pair.First);
				if(pair.Second!=0 || player!=pair.First) data.Set(SecondPartner,pair.Second!=0?pair.Second:player);
			}
		}
		internal static (long First,long Second) DevotedPair(ZDO data)
			=>CompanionBond.DevotedPair(data,data.GetLong(Partner),data.GetLong(SecondPartner));
		internal static void ReadHonors(ZDO data,HallSnapshot h,long actor)
		{
			h[HallStat.Odds]=data.GetInt(Odds);
			h[HallStat.Angel]=data.GetInt(Angels);
			h[HallStat.Cargo]=data.GetInt(Cargo);
			h[HallStat.Keeper]=data.GetInt(Fuel)/60000;
			h[HallStat.Streak]=data.GetInt(Peak);
			h[HallStat.Defier]=h.Revivals;
			h[HallStat.Travel]=ChronicleActivity.Bits(data.GetInt(Biomes));
			var pair=DevotedPair(data);
			h.Beloved=pair.Second!=0 && (actor==pair.First || actor==pair.Second);
		}
		internal static void Travel(Character body,ZDO data)
		{
			if(data.GetLong(ZDOVars.s_user)==0 || Character.InInterior(body.transform.position)) return;
			int bit=Chronicle.Biome(body.transform.position);
			int previous=data.GetInt(Biomes);
			if((previous|bit)!=previous) data.Set(Biomes,previous|bit);
		}
		private const string Fight="KC.Bio.Fight", Low="KC.Bio.Low";
		internal static void ObserveLow(Character body,ZDO data,float hp,bool fell=false)
		{
			if(data==null || !data.IsOwner() || !(data.GetBool(ZDOVars.s_tamed) || Construct.IsPrefab(data) || GameAccess.IsSummon(data))) return;
			if(fell)
			{
				if(data.GetInt(Run)!=0) data.Set(Run,0);
				if(data.GetZDOID(Fight)!=ZDOID.None) data.Set(Low,-1);
			}
			int tier=HallRank.SurvivalRank(hp,body.GetMaxHealth(),fell);
			if(!fell && tier==0) return;
			foreach(var boss in Character.GetAllCharacters())
			{
				if(!boss || !boss.IsBoss() || boss.IsDead() || boss.IsTamed() ||
					(boss.transform.position-body.transform.position).sqrMagnitude>10000 ||
					boss.GetComponent<BaseAI>()?.IsAlerted()!=true) continue;
				var enemy=GameAccess.Data(boss);
				if(enemy==null) continue;
				bool same=data.GetZDOID(Fight)==enemy.m_uid;
				int old=same?data.GetInt(Low):0;
				if(!same) data.Set(Fight,enemy.m_uid);
				if(fell || old>=0 && tier>old) data.Set(Low,fell?-1:tier);
				break;
			}
		}
		private static readonly string[] times={FirstKill,FirstAssist,FirstBirth,VictoryStamp,Born,Partner,SecondPartner};
		private static void Increment(ZDO data,string key) => data.Set(key,Math.Min(int.MaxValue-1,data.GetInt(key))+1);
		private static void First(ZDO data,string key,long now) { if(now>0 && data.GetLong(key)==0) data.Set(key,now); }
		internal static bool Victorious(long stamp,long now) => CreatureTrainingRules.VictoryActive(stamp,now);
		internal static void BossVictory(ZDO data,bool killer,ZDOID victim)
		{
			if(data?.IsOwner()!=true) return;
			var obj=GameAccess.Instance(data.m_uid);
			if(!obj || !obj.TryGetComponent<Character>(out var creature) || creature.IsDead() || creature.GetHealth()<=0 || CompanionFading.Blocking(data)) return;
			long now=Loyalty.Now;
			Increment(data,killer?BossKills:BossAssists);
			if(victim!=ZDOID.None && data.GetZDOID(Fight)==victim && data.GetInt(Low)>data.GetInt(Odds))
				data.Set(Odds,data.GetInt(Low));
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
