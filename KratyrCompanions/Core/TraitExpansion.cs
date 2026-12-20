using System;
using System.Linq;

namespace Kratyr.Companions
{
	public static partial class KratyrTamingIntegration
	{
		internal static Func<ZDO,int> TraitSupport;
		internal static Func<int> TraitRevision;
		public static void GetFlightTraitsV3(ZDO data,float[] output)
		{
			if (output.Length!=9 || !CreatureTraining.Settings.Expansion) return;
			CreatureTraining.CopyFlight(data,output);
		}
		public static void RegisterTraitsV2(Func<ZDO,int> support,Func<int> revision)
		{
			TraitSupport=support; TraitRevision=revision;
		}
		// V1 is unchanged. V2 contains deltas, with the first slot marking an active balance.
		public static bool GrantsSwimV2(ZDO data)=>CreatureTraining.GrantsSwim(data);
		public static void GetTraitEffectsV2(ZDO data,float[] result)
		{
			if (result.Length!=13 || !CreatureTraining.Settings.Expansion) return;
			result[0]=1;
			CreatureTraining.CopyTraits(data,result);
		}
	}

	internal static partial class CreatureTraining
	{
		internal static TraitBody BodyTraits(ZDO data)
		{
			if (!Settings.Expansion || data==null) return TraitBody.None;
			var body=TraitBody.Expansion;
			if (Construct.IsPrefab(data))
			{
				body|=TraitBody.Construct;
				if (Construct.Valid(data) && Construct.ShapeOf(data).Source is not ("Seeker" or "SeekerBrute"))
					body|=TraitBody.Wear;
			}
			else if (!GameAccess.IsSummon(data) && data.Persistent && GameAccess.Tamed(data)) body|=TraitBody.Tame;
			return body|(TraitBody)(KratyrTamingIntegration.TraitSupport?.Invoke(data)??0);
		}
		internal static float WearTrait(ZDO data,TraitEffect key)=>Settings.Expansion ?
			Math.Max(.60f,Math.Min(1.20f,1+TraitBonus(data,key))) : 1;
		internal static void CopyFlight(ZDO data,float[] output)
		{
			var values=Effects(data)?.TraitEffects;
			if (values!=null) Array.Copy(values,(int)TraitEffect.AirDrain,output,0,9);
		}
		internal static void CopyTraits(ZDO data,float[] result)
		{
			var values=Effects(data)?.TraitEffects;
			if (values==null) return;
			for (int i=1;i<result.Length;i++) result[i]=values[(int)TraitEffect.Carry+i-1];
		}
		internal static bool GrantsSwim(ZDO data)=>TraitsEnabled(data) && Read(data)?.Traits is CreatureTrait[] traits &&
			Array.IndexOf(traits,CreatureTrait.Amphibious)>=0;

		internal static string TraitText(TraitDefinition def,int rank,TraitBody body,bool color=false)
		{
			if (!CreatureTraits.Supported(def,body))
			{
				var missing=def.Needs&~body;
				return (missing&TraitBody.Expansion)!=0?"Inactive. Host uses legacy balance.":
					"Inactive. Requires "+missing+" support for this body. Saved rank retained.";
			}
			if (def.Id==CreatureTrait.FleetFooted && KratyrTamingIntegration.MountPolicy?.Invoke(null,8)==1)
				return "Reviewed mounts gain "+(color ? CreatureTraits.Tint("+8% sprint and +4% jog",true) : "+8% sprint and +4% jog")+" before diminishing returns. Other profiles use "+def.Describe(rank,color)+".";
			if ((body&TraitBody.Expansion)==0) return def.Describe(rank,color);
			string text=CreatureTraits.DescribeEffects(CreatureTraits.Live(def,rank,body).ToArray(),color:color);
			return def.Id switch {
				CreatureTrait.MountainClimber=>text+". Recovers uphill speed without changing the maximum angle.",
				CreatureTrait.SoftPaws=>text+". Audible volume only.",
				CreatureTrait.WebFooted=>text+". Movement penalty applies on land.",
				CreatureTrait.Independent=>text+". Reduces the magnitude of losses.",
				CreatureTrait.Trailwise=>text+". Inactive while hungry.",
				CreatureTrait.HeavyHauler=>text+". Only excess weight above the rating receives relief.",
				CreatureTrait.LongStride when (body&TraitBody.Momentum)==0=>"Legacy movement rules. Requires Taming V2 momentum for acceleration and jump cost.",
				_=>text };
		}
	}
}
