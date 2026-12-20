using System;
using System.Linq;
namespace Kratyr.Companions
{
    internal static class KeeperRules
    {
        internal static readonly string[] Axes={"Aggression","Courage","Curiosity","Sociability","Energy","Volatility","Independence","Patience","Sensitivity",
            "Happiness","Anger","Fear","Stress","Excitement","Fatigue","Boredom","Loneliness","Confidence"};
        internal static bool Authorized(bool admin,string account,string allowed)=>!string.IsNullOrWhiteSpace(account) &&
            (admin || (allowed??"").Split(',').Any(s=>s.Trim()==account));
        internal static bool Resplit(string[] args,out string loss,out long from,out long to,out int amount)
        {
            loss=null; from=to=0; amount=0;
            return (args.Length==5 || args.Length==6 && args[5]=="confirm")
                && Repayment(new[]{"kc_repay",args[2],args[1],args[4]},out from,out loss,out amount)
                && long.TryParse(args[3],out to) && to!=0 && to!=from;
        }
        internal static bool Repayment(string[] args,out long actor,out string loss,out int amount)
        {
            actor=0; loss=null; amount=0;
            if(args.Length!=4 || !long.TryParse(args[1],out actor) || actor==0 ||
                !int.TryParse(args[3],out amount) || amount<=0 || amount>1000000000)return false;
            var pair=args[2].Split(':');
            if(pair.Length!=2 || !long.TryParse(pair[0],out long user) || user==0 ||
                !uint.TryParse(pair[1],out uint serial) || serial==0)return false;
            loss=FormattableString.Invariant($"{user}:{serial}");
            return true;
        }
        internal static bool CanReverse(int owner,int first,int borrower,int second,bool sharedWallet)=>
            first>=0 && second>=0 && owner>=first && (second==0 || !sharedWallet && borrower>=second);
        internal static bool ChangeTrait(CreatureTrainingRecord r,TraitDefinition trait,int rank)
        {
            if(trait==null || rank<0 || rank>(trait.Ranked?3:1) || r.Traits==null)return false;
            var others=r.Traits.Where(t=>t!=trait.Id).ToList();
            if(rank==0 && others.Count==r.Traits.Length)return false;
            if(rank!=0){
                if(others.Count>=CreatureTraits.MaxTraits || others.Any(t=>CreatureTraits.Conflict(t,trait.Id) ||
                    trait.Group!=TraitGroup.None && CreatureTraits.Find(t)?.Group==trait.Group))return false;
                others.Add(trait.Id);
            }
            others.Sort();
            var ranks=others.Select(t=>t==trait.Id?(byte)rank:(byte)r.TraitRank(Array.IndexOf(r.Traits,t))).ToArray();
            r.Traits=others.ToArray();r.TraitRanks=ranks;
            return true;
        }
    }
}
