using System;
using BepInEx.Configuration;

namespace Kratyr.Companions
{
	internal static class AbilityMilestones
	{
		internal static readonly int Resize=CompanionAbilities.All.Length, Shrink=Resize+1;
		internal static int Count=>Shrink+1;
		private static readonly ConfigEntry<int>[] local=new ConfigEntry<int>[Count];
		private static readonly int[] remote=new int[Count];
		private static ConfigEntry<float> rate,step;
		private static readonly ConfigEntry<int>[] balance=new ConfigEntry<int>[11];
		internal static int Default(int id)
		{
			if(id==Shrink) return 5;
			return ((CompanionAbility)id) switch
			{
				CompanionAbility.Sustain or CompanionAbility.SoulWard or CompanionAbility.PackHunt or CompanionAbility.Conditioning
					or CompanionAbility.Intimidate or CompanionAbility.Stockpile or CompanionAbility.StorageModule or CompanionAbility.PersonalGolemStorage=>5,
				CompanionAbility.Guardian or CompanionAbility.Soulbond or CompanionAbility.TreasureHunter or CompanionAbility.RevivalDuty
					or CompanionAbility.DefenseMode or CompanionAbility.SpeedMode or CompanionAbility.AttackMode=>10,
				CompanionAbility.BloodScent or CompanionAbility.DeployGolem or CompanionAbility.MaintainGolem or CompanionAbility.Recharge or CompanionAbility.ReclaimGolem=>15,
				CompanionAbility.Conduit or CompanionAbility.SoulAnchor or CompanionAbility.Rally or CompanionAbility.Discharge or CompanionAbility.Overdrive=>20,
				CompanionAbility.Regroup or CompanionAbility.Forage or CompanionAbility.Target=>10,
				CompanionAbility.Console=>20,
				CompanionAbility.Subsume or CompanionAbility.FocusFire=>40,
				CompanionAbility.Cripple=>25,
				CompanionAbility.SpiritRecall or CompanionAbility.Enrage=>30,
				_=>0
			};
		}
		internal static bool Meets(int eligible,int required)=>eligible>=required;
		internal static int Required(int id)=>CompanionAbilities.FreeOrder((CompanionAbility)id) ? Default(id) : CompanionNetwork.IsHost ? local[id].Value : remote[id];
		internal static void Bind(ConfigFile cfg)
		{
			for(int i=0;i<Count;i++)
				if(!CompanionAbilities.FreeOrder((CompanionAbility)i)) local[i]=cfg.Bind("Abilities.Leadership",i==Resize ? "Resize" : i==Shrink ? "Shrink" : ((CompanionAbility)i).ToString(),
					Default(i),new ConfigDescription("Host: minimum lifetime Leadership to purchase or upgrade.",new AcceptableValueRange<int>(0,100)));
			ConfigEntry<T> BindValue<T>(string name,T value,T min,T max) where T:IComparable
			{
				var entry=cfg.Bind("Abilities.Balance",name,value,new ConfigDescription("Host: ability balance.",new AcceptableValueRange<T>(min,max)));
				entry.SettingChanged+=(_,__)=>{if(CompanionNetwork.IsHost) RestoreLocal();};
				return entry;
			}
			rate=BindValue("RestHPPercentPerSecond",.5f,0f,100f);step=BindValue("RestExtraHPPercentPerRank",.1f,0f,100f);
			balance[0]=BindValue("RestDurationSeconds",12,1,3600);balance[1]=BindValue("RestExtraSecondsPerRank",2,0,3600);
			balance[2]=BindValue("RestCooldownSeconds",120,1,86400);balance[3]=BindValue("RestCooldownReductionPerRank",3,0,3600);
			balance[4]=BindValue("RestMinimumCooldown",5,1,86400);balance[5]=BindValue("SubsumeRecoveryPercent",80,0,100);
			balance[6]=BindValue("SubsumeRecoveryPerRank",1,0,100);balance[7]=BindValue("SubsumeMaximumRecovery",95,0,100);
			balance[8]=BindValue("SettleAfterSeconds",60,1,86400);
			balance[9]=BindValue("SleepAfterSeconds",300,1,86400);
			balance[10]=BindValue("MinimumAwakeSeconds",90,0,86400);
			RestoreLocal();
		}
		private static void Apply(float baseRate,float increment,int[] v)
		{
			CompanionActivity.SettleAfter=v[8]; CompanionActivity.SleepAfter=Math.Max(v[8],v[9]); CompanionActivity.MinimumAwake=v[10];
			AbilityProgression.RestBaseRate=baseRate;AbilityProgression.RestRateStep=increment;
			AbilityProgression.RestBaseTime=v[0];AbilityProgression.RestTimeStep=v[1];
			AbilityProgression.RestBaseCooldown=v[2];AbilityProgression.RestCooldownStep=v[3];AbilityProgression.RestFloor=v[4];
			AbilityProgression.EssenceBase=v[5];AbilityProgression.EssenceStep=v[6];AbilityProgression.EssenceCap=v[7];
		}
		internal static void RestoreLocal()
		{
			if(balance[7]!=null) Apply(rate.Value,step.Value,Array.ConvertAll(balance,e=>e.Value));
			for(int i=0;i<Count;i++) remote[i]=Default(i);
		}
		internal static void Write(ZPackage p)
		{
			// Target and Feed have fixed unlocks. Keep the existing Resize and Shrink wire positions.
			for(int i=0;i<Count;i++) if(i!=(int)CompanionAbility.Target && i!=(int)CompanionAbility.Feed) p.Write(local[i]?.Value ?? 0);
			p.Write(rate.Value);p.Write(step.Value);
			foreach(var entry in balance) p.Write(entry.Value);
		}
		internal static void Read(ZPackage p)
		{
			for(int i=0;i<Count;i++) remote[i]=i==(int)CompanionAbility.Target || i==(int)CompanionAbility.Feed ? Default(i) : p.ReadInt();
			float r=p.ReadSingle(),s=p.ReadSingle();
			int[] v=new int[balance.Length];for(int i=0;i<v.Length;i++) v[i]=p.ReadInt();
			Apply(r,s,v);
		}
	}
}
