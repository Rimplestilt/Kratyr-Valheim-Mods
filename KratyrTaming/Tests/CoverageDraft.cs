using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using Kratyr.Taming;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

// Offline only. No activation or modification of host policies.
internal static class CoverageDraft
{
    private static string[] Csv(string value) => (value ?? "").Split(',').Select(s => s.Trim())
        .Where(s => s.Length != 0).Distinct(StringComparer.Ordinal).ToArray();

    private static string Field(Dictionary<string,object> row, string key) =>
        row.TryGetValue(key, out var v) ? Convert.ToString(v, CultureInfo.InvariantCulture) : "";

    private static float? Seconds(string text) => text == "" ? (float?)null :
        float.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture);

    internal static Dictionary<string,Dictionary<string,object>> Expand(string yaml)
    {
        var rows = new DeserializerBuilder().WithDuplicateKeyChecking().Build()
            .Deserialize<Dictionary<string,Dictionary<string,object>>>(yaml);
        var result = new Dictionary<string,Dictionary<string,object>>();
        foreach (var pair in rows)
        {
            if (pair.Key.StartsWith("group_", StringComparison.Ordinal)) continue;
            var fields = new Dictionary<string,object>();
            void Merge(Dictionary<string,object> source)
            {
                foreach (var entry in source) fields[entry.Key] = entry.Value;
            }
            if (rows.TryGetValue("group_Default", out var defaults)) Merge(defaults);
            foreach (string group in Csv(Field(pair.Value,"groups")))
            {
                if (!rows.TryGetValue("group_" + group, out var rule))
                    throw new FormatException("Unknown group " + group + " for " + pair.Key);
                Merge(rule);
            }
            Merge(pair.Value);
            foreach (string name in Csv(pair.Key)) result.Add(name, fields);
        }
        return result;
    }

    internal static string ConvertRule(string id, Dictionary<string,object> row, string ai,
        HashSet<string> forbidden, Dictionary<string,SpeciesEntry> output)
    {
        if (forbidden.Contains(id) || forbidden.Contains("*") ||
            (row.ContainsKey("removeTameable") && !Field(row,"removeTameable").Equals("false",StringComparison.OrdinalIgnoreCase)) ||
            Csv(Field(row,"groups")).Any(g => g == "Bosses" || g == "MiniBosses") ||
            new[]{"summon","_fader","hildir","boss","rootspawn","kvastur"}.Any(s=>id.IndexOf(s,StringComparison.OrdinalIgnoreCase)>=0))
            return "excluded";
        if (ai != "MonsterAI") return ai == null ? "missing" : "AI review";
        if (row.ContainsKey("trade")) return "trade review";
        string[] foods = Csv(Field(row,"consumeItems"));
        if (foods.Length == 0) return "diet review";
        var rules = new TamingRules {
            Policy = "enable", WildFoods = foods, MaintenanceFoods = foods,
            DurationSeconds = Seconds(Field(row,"tamingTime")), FedSeconds = Seconds(Field(row,"fedDuration")),
            SearchIntervalSeconds = Seconds(Field(row,"consumeSearchInterval")),
            RequiredWorldKeys = Csv(Field(row,"requiredWorldKeys"))
        };
        rules.Validate();
        output.Add(id, new SpeciesEntry { Taming = rules });
        return "draft";
    }

    internal static string Family(string id) => Standalone.Family(id);

    internal static void Merge(SpeciesDocument doc, Dictionary<string,SpeciesEntry> entries,
        Dictionary<string,string> models)
    {
        doc.Groups ??= new Dictionary<string,RuleGroup>();
        var assigned = new Dictionary<string,string>();
        foreach (var pair in entries)
        {
            if (doc.Species.ContainsKey(pair.Key)) continue;
            string model = models[pair.Key];
            if (!assigned.TryGetValue(model, out var key))
            {
                key = "pack_" + model;
                while (doc.Groups.ContainsKey(key)) key += "_";
                doc.Groups.Add(key,new RuleGroup { Taming=pair.Value.Taming });
                assigned.Add(model,key);
            }
            doc.Species.Add(pair.Key, new SpeciesEntry { Groups=new[]{key} });
        }
    }

    internal static void Export(string be, string destination)
    {
        string cfg = Path.Combine(be,"config");
        var catalog = File.ReadLines(Path.Combine(cfg,"KratyrTaming","SpeciesCatalog.tsv")).Skip(1)
            .Select(line=>line.Split('\t')).ToDictionary(a=>a[0]);
        var source = Expand(File.ReadAllText(Path.Combine(cfg,"LetMeTameYou_DefaultTameList.yml")));
        var cfgLines = File.ReadAllLines(Path.Combine(cfg,"Zephyrfit.Taming.cfg"));
        string[] Setting(string key) => Csv(cfgLines.Single(line=>line.StartsWith(key+" = ",StringComparison.Ordinal)).Substring(key.Length+3));
        var forbidden = new HashSet<string>(Setting("Forbidden prefabs"),StringComparer.OrdinalIgnoreCase);
        var allowed = Setting("Allowed prefabs");
        var mounts = new HashSet<string>(Setting("Allowed mounted prefabs"));
        mounts.ExceptWith(Setting("Forbidden mounted prefabs"));
        var rows = new Dictionary<string,SpeciesEntry>();
        // Explicit optional mod proposals only. Never infer a diet for arbitrary spawns.
        var analogues = new Dictionary<string,string> {
            ["FenringMage_TW"]="Fenring_Cultist", ["GoblinMage_TW"]="GoblinShaman",
            ["GreydwarfMage_TW"]="Greydwarf_Shaman", ["ObsidianGolem_TW"]="StoneGolem",
            ["SkeletonMage_TW"]="Skeleton_Poison", ["RottingElk_TW"]="Draugr",
            ["Crawler_TW"]="Seeker", ["Greydwarf_Frozen"]="Greydwarf",
            ["Greydwarf_Shaman_Frozen"]="Greydwarf_Shaman", ["Bat_Swamp"]="Bat",
            ["BlobFrost"]="Blob", ["ECP_GreydwarfSlinger"]="Greydwarf",
            ["ECP_SkeletonAxeman"]="Skeleton", ["ECP_SkeletonBonebreaker"]="Skeleton",
            ["ECP_SkeletonBowman"]="Skeleton", ["ECP_SkeletonCrossbowman"]="Skeleton",
            ["ECP_SkeletonCutthroat"]="Skeleton", ["ECP_SkeletonHalberdier"]="Skeleton",
            ["ECP_SkeletonSpearman"]="Skeleton", ["ECP_SkeletonSwordsman"]="Skeleton",
            ["SA_BlueShark"]="Serpent", ["SA_HammerHeadShark"]="Serpent",
            ["SA_HumboldtSquid"]="Serpent", ["SA_TigerShark"]="Serpent", ["Shark_TW"]="Serpent"
        };
        var models = new Dictionary<string,string>();
        var modded = new Dictionary<string,SpeciesEntry>();
        var report = new StringBuilder("Prefab\tAI\tObserved tameable\tTaming\tZephyr mount list\tGround riding review\n");
        var counts = new Dictionary<string,int>();
        var checks = new List<string>();
        using var stream = typeof(SpeciesDocument).Assembly.GetManifestResourceStream("KratyrTaming.Mounts.yaml");
        using var reader = new StreamReader(stream);
        var profiles = MountDocument.Parse(reader.ReadToEnd());
        foreach (string id in catalog.Keys.Union(source.Keys).Union(mounts).OrderBy(s=>s,StringComparer.Ordinal))
        {
            catalog.TryGetValue(id, out var entry);
            var ai = entry?[1];
            string status = !source.TryGetValue(id,out var row) ? "unmapped" :
                !allowed.Contains("*") && !allowed.Contains(id) ? "excluded" : ConvertRule(id,row,ai,forbidden,rows);
            if (source.ContainsKey(id)) counts[status] = counts.TryGetValue(status,out int n) ? n+1 : 1;
            string model = analogues.TryGetValue(id,out var analogue) ? analogue : Family(id);
            if (status=="unmapped" && entry?[2]=="no" && model!=null && !forbidden.Contains(model) &&
                source.TryGetValue(model,out var diet) && (allowed.Contains("*") || allowed.Contains(id)) &&
                ConvertRule(id,diet,ai,forbidden,modded)=="draft")
            {
                models.Add(id,model);
                status="optional analogue: "+model;
            }
            string riding = profiles.Species.ContainsKey(id) ? "existing profile" : "";
            if (mounts.Contains(id))
            {
                if (forbidden.Contains(id) || status == "excluded") riding = "excluded";
                else if (ai != "MonsterAI") riding = ai == null ? "missing" : "AI review";
                else if (new[]{"Lox","Asksvin","Moose"}.Contains(id)) riding = "check native saddle";
                else if (new[]{"Seal","Serpent","Hatchling","Gjall","Volture","Seeker"}.Contains(id)) riding = "special movement review";
                else if (riding == "") { riding = "needs fit"; checks.Add(id); }
            }
            if (!mounts.Contains(id) && !forbidden.Contains(id) && ai=="MonsterAI" &&
                new[]{"GrizzlyBear_TW","Razorback_TW","Prowler_TW","ObsidianGolem_TW","FenringMage_TW","RottingElk_TW","GoblinArcher","GoblinShaman","Greydwarf","Draugr","Draugr_Elite","TrollFrost"}.Contains(id))
            {
                riding="optional fit"; checks.Add(id);
            }
            report.AppendLine(string.Join("\t",id,ai,entry?[2],status,mounts.Contains(id)?"yes":"",riding));
        }
        // Keep explicitly configured KT species and biology in the combined trial file.
        var serializer = new SerializerBuilder().WithNamingConvention(CamelCaseNamingConvention.Instance)
            .ConfigureDefaultValuesHandling(DefaultValuesHandling.OmitNull).DisableAliases().Build();
        string yaml = "# REVIEW ONLY. Standalone diet/timer draft. Reconcile existing settings before use.\n" +
            serializer.Serialize(new SpeciesDocument { SchemaVersion=1, Species=rows });
        SpeciesDocument.Parse(yaml);
        var standalone = new SpeciesDocument { SchemaVersion=1, Species=new Dictionary<string,SpeciesEntry>() };
        Merge(standalone,modded,models);
        string extra = "# OPTIONAL analogues, see Coverage.tsv. Review balance before merging.\n" +
            serializer.Serialize(standalone);
        SpeciesDocument.Parse(extra);
        var current = File.ReadAllText(Path.Combine(cfg,"KratyrTaming","Species.yaml"));
        SpeciesDocument.Parse(current);
        var combined = new DeserializerBuilder().WithNamingConvention(CamelCaseNamingConvention.Instance)
            .WithDuplicateKeyChecking().Build().Deserialize<SpeciesDocument>(current);
        foreach (var pair in rows)
            if (!combined.Species.ContainsKey(pair.Key)) combined.Species.Add(pair.Key, pair.Value);
        Merge(combined,modded,models);
        string trial = "# DISPOSABLE WORLD ONLY. Existing KT rules take precedence. Verify ReferenceChecks.tsv first.\n" +
            serializer.Serialize(combined);
        var resolved = SpeciesDocument.Parse(trial);
        System.Console.WriteLine($"{modded.Count} optional analogues, {resolved.Count} combined species, {trial.Length} characters.");
        if (Directory.Exists(destination) || File.Exists(destination)) throw new IOException("Use a new review folder.");
        Directory.CreateDirectory(destination);
        void Save(string name,string contents)
        {
            using var file = new FileStream(Path.Combine(destination,name), FileMode.CreateNew, FileAccess.Write);
            using var writer = new StreamWriter(file);
            writer.Write(contents);
        }
        Save("Species.review.yaml",yaml);
        Save("Modded.review.yaml",extra);
        Save("Combined.trial.yaml",trial);
        Save("Coverage.tsv",report.ToString());
        Save("GroundReview.txt",string.Join(Environment.NewLine,checks.Select(s=>"kt_fitpreview " + s +
            (new[]{"Goblin","GoblinBrute","Fenring","StoneGolem","ObsidianGolem_TW","FenringMage_TW","GoblinArcher","GoblinShaman","Greydwarf","Draugr","Draugr_Elite","TrollFrost"}.Contains(s) ? " Vertical" : " Horizontal"))));
        System.Console.WriteLine($"{catalog.Count} registered, {mounts.Count} mount entries, {source.Count} legacy species: " +
            string.Join(", ",counts.Select(p=>p.Key+"="+p.Value)));
    }
}
