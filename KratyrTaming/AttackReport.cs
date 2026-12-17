using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Kratyr.Taming
{
    internal sealed partial class MountedControls
    {
        private static readonly Dictionary<string,string> observed=new();
        internal static void ModeChanged(GroundMount ride,bool auto)
        {
            if (observed.Count==0 || ride==null || !ride.Body) return;
            Plugin.Log.LogInfo($"Mount mode {ride.Species} auto={auto} attacking={ride.Body.InAttack()} stamina={ride.Controller.GetStamina():0.###}");
        }
        internal static void ClearReport()=>observed.Clear();
        private void Record(Dictionary<string,string> rows,ItemDrop.ItemData item,bool alternate,Attack attack,bool airState,string reason)
        {
            var move=Price(item,alternate,airState);
            var saddle=mount.Controller;
            float basis=RideTraining.BaseStamina(saddle);
            float price=move.Quote(RideTraining.Result,basis,RideMobility.Cost(saddle,1));
            object[] columns={mount.Species,mount.prefabName??mount.Species,move.Source,move.Weapon,alternate?"secondary":"primary",
                move.Animation,airState?"air":"ground",reason,attack.m_damageMultiplier,item.m_shared.m_aiAttackInterval,
                attack.m_projectileBursts,attack.m_projectiles,attack.m_attackChainLevels,attack.m_multiHit,
                basis,saddle.GetMaxStamina(),move.Base*100,price,move.Power(saddle.GetStamina(),price),move.Key,move.Rule};
            rows[move.Key]=string.Join(",",columns.Select(x=>"\""+Convert.ToString(x,CultureInfo.InvariantCulture).Replace("\"","\"\"")+"\""));
        }
        private string Dump(bool session)
        {
            var rows=new Dictionary<string,string>();
            if (mount!=null && beast && RideHandling.OwnsRide())
            {
                Resolve(rows);
                RefreshCaption(Manual);
                foreach (var pair in rows) observed[pair.Key]=pair.Value;
            }
            if (session) rows=observed;
            if (rows.Count==0) return "Ride a mount with native attacks first.";
            Directory.CreateDirectory(Plugin.DirectoryPath);
            string path=Path.Combine(Plugin.DirectoryPath,session?"attack-session.csv":"attack-current.csv");
            using var file=new StreamWriter(path);
            file.WriteLine("Species,Prefab,Source,Weapon,Slot,Animation,State,Status,Multiplier,Interval,Bursts,Projectiles,ChainLevels,MultiHit,BaseSP,MaximumSP,BasePercent,QuoteSP,Power,Key,Rule");
            foreach (var pair in rows.OrderBy(x=>x.Key,StringComparer.Ordinal)) file.WriteLine(pair.Value);
            Plugin.Log.LogInfo("Attack diagnostic "+path);
            return $"{rows.Count} moves exported to {path}. Attack debit logging enabled for inspected keys.";
        }
    }
}
