using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using YamlDotNet.Serialization;
using YamlDotNet.RepresentationModel;

namespace Kratyr.Taming
{
	internal static class MigrationPreview
	{
		private static readonly Dictionary<string,string> fields = new(StringComparer.Ordinal)
		{
			["tamingTime"]="durationSeconds", ["fedDuration"]="fedSeconds", ["consumeSearchInterval"]="searchIntervalSeconds",
			["consumeItems"]="wildFoods", ["requiredWorldKeys"]="requiredWorldKeys"
		};
		private static readonly string[] optional =
		{
			"meldurson.LetMeTameYou","Zephyrfit.Taming","com.kratyr.companions","com.kratyr.taming","com.kratyr.legendaryskills","com.kratyr.tweaks",
			"MidnightsFX.StarLevelSystem","MidnightsFX.NetworkPerformanceSystem","balrond.astafaraios.BalrondExtraSkills","cartur.feedingtrough",
			"balrond.astafaraios.BalrondFurRandomizer","balrond.astafaraios.BalrondHumanoidRandomizer","Therzie.Monstrum","gglasgow.elitecreaturesreborn",
			"com.EliteCreaturesPack","marlthon.SeaAnimals","expand_world_factions","DeathMonger.TheGreatestPortal"
		};
		private static string Cell(object value) => Convert.ToString(value,CultureInfo.InvariantCulture)?.Replace("\t"," ").Replace("\r"," ").Replace("\n"," ") ?? "";
		private static void Row(StringBuilder report, params object[] values) => report.AppendLine(string.Join("\t",values.Select(Cell)));
		private static string Digest(byte[] bytes)
		{
			using var sha = SHA256.Create();
			return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","");
		}
		internal static string Rules(string yaml)
		{
			var source = new DeserializerBuilder().WithDuplicateKeyChecking().Build().Deserialize<Dictionary<string,Dictionary<string,object>>>(yaml);
			if (source == null) throw new InvalidDataException("Empty legacy rule file.");
			var groups = new HashSet<string>(source.Keys.Where(k=>k.StartsWith("group_",StringComparison.Ordinal)).Select(k=>k.Substring(6)),StringComparer.Ordinal);
			var species = new HashSet<string>(StringComparer.Ordinal);
			var report = new StringBuilder();
			foreach (var entry in source.OrderBy(x=>x.Key,StringComparer.Ordinal))
			{
				bool group = entry.Key.StartsWith("group_",StringComparison.Ordinal);
				foreach (var part in entry.Key.Split(','))
				{
					string id = part.Trim();
					string scope = group ? "group" : "species";
					if (!group && !species.Add(id)) Row(report,"review","duplicate species",id);
					Row(report,"definition",scope,id);
					if (entry.Value == null) { Row(report,"review",id,"empty definition"); continue; }
					foreach (var kv in entry.Value.OrderBy(x=>x.Key,StringComparer.Ordinal))
					{
						if (kv.Value is not string value) { Row(report,"review",id,kv.Key,"structured value"); continue; }
						if (kv.Key == "groups")
						{
							foreach (var g in value.Split(',').Select(s=>s.Trim()))
								Row(report,groups.Contains(g) ? "group-reference" : "unresolved-group",id,g);
						}
						else if (fields.TryGetValue(kv.Key,out string target))
						{
							bool valid = target == "wildFoods" || target == "requiredWorldKeys" ?
								value.Split(',').All(s=>Regex.IsMatch(s.Trim(),@"^[a-zA-Z0-9_-]+$")) :
								double.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out double n) && n > 0 && !double.IsInfinity(n);
							Row(report,valid ? "candidate-field" : "review",scope,id,kv.Key,target,value);
						}
						else Row(report,"manual-field",scope,id,kv.Key,value);
					}
				}
			}
			Row(report,"summary","groups",groups.Count,"distinct species identifiers",species.Count);
			return report.ToString();
		}

		internal static string Profile(string be)
		{
			var text = new StringBuilder();
			Row(text,"KT profile migration preview",1,"changes planned",0);
			string cfg = Path.Combine(be,"config"), log = Path.Combine(be,"LogOutput.log");
			var versions = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
			var eggs = new SortedSet<string>(StringComparer.Ordinal);
			if (File.Exists(log))
			{
				var loads = new Regex(@"Loading \[(.+?)\] \(([^)]+)\)");
				var egg = new Regex(@"registered ([\w-]+Egg_LMTY)\b",RegexOptions.IgnoreCase);
				using var stream = new FileStream(log,FileMode.Open,FileAccess.Read,FileShare.ReadWrite | FileShare.Delete);
				using var reader = new StreamReader(stream);
				string line;
				while ((line=reader.ReadLine()) != null)
				{
					var match = loads.Match(line);
					if (match.Success) versions[match.Groups[2].Value] = match.Groups[1].Value;
					if (line.Contains("food=LetMeTameYou, saddles=Taming")) Row(text,"legacy ownership","food","LetMeTameYou","saddles","Zephyrfit Taming");
					match=egg.Match(line);
					if (match.Success) eggs.Add(match.Groups[1].Value);
				}
			}
			foreach (string guid in optional) Row(text,"last startup log",guid,versions.TryGetValue(guid,out string v) ? v : "not observed");
			foreach (string egg in eggs) Row(text,"registered egg",egg,"world and character counts require inspection");
			Row(text,"summary","registered egg identifiers",eggs.Count);
			var sources = Directory.EnumerateFiles(cfg,"*",SearchOption.AllDirectories)
				.Where(f=>Regex.IsMatch(f.Substring(cfg.Length+1),@"Zephyrfit|LetMeTameYou|LMTY",RegexOptions.IgnoreCase)).OrderBy(f=>f,StringComparer.Ordinal).ToArray();
			foreach (string file in sources)
			{
				string name = file.Substring(cfg.Length+1);
				using var input = File.OpenRead(file);
				using var sha = SHA256.Create();
				Row(text,"source file",name,input.Length,BitConverter.ToString(sha.ComputeHash(input)).Replace("-",""));
				if (string.Equals(Path.GetFileName(Path.GetDirectoryName(file)),"escrow",StringComparison.OrdinalIgnoreCase) && Path.GetExtension(file).Equals(".json",StringComparison.OrdinalIgnoreCase))
				{
					try
					{
						if (input.Length > 4*1024*1024) throw new InvalidDataException("Escrow exceeds preview limit.");
						using var reader = File.OpenText(file);
						var doc = new YamlStream(); doc.Load(reader);
						var root = (YamlMappingNode)doc.Documents.Single().RootNode;
						var entries = (YamlSequenceNode)root.Children["entries"];
						Row(text,"escrow",name,"entries in current file",entries.Children.Count);
					}
					catch (Exception) { Row(text,"review",name,"unread escrow, preserve original"); }
				}
				if (Path.GetFileName(file).StartsWith("LetMeTameYou_",StringComparison.OrdinalIgnoreCase) &&
					(Path.GetExtension(file).Equals(".yml",StringComparison.OrdinalIgnoreCase) || Path.GetExtension(file).Equals(".yaml",StringComparison.OrdinalIgnoreCase)))
				{
					try { text.Append(Rules(File.ReadAllText(file))); }
					catch (Exception ex) { Row(text,"review",name,"unsupported YAML",ex.GetBaseException().Message); }
				}
			}
			Row(text,"summary","legacy configuration and sidecar files",sources.Length);
			Row(text,"coverage","Profile files and recorded plugin registrations. World, character and escrow contents require separate inspection.");
			return text.ToString();
		}

		internal static bool InventoryItems(byte[] data,out List<(int prefab,ItemDrop.ItemData item)> items)
		{
			items = null;
			if (data == null || data.Length < 6 || data.Length > 4*1024*1024) return false;
			try
			{
				var p = new ZPackage(data);
				int version = p.ReadInt();
				if (version < 108 || version > (int)global::Version.Item.NewCheats) return false;
				int count = p.ReadUShort();
				if (count > 4096) return false;
				var result = new List<(int,ItemDrop.ItemData)>(count);
				for (int i=0;i<count;i++)
				{
					var row = ItemDrop.ItemData.Load(p,(global::Version.Item)version);
					if (row.Item1 == 0 || row.Item2.m_stack < 1) return false;
					result.Add(row);
				}
				if (p.GetPos()!=p.Size()) return false;
				items = result;
				return true;
			}
			catch (Exception) { return false; }
		}
		internal static bool UnpackCargo(string raw,out List<(int prefab,ItemDrop.ItemData item)> contents)
		{
			contents=null;
			if (string.IsNullOrEmpty(raw) || raw.Length>262144) return false;
			try
			{
				var p=new ZPackage(Convert.FromBase64String(raw));
				if (p.Size()<20 || p.ReadInt()!=1514557511 || p.ReadInt()!=1) return false;
				int width=p.ReadInt(),height=p.ReadInt(),length=p.ReadInt();
				if (width<1 || width>128 || height<1 || height>128 || length<6 || length!=p.Size()-p.GetPos()) return false;
				p.SetPos(p.GetPos()-4);
				if (!InventoryItems(p.ReadByteArray(),out var parsed) || parsed.Count>width*height) return false;
				var coordinates=new HashSet<(int,int)>();
				foreach (var entry in parsed)
				{
					var slot=entry.item.m_gridPos;
					if (slot.x<0 || slot.y<0 || slot.x>=width || slot.y>=height || !coordinates.Add((slot.x,slot.y))) return false;
				}
				contents=parsed; return true;
			}
			catch (Exception) { return false; }
		}
		internal static string Fingerprint(ItemDrop.ItemData item)
		{
			using var bytes = new MemoryStream();
			using (var w = new BinaryWriter(bytes, Encoding.UTF8, true))
			{
				w.Write(item.m_stack); w.Write(item.m_quality); w.Write(item.m_variant); w.Write(item.m_durability);
				w.Write(item.m_crafterID); w.Write(item.m_crafterName ?? "");
				w.Write(item.m_worldLevel);
				foreach (var kv in item.m_customData.OrderBy(k=>k.Key,StringComparer.Ordinal))
				{
					w.Write(kv.Key); w.Write(kv.Value ?? "");
				}
			}
			return Digest(bytes.ToArray());
		}
		private static string Mark(string value) => string.IsNullOrEmpty(value) ? "" : Digest(Encoding.UTF8.GetBytes(value));
		internal static string Seal(string report) => report+"sha256\t"+Mark(report)+"\n";

		private static bool Legacy(string id) => id.StartsWith("Zephyrfit_",StringComparison.Ordinal) || id.EndsWith("_LMTY",StringComparison.Ordinal);
		internal static void Install()
		{
			new Terminal.ConsoleCommand("kt_migration_preview","Write a private migration inventory (host world or joining character)",a =>
			{
				if (!ZNet.instance || !ZNetScene.instance || (!ZNet.instance.IsServer() && !Player.m_localPlayer)) { a.Context.AddString("Load a world first."); return; }
				try
				{
					bool host = ZNet.instance.IsServer();
					string report = World(host,out string summary);
					string dir = Path.Combine(BepInEx.Paths.BepInExRootPath,"KratyrTaming-reports");
					Directory.CreateDirectory(dir);
					string path = Path.Combine(dir,(host ? "world-" : "character-")+ZNet.instance.GetWorldUID()+"-"+Guid.NewGuid().ToString("N")+".tsv");
					using (var fs = new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None))
					using (var writer = new StreamWriter(fs,new UTF8Encoding(false))) writer.Write(Seal(report));
					a.Context.AddString(summary);
					a.Context.AddString("Review before removing providers. No saves changed. " + path);
				}
				catch (Exception e) { a.Context.AddString("Migration preview interrupted: "+e.GetBaseException().Message); }
			});
		}
		private static void Escrow(StringBuilder text,Action<string,object> flag)
		{
			int files=0;
			foreach (string path in Directory.EnumerateFiles(BepInEx.Paths.ConfigPath,"*.json",SearchOption.AllDirectories))
			{
				if (!string.Equals(Path.GetFileName(Path.GetDirectoryName(path)),"escrow",StringComparison.OrdinalIgnoreCase)
					|| path.IndexOf("Zephyrfit",StringComparison.OrdinalIgnoreCase)<0) continue;
				files++;
				string name=Path.GetFileName(path);
				try
				{
					if (new FileInfo(path).Length>4*1024*1024) throw new InvalidDataException();
					byte[] contents=File.ReadAllBytes(path);
					var doc=new YamlStream();
					using var reader=new StreamReader(new MemoryStream(contents));
					doc.Load(reader);
					var root=(YamlMappingNode)doc.Documents.Single().RootNode;
					int count=((YamlSequenceNode)root.Children["entries"]).Children.Count;
					Row(text,"escrow",name,count,Digest(contents));
					if (count!=0) flag("outstanding escrow",name);
				}
				catch (Exception) { flag("unread escrow",name); }
			}
			Row(text,"summary","escrow files",files);
		}

		// A tamed juvenile needs a working adult destination, not a second food rule.
		private static bool HasCareRule(UnityEngine.GameObject prefab)
		{
			if (!prefab || !prefab.GetComponent<Character>()) return false;
			if (SpeciesRegistry.TryGet(prefab.name.GetStableHashCode(),out var rule))
				return rule.Rules.Policy=="enable";
			return prefab.GetComponent<Tameable>();
		}

		private static string World(bool host,out string summary)
		{
			var text = new StringBuilder();
			var player = Player.m_localPlayer;
			Row(text,"KT migration preview",2,host ? "world" : "character",ZNet.instance.GetWorldUID(),
				player ? Mark(player.GetPlayerID().ToString(CultureInfo.InvariantCulture)) : "none");
			Row(text,"build",Plugin.Version,Plugin.Passive ? "legacy" : "standalone");
			int flagged=0;
			var counts = new SortedDictionary<string,int>(StringComparer.Ordinal);
			void Flag(string category,object id)
			{
				++flagged;
				counts[category] = counts.TryGetValue(category,out int count) ? count+1 : 1;
				Row(text,"review",category,id);
			}
			var records = host ? CargoRecovery.Records(ZDOMan.instance) : new Dictionary<ZDOID,ZDO>();
			var names = new Dictionary<int,string>();
			string Name(int hash)
			{
				if (!names.TryGetValue(hash,out string name))
				{
					var prefab = ZNetScene.instance.GetPrefab(hash);
					names[hash] = name = prefab ? prefab.name : "unresolved#"+hash;
				}
				return name;
			}
			int tames=0, inventories=0, held=0, legacy=0, stacks=0, packs=0, unresolvedPacks=0, equippedPacks=0;
			var cargoKeys = new[]{(LegacyGuard.MountPackItems,"zf_mount_pack_items_v1"),(LegacyGuard.MountPackItems2,"zf_mount_pack_items2_v1")};
			void Pack(string location,string raw)
			{
				++packs; Flag("legacy packed cargo",location);
				if (!UnpackCargo(raw,out var contents))
				{ ++unresolvedPacks; Flag("unread cargo",location); Row(text,"unread legacy cargo",location,Digest(Encoding.UTF8.GetBytes(raw))); return; }
				Row(text,"legacy cargo",location,contents.Count,Digest(Encoding.UTF8.GetBytes(raw)));
				foreach (var entry in contents)
					Row(text,"cargo stack",location,Name(entry.prefab),entry.item.m_stack,entry.item.m_quality,entry.item.m_durability,entry.item.m_customData.Count,Fingerprint(entry.item));
			}
			foreach (var d in records.Values)
			{
				string prefab = Name(d.GetPrefab());
				bool tame = d.GetBool(ZDOVars.s_tamed);
				float remaining = d.GetFloat(ZDOVars.s_tameTimeLeft,-1);
				long pregnancy = d.GetLong(ZDOVars.s_pregnant);
				if (tame)
				{
					++tames;
					if (!Plugin.Passive && Plugin.Ready)
					{
						var obj = ZNetScene.instance.GetPrefab(d.GetPrefab());
						if (obj && obj.TryGetComponent<Growup>(out var juvenile))
						{
							if (!juvenile.m_inheritTame)
								Flag("juvenile does not inherit tame",d.m_uid);
							else if (!HasCareRule(juvenile.m_grownPrefab))
								Flag("juvenile missing adult taming rule",d.m_uid);
						}
						else if (obj && !HasCareRule(obj))
							Flag("no active taming rule",d.m_uid);
					}
				}
				if (Legacy(prefab)) { ++legacy; Flag("legacy prefab",d.m_uid); }
				if (prefab.StartsWith("unresolved#",StringComparison.Ordinal)) Flag("missing prefab",d.m_uid);
				if (!tame && remaining>=0) Flag("taming progress",d.m_uid);
				if (pregnancy!=0) Flag("pregnancy",d.m_uid);
				long growth=d.GetLong(ZDOVars.s_growStart), start=d.GetLong(LegacyGuard.PregnancyStart,-1);
				if (growth!=0) Flag("growth",d.m_uid);
				bool signed=d.GetBool(LegacyGuard.PregnancySigned);
				bool pending=LegacyGuard.Pending(start,signed);
				if (pending) Flag("legacy pregnancy",d.m_uid);
				int sex=d.GetInt(LegacyGuard.Sex);
				if (sex!=0 && (sex<1 || sex>2 || (d.GetInt(BiologyRuntime.SexKey)!=0 && d.GetInt(BiologyRuntime.SexKey)!=sex)))
					Flag("sex conflict",d.m_uid);
				string saddle=d.GetString(LegacyGuard.EquippedSaddlePrefab), gear=d.GetString(LegacyGuard.EquippedSaddleItem), placement=d.GetString(LegacyGuard.RiderPreset);
				string bag1=d.GetString(LegacyGuard.MountPackItem), bag2=d.GetString(LegacyGuard.MountPackItem2);
				if (saddle.Length!=0 || gear.Length!=0) Flag("legacy saddle",d.m_uid);
				if (placement.Length!=0) Flag("legacy placement",d.m_uid);
				if (bag1.Length!=0 || bag2.Length!=0) Flag("legacy bag item",d.m_uid);
				if (tame || remaining >= 0 || pregnancy != 0 || growth!=0 || pending || bag1.Length!=0 || bag2.Length!=0 || sex!=0 || saddle.Length!=0 || gear.Length!=0 || placement.Length!=0 || Legacy(prefab) || prefab.StartsWith("unresolved#",StringComparison.Ordinal))
					Row(text,"object",d.m_uid,prefab,"level",d.GetInt(ZDOVars.s_level,1),"health",d.GetFloat(ZDOVars.s_health,-1),
						"tamed",tame,"name",d.GetString(ZDOVars.s_tamedName),"remaining",remaining,"pregnant",pregnancy,"growth",growth,
						"KC owner",d.GetLong("KratyrCompanions.Owner"),"KC borrower",d.GetLong("KratyrCompanions.Borrower"),"saddled",d.GetBool(ZDOVars.s_haveSaddleHash),
						"legacy sex",sex,"legacy pregnancy start",start,"legacy saddle",saddle,"saddle digest",Mark(gear),"placement digest",Mark(placement),
						"legacy signed",signed,"bag 1",Mark(bag1),"bag 2",Mark(bag2),"KT sex",d.GetInt(BiologyRuntime.SexKey),
						"KT pregnancy",Mark(d.GetString(Reproduction.Pregnancy)),"KT lineage",Mark(d.GetString(Reproduction.Record)),
						"KT gear",d.GetString(GroundMount.Gear),"KT bags",d.GetString(GroundMount.Bags),"KT cargo",Mark(d.GetString(MountCargo.Token)));
				if (d.GetBool(LegacyGuard.MountPacks) || d.GetInt(LegacyGuard.MountPackPairs)>0)
				{
					++equippedPacks; Flag("equipped legacy bags",d.m_uid);
					Row(text,"equipped bag carrier",d.m_uid,prefab,"pairs",d.GetInt(LegacyGuard.MountPackPairs,1),"width",d.GetInt(LegacyGuard.MountPackWidth),"height",d.GetInt(LegacyGuard.MountPackHeight));
				}
				foreach (var (hash,key) in cargoKeys)
				{
					var cargo=d.GetByteArray(hash);
					if (cargo==null || cargo.Length==0) continue;
					Flag("equipped cargo",d.m_uid);
					if (!InventoryItems(cargo,out var cargoItems)) { ++unresolvedPacks; Row(text,"unread equipped cargo",d.m_uid,key,Digest(cargo)); continue; }
					Row(text,"equipped cargo",d.m_uid,key,cargoItems.Count,Digest(cargo));
					foreach (var entry in cargoItems)
						Row(text,"cargo stack",d.m_uid,key,Name(entry.prefab),entry.item.m_stack,entry.item.m_quality,entry.item.m_durability,entry.item.m_customData.Count,Fingerprint(entry.item));
				}
				var drop=Legacy(prefab) ? d.GetByteArray(ZDOVars.s_itemData) : null;
				if (drop!=null)
				{
					try
					{
						var p=new ZPackage(drop); int version=p.ReadByte();
						if (version<108 || version>(int)global::Version.Item.NewCheats) throw new InvalidDataException();
						var item=ItemDrop.ItemData.Load(p,(global::Version.Item)version).Item2;
						if (p.GetPos()!=p.Size()) throw new InvalidDataException();
						Row(text,"dropped stack",d.m_uid,prefab,item.m_stack,item.m_quality,item.m_durability,item.m_customData.Count,Fingerprint(item));
						if (item.m_customData.TryGetValue("zf_pack_cargo_v1",out string raw)) Pack(d.m_uid.ToString(),raw);
					}
					catch (Exception) { Row(text,"unread dropped stack",d.m_uid,prefab,Digest(drop)); }
				}
				byte[] bytes = d.GetByteArray(ZDOVars.s_items);
				if (bytes == null || bytes.Length == 0) continue;
				++inventories;
				Row(text,"inventory digest",d.m_uid,prefab,Digest(bytes));
				if (!InventoryItems(bytes,out var list)) { ++held; Flag("unread inventory",d.m_uid); Row(text,"unread inventory",d.m_uid,prefab,bytes.Length,Digest(bytes)); continue; }
				foreach (var tuple in list)
				{
					string name = Name(tuple.prefab);
					if (tuple.item.m_customData.TryGetValue("zf_pack_cargo_v1",out string raw)) Pack(d.m_uid + "/" + tuple.item.m_gridPos,raw);
					if (Legacy(name) || name.StartsWith("unresolved#",StringComparison.Ordinal))
					{ ++stacks; Flag("legacy or missing item",d.m_uid); Row(text,"inventory stack",d.m_uid,name,tuple.item.m_stack,tuple.item.m_quality,tuple.item.m_durability,tuple.item.m_customData.Count,Fingerprint(tuple.item)); }
				}
			}
			if (player) foreach (var item in player.GetInventory().GetAllItems())
			{
				string id = item.m_dropPrefab ? item.m_dropPrefab.name : "unresolved";
				if (item.m_customData.TryGetValue("zf_pack_cargo_v1",out string raw)) Pack("local character/"+item.m_gridPos,raw);
				if (Legacy(id) || id=="unresolved") Flag("character legacy or missing item",id);
				Row(text,"local character stack",id,item.m_stack,item.m_quality,item.m_durability,item.m_customData.Count,Fingerprint(item));
			}
			if (player) Row(text,"local character skills",SkillArchive.Preview(player));
			if (host) Escrow(text,Flag);
			summary = (host ? $"World: {tames} tames, {inventories} inventories" : "Local character only") +
				$". Review flags: {flagged}. " + string.Join(", ",counts.Select(p=>p.Key+" "+p.Value));
			Row(text,"summary","review flags",flagged);
			Row(text,"summary","packed legacy bags",packs,"equipped carriers",equippedPacks,"unread bag payloads",unresolvedPacks);
			Row(text,"summary","world records",records.Count,"tamed",tames,"legacy objects",legacy,"native inventories",inventories,
				"unread inventories",held,"legacy or unresolved inventory stacks",stacks);
			Row(text,"coverage",host ? "Host ZDOs in all zones; native inventory formats 108-110; local host character if present. Remote/offline characters, escrow, legacy-specific metadata, and older inventory formats require review." : "Local character only. No world or other character coverage.");
			return text.ToString();
		}
	}
}
