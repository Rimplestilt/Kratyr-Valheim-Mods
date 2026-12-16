using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionInspection
	{
		private const string SampleRpc="KC_TemperamentSample_v1";
		private static bool requested;
		private static int requestToken;
		private sealed class Sample
		{
			internal ZDOID Id;
			internal int Token;
			internal EmotionAxes Axes;
			internal MoodView Mood;
			internal ShadowContext Reason;
			internal float Time;
			internal byte[] Experiences;
		}
		private static readonly Dictionary<long,Sample> sent=new();
		private static Sample sample;
		private static void ResetSamples() { requested=false; requestToken=0; sample=null; sent.Clear(); }
		internal static bool CanRead(ZDO data) => NearbyLiving(GameAccess.Data(Player.m_localPlayer),data,MoodRange(GameAccess.Data(Player.m_localPlayer))) && BiologicalTame(data);
		internal static bool TrySample(Character creature,ZDO data,out EmotionAxes axes,out MoodView mood,out ShadowContext reason)
		{
			axes=default; mood=default; reason=default;
			if (!CanRead(data) || !TamedProgression.ShadowEnabled) return false;
			if (TamedProgression.ShadowSample(creature,data,out axes,out mood,out reason)) return true;
			if (!requested || sample==null || data.m_uid!=sample.Id || sentOwner!=data.GetOwner() || Time.unscaledTime-sample.Time>80) return false;
			axes=sample.Axes; mood=sample.Mood; reason=sample.Reason;
			return true;
		}
		internal static byte[] RecentExperiences(ZDO data)
		{
			if(!ExperienceArchive.Enabled || !CanRead(data) || !CanPause(GameAccess.Data(Player.m_localPlayer),data) || !CompanionMenu.WantsTemperamentDetail) return null;
			if(data.IsOwner()) return ExperienceArchive.Detail(data);
			return requested && sample!=null && sample.Id==data.m_uid && sentOwner==data.GetOwner() && Time.unscaledTime-sample.Time<=80 ? sample.Experiences : null;
		}
		private static void ReplySample(long peer,ZDOID id,int token,ZDO data,bool includeHistory)
		{
			if (peer==data.GetOwner() || !ZNetScene.instance) return;
			bool previous=sent.TryGetValue(peer,out var last) && last.Id==id && last.Token==token;
			if(last!=null && Time.unscaledTime-last.Time<1) return;
			var obj=GameAccess.Instance(id);
			if(!obj || !TamedProgression.ShadowSample(obj.GetComponent<Character>(),data,out var e,out var m,out var reason))
			{
				if(previous) { sent.Remove(peer); ZRoutedRpc.instance.InvokeRoutedRPC(peer,SampleRpc,id,token,new ZPackage()); }
				return;
			}
			var history=includeHistory ? ExperienceArchive.Detail(data) : null;
			if(previous && ReferenceEquals(last.Experiences,history) && ShadowCheckpoint.Equal(last.Axes,e) && last.Mood.General==m.General && last.Mood.Primary==m.Primary
				&& last.Mood.Secondary==m.Secondary && last.Reason==reason && Time.unscaledTime-last.Time<60) return;
			var p=new ZPackage();
			p.Write(e.Happiness);p.Write(e.Anger);p.Write(e.Fear);p.Write(e.Stress);p.Write(e.Excitement);p.Write(e.Fatigue);
			p.Write(e.Boredom);p.Write(e.Loneliness);p.Write(e.Confidence);p.Write((byte)m.General);p.Write((byte)m.Primary);p.Write((byte)m.Secondary);p.Write((int)reason);
			if(history!=null) foreach(byte value in history) p.Write(value);
			if (PerformanceTrace.Sampling) PerformanceTrace.DetailPayloadBytes+=p.Size();
			sent[peer]=new Sample { Id=id,Token=token,Experiences=history,Axes=e,Mood=m,Reason=reason,Time=Time.unscaledTime };
			ZRoutedRpc.instance.InvokeRoutedRPC(peer,SampleRpc,id,token,p);
		}
		private static void ReceiveSample(long peer,ZDOID id,int token,ZPackage p)
		{
			if (!Accepts(requested && CompanionMenu.WantsTemperamentDetail,id,sentTarget,token,requestToken,peer,sentOwner)) return;
			var data=GameAccess.Data(selected);
			if(data==null || data.m_uid!=id || data.GetOwner()!=peer || !CanRead(data)) return;
			if(p.Size()==0) { sample=null; return; }
			if(DecodeDetail(p,out var axes,out var mood,out var reasons,out var history))
				sample=new Sample { Id=id,Token=token,Experiences=history,Axes=axes,Mood=mood,Reason=reasons,Time=Time.unscaledTime };
		}
		internal static bool Accepts(bool open,ZDOID target,ZDOID selectedId,int token,int expected,long peer,long owner) =>
			open && target!=ZDOID.None && target==selectedId && token>0 && token==expected && owner!=0 && peer==owner;
		internal static bool DecodeSample(ZPackage p,out EmotionAxes axes,out MoodView mood,out ShadowContext reasons)
			=> DecodeDetail(p,out axes,out mood,out reasons,out _);
		private static bool DecodeDetail(ZPackage p,out EmotionAxes axes,out MoodView mood,out ShadowContext reasons,out byte[] history)
		{
			history=null; axes=default; mood=default; reasons=default;
			if(p.Size()<16 || p.Size()>65) return false;
			var bytes=new byte[9];
			for(int i=0;i<9;i++) if((bytes[i]=p.ReadByte())>100) return false;
			var g=(Wellbeing)p.ReadByte();var a=(SpecificMood)p.ReadByte();var b=(SpecificMood)p.ReadByte();int reason=p.ReadInt();
			if (g>Wellbeing.Excellent || !TemperamentRules.KnownMood((byte)a) || !TemperamentRules.KnownMood((byte)b) || (reason & ~262143)!=0) return false;
			if(p.Size()>16)
			{
				history=new byte[p.Size()-16];
				for(int i=0;i<history.Length;i++) history[i]=p.ReadByte();
				if(!ExperienceRing.TryRead(history,out _)) return false;
			}
			axes=new EmotionAxes(bytes[0],bytes[1],bytes[2],bytes[3],bytes[4],bytes[5],bytes[6],bytes[7],bytes[8]);
			mood=new MoodView(g,a,0,b); reasons=(ShadowContext)reason;
			return true;
		}
	}
}
