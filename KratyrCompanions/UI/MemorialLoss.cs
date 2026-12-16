using System;
using System.IO;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace Kratyr.Companions
{
    // Presentation only. A hit cannot create a memorial or decide a reward.
    internal sealed class MemorialLoss
    {
        private const string Key = "KC.Hall.FatalHit.1";
        private const string Cause = "Cause of death", Killer = "Killed by", Impact = "Fatal hit", End = "Final moments";
        private static readonly ConditionalWeakTable<HallSnapshot, MemorialLoss> cards = new();
        private string cause, killer, impact, end;
        internal string Summary => string.IsNullOrEmpty(killer) ? cause : "Killed by " + killer + " · " + cause;
        internal string Tip => Summary + (string.IsNullOrEmpty(impact) ? "" : "\n" + impact)
            + (string.IsNullOrEmpty(end) ? "" : "\n" + end);

        private static string Clean(string value)
        {
            var text = (value ?? "").Replace('\n',' ').Replace('\r',' ').Replace('<','‹').Replace('>','›').Trim();
            return text.Length > 80 ? text.Substring(0,80) : text;
        }

        private static string Damage(HitData hit)
        {
            var d = hit.m_damage;
            float max = 0;
            string kind = hit.m_ranged ? "Ranged attack" : "Direct damage";
            void Check(float amount, string label)
            {
                if (amount > max) { max = amount; kind = label; }
            }
            Check(d.m_blunt,"Blunt damage"); Check(d.m_pierce,"Piercing damage"); Check(d.m_slash,"Slashing damage");
            Check(d.m_fire,"Fire"); Check(d.m_frost,"Frost"); Check(d.m_poison,"Poison");
            Check(d.m_lightning,"Lightning"); Check(d.m_spirit,"Spirit damage");
            return hit.m_hitType switch
            {
                HitData.HitType.Undefined or HitData.HitType.EnemyHit or HitData.HitType.PlayerHit => kind,
                HitData.HitType.Fall => "Fall damage",
                HitData.HitType.Water => "Water damage",
                HitData.HitType.Self => "Self-inflicted damage",
                HitData.HitType.Tree => "Falling tree",
                HitData.HitType.Smoke => "Smoke inhalation",
                HitData.HitType.AshlandsLava => "Lava",
                HitData.HitType.AshlandsOcean => "Boiling water",
                HitData.HitType.CinderFire => "Cinder fire",
                HitData.HitType.EdgeOfWorld => "World edge",
                HitData.HitType.DrawBridge => "Drawbridge",
                HitData.HitType.Stalagtite => "Falling stalactite",
                _ => Enum.IsDefined(typeof(HitData.HitType),hit.m_hitType) ? hit.m_hitType.ToString() : kind
            };
        }

        // Only the owning peer reaches this point, before the lethal SetHealth can begin Fading.
        internal static void Capture(Character victim, ZDO data)
        {
            try
            {
                if (CompanionLoss.Recipient(data)==0) return;
                var hit = CombatTraining.CurrentHit(victim);
                string source = "", detail = "", reason = "";
                if (hit != null)
                {
                    reason = Damage(hit);
                    var attacker = hit.GetAttacker();
                    if (attacker && attacker != victim)
                    {
                        string name = attacker is Player p ? p.GetPlayerName() : attacker.m_name;
                        if (!string.IsNullOrEmpty(name) && name.StartsWith("$") && Localization.instance!=null)
                            name = Localization.instance.Localize(name);
                        if (string.IsNullOrWhiteSpace(name) || name.StartsWith("[") || name.StartsWith("$"))
                            name = TamedProgression.PrefabName(attacker.gameObject).Replace('_',' ');
                        source = Clean(name);
                    }
                    detail = $"{hit.GetTotalDamage():0.##} damage · {victim.GetHealth():0.##} HP before impact";
                }
                if (Construct.IsPrefab(data) && data.GetBool(Construct.CoreCollapseKey)) reason = "Core collapse";
                if (reason.Length != 0) data.Set(Key, reason + "\n" + source + "\n" + detail);
                else Clear(data);
            }
            catch (Exception e) { Plugin.ReportFault("Memorial hit", e); }
        }

        internal static void Clear(ZDO data)
        {
            if (data.GetString(Key,"").Length != 0) data.Set(Key,"");
        }

        internal static void Seal(HallFacts facts, ZDO data, string outcome)
        {
            var text = data.GetString(Key,"");
            var fields = text.Length <= 300 ? text.Split('\n') : Array.Empty<string>();
            var loss = new MemorialLoss {end=outcome};
            if (fields.Length == 3)
            {
                loss.cause=Clean(fields[0]); loss.killer=Clean(fields[1]); loss.impact=Clean(fields[2]);
            }
            if (Construct.IsPrefab(data) && data.GetBool(Construct.CoreCollapseKey))
            {
                if (string.IsNullOrEmpty(loss.cause)) loss.cause="Core collapse";
                else if (loss.cause!="Core collapse") loss.end="Core collapsed on impact";
            }
            if (string.IsNullOrEmpty(loss.cause)) loss.cause="Cause not recorded";
            var rows = new HallFacts();
            loss.Describe((label,value)=>rows.Add(0,label,value));
            facts.Rows.InsertRange(0,rows.Rows);
            if (facts.Rows.Count>150) facts.Rows.RemoveRange(150,facts.Rows.Count-150);
        }

        internal void Describe(Action<string,string> add)
        {
            add(Cause,cause);
            if (!string.IsNullOrEmpty(killer)) add(Killer,killer);
            if (!string.IsNullOrEmpty(impact)) add(Impact,impact);
            if (!string.IsNullOrEmpty(end)) add(End,end);
        }

        internal static MemorialLoss Read(HallSnapshot h) => cards.GetValue(h, Load);
        private static MemorialLoss Load(HallSnapshot h)
        {
            var loss = new MemorialLoss();
            var facts=HallFacts.Restore(h.Details);
            if (facts!=null) foreach (var row in facts.Rows)
            {
                if (row.Tab!=0) continue;
                switch (row.Label)
                {
                    case Cause: loss.cause=Clean(row.Value); break;
                    case Killer: loss.killer=Clean(row.Value); break;
                    case Impact: loss.impact=Clean(row.Value); break;
                    case End: loss.end=Clean(row.Value); break;
                }
            }
            if (!string.IsNullOrEmpty(loss.cause)) return loss;
            loss.cause="Cause not recorded";
            // Optional local evidence for legacy records. Match the full permanent key and exact observation.
            try
            {
                string path=Path.Combine(BepInEx.Paths.ConfigPath,"KratyrCompanions",
                    $"Hall-{h.Key.World}-{h.Key.User}-{h.Key.Serial}-{h.Observed}.loss");
                if (File.Exists(path) && new FileInfo(path).Length<=1024)
                {
                    var lines=File.ReadAllLines(path);
                    if (lines.Length==5 && lines[0]==h.Species && lines[1]==h.Name && !string.IsNullOrWhiteSpace(lines[2]))
                    {
                        loss.cause=Clean(lines[2]); loss.killer=Clean(lines[3]); loss.impact=Clean(lines[4]);
                        loss.end="Recovered from the local gameplay log";
                    }
                }
            }
            catch (Exception) { Plugin.Log.LogWarning("Could not read local memorial note."); }
            return loss;
        }
    }
}
