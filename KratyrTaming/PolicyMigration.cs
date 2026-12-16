using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using YamlDotNet.RepresentationModel;
using YamlDotNet.Serialization;

namespace Kratyr.Taming
{
	// This command-line path is never invoked by the game. A bundle is a frozen, reversible policy change.
	internal static class PolicyMigration
	{
		private static readonly (string source,string target)[] timers =
			{("tamingTime","durationSeconds"),("fedDuration","fedSeconds"),("consumeSearchInterval","searchIntervalSeconds")};
		private static string Hash(byte[] bytes)
		{
			using var sha=SHA256.Create();
			return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","");
		}
		private static byte[] Bytes(string path)
		{
			if (new FileInfo(path).Length > 1024*1024) throw new InvalidDataException("Policy input exceeds one MiB.");
			return File.ReadAllBytes(path);
		}
		private static string Utf8(byte[] bytes)
		{
			using var r=new StreamReader(new MemoryStream(bytes),new UTF8Encoding(false,true),true);
			return r.ReadToEnd();
		}
		private static void New(string path,byte[] bytes)
		{
			using var f=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
			f.Write(bytes,0,bytes.Length); f.Flush(true);
		}
		internal static string Prepare(string legacy,string policy,string bundle,string[] species)
		{
			if (Directory.Exists(bundle) || File.Exists(bundle)) throw new IOException("Choose a new review bundle directory.");
			var requested=new HashSet<string>(species,StringComparer.Ordinal);
			if (requested.Count==0 || requested.Count!=species.Length || requested.Any(s=>string.IsNullOrWhiteSpace(s))) throw new InvalidDataException("Select unique, explicit species IDs.");
			var original=Bytes(policy);
			var legacyBytes=Bytes(legacy);
			var target=Utf8(original);
			SpeciesDocument.Parse(target);
			var parser=new YamlDotNet.Core.Parser(new StringReader(target));
			while (parser.MoveNext())
				if (parser.Current is YamlDotNet.Core.Events.AnchorAlias)
					throw new InvalidDataException("Expand aliases in the copied policy before preparing a species-specific edit.");
			var source=new DeserializerBuilder().WithDuplicateKeyChecking().Build().Deserialize<Dictionary<string,Dictionary<string,object>>>(Utf8(legacyBytes));
			var stream=new YamlStream();
			stream.Load(new StringReader(target));
			var doc=(YamlMappingNode)((YamlMappingNode)stream.Documents.Single().RootNode).Children["species"];
			var changes=new StringBuilder();
			foreach (var id in requested.OrderBy(s=>s,StringComparer.Ordinal))
			{
				var matches=source.Where(pair=>!pair.Key.StartsWith("group_",StringComparison.Ordinal) && pair.Key.Split(',').Any(k=>k.Trim()==id)).ToArray();
				if (matches.Length!=1 || matches[0].Value==null || !doc.Children.TryGetValue(id,out var node) || node is not YamlMappingNode entry)
					throw new InvalidDataException("Both files must contain one explicit reviewed entry for "+id);
				if (!entry.Children.TryGetValue("taming",out var existing)) entry.Add("taming",existing=new YamlMappingNode());
				if (existing is not YamlMappingNode taming) throw new InvalidDataException("Invalid target taming entry.");
				int found=0;
				foreach (var mapping in timers)
				{
					if (!matches[0].Value.TryGetValue(mapping.source,out var raw)) continue;
					if (raw is not string value || !float.TryParse(value,NumberStyles.Float,CultureInfo.InvariantCulture,out var n) || !(n>0) || float.IsInfinity(n))
						throw new InvalidDataException("Invalid "+mapping.source+" on "+id);
					++found;
					value=n.ToString("R",CultureInfo.InvariantCulture);
					var prior=taming.Children.TryGetValue(mapping.target,out var old) ? ((YamlScalarNode)old).Value : "(inherited)";
					if (prior==value) continue;
					changes.AppendLine(id+"\t"+mapping.target+"\t"+prior+"\t"+value);
					taming.Children[mapping.target]=new YamlScalarNode(value);
				}
				if (found==0) throw new InvalidDataException(id+" has no explicit legacy timer. Group-derived values require review.");
			}
			byte[] candidate=original;
			if (changes.Length!=0)
			{
				using var sw=new StringWriter(CultureInfo.InvariantCulture);
				stream.Save(sw,false);
				string proposed=sw.ToString();
				SpeciesDocument.Parse(proposed);
				candidate=new UTF8Encoding(false).GetBytes(proposed);
			}
			string path=Path.GetFullPath(bundle);
			string stage=path+"."+Guid.NewGuid().ToString("N")+".tmp";
			Directory.CreateDirectory(stage);
			New(Path.Combine(stage,"before.yaml"),original);
			New(Path.Combine(stage,"after.yaml"),candidate);
			New(Path.Combine(stage,"journal.tsv"),Encoding.UTF8.GetBytes("KT policy migration v1\n"+Hash(original)+"\n"+Hash(candidate)+"\n"+Hash(legacyBytes)+"\n"+changes));
			Directory.Move(stage,path);
			return changes.Length==0 ? "Selected timers already match." : changes.ToString().TrimEnd();
		}
		internal static string Commit(string policy,string bundle,bool rollback)
		{
			var journal=File.ReadAllLines(Path.Combine(bundle,"journal.tsv"));
			if (journal.Length<4 || journal[0]!="KT policy migration v1") throw new InvalidDataException("Unsupported journal.");
			var before=Bytes(Path.Combine(bundle,"before.yaml")); var after=Bytes(Path.Combine(bundle,"after.yaml"));
			if (Hash(before)!=journal[1] || Hash(after)!=journal[2]) throw new InvalidDataException("Bundle input or candidate changed.");
			SpeciesDocument.Parse(Utf8(after)); SpeciesDocument.Parse(Utf8(before));
			string path=Path.GetFullPath(policy);
			using var guard=new FileStream(path+".kt-migration.lock",FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None,1,FileOptions.DeleteOnClose);
			string current=Hash(Bytes(path));
			string want=rollback ? journal[1] : journal[2];
			if (current==want) return "Already at the requested revision.";
			if (current!=(rollback ? journal[2] : journal[1])) throw new InvalidDataException("Target changed since the preview. Prepare a new bundle.");
			string temp=path+"."+Guid.NewGuid().ToString("N")+".tmp";
			try { New(temp,rollback ? before : after); File.Replace(temp,path,null); }
			finally { if (File.Exists(temp)) File.Delete(temp); }
			return rollback ? "Original policy restored." : "Reviewed timers applied.";
		}
	}
}
