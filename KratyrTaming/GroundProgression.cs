using System;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Taming
{
	public sealed class GroundReference
	{
		public float? Jog { get; set; }
		public float? Run { get; set; }
		public string Family { get; set; }
		public bool Absolute { get; set; }
		internal bool Valid() => (Jog==null && Run==null || Jog>0 && Run>=Jog && Run<=100) &&
			Family is null or "Quick" or "Runner" or "Standard" or "Heavy";
	}

	internal readonly struct RiderProfile
	{
		internal readonly int Revision;
		internal readonly float Mastery,Jog,Run,Accel,Response;
		internal readonly string Label;
		internal RiderProfile(int revision,float mastery,float jog,float run,float accel,float response,string label)
		{ Revision=revision; Mastery=mastery; Jog=jog; Run=run; Accel=accel; Response=response; Label=label; }
		// Mirror the saddle travel multiplier. KLS extends the negative side only.
		internal static float TravelFactor(float skill) => 1-.5f*Math.Min(1,provider==null ? Math.Max(0,skill) : skill);
		internal static readonly RiderProfile Neutral=new(0,0,1,1,1,1,"No rider");
		private static Func<Player,(int Revision,float Mastery,float Jog,float Run,float Accel,float Response,string Label)> provider;
		private static bool legacy;
		internal static void Bind()
		{
			if (!Chainloader.PluginInfos.TryGetValue("com.kratyr.legendaryskills",out var plugin)) return;
			var method=plugin.Instance?.GetType().GetMethod("TryGetRidingEffectsV1");
			if (method!=null)
				provider=(Func<Player,(int,float,float,float,float,float,string)>)method.CreateDelegate(typeof(Func<Player,(int,float,float,float,float,float,string)>));
			legacy=provider==null;
			if (legacy) Plugin.Log.LogWarning("Player Riding bridge unavailable. Using legacy ground speeds.");
		}
		internal static RiderProfile Read(Player p)
		{
			if (legacy) return new(-1,0,1,1,1,1,"Legacy KLS");
			if (!p) return Neutral;
			if (provider!=null)
			{
				var v=provider(p);
				if (v.Revision>0 && v.Mastery>=0 && v.Mastery<=1 && v.Jog>0 && v.Jog<=1 && v.Run>0 && v.Run<=1 &&
					v.Accel>0 && v.Accel<=1 && v.Response>0 && v.Response<=1)
					return new(v.Revision,v.Mastery,v.Jog,v.Run,v.Accel,v.Response,v.Label);
				return new(-1,0,1,1,1,1,"KLS unavailable");
			}
			float vanilla=Mathf.Clamp01(p.GetSkillFactor(Skills.SkillType.Ride));
			return new(1+(int)(vanilla*10000),vanilla,1,1,1,1,"Vanilla");
		}
	}

	internal readonly struct GroundCurve
	{
		internal readonly string Family,Reference;
		internal readonly float Jog,Run,JogCap,RunCap,Turn,Acceleration,Response,Progress;
		internal readonly float JogStart,JogEnd,RunStart,RunEnd;
		internal readonly RiderProfile Rider;
		internal readonly bool Active;
		internal static string Class(string id) => id switch {
			"Wolf" or "Fox_TW" or "Ulv" or "Fenring" or "FenringMage_TW"=>"Quick",
			"Deer" or "RottingElk_TW" or "Asksvin"=>"Runner",
			"Bjorn" or "Unbjorn" or "SeekerBrute" or "Troll" or "GoblinBrute" or "StoneGolem" or "ObsidianGolem_TW" or "Lox"=>"Heavy",
			_=>"Standard" };
		internal GroundCurve(string id,RideStats b,RidingPolicy policy,RiderProfile rider,float creature)
		{
			string parent=Standalone.Family(id) ?? id;
			if (!policy.References.TryGetValue(id,out var n)) policy.References.TryGetValue(parent,out n);
			Family=n?.Family ?? Class(parent);
			Active=policy.GroundTrial && n?.Absolute!=true && rider.Revision>=0;
			Rider=rider;
			float p=rider.Mastery;
			float t=Progress=.45f*p+.55f*creature;
			var v=policy.Reviewed(id);
			if (v!=null)
			{
				if (n?.Absolute==true) return;
				Active=true;
				Family=v.Family;
				Reference="Balance v3";
				JogStart=b.Jog.Value; RunStart=b.Sprint.Value;
				JogEnd=JogStart*v.JogEnd/v.Jog;
				RunEnd=Math.Max(JogEnd,RunStart*v.SprintEnd/v.Sprint);
				Jog=Lerp(JogStart,JogEnd,t); Run=Lerp(RunStart,RunEnd,t);
				JogCap=RunCap=float.PositiveInfinity;
				Acceleration=b.Acceleration.Value*Lerp(1,v.AccelEnd/v.Accel,.3f*p+.7f*creature);
				Turn=b.Turn.Value*Lerp(1,v.TurnEnd/v.Turn,.6f*p+.4f*creature);
				Response=b.Response.Value*Lerp(1,v.ResponseEnd/v.Response,.6f*p+.4f*creature);
				return;
			}
			var (low,high,accel,turn,response)=Family switch {
				"Quick"=>(.72f,.96f,.72f,.80f,.70f),
				"Runner"=>(.73f,.97f,.76f,.84f,.76f),
				"Heavy"=>(.79f,.97f,.87f,.91f,.87f),
				_=>(.76f,.96f,.80f,.86f,.80f) };
			Reference=n?.Jog!=null ? "Host calibration" : "Provisional (profile only)";
			float jog=n?.Jog ?? float.PositiveInfinity,run=n?.Run ?? float.PositiveInfinity;
			float j=b.Jog.Value,r=b.Sprint.Value;
			JogStart=Math.Min(.88f*jog,.78f*j); JogEnd=Math.Min(1.04f*jog,.96f*j);
			RunStart=Math.Min(.84f*run,low*r); RunEnd=Math.Min(1.10f*run,high*r);
			Jog=Lerp(JogStart,JogEnd,t); Run=Lerp(RunStart,RunEnd,t);
			JogCap=Math.Min((.96f+.14f*t)*jog,(.86f+.16f*t)*j);
			RunCap=Math.Min((.94f+.22f*t)*run,Lerp(low+.09f,1.03f,t)*r);
			Acceleration=b.Acceleration.Value*Lerp(accel,1,.3f*p+.7f*creature);
			Turn=b.Turn.Value*Lerp(turn,1,.6f*p+.4f*creature);
			Response=b.Response.Value*Lerp(response,1,.6f*p+.4f*creature);
		}
		private static float Lerp(float a,float b,float t) => a+(b-a)*t;
	}
}
