using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Kratyr.Taming
{
	// The host selects a version of the embedded table. Exact KT patch parity is
	// already required on every active peer. Only the selector travels in YAML.
	internal sealed class RidingV3
	{
		internal readonly string Family;
		internal readonly float Jog,JogEnd,Sprint,SprintEnd,Turn,TurnEnd,Accel,AccelEnd,Response,ResponseEnd,
			Brake,Slope,Steps,HopLow,HopHigh,CostLow,CostHigh,Air,Reach,Swim,WaterAccel,SwimSeconds,
			Drown,CoverLow,CoverHigh,RunSeconds,RefillSeconds;
		private static readonly Lazy<Dictionary<string,RidingV3>> table=new(Load);
		internal static int Count => table.Value.Count;
		internal static RidingV3 Find(string id)
		{
			if (id==null) return null;
			if (table.Value.TryGetValue(id,out var row)) return row;
			string family=Standalone.StatFamily(id);
			return family!=null && table.Value.TryGetValue(family,out row) ? row : null;
		}
		private static Dictionary<string,RidingV3> Load()
		{
			using var reader=new StreamReader(typeof(RidingV3).Assembly.GetManifestResourceStream("KratyrTaming.RidingV3.csv"));
			var map=new Dictionary<string,RidingV3>(StringComparer.Ordinal);
			reader.ReadLine();
			while (reader.ReadLine() is string line)
			{
				var fields=line.Split(',');
				var row=new RidingV3(fields);
				foreach (var key in fields[28].Split('|')) map.Add(key,row);
			}
			return map;
		}
		internal RidingV3(string[] fields)
		{
			if (fields.Length!=29) throw new FormatException("Invalid riding v3 row");
			Family=fields[0];
			float Read(int i,float min,float max)
			{
				float v=float.Parse(fields[i],CultureInfo.InvariantCulture);
				if (!(v>=min && v<=max)) throw new FormatException($"Invalid {Family} riding v3 column {i}");
				return v;
			}
			Jog=Read(1,1,12); JogEnd=Read(2,Jog,12);
			Sprint=Read(3,Jog,22); SprintEnd=Read(4,Math.Max(Sprint,JogEnd),22);
			Turn=Read(5,45,720); TurnEnd=Read(6,Turn,720);
			Accel=Read(7,1,60); AccelEnd=Read(8,Accel,60);
			Response=Read(9,1,60); ResponseEnd=Read(10,Response,60);
			Brake=Read(11,1,80); Slope=Read(12,20,60); Steps=Read(13,0,1);
			HopLow=Read(14,.01f,8); HopHigh=Read(15,HopLow,8);
			CostLow=Read(16,.01f,100); CostHigh=Read(17,CostLow,100);
			Air=Read(18,.01f,20); Reach=Read(19,.01f,30); Swim=Read(20,.01f,12);
			WaterAccel=Read(21,.01f,5); SwimSeconds=Read(22,.1f,600);
			Drown=Read(23,.5f,5)/100;
			CoverLow=Read(24,0,60); CoverHigh=Read(25,CoverLow,60);
			RunSeconds=Read(26,.1f,600); RefillSeconds=Read(27,.1f,600);
		}
		internal RideStats Stats() => new() { Jog=Jog,Sprint=Sprint,Turn=Turn,Acceleration=Accel,
			Response=Response,Brake=Brake,Climb=Slope,Steps=Steps,ProtectionMin=CoverLow/100,ProtectionMax=CoverHigh/100 };
		internal float Height(float roll) => (HopLow+HopHigh+(HopHigh-HopLow)*roll)*.5f;
		internal float Cost(float roll) => (CostLow+CostHigh-(CostHigh-CostLow)*roll)/200;
		internal static float NeckLoad(float ratio) => ratio<.5f ? 0 : Math.Min(1,Math.Max(.5f,.72f+.8f*(ratio-1)));
		internal (float Run,float Swim,float Fed,float Hungry) Rates(float bar,float fed,float hungry)
		{
			float refill=bar/RefillSeconds;
			return (bar/RunSeconds,bar/SwimSeconds,refill,refill*(fed>0 ? hungry/fed : .5f));
		}
	}
}
