using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Item = ItemDrop.ItemData;

namespace Kratyr.Companions
{
	internal static partial class ConstructWorkbench
	{
		private const string PresetKey = "KC.Bench.Presets.1";
		private static readonly List<string> savedRecipes = new();
		private static readonly Dictionary<string,(string[] Fields,bool Kit,bool Valid,string Title)> cards = new();
		private static readonly List<(string Name,Item Item,Inventory Source)> copies = new();
		private static string selectedPreset, deleting;
		private static KitMatch match;
		private static bool copying;
		private static double scanAfter;

		private static void ResetPresets()
		{
			savedRecipes.Clear();
			copies.Clear();
			cards.Clear();
			selectedPreset = deleting = null;
			match = null;
			copying = false;
			scanAfter = 0;
		}

		private static void ReadPresets(Player player)
		{
			savedRecipes.Clear();
			if (player.m_customData.TryGetValue(PresetKey,out var value))
				savedRecipes.AddRange(value.Split(new[]{'\n'},StringSplitOptions.RemoveEmptyEntries));
		}

		private static void SavePreset(string code)
		{
			if (string.IsNullOrEmpty(code)) { status = "This component does not have a current crafting recipe."; return; }
			var player = Player.m_localPlayer;
			ReadPresets(player);
			if (savedRecipes.Contains(code)) { status = "Already saved in Presets."; return; }
			savedRecipes.Insert(0,code);
			player.m_customData[PresetKey] = string.Join("\n",savedRecipes);
			status = "Saved to Presets.";
			deleting = null;
		}

		private static BenchRecipe Recipe(Item item)
		{
			if (!(ConstructAssembly.PartType(item) is ConstructPart part) || !ConstructAssembly.FinishedPart(item,part)
				|| !ConstructAssembly.TryPart(item,part,out var mix)) return null;
			var shape = part == ConstructPart.Chassis ? ConstructAssembly.FrameShape(item) : null;
			var recipe = new BenchRecipe(part,mix,shape != null ? ConstructAssembly.Plating(item) :
				part == ConstructPart.Joints ? ConstructAssembly.JointExtras(item) ?? JointMaterials.DefaultBindings : "",
				shape,shape == null ? 0 : ConstructPockets.Purchased(item,shape),FormPaint.Read(item));
			return recipe.Valid ? recipe : null;
		}

		private static void SavePlan(ConstructPart part,PartChoice choice,string mix)
		{
			if (choice.Blank != null && ConstructAssembly.TryPart(choice.Blank,part,out var installed))
				mix = installed + choice.Additions;
			var shape = part == ConstructPart.Chassis ? choice.Chassis : null;
			var extras = shape != null ? choice.UsePlating ? choice.Plates : "" :
				part != ConstructPart.Joints ? "" : choice.Blank == null ? choice.Binder + choice.Reinforcement :
				ConstructAssembly.JointExtras(choice.Blank) ?? JointMaterials.DefaultBindings;
			var recipe = new BenchRecipe(part,mix,extras,shape,shape == null ? 0 :
				choice.Blank == null ? choice.Slots : ConstructPockets.Purchased(choice.Blank,shape),choice.Input(part).Paint);
			SavePreset(recipe.Valid ? recipe.Code : null);
		}

		private static string ModuleCode(Item item) => $"{(int)ConstructModules.ItemKind(item)}:{ConstructModules.Tier(item)}:{(ConstructModules.IsGilded(item) ? 1 : 0)}";
		private static string KitCode(Item kit)
		{
			if (!ConstructAssembly.TryKit(kit,out var spec) || ConstructAssembly.KitMissing(kit) != 0) return null;
			kit.m_customData.TryGetValue(GolemComponentSnapshot.Key(ConstructPart.Chassis),out var raw);
			int paint = FormPaint.Read(GolemComponentSnapshot.Read(raw));
			return KitCode(spec, ConstructPockets.Purchased(kit,spec.Chassis),kit,paint);
		}

		private static string KitCode(ConstructMaterials spec,int slots,Item kit=null,int paint=0)
		{
			var codes = new string[3+modules.Length];
			foreach (var part in CraftTabs)
			{
				var frame = part == ConstructPart.Chassis;
				var recipe = new BenchRecipe(part,spec.Part(part),frame ? spec.Plating :
					part == ConstructPart.Joints ? spec.JointBindings + spec.Reinforcement : "",
					frame ? spec.Chassis : null,frame ? slots : 0,frame ? paint : 0);
				if (!recipe.Valid) return null;
				codes[(int)part] = recipe.Code;
			}
			for (int i=0;i<modules.Length;i++)
			{
				if (kit==null)
				{
					if (modules[i]!=null) codes[3+i] = ModuleCode(modules[i]);
					continue;
				}
				if (ConstructModules.KitKind(kit,i)==ModuleKind.Empty) continue;
				if (!ConstructModules.Unpack(kit,out var module,i)) return null;
				codes[3+i] = ModuleCode(module);
			}
			return string.Join(";",codes);
		}

		private static string Describe(BenchRecipe r) => r.Part switch
		{
			ConstructPart.Core => "Core · " + CoreFabrication.Summary(r.Mix),
			ConstructPart.Joints => "Joints · " + MaterialSummary(r.Mix) + " · " +
				JointMaterials.Summary(r.Extras.Substring(0,ConstructMaterials.JointResin),r.Extras.Substring(ConstructMaterials.JointResin)),
			_ => $"{r.Shape.Name} form · {r.Slots} slots · {MaterialSummary(r.Mix)}" +
				(r.Extras.Length == 0 ? "" : " · Plating " + MaterialSummary(r.Extras)) + (r.Paint == 0 ? "" : " · " + FormPaint.Name(r.Paint))
		};

		private static void LoadRecipe(BenchRecipe r)
		{
			var shape = r.Shape?.CraftChoice;
			if (shape != null && !ConstructAssembly.ImageKnown(Player.m_localPlayer,shape))
			{ status = "Discover this form's catalyst first."; return; }
			SetPage(Page.Craft);
			tab = r.Part;
			craftingStorage = false;
			var plan = new PartChoice();
			if (r.Shape != null)
			{
				SelectChassis(shape);
				plan.Chassis = shape;
				plan.Slots = r.Slots;
				plan.Paint = r.Paint;
				plan.Plates = r.Extras;
				plan.PlatingOpen = plan.UsePlating = r.Extras.Length > 0;
				chassisPlans[shape.Id] = plan;
			}
			if (r.Part == ConstructPart.Joints)
			{
				plan.Binder = r.Extras.Substring(0,ConstructMaterials.JointResin);
				plan.Reinforcement = r.Extras.Substring(ConstructMaterials.JointResin);
			}
			if (r.Part == ConstructPart.Core) r.Mix.Substring(1).Split('.').CopyTo(plan.CoreSelection,0);
			else plan.Additions = r.Mix;
			plans[(int)tab] = plan;
			status = r.Shape?.LegacyRandom == true ? "Legacy Troll preset loaded as Rock. Review the form before crafting."
				: "Preset loaded. Review the materials before crafting.";
		}

		private static IEnumerable<(Inventory Source,string Name)> Sources(Inventory pack)
		{
			yield return (pack,"Inventory");
			if (PersonalGolemStorage.Bag is Inventory bag) yield return (bag,"Personal storage");
			if (ConstructStorage.Contents is Inventory shared) yield return (shared,"Bench storage");
			foreach (var source in NearbyBenchCraft.Supplies(pack,MaterialBench,false))
				if (source != null && source != pack && source != ConstructStorage.Contents) yield return (source,"Nearby chest");
		}

		private sealed class KitMatch
		{
			internal readonly ConstructAssembly.PartInput[] Parts = new ConstructAssembly.PartInput[3];
			internal readonly Item[] Modules = new Item[modules.Length];
			internal readonly Inventory[] Origins = new Inventory[modules.Length];
			internal readonly HashSet<Inventory> Chests = new();
			internal readonly List<string> Lines = new();
			internal readonly HashSet<Item> Used = new();
			internal readonly List<BenchRecipe> Missing = new();
			internal bool Ready = true;
			internal KitMatch(Inventory pack,string[] codes)
			{
				var sources = Sources(pack).ToArray();

				for (int i=0;i<codes.Length;i++)
				{
					if (codes[i].Length == 0) continue;
					var recipe = i<3 ? BenchRecipe.Parse(codes[i]) : null;
					var fields = codes[i].Split(':');
					string name = recipe != null ? Describe(recipe) : $"Slot {i-2} · {(fields[2]=="1"?"Gilded ":"")}{ConstructModules.Name((ModuleKind)int.Parse(fields[0]))} tier {fields[1]}";
					bool found = false;
					foreach (var (source,place) in sources)
					{
						foreach (var item in source.GetAllItems())
						{
							if (Used.Contains(item) || item.m_equipped || item.m_stack!=1) continue;
							if (i<3)
							{
								if (Recipe(item)?.Code != codes[i]) continue;
								if (i==(int)ConstructPart.Chassis)
								{
									int capacity = ConstructPockets.Total(item,recipe.Shape);
									if (codes.Skip(3+capacity).Any(x=>x.Length!=0)) continue;
								}
								Parts[i] = new ConstructAssembly.PartInput(item,"",source:source);
							}
							else
							{
								if (ConstructModules.ItemKind(item)==ModuleKind.Empty || ModuleCode(item)!=codes[i]) continue;
								Modules[i-3] = item;
								Origins[i-3] = source;
							}
							Used.Add(item);
							if (source!=pack && source!=PersonalGolemStorage.Bag && source!=ConstructStorage.Contents) Chests.Add(source);
							Lines.Add($"{place} · {name} · {ConstructAssembly.PartCondition(item):0.#}% durability" +
								(GolemAugments.Read(item).Length>0 ? " · Augmented" : ""));
							found = true;
							break;
						}
						if (found) break;
					}
					if (!found)
					{
						Lines.Add("Missing · " + name);
						if(recipe!=null) Missing.Add(recipe);
						Ready = false;
					}
				}
			}
		}

		private static void AssemblePreset(Player player,Inventory pack,string code,KitMatch preview)
		{
			var message = NearbyBenchCraft.Start(MaterialBench,new Dictionary<string,int>(),() =>
			{
				var current = new KitMatch(pack,code.Split(';'));
				if (!current.Ready || !preview.Used.SetEquals(current.Used) || !current.Chests.SetEquals(preview.Chests))
				{ status = "Parts changed. Review the refreshed kit."; match = null; return; }
				status = ConstructStorage.Assemble(player,bench,current.Parts,current.Modules,current.Origins,
					()=> { match=null; scanAfter=0; },current.Chests);
			},preview.Chests);
			if(message!=null) status=message;
		}

		private static bool ValidKit(string[] fields)
		{
			if (fields.Length!=3+modules.Length) return false;
			for(int i=0;i<3;i++) if(BenchRecipe.Parse(fields[i])?.Part!=(ConstructPart)i) return false;
			foreach(string module in fields.Skip(3))
			{
				if(module.Length==0) continue;
				var f=module.Split(':');
				if(f.Length!=3 || !int.TryParse(f[0],out int kind) || !Enum.IsDefined(typeof(ModuleKind),(ModuleKind)kind)
					|| !int.TryParse(f[1],out int tier) || tier<1 || (f[2]!="0" && f[2]!="1")) return false;
			}
			return true;
		}

		private static void DrawPresets(Player player,Inventory pack)
		{
			bool ready = !ConstructStorage.Opening && !NearbyBenchCraft.Busy;
			if (Button(copying ? "Back to saved presets" : "Save from inventory or storage",ready))
				pending = ()=> { copying=!copying; scanAfter=0; scroll=Vector2.zero; deleting=null; };
			bool refresh = Event.current.type==EventType.Layout && Time.unscaledTime>=scanAfter;
			if (refresh) scanAfter=Time.unscaledTime+1d;
			if (copying)
			{
				GUILayout.Label("Save a finished part or a complete kit. The original stays in place.",label);
				if (refresh)
				{
					copies.Clear();
					foreach (var (source,place) in Sources(pack))
						foreach(var item in source.GetAllItems())
						{
							if (ConstructAssembly.TryKit(item,out var spec) && ConstructAssembly.KitMissing(item)==0)
								copies.Add((place+" · "+spec.ChassisName+" kit · "+spec.MixText,item,source));
							else if (Recipe(item) is BenchRecipe r) copies.Add((place+" · "+Describe(r),item,source));
						}
				}
				if(copies.Count==0) GUILayout.Label("No finished components or kits found.",label);
				foreach(var entry in copies)
				{
					Divider();
					GUILayout.Label(entry.Name,label);
					if (Button("Save preset",ready)) pending=()=>
					{
						if (!Sources(pack).Any(x=>x.Source==entry.Source) || !entry.Source.ContainsItem(entry.Item))
						{ status="The item moved. Select it again."; return; }
						SavePreset(Recipe(entry.Item)?.Code ?? KitCode(entry.Item));
					};
				}
				return;
			}
			GUILayout.Label("Component presets load a recipe. Kits use matching finished parts and modules, including their actual wear and augments.",label);
			if(savedRecipes.Count==0) GUILayout.Label("Save a ready recipe on Craft or copy an existing item above.",heading);
			foreach(var code in savedRecipes)
			{
				Divider();
				if(!cards.TryGetValue(code,out var card))
				{
					var pieces=code.Split(';');
					var first=BenchRecipe.Parse(pieces[0]);
					bool full=ValidKit(pieces);
					bool usable=full || pieces.Length==1 && first!=null;
					string title=!usable ? "Unavailable recipe" : (full ? "Kit · " : "")+Describe(first);
					if(full) title += $" · {pieces.Skip(3).Count(x=>x.Length>0)} modules";
					cards[code]=card=(pieces,full,usable,title);
				}
				var (fields,kit,valid,caption)=card;
				GUILayout.Label(caption,heading);
				using(new GUILayout.HorizontalScope())
				{
					if(Button(kit ? selectedPreset==code ? "Hide parts" : "Find parts" : "Load recipe",ready && valid))
						pending=()=>
						{
							if(!kit) { LoadRecipe(BenchRecipe.Parse(code)); return; }
							selectedPreset=selectedPreset==code ? null : code;
							match=null; scanAfter=0; deleting=null;
						};
					if(Button(deleting==code ? "Confirm delete" : "Delete",ready,GUILayout.Width(155))) pending=()=>
					{
						if(deleting!=code) { deleting=code; return; }
						savedRecipes.Remove(code);
					cards.Remove(code);
						player.m_customData[PresetKey]=string.Join("\n",savedRecipes);
						deleting=null;
						if(selectedPreset==code) { selectedPreset=null; match=null; }
					};
					if(deleting==code && Button("Cancel",true,GUILayout.Width(90))) pending=()=>deleting=null;
				}
				if(!kit || selectedPreset!=code) continue;
				if(refresh && ready) match=new KitMatch(pack,fields);
				if(match==null) continue;
				foreach(var line in match.Lines) GUILayout.Label(line,label);
				foreach(var missing in match.Missing)
					if(Button("Load missing " + ConstructAssembly.Label(missing.Part) + " recipe",ready))
						pending=()=>LoadRecipe(missing);
				var preview=match;
				if(Button("Assemble portable kit",ready && preview.Ready))
					pending=()=>AssemblePreset(player,pack,code,preview);
			}
		}
	}
}
