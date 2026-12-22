using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace Kratyr.Taming
{
	// Read prefab reference poses only. Never register a mount or change a creature here.
	internal static class PackReview
	{
		private static string Folder => Path.Combine(BepInEx.Paths.BepInExRootPath, "KratyrTaming-reports", Plugin.Version, "pack");
		internal static void Install()
		{
			new Terminal.ConsoleCommand("kt_dietpreview", "kt_dietpreview TargetPrefab ModelOrDiet - draft a Kratyr diet for a compatible creature", a =>
			{
				try
				{
					if (!ZNetScene.instance || a.Args.Length != 3) throw new FormatException("In a world use kt_dietpreview TargetPrefab ModelPrefab");
					string id = a.Args[1], model = a.Args[2];
					if (!SafeName(id)) throw new FormatException("Use a simple prefab name.");
					var diet = Standalone.Model(model);
					string trial = Path.Combine(Folder,"Combined.trial.yaml");
					if (diet == null && File.Exists(trial))
						SpeciesDocument.Parse(File.ReadAllText(trial)).TryGetValue(model,out diet);
					if (diet?.Policy != "enable") throw new FormatException("Choose a Kratyr diet or species such as Grazers, Deer or Goblin.");
					var obj = ZNetScene.instance.GetPrefab(id);
					bool passive = obj && obj.GetComponent<AnimalAI>();
					if (Check(id,passive).GetComponent<Tameable>()) throw new FormatException("Already has a taming provider.");
					Directory.CreateDirectory(Folder);
					VerifyDiet(diet, new SpeciesRegistry.DietCache());
					string file = Path.Combine(Folder, "Diet-" + id + ".review.yaml");
					Plugin.WriteFile(file, DietDraft(id, diet, passive));
					a.Context.AddString("Review only. Check progression, food and timers in " + file);
				}
				catch (Exception e) { a.Context.AddString(e.Message); }
			});
			new Terminal.ConsoleCommand("kt_fitpreview", "kt_fitpreview Prefab Horizontal|Vertical - write a disabled ground mount draft", a =>
			{
				try
				{
					if (!ZNetScene.instance || a.Args.Length != 3) throw new FormatException("In a world use kt_fitpreview Prefab Horizontal|Vertical");
					string id = a.Args[1];
					var draft = Empty();
					draft.Species.Add(id, Fit(id, a.Args[2]));
					Write(draft, "Fit-" + id + ".review.yaml");
					a.Context.AddString("Disabled draft saved in " + Folder);
				}
				catch (Exception e) { a.Context.AddString(e.Message); }
			});
			new Terminal.ConsoleCommand("kt_review", "Check draft foods, creatures and ground rigs in the current pack", a =>
			{
				try
				{
					if (!ZNetScene.instance) throw new InvalidOperationException("Load a world first.");
					a.Context.AddString(Review() + " " + Folder);
				}
				catch (Exception e) { a.Context.AddString(e.Message); }
			});
		}

		private static MountDocument Empty() => new MountDocument { SchemaVersion = 1, Enabled = false,
			IndividualOverrides = true, Species = new Dictionary<string, MountPlacement>() };

		private static void Write(MountDocument draft, string file)
		{
			string text = MountDocument.Encode(draft);
			MountDocument.Parse(text);
			Directory.CreateDirectory(Folder);
			Plugin.WriteFile(Path.Combine(Folder, file), text);
		}

		private static GameObject Check(string id, bool passive = false)
		{
			var obj = ZNetScene.instance.GetPrefab(id);
			string issue = SpeciesRegistry.ValidateCreature(obj,passive);
			if (issue != null || obj.name != id) throw new FormatException(issue ?? "prefab hash collision");
			if (obj.GetComponent<Growup>()) throw new FormatException("young creature");
			return obj;
		}

		internal static bool SafeName(string id) => !string.IsNullOrEmpty(id) && id.Length <= 100 &&
			id.All(c=>char.IsLetterOrDigit(c) || c=='_' || c=='-');

		internal static string DietDraft(string id, TamingRules diet, bool passive = false)
		{
			var doc = new SpeciesDocument { SchemaVersion=1, Species=new Dictionary<string,SpeciesEntry>
				{ [id]=new SpeciesEntry { Taming=diet, PassiveAnimal=passive } } };
			string text = new SerializerBuilder().WithNamingConvention(CamelCaseNamingConvention.Instance)
				.ConfigureDefaultValuesHandling(DefaultValuesHandling.OmitNull).DisableAliases().Build().Serialize(doc);
			SpeciesDocument.Parse(text);
			return "# Review only. No breeding or mounting changes.\n" + text;
		}

		private static void VerifyDiet(TamingRules rule, SpeciesRegistry.DietCache diets)
		{
			if (rule.Policy != "enable") throw new FormatException("unchanged: " + rule.Policy);
			if (rule.WildFoods == null || rule.MaintenanceFoods == null) throw new FormatException("inspect native diet");
			if (diets.Resolve(rule.WildFoods, null).Count == 0) throw new FormatException("no explicit diet");
			diets.Resolve(rule.MaintenanceFoods, null);
		}

		internal static void FirstCatalog()
		{
			// Only run on a machine with a staged trial and no previous report.
			try
			{
				if (!File.Exists(Path.Combine(Folder,"Combined.trial.yaml")) ||
					File.Exists(Path.Combine(Folder,"ReferenceChecks.tsv"))) return;
				Plugin.Log.LogInfo(Review());
			}
			catch (Exception ex) { Plugin.Log.LogWarning("Pack review: " + ex.GetBaseException().Message); }
		}

		private static string Review()
		{
			if (!Directory.Exists(Folder)) throw new IOException("Generate the review folder first: " + Folder);
			var results = new StringBuilder("Prefab\tCheck\tResult\n");
			int passed = 0, total = 0;
			void Test(string id, string kind, Action check)
			{
				results.Append(id).Append('\t').Append(kind).Append('\t');
				total++;
				try { check(); passed++; results.AppendLine("reference OK"); }
				catch (Exception ex) { results.AppendLine(ex.Message.Replace('\n',' ').Replace('\r',' ')); }
			}
			var diets = new SpeciesRegistry.DietCache();
			var eligible = new HashSet<string>();
			var trial = SpeciesDocument.Parse(File.ReadAllText(Path.Combine(Folder,"Combined.trial.yaml")));
			foreach (var pair in trial)
				Test(pair.Key, "trial diet", () =>
				{
					Check(pair.Key);
					VerifyDiet(pair.Value, diets);
					eligible.Add(pair.Key);
				});
			int validDiets = passed;
			var mounts = Empty();
			foreach (var entry in MountDocument.Parse(MountDocument.Defaults()).Species)
				Test(entry.Key, "shipped rig", () => MountFit.ValidateReference(Check(entry.Key), entry.Value));
			string list = Path.Combine(Folder,"GroundReview.txt");
			if (File.Exists(list))
				foreach (string line in File.ReadLines(list).Take(128))
				{
					var fields = line.Split(' ');
					if (fields.Length != 3 || fields[0] != "kt_fitpreview") continue;
					Test(fields[1], "estimated rig", () => mounts.Species.Add(fields[1], Fit(fields[1],fields[2])));
				}
			Write(mounts, "Mounts.review.yaml");
			// Keep each group well below the serialized mount document limit. Inspect
			// each rig independently, even when the base creature has no usable spine.
			foreach (string family in VariantFamilies)
			{
				var variants = Empty();
				const int limit = 50;
				foreach (string id in eligible.Where(id => VariantOf(id, family)).OrderBy(id => id, StringComparer.Ordinal).Take(limit))
					Test(id, "variant rig", () => variants.Species.Add(id, Fit(id,"Vertical")));
				Write(variants, "Mounts-" + family + ".review.yaml");
			}
			Plugin.WriteFile(Path.Combine(Folder, "ReferenceChecks.tsv"), results.ToString());
			return $"Pack review: {validDiets}/{trial.Count} diets, {passed-validDiets}/{total-trial.Count} rigs passed reference checks. No policies applied.";
		}

		private static readonly string[] VariantFamilies = { "Draugr", "Draugr_Elite", "Draugr_Ranged", "Goblin", "GoblinArcher", "GoblinShaman" };
		internal static bool VariantOf(string id, string family)
		{
			string prefix = family + "_Variant_";
			return SafeName(id) && id.StartsWith(prefix, StringComparison.Ordinal) && id.Length > prefix.Length &&
				id.IndexOf('_', prefix.Length) < 0;
		}

		internal static string SelectBone(IEnumerable<string> names, bool vertical)
		{
			var available = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
			string[] priority = vertical ? new[]{"Spine2","Spine_02","Chest","Spine1","Spine_01","Spine"} :
				new[]{"Spine1","Spine_01","Spine2","Spine_02","Spine","Chest"};
			return priority.FirstOrDefault(available.Contains);
		}

		internal static MountPlacement Fit(string id, string posture) => FitCore(id,posture,true,true,true);
		internal static MountPlacement BeforeLibrary(string id,string posture)=>FitCore(id,posture,true,true);
		internal static MountPlacement PriorFit(string id,string posture) => FitCore(id,posture,id is not ("Fenring" or "Goblin"));
		internal static MountPlacement BeforeArchers(string id,string posture)=>FitCore(id,posture,id!="Goblin");
		private static MountPlacement FitCore(string id,string posture,bool authoredFit,bool familyAliases=false,bool library=false)
		{
			if (posture != "Horizontal" && posture != "Vertical") throw new FormatException("Use Horizontal or Vertical.");
			var obj = Check(id, id == "Deer" || library && Standalone.PassiveCandidate(id));
			if (!library && id is not ("Goblin" or "Fenring" or "Elaking" or "ElakingMole" or "Blob" or "BlobLava" or "Barka")) authoredFit=false;
			if (authoredFit && Standalone.SavedFit(library && Standalone.FitParent(id)=="Shark_TW"?"Shark_TW":id,!library) is MountPlacement authored)
			{
				if (!RideFlight.Supported(id) && (obj.GetComponent<Character>().m_flying || obj.GetComponent<BaseAI>().m_randomFly))
					throw new FormatException("Flying creature.");
				if (id!="Lox" && !MountSettings.MonstrumMount(id) && (obj.GetComponent<Tameable>()?.m_saddle || obj.GetComponentInChildren<Sadle>(true)))
					throw new FormatException("Existing saddle provider.");
				if (library && Standalone.FitBase(id) && authored.Bone.Contains("/"))
				{
					var alias="@"+authored.Bone.Substring(authored.Bone.LastIndexOf('/')+1);
					if (MountFit.Resolve(obj.transform,alias) && MountFit.Resolve(obj.transform,alias)==MountFit.Resolve(obj.transform,authored.Bone))
						authored.Bone=alias;
				}
				if (familyAliases && id=="Fenring" && MountFit.Resolve(obj.transform,"@Spine1") &&
					MountFit.Resolve(obj.transform,"@Spine1")==MountFit.Resolve(obj.transform,authored.Bone))
					authored.Bone="@Spine1";
				if (id=="Blob" && MountFit.Resolve(obj.transform,"@Bone") &&
					MountFit.Resolve(obj.transform,"@Bone")==MountFit.Resolve(obj.transform,authored.Bone))
					authored.Bone="@Bone";
				MountFit.ValidateReference(obj,authored);
				return authored;
			}
			var fit=FitBody(obj,posture,false);
			if (id=="Abomination" && posture=="Horizontal")
			{
				var saved=Standalone.AbominationFit();
				saved.Bone=fit.Bone;
				MountFit.ValidateReference(obj,saved);
				return saved;
			}
			return fit;
		}
		internal static MountPlacement FitBody(GameObject obj,string posture,bool nativeSource)
		{
			var c = obj.GetComponent<Character>();
			var tame = obj.GetComponent<Tameable>();
			if (!c || !obj.GetComponent<BaseAI>() || !RideFlight.Supported(obj.name) && (c.m_flying || obj.GetComponent<BaseAI>().m_randomFly) ||
				!nativeSource && ((tame && tame.m_saddle) || obj.GetComponentInChildren<Sadle>(true))) throw new FormatException("Flight or existing saddle provider.");
			var capsule = obj.GetComponent<CapsuleCollider>();
			if (!capsule) throw new FormatException("Missing body capsule.");
			bool vertical = posture == "Vertical";
			var root = obj.transform;
			if (RideFlight.Hoverer(obj.name) && !vertical)
			{
				// Start from the body capsule so a particular wing rig is not required.
				var top=capsule.center+Vector3.up*(capsule.direction==1 ? Mathf.Max(capsule.height*.5f,capsule.radius) : capsule.radius);
				var offset3=root.TransformVector(top);
				var drake=new MountPlacement { Bone="$body", Pose="native", MaxHeight=RideFlight.Gjall(obj.name)?10f:4.5f,
					Saddle=new[]{offset3.x,offset3.y,offset3.z}, Seat=new[]{offset3.x,offset3.y+.17f,offset3.z} };
				drake.Validate();
				MountFit.ValidateReference(obj,drake);
				return drake;
			}
			var bones = obj.GetComponentsInChildren<SkinnedMeshRenderer>(true).SelectMany(s=>s.bones)
				.Where(b=>b && b.IsChildOf(root)).Distinct().ToArray();
			string choice = SelectBone(bones.Select(b=>b.name), vertical);
			var matches = bones.Where(b=>string.Equals(b.name,choice,StringComparison.OrdinalIgnoreCase)).ToArray();
			if (choice == null || matches.Length != 1) throw new FormatException("Missing or ambiguous spine. Fit manually.");
			var bone = matches[0];
			var direction = vertical ? Vector3.back : Vector3.up;
			float radius = capsule.direction == (vertical ? 2 : 1) ?
				Mathf.Max(capsule.radius, capsule.height * .5f) : capsule.radius;
			var edge = root.TransformPoint(capsule.center + direction * radius);
			float offset = Vector3.Dot(edge - bone.position, root.rotation * direction);
			if (!(offset > 0 && offset <= 2)) throw new FormatException("Uncertain body clearance. Fit manually.");
			float[] Point(float distance) => vertical ? new[]{0f,0f,-distance} : new[]{0f,distance,0f};
			var p = new MountPlacement { Bone = "@" + bone.name, Posture = posture, Pose = vertical ? "attach_chair" : "native",
				Saddle = Point(offset), Seat = Point(offset + .17f), CargoRows = 0 };
			if (vertical) p.Interaction = new[]{0f,1f,-offset};
			p.Validate();
			MountFit.ValidateReference(obj, p);
			return p;
		}
	}
}
