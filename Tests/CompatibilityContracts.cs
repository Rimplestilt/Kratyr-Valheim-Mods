using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using HarmonyLib;
using Mono.Cecil;

internal static class CompatibilityContracts
{
	private static string managed, profile;
	private static Dictionary<string, string> references;
	private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

	private static void VerifyFollowerMap(Assembly game, Assembly zephyr)
	{
		var map = game.GetType("Minimap", true);
		var pin = game.GetType("Minimap+PinData", true);
		var pinCode = ReadInstructions(map.GetMethod("UpdatePins", Members), out _);
		Check(Enumerable.Range(3, pinCode.Count - 3).Count(i => pinCode[i].opcode == OpCodes.Ldelem_U1
			&& pinCode[i - 1].operand is FieldInfo type && type.Name == "m_type"
			&& pinCode[i - 2].IsLdloc() && pinCode[i - 3].operand is FieldInfo filters && filters.Name == "m_visibleIconTypes") == 1,
			"native map filter for hidden follower pins and labels");
		var mountPins = typeof(Dictionary<,>).MakeGenericType(game.GetType("ZDOID", true), pin);
		Check(map.GetField("m_visibleIconTypes", Members)?.FieldType == typeof(bool[]), "map icon filters");
		Check(map.GetField("m_pinUpdateRequired", Members)?.FieldType == typeof(bool), "moving pin refresh");
		Check(zephyr.GetType("Zephyrfit.Taming.MountMarkers", true).GetField("pins", Members)?.FieldType == mountPins,
			"Zephyrfit mount pins keyed by creature ID");
		if (references.TryGetValue("CarturMapPins", out var path))
		{
			var trackers = Load(path).GetType("CarturMapPins.Trackers", true);
			var tracked = trackers.GetNestedType("Tracked", Members);
			Check(tracked?.GetField("Pin", Members)?.FieldType == pin, "Cartur tracked pin");
			Check(trackers.GetField("Entries", Members)?.FieldType == typeof(Dictionary<,>).MakeGenericType(typeof(string), tracked),
				"Cartur tracker lookup");
			Calls(trackers.GetMethod("Note", Members), "ZNetView", "GetZDO", 1);
		}
		System.Console.WriteLine("PASS follower map provider and filter contracts");
	}

	private static int Main(string[] args)
	{
		bool measure=args.FirstOrDefault()=="--measure-release";
		bool checkFallback=args.FirstOrDefault()=="--check-optional-fallback";
		bool checkStars=args.FirstOrDefault()=="--check-star-health";
		bool checkCombat=args.FirstOrDefault()=="--check-companion-combat";
		if (measure || checkFallback || checkStars || checkCombat) args=args.Skip(1).ToArray();
		string companionsPath = "KratyrCompanions/bin/Compatibility/KratyrCompanions.dll";
		if (!File.Exists(companionsPath)) companionsPath = "KratyrCompanions/bin/Release/net48/KratyrCompanions.dll";
		if (args.Length >= 2 && args[args.Length - 2] == "--companions")
		{
			companionsPath = args[args.Length - 1];
			args = args.Take(args.Length - 2).ToArray();
		}
		if (args.Length < (checkCombat ? 3 : 2) || args.Length > 4)
		{
			System.Console.Error.WriteLine("Usage: CompatibilityContracts [--measure-release|--check-optional-fallback|--check-companion-combat] <game root> <profile root> [Taming DLL for combat, otherwise Zephyrfit DLL] [StarLevelSystem DLL] [--companions <DLL>]");
			return 2;
		}
		managed = Path.Combine(Path.GetFullPath(args[0]), "valheim_Data", "Managed");
		profile = Path.Combine(Path.GetFullPath(args[1]), "BepInEx");
		references = new[] { managed, Path.Combine(profile, "core"), Path.Combine(profile, "plugins") }
			.SelectMany(dir => Directory.EnumerateFiles(dir, "*.dll", SearchOption.AllDirectories))
			.GroupBy(Path.GetFileNameWithoutExtension, StringComparer.OrdinalIgnoreCase)
			.ToDictionary(group => group.Key, group => group.First(), StringComparer.OrdinalIgnoreCase);
		AssemblyLoadContext.Default.Resolving += (context, name) => references.TryGetValue(name.Name, out var path)
			? context.LoadFromAssemblyPath(path) : null;
		try
		{
			if (checkCombat)
			{
				CheckCombat(Load(Path.GetFullPath(companionsPath)), args[2]);
				return 0;
			}
			if (checkStars)
			{
				CheckStarProviders(Load(Path.GetFullPath(companionsPath)));
				return 0;
			}
			if (checkFallback)
			{
				VerifyAbsentAdapters(Load(Path.GetFullPath(companionsPath)));
				return 0;
			}
			if (measure)
			{
				MeasureRelease(Load(references["assembly_valheim"]),Load(Path.GetFullPath(companionsPath)));
				return 0;
			}
			Run(args.Length >= 3 ? Path.GetFullPath(args[2]) : references["ZephyrfitTaming"],
				args.Length >= 4 ? Path.GetFullPath(args[3]) : references["StarLevelSystem"], Path.GetFullPath(companionsPath));
			return 0;
		}
		catch (Exception ex)
		{
			System.Console.Error.WriteLine(ex);
			return 1;
		}
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void CheckMountedObjects(Assembly game, Assembly companions)
	{
		const string hooks = "Kratyr.Companions.MountedObjects";
		var restore = Method(companions, hooks, "NativeDamage");
		var damage = restore.ReturnType;
		object Profile(float slash, float chop = 0, float mine = 0, float props = 0)
		{
			var d = Activator.CreateInstance(damage);
			damage.GetField("m_slash").SetValue(d, slash);
			damage.GetField("m_chop").SetValue(d, chop);
			damage.GetField("m_pickaxe").SetValue(d, mine);
			damage.GetField("m_nonPlayer").SetValue(d, props);
			return d;
		}
		float Read(object d, string name) => (float)damage.GetField(name).GetValue(d);
		var source = Profile(30);
		var brute = restore.Invoke(null, new[] { Profile(32), Profile(32), source });
		Check(Read(brute, "m_slash") == 30 && Read(brute, "m_chop") == 0, "Brute uses original object damage without gaining tool damage");
		var tool = Profile(40, 60, 20, 10);
		var hit = restore.Invoke(null, new[] { Profile(25, 30, 10), Profile(50, 60, 20), tool });
		Check(Read(hit, "m_slash")==20 && Read(hit, "m_chop")==30 && Read(hit, "m_pickaxe")==10 &&
			Read(hit, "m_nonPlayer")==5 && Read(tool, "m_chop")==60, "Tool and object damage scale once and preserve source");
		foreach (var name in new[] {"Aoe", "Projectile"})
		{
			var parameters = Method(game, name, "Setup").GetParameters();
			Check(parameters.Length==6 && parameters[0].ParameterType.Name=="Character" && parameters[3].ParameterType.Name=="HitData" &&
				parameters[4].ParameterType.Name=="ItemData" && Method(game, name, "OnHit") != null, name+" mounted launch and impact hooks");
		}
		foreach (var name in new[] {"WearNTear", "TreeBase", "TreeLog", "MineRock", "MineRock5", "Destructible"})
			Check(Method(game, name, "Damage").GetParameters().Single().ParameterType.Name=="HitData", name+" object damage hook");
		var contact = Method(game, "Aoe", "OnHit");
		Check(contact.ReturnType == typeof(bool) && contact.GetParameters().Select(p=>p.ParameterType.Name).SequenceEqual(new[]{"Collider","Vector3"}),
			"Lox movement contact hook matches native Aoe.OnHit");
		var treeContact = Method(companions, "Kratyr.Companions.BehaviorPatches", "TreeContact");
		Calls(treeContact, "Character", "Damage", 1);
		Calls(treeContact, "ZNetView", "IsOwner", 1);
		Check(game.GetType("ImpactEffect", true).GetField("m_hitEffectEnabled", Members)?.FieldType == typeof(bool)
			&& Method(game, "ImpactEffect", "OnCollisionEnter").GetParameters().Single().ParameterType.Name == "Collision",
			"Tree impact timer and callback match Valheim");
		var lox = Method(companions, "Kratyr.Companions.BehaviorPatches", "LoxContact");
		Calls(lox, "Kratyr.Companions.LeadershipAbilities", "Size", 1);
		Calls(lox, "Projectile", "FindHitObject", 1);
		Calls(Method(companions, "Kratyr.Companions.BehaviorPatches", "PieceDamagePrefix"), hooks, "Matches", 1);
		Calls(Method(companions, "Kratyr.Companions.ConstructPatches", "ProtectStructures"), hooks, "Matches", 1);
	}

	private static void CheckCombat(Assembly companions, string tamingPath)
	{
		CheckSummonDamage(Load(references["assembly_valheim"]), companions);
		var abilities = companions.GetType("Kratyr.Companions.CompanionAbility", true);
		var eligible = Method(companions, "Kratyr.Companions.CompanionAbilities", "OverLimitAbility");
		foreach (var value in Enum.GetValues(abilities))
			Check((bool)eligible.Invoke(null, new object[]{value}) == (value.ToString() is "Hold" or "CallFollower"), "Over-limit ability " + value);
		var orderType = companions.GetType("Kratyr.Companions.StaffOrder", true);
		var utility = Method(companions, "Kratyr.Companions.CompanionNetwork", "UtilityOrder");
		int unfollow = Convert.ToInt32(Enum.Parse(companions.GetType("Kratyr.Companions.Command", true), "Wander"));
		foreach (var order in Enum.GetValues(orderType))
		foreach (var value in Enum.GetValues(abilities))
			Check((bool)utility.Invoke(null, new object[]{order, Convert.ToInt32(value)}) ==
				(order.ToString() is "Hold" or "Resize" || order.ToString()=="Command" && Convert.ToInt32(value)==unfollow || order.ToString()=="Leadership" && value.ToString()=="Hold"), "Staff exception " + order + "/" + value);
		var game = Load(references["assembly_valheim"]);
		Calls(Method(game, "Attack", "DoMeleeAttack"), "BaseAI", "IsEnemy", 1);
		var meleeType = game.GetType("Attack", true);
		CheckMountedObjects(game, companions);
		const string construct = "Kratyr.Companions.Construct";
		var finish = Method(companions, "Kratyr.Companions.ConstructPatches", "FinishConstructUpdate");
		Calls(finish, construct, "UpdateRepair", 2);
		var repair = Method(companions, construct, "UpdateRepair");
		Calls(repair, construct, "TickAutoRepair", 1);
		Calls(repair, "Kratyr.Companions.RepairProgress", "Advance", 1);
		VerifyCompanionVolume(game, companions);
		var swing = System.Runtime.CompilerServices.RuntimeHelpers.GetUninitializedObject(meleeType);
		void SetSwing(string name, float v) => meleeType.GetField(name).SetValue(swing, v);
		float Swing(string name) => (float)meleeType.GetField(name).GetValue(swing);
		SetSwing("m_attackRange", 3f);
		SetSwing("m_attackRayWidth", .7f);
		SetSwing("m_attackHeight", 1.2f);
		SetSwing("m_damageMultiplier", 1f);
		meleeType.GetField("m_hitFriendly").SetValue(swing, true);
		Method(companions, "Kratyr.Companions.ConstructPatches", "FilterAllies").Invoke(null, new[] { swing });
		Check(!(bool)meleeType.GetField("m_hitFriendly").GetValue(swing) && Swing("m_attackRange")==3f &&
			Swing("m_attackRayWidth")==.7f && Swing("m_attackHeight")==1.2f && Swing("m_damageMultiplier")==1f &&
			Swing("m_attackHeightChar1")==0f && Swing("m_attackHeightChar2")==0f && Swing("m_attackRayWidthCharExtra")==0f,
			"Mounted golem skips allies before ray termination without altering the native hitbox or power");
		Calls(Method(companions, "Kratyr.Companions.BehaviorPatches", "CanEngage"), "Kratyr.Companions.ConstructPatches", "RiddenHit", 1);
		var taming = Load(Path.GetFullPath(tamingPath));
		var boarding = Method(taming, "Kratyr.Taming.GroundMount", "RideProblem");
		Calls(boarding, "Character", "InAttack", 1);
		Calls(boarding, "BaseAI", "IsAlerted", 0);
		var hud = ReadInstructions(Method(Load(references["assembly_valheim"]), "EnemyHud", "UpdateHuds"), out _);
		var align = Method(taming, "Kratyr.Taming.RideView+Overhead", "Transpiler");
		var aligned = ((IEnumerable<CodeInstruction>)align.Invoke(null, new object[] { hud })).ToArray();
		Check(aligned.Count(op => op.opcode == OpCodes.Call && op.operand is MethodInfo m && m.Name == "RiderHead") == 1 &&
			aligned.Any(op => op.operand is MethodInfo m && m.Name == "WorldToScreenPointScaled"), "Rider head offset precedes native HUD projection");
		const string menu = "Kratyr.Companions.CompanionMenu";
		Calls(Method(companions, menu, "DrawOverview"), menu, "DistanceControls", 1);
		Calls(Method(companions, menu, "DrawWideMenu"), menu, "DrawHeaderCurrency", 2);
		Calls(Method(companions, menu, "DrawHeaderCurrency"), menu, "DrawCurrency", 1);
		var staff = ReadInstructions(Method(companions, menu, "DrawStaffControls"), out _);
		Check(staff.All(op => !Equals(op.operand, "Apply distance")) && staff.Any(op => op.operand is MethodInfo m && m.Name == "get_rawType"), "Staff distance commits on release");
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void CheckSummonDamage(Assembly game, Assembly companions)
	{
		const string damageTrace = "Kratyr.Companions.SummonDamageTrace";
		var nativeSkill = ReadInstructions(Method(game, "Character", "GetRandomSkillFactor"), out _);
		var patchedSkill = ((IEnumerable<CodeInstruction>)Method(companions, damageTrace, "SkillTranspiler").Invoke(null, new object[] { nativeSkill })).ToArray();
		Check(patchedSkill.Count(op => op.operand is MethodInfo read && read.Name == "ReadSkill") == 1
			&& patchedSkill.Any(op => op.opcode == OpCodes.Mul), "MagicPlugin summons skip only the copied skill multiplier in the native roll");
		var nativeDamage = ReadInstructions(Method(game, "Character", "RPC_Damage"), out _);
		var backstab = Method(companions, damageTrace, "BackstabTranspiler");
		var cappedDamage = ((IEnumerable<CodeInstruction>)backstab.Invoke(null, new object[] { nativeDamage })).ToArray();
		int rate = Array.FindIndex(cappedDamage, op => op.operand is FieldInfo field && field.Name == "m_enemyDamageRate");
		Check(rate >= 0 && cappedDamage[rate + 1].opcode == OpCodes.Ldarg_2
			&& cappedDamage[rate + 2].operand is MethodInfo filter && filter.Name == "OutgoingRate"
			&& cappedDamage[rate + 3].operand is MethodInfo scale && scale.Name == "ApplyModifier",
			"Companion exemption filters the enemy world rate before native application");
		int condition = Array.FindIndex(cappedDamage, instruction => instruction.operand is MethodInfo method && method.Name == "BackstabFactor");
		int applied = Array.FindIndex(cappedDamage, instruction => instruction.operand is MethodInfo method && method.Name == "RecordBackstab");
		Check(condition >= 0 && applied > condition && cappedDamage[applied + 1].operand is MethodInfo applyBackstab
			&& applyBackstab.Name == "ApplyModifier", "Companion backstabs use the cap in the native check and record it at actual application");
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void CheckStarProviders(Assembly companions)
	{
		const string patches = "Kratyr.Companions.ProgressionPatches";
		var sls = ReadInstructions(Method(Load(references["StarLevelSystem"]),
			"StarLevelSystem.modules.Health.HealthModifications", "ApplyHealthModifications"), out _);
		Check((bool)Method(companions, "Kratyr.Companions.StarHealthContract","ValidStarHealthContract")
			.Invoke(null, new object[] { sls }), "SLS health write");
		Check(sls.Any(i => i.operand is FieldInfo f && f.Name == "OverrideCreatureModifiedHealth"), "SLS modified health guard");
		var elite = ReadInstructions(Method(Load(references["EliteCreaturesReborn"]),
			"EliteCreaturesReborn.Scaling.StatApplier", "ApplyHealth"), out var gen);
		var patched = (IEnumerable<CodeInstruction>)Method(companions, patches, "EliteStarTranspiler")
			.Invoke(null, new object[] { elite, gen });
		Check(patched.Count(i => i.operand is MethodInfo m && m.Name == "EliteStarPool") == 1, "ECR pool hook");
		System.Console.WriteLine("PASS installed SLS health contract and Elite Creatures Reborn health rewrite");
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void Run(string zephyrPath, string starPath, string companionsPath)
	{
		var game = Load(references["assembly_valheim"]);
		var zephyr = Load(zephyrPath);
		var star = Load(starPath);
		var companions = Load(companionsPath);
		var binding = companions.GetType("Kratyr.Companions.NaturalBreeding", true);
		var contract = companions.GetType("Kratyr.Companions.BirthSpawnContract", true);
		var capture = binding.GetMethod("OnSpawn", Members);
		const string temperament = "Kratyr.Companions.CompanionTemperament";
		Calls(capture, temperament, "CopyGrowth", 1);
		Calls(Method(companions, "Kratyr.Companions.TamedProgression", "VisitProgression"), temperament, "Initialize", 0);
		Calls(Method(companions, "Kratyr.Companions.TamedProgression", "VisitWithTemperament"), temperament, "Initialize", 1);
		Calls(Method(companions, temperament, "Initialize"), "Kratyr.Companions.TemperamentStorage", "StoreIfMissing", 1);
		var matcher = contract.GetMethod("IsNativeSpawn", Members);
		var splice = contract.GetMethod("InsertCapture", Members);
		var birthWrapper = VerifySpawnWrapper("BearBirth");
		var growthWrapper = VerifySpawnWrapper("PreserveAdultSex");

		var targets = new[]
		{
			(Original: Method(game, "Procreation", "Procreate"), Wrapper: birthWrapper,
				StarPatch: Method(star, "StarLevelSystem.modules.LevelSystem.LevelPatches+SetChildLevel", "SetChildLevelProcreateTranspiler")),
			(Original: Method(game, "Growup", "GrowUpdate"), Wrapper: growthWrapper,
				StarPatch: Method(star, "StarLevelSystem.modules.LevelSystem.LevelPatches+SetGrowUpLevel", "Transpiler")),
			(Original: Method(game, "EggGrow", "GrowUpdate"), Wrapper: null,
				StarPatch: Method(star, "StarLevelSystem.modules.LevelSystem.LevelPatches+SetChildLevel", "EggSetChildLevelTranspiler")),
			(Original: Method(game, "EggHatch", "Hatch"), Wrapper: null, StarPatch: null),
			(Original: Method(star, "StarLevelSystem.modules.LevelSystem.LevelPatches+EggHatchSpawnPatch", "Prefix"), Wrapper: null, StarPatch: null)
		};

		foreach (var (original, wrapper, starPatch) in targets)
		{
			CheckVariant(original, null, null);
			if (wrapper != null) CheckVariant(original, wrapper, null);
			if (starPatch != null) CheckVariant(original, null, starPatch);
			if (wrapper != null && starPatch != null) CheckVariant(original, wrapper, starPatch);
		}
		VerifyFollowerHud(game, companions);
		VerifyMemorial(companions);
		VerifyTemperamentSettings(game, companions);
		VerifyReleaseDefaults(companions);
		VerifyAbilityCardStates(companions);
		VerifyLeadershipMilestones(companions);
		VerifyOriginProfiles(star, companions);
		VerifyShadowAuthority(game, companions);
		VerifyTemperamentInspection(game, companions);
		VerifyFollowerMap(game, zephyr);
		var portalFollower = zephyr.GetType("Zephyrfit.Taming.PortalAnimal", true).GetMethod("Follows", Members);
		Check(portalFollower?.IsStatic == true && portalFollower.ReturnType == typeof(bool)
			&& portalFollower.GetParameters().Select(p => p.ParameterType).SequenceEqual(new[] { game.GetType("ZDO"), game.GetType("ZDO") }),
			"Zephyrfit portal follower eligibility hook");
		VerifyHealth(game, zephyr, star, companions);
		VerifyDomesticationBalance(companions);
		VerifyAugmentIntegrity(game, companions);
		VerifyGolemAugments(companions);
		VerifyNames(game, zephyr, star, companions);
		VerifyFollowerTravelAndGrowth(game, companions);
		VerifyCompanionEnemyTargeting(game, zephyr, companions);
		VerifyEggInheritanceAndRename(game, star, companions);
		string legendaryPath = Path.GetFullPath("KratyrLegendarySkills/bin/Release/net48/KratyrLegendarySkills.dll");
		var legendary = Load(legendaryPath);
		VerifySpecializationFoundation(game, companions, legendary);
		VerifyArtificer(game, companions);
		VerifySummonSustain(game, star, companions, legendary);
		VerifyFading(game, zephyr, companions);
		VerifySummonActions(game, companions);
		VerifyScaleWriters(game, star, zephyr, companions);
		VerifyAbilityOrders(game, companions);
		VerifyRations(companions);
		VerifyCargoEdits(companions);
		VerifyCargoSplits(game, companions);
		VerifyCompanionVolume(game, companions);
		VerifyStorageAndRecovery(game, companions, Load(Path.GetFullPath("KratyrTweaks/bin/Release/net48/KratyrTweaks.dll")));
		VerifyCargoInventoryPanel(companions);
		VerifyPlayerResurrection(game, companions);
		VerifyMountMobility(game, zephyr, companions);
		VerifyPackContracts(game, companions);
		VerifyZephyrfitMountRegistry(zephyr);
		VerifyMultiplayerStability(companions);
		VerifyLegendarySkills(game, legendary);
		foreach (var path in new[]
		{
			companionsPath,
			"KratyrTweaks/bin/Release/net48/KratyrTweaks.dll",
			legendaryPath
		}) VerifyNativeReferences(Load(Path.GetFullPath(path)), game.GetName().Name);
		System.Console.WriteLine($"Contracts passed for {game.ManifestModule.ModuleVersionId}, {zephyrPath} and {starPath}.");

		MethodInfo VerifySpawnWrapper(string wrapperType)
		{
			var method = Method(zephyr, "Zephyrfit.Taming." + wrapperType, "Spawn");
			Check(ReadInstructions(method, out _).Count(Native) == 1, wrapperType + " native spawn");
			return method;
		}

		bool Native(CodeInstruction instruction) => (bool)matcher.Invoke(null, new object[] { instruction });

		void CheckVariant(MethodInfo method, MethodInfo wrapper, MethodInfo starPatch)
		{
			var code = ReadInstructions(method, out _);
			int spawn = code.FindIndex(Native);
			Check(spawn >= 0, method.Name + " native spawn site");
			if (wrapper != null)
			{
				// Zephyrfit swaps the native call operand for this same-signature wrapper.
				code[spawn].operand = wrapper;
			}
			if (starPatch != null)
			{
				// SLS transpiles the SetLevel/setup downstream of the spawn, leaving the call itself in place.
				// Model that change here. HarmonyX 2.9's native detour helpers require Unity's Mono runtime.
				Check(ReadInstructions(starPatch, out _).Any(i => i.operand is MethodInfo called
					&& called.Name.Contains("Match", StringComparison.Ordinal)), starPatch.Name + " uses its expected matcher");
				code.Insert(spawn + 1, new CodeInstruction(OpCodes.Nop));
			}
			string name = $"{method.DeclaringType.Name}.{method.Name}, Zephyrfit={wrapper != null}, StarLevelSystem={starPatch != null}";
			int length = code.Count;
			var next = code[spawn + 1];
			Check((bool)splice.Invoke(null, new object[] { code, wrapper, capture, 0, null })
				&& code.Count == length + 2 && code[spawn + 1].opcode == OpCodes.Ldarg_0
				&& Equals(code[spawn + 2].operand, capture)
				&& ReferenceEquals(code[spawn + 3], next), name + " capture before vanilla and mod setup");
			code.Insert(spawn, new CodeInstruction(code[spawn]));
			length = code.Count;
			Check(!(bool)splice.Invoke(null, new object[] { code, wrapper, capture, 0, null })
				&& code.Count == length, name + " ambiguous or unverified spawns fail closed");
			System.Console.WriteLine("PASS " + name);
		}
	}

	private static void VerifyCompanionVolume(Assembly game, Assembly companions)
	{
		const string volume = "Kratyr.Companions.CompanionVolume";
		bool Flap(string soundName) => (bool)Method(companions,volume,"DrakeFlap").Invoke(null,new object[]{soundName});
		Check(Flap("sfx_hatchling_flap(Clone)") && Flap("sfx_hatchling_flap") && !Flap("sfx_hatchling_idle(Clone)") &&
			!Flap("sfx_hatchling_coldball_launch(Clone)") && !Flap("sfx_dragon_flap(Clone)"), "Steps isolates Drake wingbeats");
		Calls(Method(companions, volume, "Remember"), volume, "MovementSound", 1);
		Calls(Method(companions, volume, "NetworkEffectCreated"), volume, "MovementSound", 1);
		var mix = Method(companions, volume, "Mix");
		foreach (var name in new[] { "Play", "CustomUpdate" })
		{
			var code = ReadInstructions(Method(game, "ZSFX", name), out _);
			var result = ((IEnumerable<CodeInstruction>)mix.Invoke(null, new object[] { code })).ToList();
			var writes = result.FindAll(i => i.operand is MethodInfo m && m.Name=="set_volume" && m.DeclaringType.FullName=="UnityEngine.AudioSource");
			Check(writes.Count > 0 && writes.All(i => Equals(result[result.IndexOf(i)-1].operand, Method(companions, volume, "Scale"))),
				"Scale each native sound volume write during "+name);
		}
		var sourceType = game.GetType("ZSFX",true);
		var idType = game.GetType("ZDOID",true);
		var actor = Activator.CreateInstance(idType,new object[]{123L,7u});
		var sound = RuntimeHelpers.GetUninitializedObject(sourceType);
		var other = RuntimeHelpers.GetUninitializedObject(sourceType);
		Method(companions,volume,"Playing").Invoke(null,new[]{sound,actor});
		var levels = (IDictionary)companions.GetType(volume,true).GetField("levels",Members).GetValue(null);
		float Mix(object s) => (float)Method(companions,volume,"Scale").Invoke(null,new object[]{.8f,s});
		Check(Mix(sound)==.8f,"Default volume leaves native sound intact");
		levels[actor] = 25;
		Check(Mix(sound)==.2f && Mix(sound)==.2f && Mix(other)==.8f,"Per-creature gain does not compound or affect unrelated sounds");
		var steps = (IDictionary)companions.GetType(volume,true).GetField("stepLevels",Members).GetValue(null);
		var sources = companions.GetType(volume,true).GetField("sources",Members).GetValue(null);
		var source = sources.GetType().GetMethod("GetOrCreateValue").Invoke(sources,new[]{sound});
		steps[actor] = 0;
		Check(Mix(sound)==.2f,"Step mute preserves voices and attacks");
		source.GetType().GetField("Step",Members).SetValue(source,true);
		Check(Mix(sound)==0f,"Footsteps can be muted separately");
		steps[actor] = 50;
		Check(Mix(sound)==.1f && Mix(sound)==.1f,"Steps scale the master once");
		levels.Clear();
		Check(Mix(sound)==.4f,"Steps work without a master override");
		levels[actor] = 0;
		Check(Mix(sound)==0f,"Zero volume mutes the selected companion");
		Method(companions,volume,"Reset").Invoke(null,null);
		Check(steps.Count==0 && Mix(sound)==.8f,"World change clears volume overrides");

		// ZDO construction requires Unity's native quaternion runtime. Verify the
		// network field contract in IL, then exercise the common receiver and mixer.
		Calls(Method(game, "BaseAI", "DoIdleSound"), "EffectList", "Create", 1);
		Calls(Method(companions, volume, "NetworkEffectCreated"), volume, "Stamp", 1);
		Calls(Method(companions, volume, "Playing"), volume, "ReadOrigin", 1);
		Calls(Method(companions, volume, "ReadOrigin"), volume, "BindSource", 1);
		Calls(Method(companions, volume, "Stamp"), "ZDO", "Set", 2);
		Calls(Method(companions, volume, "ReadOrigin"), "ZDO", "GetZDOID", 1);
		Calls(Method(companions, volume, "ReadOrigin"), "ZDO", "GetBool", 1);
		foreach (var method in new[] { "Stamp", "ReadOrigin" })
		{
			var keys = ReadInstructions(Method(companions, volume, method), out _)
				.Where(i => i.operand is FieldInfo f && f.DeclaringType.FullName == volume)
				.Select(i => ((FieldInfo)i.operand).Name);
			Check(keys.SequenceEqual(new[] { "OriginKey", "FootstepKey" }), "Only emitter identity and step type travel with audio");
		}
		void Receive(object s, object id, bool isStep) =>
			Method(companions, volume, "BindSource").Invoke(null, new[] { s, id, isStep });
		levels[actor] = 0;
		Receive(sound, actor, false);
		Receive(other, Activator.CreateInstance(idType, 124L, 7u), false);
		Check(Mix(sound)==0f && Mix(other)==.8f, "Idle mute isolates creatures with matching numeric indices");
		Method(companions,volume,"Reset").Invoke(null,null);
		Receive(sound, actor, false);
		Check(Mix(sound)==.8f, "Next listener has independent default volume");
		levels[actor] = 25;
		steps[actor] = 0;
		Receive(other, actor, true);
		Check(Mix(other)==0f && Mix(sound)==.2f, "Remote steps and voices respect separate local settings");
		Method(companions,volume,"Reset").Invoke(null,null);
		System.Console.WriteLine("PASS multiplayer companion audio identity and listener isolation");
	}

	private static void VerifyBossLoot(Assembly game, Assembly tweaks)
	{
		var limit = Method(tweaks, "KratyrTweaks.Features.BossWeaponDrops", "LimitRoll");
		var signature = limit.GetParameters();
		var drops = (IList)Activator.CreateInstance(signature[0].ParameterType);
		var results = (IList)Activator.CreateInstance(signature[2].ParameterType);
		var entry = signature[2].ParameterType.GetGenericArguments()[0];
		var weapon = RuntimeHelpers.GetUninitializedObject(signature[1].ParameterType);
		var material = RuntimeHelpers.GetUninitializedObject(signature[1].ParameterType);
		var rule = Activator.CreateInstance(signature[0].ParameterType.GetGenericArguments()[0]);
		rule.GetType().GetField("m_prefab").SetValue(rule, weapon);
		drops.Add(rule);
		void Add(object item, int quantity) => results.Add(Activator.CreateInstance(entry, item, quantity));
		void Apply(int i) => limit.Invoke(null, new object[] { drops, weapon, results, i });
		int CountAt(int i) => (int)entry.GetProperty("Value").GetValue(results[i]);
		Check(Method(game, "CharacterDrop", "GenerateDropList").ReturnType == signature[2].ParameterType, "Boss drop list signature");
		Add(material, 12);
		Add(weapon, 12);
		Add(weapon, 1);
		Apply(2);
		Apply(1);
		Check(results.Count == 2 && CountAt(0) == 12 && CountAt(1) == 1, "Limit multiplied and split weapon copies only");
		results.Clear();
		Add(weapon, 6);
		rule.GetType().GetField("m_onePerPlayer").SetValue(rule, true);
		Apply(0);
		Check(CountAt(0) == 6, "Preserve one-per-player loot");
		rule.GetType().GetField("m_onePerPlayer").SetValue(rule, false);
		rule.GetType().GetField("m_amountMax").SetValue(rule, 2);
		Apply(0);
		Check(CountAt(0) == 6, "Preserve intentional multi-item drops");
		rule.GetType().GetField("m_amountMax").SetValue(rule, 1);
		drops.Add(rule);
		Apply(0);
		Check(CountAt(0) == 6, "Preserve independent rolls");
	}

	private static void VerifyStorageAndRecovery(Assembly game, Assembly companions, Assembly tweaks)
	{
		VerifyBossLoot(game, tweaks);
		if (references.TryGetValue("TweakStats", out var statsPath))
		{
			var stats = Load(statsPath);
			Calls(Method(stats, "TweakStats.ZNetOnDestroyPatch", "Postfix"), "TweakStats.Tweaks", "Apply", 1);
			var apply = ReadInstructions(Method(stats, "TweakStats.Tweaks", "Apply"), out _);
			var guard = Method(tweaks, "KratyrTweaks.Features.TweakStatsCompatibility", "GuardRefresh");
			var guarded = (IEnumerable<CodeInstruction>)guard.Invoke(null, new object[] { apply });
			Check(guarded.Count(i => i.operand is MethodInfo m && m.Name == "RefreshPlayer") == 1, "Tweak Stats shutdown guard");
		}
		if (references.TryGetValue("BalrondPapayonPack", out var packPath))
		{
			var pack = Load(packPath);
			const string conversions = "BalrondTreesNDecor.ConversionChanges";
			Calls(Method(pack, conversions, "FermenterConversion"), conversions, "FindItem", 2);
			Check(pack.GetType(conversions).GetField("items", Members)?.FieldType == typeof(List<>).MakeGenericType(Method(pack, conversions, "FindItem").ReturnType),
				"Papayon fermenter prefab list");
		}
		const string ns = "Kratyr.Companions.";
		var storage = Method(companions, ns + "ConstructStorage", "AddTo");
		var shelfType = companions.GetType(ns+"ConstructStorage",true);
		var openShelf = shelfType.GetMethod("Open",Members);
		Calls(openShelf,ns+"ConstructStorage","RefreshView",1);
		Check(!ReadInstructions(openShelf,out _).Any(i => i.operand is MethodInfo m && m.Name=="InvokeRPC"),"browsing does not acquire native container ownership");
		var updateShelf = ReadInstructions(shelfType.GetMethod("Update",Members),out _);
		int loadShelf = updateShelf.FindIndex(i => i.operand is FieldInfo f && f.Name=="Load");
		int lockShelf = updateShelf.FindIndex(i => i.operand is MethodInfo m && m.Name=="SetInUse");
		Check(loadShelf>=0 && lockShelf>loadShelf,"refresh native inventory before claiming its in-use flag");
		Calls(shelfType.GetMethod("Augment",Members),ns+"ConstructStorage","QueueWrite",1);
		Calls(Method(companions,ns+"SoulEssence","CompleteBench"),ns+"ConstructStorage","ConsumeGems",1);
		Calls(Method(companions,ns+"ConstructAssembly","StageGems"),ns+"ConstructAssembly","GatherCosts",1);
		Calls(Method(companions,ns+"ConstructAssembly","StageGems"),ns+"ConstructAssembly","Exchange",1);
		var setup = ReadInstructions(storage, out _);
		int root = setup.FindIndex(i => i.opcode == OpCodes.Stfld && i.operand is FieldInfo f && f.Name == "m_rootObjectOverride");
		int activate = setup.FindLastIndex(i => i.operand is MethodInfo m && m.Name == "SetActive");
		Check(root > 0 && root < activate && setup[activate - 1].opcode == OpCodes.Ldc_I4_1, "storage has its parent network view before Awake");
		var awake = ReadInstructions(Method(game, "Container", "Awake"), out _);
		Check(awake.Any(i => i.opcode == OpCodes.Ldftn && i.operand is MethodInfo m && m.Name == "OnDestroyed")
			&& awake.Any(i => i.opcode == OpCodes.Stfld && i.operand is FieldInfo f && f.DeclaringType.Name == "WearNTear" && f.Name == "m_onDestroyed"),
			"native container subscribes to workbench destruction");
		var destroy = ReadInstructions(Method(game, "WearNTear", "Destroy"), out _);
		Check(destroy.Any(i => i.operand is FieldInfo f && f.Name == "m_onDestroyed"), "workbench destruction invokes container cleanup");
		Calls(Method(game, "Container", "OnDestroyed"), "ZNetView", "IsOwner", 1);
		var drop = game.GetType("Container").GetMethod("DropAllItems", Members, null, Type.EmptyTypes, null);
		var nativeDrop = ReadInstructions(Method(game, "Container", "OnDestroyed"), out _);
		Check(nativeDrop.Any(i => Equals(i.operand, drop)), "container runs loose-item drop path");
		Calls(drop, "ItemDrop", "DropItem", 1);
		Calls(drop, "Inventory", "RemoveAll", 1);
		Calls(drop, "Container", "Save", 1);

		var inspect = Method(companions, ns + "CompanionInspection", "StopIfIdle");
		Calls(inspect, "BaseAI", "IsAlerted", 1);
		Calls(inspect, ns + "BehaviorPatches", "HasCombatTarget", 1);
		Calls(inspect, "Tameable", "HaveRider", 1);
		Calls(inspect, "BaseAI", "StopMoving", 1);
		Calls(Method(companions, ns + "CompanionMenu", "Close"), ns + "CompanionInspection", "Inspect", 1);
		Calls(Method(companions, ns + "CompanionInspection", "Receive"), "ZDO", "GetOwner", 1);
		Check((float)companions.GetType(ns + "ConstructRepairSupplies").GetField("Range", Members).GetRawConstantValue() == 7f,
			"nearby repair uses seven metres");

		var isolate = Method(tweaks, "KratyrTweaks.Features.BackpackCompatibility", "Isolate");
		var bagType = game.GetType("ItemDrop+ItemData", true);
		var sharedBag = bagType.GetField("m_shared", Members);
		var template = RuntimeHelpers.GetUninitializedObject(sharedBag.FieldType);
		var firstBag = RuntimeHelpers.GetUninitializedObject(bagType);
		var secondBag = RuntimeHelpers.GetUninitializedObject(bagType);
		sharedBag.SetValue(firstBag, template);
		sharedBag.SetValue(secondBag, template);
		isolate.Invoke(null, new[]{firstBag});
		var firstData = sharedBag.GetValue(firstBag);
		isolate.Invoke(null, new[]{secondBag});
		isolate.Invoke(null, new[]{firstBag});
		Check(!ReferenceEquals(firstData,template) && !ReferenceEquals(firstData,sharedBag.GetValue(secondBag))
			&& ReferenceEquals(firstData,sharedBag.GetValue(firstBag)), "Backpacks isolate per-quality effects once per item.");
		var inventoryClass = game.GetType("Inventory",true);
		var outer = RuntimeHelpers.GetUninitializedObject(inventoryClass);
		var inner = RuntimeHelpers.GetUninitializedObject(inventoryClass);
		var bags = Array.CreateInstance(inventoryClass,1);
		bags.SetValue(inner,0);
		var updates = new List<object>();
		Action<object> recordUpdate = updates.Add;
		Method(tweaks, "KratyrTweaks.Features.BackpackCompatibility", "RefreshWeights").Invoke(null,
			new object[]{outer,bags,recordUpdate});
		Check(updates.SequenceEqual(new[]{inner,outer}),"Refresh backpack contents before calculating player weight.");
		const string pickup = "KratyrTweaks.Features.PickupEquip";
		var recovered = Method(tweaks, "KratyrTweaks.Features.TombstoneEquip", "FinishPickup");
		Calls(recovered, "Humanoid", "EquipItem", 1);
		Calls(recovered, pickup, "Equipped", 2);
		Calls(Method(tweaks, pickup, "Update"), pickup, "RefreshBonuses", 1);
		var refresh = Method(tweaks, pickup, "RefreshBonuses");
		Calls(refresh, "Kratyr.EquipmentEffects", "Refresh", 1);
		Calls(refresh, "Player", "UpdateFood", 0);
		Calls(refresh, "Humanoid", "IsItemEquiped", 1);
		var fields = ReadInstructions(refresh, out _).Where(i => i.opcode == OpCodes.Ldsfld)
			.Select(i => ((FieldInfo)i.operand).Name).ToArray();
		Check(fields.SequenceEqual(new[] { "readTotals", "setHealth", "setStamina", "setEitr" }), "recovery reads totals and updates all three resource caps");
		Calls(Method(game, "Player", "UpdateFood"), "Player", "GetTotalFoodValue", 1);
		Calls(Method(game, "Player", "GetBodyArmor"), "SEMan", "ApplyArmorMods", 1);
		Console.WriteLine("PASS native storage destruction, inspection movement guards, repair reach and recovered equipment bonuses.");
	}

	private static void VerifyCargoEdits(Assembly companions)
	{
		var editType = companions.GetType("Kratyr.Companions.WardenCargo+Edit", true);
		var kindType = companions.GetType("Kratyr.Companions.WardenCargo+CargoEdit", true);
		var read = editType.GetMethod("Read", Members);
		var pack = editType.GetMethod("Pack", Members);
		var idType = editType.GetField("Creature", Members).FieldType;
		var seek = pack.ReturnType.GetMethod("SetPos", new[] { typeof(int) });
		foreach (string kind in new[] { "Rearrange", "Deposit", "Withdraw" })
		{
			var edit = Activator.CreateInstance(editType, nonPublic: true);
			Set("Creature", Activator.CreateInstance(idType, 17L, 1u));
			Set("Kind", Enum.Parse(kindType, kind));
			Set("Ticket", 42L);
			Set("Session", -1731L);
			Set("Source", 1);
			Set("Target", 2);
			Set("Snapshot", -500);
			Set("Item", kind == "Deposit" ? "stored-item" : "");
			Set("Amount", 10);
			if (kind != "Rearrange") Set("Target", -1);
			var packet = pack.Invoke(edit, null);
			seek.Invoke(packet, new object[] { 0 });
			var copy = read.Invoke(null, new[] { packet });
			Check(copy != null && editType.GetFields(Members).All(field => Equals(field.GetValue(edit), field.GetValue(copy))),
				$"{kind} cargo packet preserves slots, amount, snapshot and item data");
			if (kind == "Deposit")
			{
				Set("Item", "");
				packet = pack.Invoke(edit, null);
				seek.Invoke(packet, new object[] { 0 });
				Check(read.Invoke(null, new[] { packet }) == null, "deposit without the reserved item is rejected");
			}

			void Set(string name, object value) => editType.GetField(name, Members).SetValue(edit, value);
		}
		const string cargo = "Kratyr.Companions.WardenCargo";
		Calls(Method(companions, cargo, "CommitEdit"), cargo, "UpdateCargo", 1);
		Calls(Method(companions, cargo, "CommitEdit"), cargo, "SendResult", 1);
		Calls(Method(companions, cargo, "GiveEditControl"), cargo, "UpdateCargo", 0);
		Calls(Method(companions, cargo, "ReceiveEditRequest"), "Kratyr.Companions.SoulEssence", "CargoJournal", 1);
		Calls(Method(companions, cargo, "EditAllowed"), cargo, "CanManage", 1);
		Calls(Method(companions, cargo, "DispatchUnload"), cargo, "CanManage", 1);
		Calls(Method(companions, cargo, "ReceiveUnload"), cargo, "CanManage", 1);
		Calls(Method(companions, cargo, "UpdateCargo"), cargo, "InsertStack", 1);
		Calls(Method(companions, cargo, "ReceiveEditResult"), cargo, "InsertStack", 1);
	}

	private static void VerifyCargoSplits(Assembly game, Assembly companions)
	{
		const string cargo = "Kratyr.Companions.WardenCargo";
		var move = Method(companions, cargo, "MoveStack");
		var inventory = game.GetType("Inventory", true);
		var itemType = game.GetType("ItemDrop+ItemData", true);
		var pack = Activator.CreateInstance(inventory, new object[] { "test", null, 3, 1 });
		var items = (IList)inventory.GetMethod("GetAllItems", Type.EmptyTypes).Invoke(pack, null);
		var stack = itemType.GetField("m_stack", Members);
		var fields = itemType.GetField("m_customData", Members);
		var equipped = itemType.GetField("m_equipped", Members);
		var position = itemType.GetField("m_gridPos", Members);
		var shared = itemType.GetField("m_shared", Members);
		var properties = RuntimeHelpers.GetUninitializedObject(shared.FieldType);
		shared.FieldType.GetField("m_maxStackSize", Members).SetValue(properties, 10);
		var source = RuntimeHelpers.GetUninitializedObject(itemType);
		stack.SetValue(source, 5);
		fields.SetValue(source, new Dictionary<string, string> { ["mix"] = "original" });
		shared.SetValue(source, properties);
		equipped.SetValue(source, true);
		items.Add(source);
		bool Move(int slot, int amount) => (bool)move.Invoke(null, new object[] { pack, source, slot, amount });
		int Count(object item) => (int)stack.GetValue(item);
		Check(!Move(0, 2) && !Move(3, 2) && !Move(1, 6) && Count(source) == 5 && items.Count == 1,
			"Cancelling a split or using an invalid slot or stale amount preserves the stack.");
		Check(Move(1, 2) && items.Count == 2 && Count(source) == 3 && Count(items[1]) == 2, "Split five into three and two.");
		var half = items[1];
		var metadata = (Dictionary<string, string>)fields.GetValue(half);
		Check(metadata["mix"] == "original" && !ReferenceEquals(metadata, fields.GetValue(source))
			&& !(bool)equipped.GetValue(half) && (bool)equipped.GetValue(source), "A split preserves item data and keeps equipment on the original stack.");
		metadata["mix"] = "different";
		Check(!Move(1, 1) && Count(source) == 3 && Count(half) == 2, "Partial stacks cannot swap with incompatible items.");
		metadata["mix"] = "original";
		stack.SetValue(source, 6);
		stack.SetValue(half, 9);
		Check(Move(1, 3) && Count(source) == 5 && Count(half) == 10 && !Move(1, 2), "Merging fills available space and keeps overflow at the source.");
		Check(Move(2, 0) && items.Count == 2 && Equals(position.GetValue(source), Activator.CreateInstance(position.FieldType, 2, 0)),
			"A regular drag still moves the whole original stack.");
		Calls(Method(companions, cargo, "UpdateCargo"), cargo, "MoveStack", 1);
		Calls(Method(companions, cargo, "MovePlayerItem"), cargo, "MoveInventoryItem", 1);
		Calls(Method(companions, cargo, "MoveInventoryItem"), cargo, "MoveStack", 1);
	}

	private static void VerifyCargoInventoryPanel(Assembly companions)
	{
		const string ui = "Kratyr.Companions.WardenCargoUi", menu = "Kratyr.Companions.CompanionMenu";
		var fitWidth = Method(companions, ui, "FitParentWidth");
		var fitCells = Method(companions, ui, "FitCells");
		var bounds = Method(companions, ui, "InventoryBounds");
		var rect = bounds.ReturnType;
		object Rect(float x, float y, float width, float height) => Activator.CreateInstance(rect, x, y, width, height);
		float Edge(object rectangle, string edge) => (float)rect.GetProperty(edge).GetValue(rectangle);

		var screenshot = Rect(0, 0, 1655, 893);
		float side = (float)fitCells.Invoke(null, new[] { screenshot, (object)680f, 8, 4 });
		var open = bounds.Invoke(null, new[] { Rect(936, 18, 680, 760), screenshot, 8, 4, side });
		Check(side == 52f && Edge(open, "xMax") == 930f && Edge(open, "yMin") == 18f
			&& Edge(open, "width") == 464f, "the inventory panel preserves square slots and docks to the upper left at the reported resolution");

		var small = Rect(0, 0, 1024, 720);
		float width = (float)fitWidth.Invoke(null, new[] { small, (object)994f, 8 });
		float compact = (float)fitCells.Invoke(null, new[] { small, (object)width, 8, 4 });
		var compactPanel = bounds.Invoke(null, new[] { Rect(1024 - width, 8, width, 690), small, 8, 4, compact });
		Check(compact >= 18f && Edge(compactPanel, "yMin") == 8f && Edge(compactPanel, "xMin") >= 0f && Edge(compactPanel, "xMax") < 1024f - width,
			"compact mode leaves space for the player inventory without covering the creature page");
		Calls(Method(companions, ui, "DrawPlayerInventory"), ui, "DrawGrid", 1);
		Calls(Method(companions, ui, "DrawPlayerInventory"), "UnityEngine.GUI", "Window", 0);
		Calls(Method(companions, menu, "Draw"), ui, "DrawPlayerInventory", 1);
		Calls(Method(companions, menu, "Draw"), ui, "HandleDragInput", 1);
		Calls(Method(companions, ui, "DrawPlayerInventory"), ui, "HandleSlots", 1);
		Calls(Method(companions, ui, "HandleSlots"), ui, "BeginDrag", 1);
		Calls(Method(companions, ui, "HandleSlots"), ui, "QuickTransfer", 1);
		Calls(Method(companions, ui, "QuickTransfer"), "Kratyr.Companions.WardenCargo", "RequestCargoEdit", 2);
		Calls(Method(companions, ui, "HandleSlots"), ui, "CompleteDrag", 1);
		Check(!ReadInstructions(Method(companions, ui, "HandleSlots"), out _).Any(i => i.operand is FieldInfo field && field.Name == "splitAmount"),
			"Picking up and placing whole and split stacks must use the same pointer gestures.");
		Calls(Method(companions, ui, "CompleteDrag"), "Kratyr.Companions.WardenCargo", "MovePlayerItem", 1);
		Calls(Method(companions, ui, "CompleteDrag"), "Kratyr.Companions.WardenCargo", "RequestCargoEdit", 3);
		Calls(Method(companions, menu, "DrawWindow"), ui, "DrawDragInWindow", 1);
		Calls(Method(companions, menu, "DrawWideMenu"), ui, "DrawDragInWindow", 1);
		Calls(Method(companions, ui, "DrawDrag"), ui, "DrawHeldItem", 1);
		Console.WriteLine("PASS cargo inventory dock, compact layout and root IMGUI rendering.");
	}

	private static void VerifyPlayerResurrection(Assembly game, Assembly companions)
	{
		const string rules = "Kratyr.Companions.PlayerResurrectionRules";
		const string revival = "Kratyr.Companions.PlayerResurrection";
		const string hooks = "Kratyr.Companions.PlayerResurrectionPatches";
		var hudCode = ReadInstructions(Method(game, "EnemyHud", "UpdateHuds"), out _);
		var hudPatch = Method(companions, hooks, "RewriteHudHostility");
		var colors = (IEnumerable<CodeInstruction>)hudPatch.Invoke(null, new object[] { hudCode });
		Check(colors.Count(i => i.operand is MethodInfo call && call.Name == "HudHostility") == 1,
			"Only the EnemyHud color query bypasses downed targeting protection");
		Calls(Method(companions, hooks, "HudHostility"), "BaseAI", "IsEnemy", 1);
		const string network = "Kratyr.Companions.CompanionNetwork";
		var order = (string[])Method(companions, rules, "PotionOrder").Invoke(null,
			new object[] { "MeadHealthMinor, MeadHealthMedium; MeadHealthMajor, MeadHealthMinor" });
		var pick = Method(companions, rules, "FirstAvailable");
		string Select(params string[] inventory) => (string)pick.Invoke(null, new object[] { order, new Func<string, bool>(inventory.Contains) });
		Check(order.Length == 3 && Select("MeadHealthMajor", "MeadHealthMinor") == "MeadHealthMinor"
			&& Select("MeadHealthMajor", "MeadHealthMedium") == "MeadHealthMedium"
			&& Select("MeadHealthMajor") == "MeadHealthMajor" && Select("MeadEitrMinor") == null,
			"Player revival chooses the lowest eligible health mead, independent of item order");
		var canDown = Method(companions, rules, "CanDown");
		bool Down(bool enabled, long token, long ready, long now) => (bool)canDown.Invoke(null, new object[] { enabled, token, ready, now, 600 });
		Check(Down(true, 0, 0, 1000) && !Down(true, 0, 1001, 1000) && Down(true, 0, 1001, 1001)
			&& !Down(true, 1, 0, 1000) && !Down(false, 0, 0, 1000), "only a living player outside revival cooldown can enter a new downed window");
		Check((long)Method(companions, rules, "Remaining").Invoke(null, new object[] { 10000L, 1000L, 120 }) == 120L,
			"a restored world clock cannot extend a downed window beyond its configured length");
		Calls(Method(companions, hooks, "BeforeDeath"), revival, "TryDown", 1);
		Calls(Method(companions, hooks, "BeforeCheckDeath"), revival, "TryDown", 1);
		Calls(Method(companions, revival, "EnterDowned"), "SEMan", "RemoveAllStatusEffects", 1);
		Calls(Method(companions, hooks, "BeforeControls"), revival, "Downed", 1);
		Calls(Method(companions, hooks, "BeforeCharacterMovement"), revival, "Downed", 1);
		Calls(Method(companions, hooks, "BeforeStatus"), revival, "Downed", 1);
		Check(Method(game, "Player", "SetControls").GetParameters().Length == 12
			&& Method(game, "Character", "UpdateMotion").GetParameters().Single().ParameterType == typeof(float)
			&& Method(game, "Character", "StopMovementXZ").ReturnType == typeof(void), "downed motion hooks match the native control signatures");
		Calls(Method(companions, revival, "ReceiveCheck"), rules, "CompletedHold", 1);
		Calls(Method(companions, revival, "ReceiveCharge"), revival, "AllyHoldProblem", 1);
		Calls(Method(companions, revival, "ReceiveCharge"), revival, "PayPotion", 1);
		Calls(Method(companions, revival, "SyncSickness"), "SEMan", "AddStatusEffect", 1);
		var held = Method(companions, rules, "CompletedHold");
		Check(!(bool)held.Invoke(null, new object[] { 2.99d, 3f }) && (bool)held.Invoke(null, new object[] { 3d, 3f }),
			"the host waits the full three seconds before authorizing a revival");
		Calls(Method(companions, hooks, "Release"), "Character", "OnDeath", 1);
		Calls(Method(companions, revival, "Revive"), "Character", "OnDeath", 0);
		Calls(Method(companions, network, "ReceiveBoundsRequest"), revival, "WritePolicy", 1);
		Calls(Method(companions, network, "ReceiveBounds"), revival, "ReadPolicy", 1);
		Check(Method(game, "Player", "TakeInput").ReturnType == typeof(bool), "downed state can use the native player input gate");
		Console.WriteLine("PASS player resurrection potion order, cooldown, native death and host policy.");
	}

	private static void VerifyRations(Assembly companions)
	{
		const string rations = "Kratyr.Companions.WardenRations", cargo = "Kratyr.Companions.WardenCargo";
		const string network = "Kratyr.Companions.CompanionNetwork", fading = "Kratyr.Companions.FadingPatches";
		var apply = Method(companions, rations, "ReceiveApply");
		Calls(Method(companions, network, "HandleAbility"), rations, "AcceptRequest", 1);
		Calls(Method(companions, network, "HandleAbility"), rations, "Dispatch", 1);
		Calls(Method(companions, rations, "Dispatch"), cargo, "Snapshot", 1);
		Calls(apply, cargo, "Snapshot", 1);
		Calls(apply, cargo, "Write", 1);
		Calls(apply, "Inventory", "RemoveItem", 1);
		Calls(apply, rations, "PayFromHand", 1);
		var hand = Method(companions, rations, "PayFromHand");
		Calls(hand, "Inventory", "ContainsItem", 1);
		Calls(hand, "Inventory", "RemoveItem", 1);
		Calls(Method(companions, rations, "NewRequest"), rations, "Select", 1);
		Calls(Method(companions, network, "RequestAbility"), rations, "NewRequest", 1);
		Calls(Method(companions, network, "RequestStaffOrder"), rations, "NewRequest", 1);
		Calls(Method(companions, rations, "ReceiveAutoEat"), rations, "NewRequest", 0);
		Calls(Method(companions, rations, "Heal"), "Character", "SetHealth", 1);
		Calls(Method(companions, rations, "Heal"), "Kratyr.Companions.CreatureTraining", "Recover", 1);
		Calls(Method(companions, fading, "Health"), rations, "Interrupt", 1);
		Calls(Method(companions, fading, "FixedUpdate"), rations, "Update", 1);
		Calls(Method(companions, rations, "ReceiveXP"), network, "AwardAbilityExperience", 1);
		Calls(Method(companions, rations, "Update"), rations, "TryAutoEat", 1);
		Calls(Method(companions, rations, "ReceiveAutoEat"), rations, "Dispatch", 1);
		Calls(apply, rations, "AutoEatEnabled", 1);
		const string duty = "Kratyr.Companions.GolemDuty", deploy = "Kratyr.Companions.Deployment";
		Calls(Method(companions, network, "HandleAbility"), duty, "Dispatch", 1);
		Calls(Method(companions, duty, "Dispatch"), deploy, "PermitWorker", 1);
		Calls(Method(companions, deploy, "PermitWorker"), network, "CanDeployConstruct", 1);
		Calls(Method(companions, duty, "Receive"), deploy, "ThrowFromCargo", 1);
		Calls(Method(companions, deploy, "ThrowFromCargo"), deploy, "Launch", 1);
		Calls(Method(companions, duty, "Tick"), "Kratyr.Companions.Construct", "PerformMaintenance", 2);
		Calls(Method(companions, duty, "Tick"), "Kratyr.Companions.BehaviorPatches", "MoveForMood", 1);
		Calls(Method(companions, "Kratyr.Companions.Construct", "PerformMaintenance"), "Kratyr.Companions.Construct", "StartRepairCycle", 1);
		Calls(Method(companions, "Kratyr.Companions.Construct", "StartRepairCycle"), "Kratyr.Companions.Construct", "StoreRepair", 1);
		Calls(Method(companions, "Kratyr.Companions.Construct", "PerformMaintenance"), "Kratyr.Companions.ConstructAssembly", "RepairCosts", 1);
		System.Console.WriteLine("PASS Rations host dispatch, cargo transaction, interruption and effective-healing XP paths");
	}

	private static void VerifyLegendarySkills(Assembly game, Assembly legendary)
	{
		const string effects = "Kratyr.LegendarySkills.SkillEffects";
		const string patches = "Kratyr.LegendarySkills.GameSkillPatches";
		const string bonuses = "Kratyr.LegendarySkills.LegendaryBonuses";
		CheckPatch(Method(game, "Skills", "GetSkillFactor"), effects, "SignedFactorTranspiler", 1);
		CheckPatch(Method(game, "Skills", "GetRandomSkillRange"), effects, "FirstLerp", 1);
		CheckPatch(Method(game, "Skills", "GetRandomSkillFactor"), effects, "FirstLerp", 1);
		foreach (string name in new[] { "OnSwimming", "GetDodgeStaminaUse", "UpdateStealth" })
			CheckPatch(Method(game, "Player", name), effects, "SkillLerp", 1);
		CheckPatch(Method(game, "Player", "CheckRun"), effects, "RunLerp", 1);
		CheckPatch(Method(game, "Player", "OnJump"), effects, "JumpSpendTranspiler", 1);
		CheckPatch(Method(game, "Character", "Jump"), effects, "JumpCheckTranspiler", 1);
		CheckPatch(Method(game, "Player", "GetBuildStamina"), effects, "BuildCostTranspiler", 1);
		var magicCost = game.GetType("Attack", true).GetMethods(Members).Single(m => m.Name == "GetAttackEitr" && m.GetParameters().Length == 2);
		CheckPatch(magicCost, effects, "ResourceCostTranspiler", 1);
		foreach (string name in new[] { "GetAttackStamina", "GetAttackHealth" })
			CheckPatch(Method(game, "Attack", name), effects, "ResourceCostTranspiler", 1);
		foreach (string name in new[] { "GetDrawStaminaDrain", "GetDrawEitrDrain" })
			CheckPatch(Method(game, "ItemDrop+ItemData", name), effects, "ResourceCostTranspiler", 1);
		CheckPatch(Method(game, "InventoryGui", "DoCrafting"), "Kratyr.LegendarySkills.LegendaryCrafting", "Transpiler", 1);
		foreach (string name in new[] { "DoMeleeAttack", "DoAreaAttack", "FireProjectileBurst" })
			CheckPatch(Method(game, "Attack", name), bonuses, "ReplaceCritRoll", 1);
		CheckPatch(Method(game, "Attack", "Update"), bonuses, "ReplaceEitrCharge", 1);
		CheckPatch(Method(game, "Attack", "FireProjectileBurst"), bonuses, "AdjustBurstEitr", 1);
		Calls(Method(game, "Attack", "Start"), "Character", "TryUseEitr", 1);
		CheckPatch(Method(game, "Player", "OnSneaking"), effects, "SneakLerp", 2);
		CheckPatch(Method(game, "Humanoid", "GetAttackDrawPercentage"), effects, "SkillLerp", 1);
		CheckPatch(Method(game, "ItemDrop+ItemData", "GetWeaponLoadingTime"), effects, "SkillLerp", 1);
		CheckPatch(Method(game, "Sadle", "UpdateRiding"), effects, "SkillLerp", 1);
		CheckPatch(Method(game, "FishingFloat", "FixedUpdate"), effects, "FishingLerp", 3);
		CheckPatch(Method(game, "Piece", "Awake"), effects, "HarvestLerp", 1);
		CheckPatch(Method(game, "Piece", "OnPlaced"), effects, "HarvestLerp", 1);
		CheckPatch(Method(game, "Attack", "DoMeleeAttack"), effects, "SkillLerp", 1);
		CheckPatch(Method(game, "Attack", "FireProjectileBurst"), effects, "SkillLerp", 1);
		var spawn = Method(game, "SpawnAbility", "Spawn");
		var iterator = spawn.GetCustomAttribute<IteratorStateMachineAttribute>()?.StateMachineType;
		Check(iterator != null, "native summon coroutine exposes its state machine");
		CheckPatch(iterator.GetMethod("MoveNext", Members), effects, "SummonTranspiler", 1);
		CheckPatch(Method(game, "Skills", "CheatRaiseSkill"), patches, "ReplaceCheatClamp", 1);
		Calls(Method(game, "Skills", "Load"), "ZPackage", "ReadSingle", 2);
		Calls(Method(game, "Skills", "Save"), "ZPackage", "Write", 5);
		Calls(Method(game, "Skills", "OnDeath"), "Skills", "LowerAllSkills", 1);
		var nativeDeath = ReadInstructions(Method(game, "Skills", "OnDeath"), out _);
		Check(nativeDeath.Any(i => i.operand is FieldInfo f && f.Name == "m_DeathLowerFactor")
			&& nativeDeath.Any(i => i.operand is FieldInfo f && f.Name == "m_skillReductionRate"),
			"the preview uses the same world skill-loss factors as native death");
		Calls(Method(legendary, "Kratyr.LegendarySkills.GameSkillPatches+DeathPatch", "Prefix"), patches, "EvaluateDeath", 1);
		Calls(Method(legendary, "Kratyr.LegendarySkills.KratyrSkillAdmin", "PreviewDeath"), patches, "EvaluateDeath", 1);
		CheckPatch(Method(game, "Skills", "LowerAllSkills"), patches, "ReplaceVanillaLossStore", 1);
		Calls(Method(game, "Skills", "CheatResetSkill"), "Skills", "ResetSkill", 2);
		var death = ReadInstructions(Method(game, "Player", "OnDeath"), out _);
		int drains = death.FindIndex(i => i.operand is MethodInfo m && m.DeclaringType?.Name == "Skills" && m.Name == "OnDeath");
		Check(drains >= 3 && death[drains - 3].opcode.FlowControl == FlowControl.Cond_Branch
			&& death[drains - 3].operand is Label skipDrain && death[drains + 1].labels.Contains(skipDrain),
			"No Skill Drain bypasses the skill-loss hook");
		var levelsDialog = ReadInstructions(Method(game, "SkillsDialog", "Setup"), out _);
		Check(levelsDialog.Any(i => Equals(i.operand, "currentlevel")) && levelsDialog.Any(i => Equals(i.operand, "name")),
			"skills dialog exposes its per-level progress bar and skill name");
		foreach (string name in new[] { "Save", "Load" })
			Check(ReadInstructions(Method(game, "Player", name), out _).Any(i => i.operand is FieldInfo f && f.Name == "m_customData"),
				"native player persistence includes per-skill grace timestamps");
		Check((string)legendary.GetType(patches, true).GetField("GraceKeyPrefix", Members).GetRawConstantValue() == "com.kratyr.expandedskills.grace.",
			"the rename preserves grace timestamps already stored on characters");
		VerifyLegendarySettings(legendary);
		if (references.TryGetValue("BalrondExtraSkills", out string providerPath))
		{
			var extra = Load(providerPath);
			CheckPatch(Method(extra, "BalrondExtraSkills.BesSkillPersistence", "RestoreAfterPlayerLoad"), effects, "ExtraSkillsRestore", 1);
			CheckPatch(Method(extra, "BalrondExtraSkills.BalrondSkillSystem+Skills_CheatRaiseSkill_Patch", "Prefix"), effects, "ExtraSkillsCheat", 1);
			CheckPatch(Method(extra, "BalrondExtraSkills.SkillRuntime", "GetLevel"), effects, "ExtraSkillsLevel", 4);
			foreach (var factor in extra.GetType("BalrondExtraSkills.SkillRuntime", true).GetMethods(Members).Where(m => m.Name == "SignedFactor"))
				CheckPatch(factor, effects, "ExtraSkillsFactor", 1);
		}
		System.Console.WriteLine("PASS Legendary Skills native signed effects, skill records, custom caps and Balrond Extra Skills hooks.");

		void CheckPatch(MethodInfo original, string patchType, string patch, int expected)
		{
			var code = ReadInstructions(original, out _);
			var apply = Method(legendary, patchType, patch);
			var result = (IEnumerable<CodeInstruction>)apply.Invoke(null, new object[] { code, original });
			Check(result.Count(i => i.operand is MethodInfo call && call.DeclaringType?.Assembly == legendary) == expected,
				original.DeclaringType?.Name + "." + original.Name + " did not match Legendary Skills " + patch);
		}
	}

	private static void VerifyLegendarySettings(Assembly legendary)
	{
		var directory = Directory.CreateTempSubdirectory("kratyr-skills-contract-").FullName;
		string newPath = Path.Combine(directory, "com.kratyr.legendaryskills.cfg");
		string prior = Path.Combine(directory, "kratyr.valheim.unifiedskills.playtest.cfg");
		string expandedPath = Path.Combine(directory, "com.kratyr.expandedskills.cfg");
		string balrond = Path.Combine(directory, "balrond.astafaraios.BalrondNegativeSkills.cfg");
		try
		{
			File.WriteAllText(prior, "[1 - Skill Caps]\nMaximum Positive Skill Level = 400\nGod Rank Level = 325\n[2 - Experience]\nNegative Skill Speed Multiplier = 3\n"
				+ "[4 - Effects]\nExtend Positive Skill Factor = true\nExtended Skill Factor Ceiling = 4\n"
				+ "[3 - Death]\nUse Vanilla Skill Loss = true\nSkill Level Grace Cooldown Minutes = 30\nLegendary Skill Loss Curve = Harsh\nStandard Skill Loss Curve = VeryForgiving\n"
				+ "Standard Minimum Death Loss = 0.7\nExtended Minimum Death Loss = 0\nTiered Skill Loss = false\nSkill Loss Curve Exponent = 2.5\nMaximum Skill Loss = 3.75\nProtect Legendary Tiers = true\n"
				+ "[8 - Legendary Bonuses]\nExtra Craft Chance Per Level = 0.2\nWeapon Critical Chance Per Level = 0.3\nFree Magic Cast Chance Per Level = 0.4\n");
			File.WriteAllText(balrond, "[2 - Skill Loss]\nDeath Can Cross Zero = false\nMinimum Negative Loss Per Hard Death = 0.2\n");
			var bepin = Load(references["BepInEx"]);
			var configType = bepin.GetType("BepInEx.Configuration.ConfigFile", true);
			const string settings = "Kratyr.LegendarySkills.SkillSettings";
			object config = null, bound = null;
			var warnings = new List<string>();
			var local = LoadConfig();
			CheckPolicy(local);
			File.Delete(newPath);
			File.WriteAllText(expandedPath, File.ReadAllText(prior).Replace("[1 - Skill Caps]\n", "[1 - Skill Caps]\nEnable Negative Skills = false\n")
				.Replace("[3 - Death]\n", "[3 - Death]\nDeath Can Cross Zero = false\nNegative Minimum Death Loss = 0.2\n")
				+ "[6 - Multiplayer]\nImported Legacy Settings = true\n");
			local = LoadConfig();
			var write = Method(legendary, settings, "Write");
			var packageType = write.GetParameters()[0].ParameterType;
			var package = Activator.CreateInstance(packageType);
			write.Invoke(null, new[] { package, local });
			packageType.GetMethod("SetPos").Invoke(package, new object[] { 0 });
			var synced = Method(legendary, settings, "ReadRemote").Invoke(null, new[] { package });
			CheckPolicy(local);
			CheckPolicy(synced);
			Check(!(bool)synced.GetType().GetField("NegativeSkills", Members).GetValue(synced)
				&& (float)synced.GetType().GetMethod("Factor", Members).Invoke(synced, new object[] { -10f }) == 0f,
				"Expanded Skills settings take precedence and the host round trip preserves the negative-skills opt-out");
			int packetSize = (int)packageType.GetMethod("Size").Invoke(package, null);
			packageType.GetMethod("SetPos").Invoke(package, new object[] { packetSize - 5 });
			packageType.GetMethod("Write", new[] { typeof(float) }).Invoke(package, new object[] { -0.75f });
			packageType.GetMethod("SetPos").Invoke(package, new object[] { 0 });
			try
			{
				Method(legendary, settings, "ReadRemote").Invoke(null, new[] { package });
				throw new InvalidOperationException("a host packet accepted an invalid death curve");
			}
			catch (TargetInvocationException ex) when (ex.InnerException is InvalidDataException) { }
			Check(warnings.Count == 0, "valid configs migrate without warnings");
			Set("Maximum Skill Loss", 0f);
			CheckPolicy(ReadLocal());
			CheckPolicy(ReadLocal());
			Check(warnings.Count == 1 && warnings[0].Contains("Keeping the last valid curve"), "invalid live edits retain the accepted death policy with one warning");
			Set("Minimum Skill Loss", 0f);
			Check((float)DeathField(ReadLocal(), "Maximum") == 0f && (float)DeathField(ReadLocal(), "Minimum") == 0f,
				"correcting the second endpoint accepts a zero curve");
			configType.GetMethod("Save").Invoke(config, null);
			Check(!File.ReadAllText(newPath).Contains("Standard Minimum Death Loss") && !File.ReadAllText(newPath).Contains("Extended Minimum Death Loss"),
				"only the common positive overrides are written after migration");
			File.WriteAllText(newPath, "[3 - Death]\nStandard Minimum Death Loss = 0.5\nExtended Minimum Death Loss = 0.6\n");
			var distinct = LoadConfig();
			Check((float)DeathField(distinct, "Minimum") == -1f && warnings.Any(message => message.Contains("cannot become one valid shared")),
				"different old minima fall back to the automatic presets and identify the conflict");
			File.WriteAllText(newPath, "[3 - Death]\nStandard Minimum Death Loss = 0.6\nMinimum Skill Loss = -1\n");
			Check((float)DeathField(LoadConfig(), "Minimum") == -1f, "an explicitly selected automatic minimum takes precedence over legacy entries");
			File.WriteAllText(newPath, "");
			var fresh = LoadConfig();
			var freshStandard = fresh.GetType().GetField("Standard", Members).GetValue(fresh);
			var freshLegendary = fresh.GetType().GetField("Extended", Members).GetValue(fresh);
			Check(freshStandard.GetType().GetField("Curve", Members).GetValue(freshStandard).ToString() == "Forgiving"
				&& freshLegendary.GetType().GetField("Curve", Members).GetValue(freshLegendary).ToString() == "Forgiving"
				&& (bool)DeathField(fresh, "Tiered") && !(bool)DeathField(fresh, "ProtectTiers"), "fresh configs select Forgiving and opt into tier resets only");

			File.WriteAllText(newPath, "[1 - Skill Caps]\nSkill Cap Overrides = 939069446=-20,175;783958857=-10,250;1424368791=-30,350\n");
			var specializations = LoadConfig();
			var policyType = specializations.GetType();
			foreach (var (id, minimum, maximum) in new[] { (939069446, -20f, 175f), (783958857, -10f, 250f), (1424368791, -30f, 350f) })
			{
				var bounds = policyType.GetMethod("Limits", Members).Invoke(specializations, new object[] { id });
				Check((float)bounds.GetType().GetField("Minimum", Members).GetValue(bounds) == minimum
					&& (float)bounds.GetType().GetField("Maximum", Members).GetValue(bounds) == maximum, "specialization IDs use Legendary cap overrides");
				var tier = ((int Level, int Stars))policyType.GetMethod("DisplayLevel", Members, null, new[] { typeof(int), typeof(float) }, null)
					.Invoke(specializations, new object[] { id, 150f });
				Check(tier == (50, 1), "specialization raw 150 displays a first-tier star");
				var gain = new object[] { id, 150f, 0f, 1f };
				policyType.GetMethod("Earn", Members).Invoke(specializations, gain);
				Check((float)gain[1] >= 150f && ((float)gain[2] > 0f || (float)gain[1] > 150f), "raw legendary ranks can accrue specialization XP");
				var death = policyType.GetMethod("DeathLoss", Members).Invoke(specializations, new object[] { id, 150.5f, 0.05f, 1000L, 999L });
				Check((float)death.GetType().GetField("After", Members).GetValue(death) < 150.5f, "specializations participate in tiered death loss");
			}
			Set("Enable Negative Skills", false, "1 - Skill Caps");
			var noNegatives = ReadLocal();
			var wardenLimits = policyType.GetMethod("Limits", Members).Invoke(noNegatives, new object[] { 1424368791 });
			Check((float)wardenLimits.GetType().GetField("Minimum", Members).GetValue(wardenLimits) == 0f, "negative opt-out applies to specializations");

			object LoadConfig()
			{
				config = Activator.CreateInstance(configType, new object[] { newPath, false, null });
				configType.GetProperty("SaveOnConfigSet").SetValue(config, false);
				Action<string> warn = warnings.Add;
				var legacy = Method(legendary, settings, "Import").Invoke(null, new[] { config, warn });
				bound = legendary.GetType(settings, true).GetConstructors(Members).Single().Invoke(new[] { config, warn, legacy });
				return ReadLocal();
			}

			object ReadLocal() => Method(legendary, settings, "ReadLocal").Invoke(bound, null);

			void Set(string key, object value, string section = "3 - Death")
			{
				var definitionType = bepin.GetType("BepInEx.Configuration.ConfigDefinition", true);
				var definition = Activator.CreateInstance(definitionType, new object[] { section, key });
				var entry = configType.GetProperty("Item", new[] { definitionType }).GetValue(config, new[] { definition });
				entry.GetType().GetProperty("Value").SetValue(entry, value);
			}
		}
		finally
		{
			foreach (var file in new[] { newPath, prior, expandedPath, balrond }) File.Delete(file);
			Directory.Delete(directory);
		}

		static void CheckPolicy(object policy)
		{
			var type = policy.GetType();
			var defaults = type.GetField("DefaultLimits", Members).GetValue(policy);
			var recovery = type.GetField("Negative", Members).GetValue(policy);
			var legendary = type.GetField("Extended", Members).GetValue(policy);
			var standard = type.GetField("Standard", Members).GetValue(policy);
			Check((float)defaults.GetType().GetField("Maximum", Members).GetValue(defaults) == 400f
				&& (float)type.GetMethod("Factor", Members).Invoke(policy, new object[] { 400f }) == 4f
				&& (float)recovery.GetType().GetField("Gain", Members).GetValue(recovery) == 3f
				&& (float)recovery.GetType().GetField("MinimumLoss", Members).GetValue(recovery) == 0.2f
				&& (bool)type.GetField("CrossZero", Members).GetValue(policy) == false
				&& (bool)type.GetField("VanillaLoss", Members).GetValue(policy)
				&& (int)type.GetField("GraceMinutes", Members).GetValue(policy) == 30
				&& (int)type.GetField("GodLevel", Members).GetValue(policy) == 325
				&& (float)type.GetField("CraftingBonusPerLevel", Members).GetValue(policy) == 0.2f
				&& (float)type.GetField("CriticalChancePerLevel", Members).GetValue(policy) == 0.3f
				&& (float)type.GetField("FreeCastChancePerLevel", Members).GetValue(policy) == 0.4f
				&& !(bool)DeathField(policy, "Tiered") && (bool)DeathField(policy, "ProtectTiers")
				&& (float)DeathField(policy, "Exponent") == 2.5f && (float)DeathField(policy, "Minimum") == 0.7f
				&& (float)DeathField(policy, "Maximum") == 3.75f
				&& standard.GetType().GetField("Curve", Members).GetValue(standard).ToString() == "VeryForgiving"
				&& legendary.GetType().GetField("Curve", Members).GetValue(legendary).ToString() == "Harsh",
				"profile migration and host packet preserve the prior skill policies");
		}

		static object DeathField(object policy, string name)
		{
			var death = policy.GetType().GetField("PositiveDeath", Members).GetValue(policy);
			return death.GetType().GetField(name, Members).GetValue(death);
		}
	}

	private static void VerifyFollowerTravelAndGrowth(Assembly game, Assembly companions)
	{
		Calls(Method(game, "TeleportWorld", "Teleport"), "Character", "TeleportTo", 1);
		Calls(Method(game, "Teleport", "Interact"), "Character", "TeleportTo", 1);
		Calls(Method(game, "MonsterAI", "SetFollowTarget"), "ZDO", "Set", 0);
		const string network = "Kratyr.Companions.CompanionNetwork";
		var staffGate = Method(companions, network, "StaffCapacityFull");
		Calls(Method(companions, network, "CountRoster"), network, "DescribeRosterEntry", 3);
		Calls(Method(companions, network, "ReceiveBounds"), "ZPackage", "ReadByte", 4); // price, star policy, roster tab, movement flags
		Calls(staffGate, "Kratyr.Companions.GameAccess", "SummonedBy", 1);
		Check(!ReadInstructions(staffGate, out _).Any(i => i.operand is FieldInfo f && f.DeclaringType.Name == "CompanionState"
			&& f.Name is "Controller" or "Lost" or "Borrower"),
			"staff admission counts original summons independently of their follower assignment, Lost status or loan");
		Calls(Method(companions, "Kratyr.Companions.RecallNetwork", "Finish"), "Kratyr.Companions.RecallNetwork", "MarkMissedFollowers", 1);
		const string recall = "Kratyr.Companions.RecallNetwork", menu = "Kratyr.Companions.CompanionMenu";
		const string creatureAbilities = "Kratyr.Companions.CreatureAbilityUi";
		Calls(Method(companions, menu, "DrawCreaturePage"), creatureAbilities, "Draw", 1);
		Calls(Method(companions, creatureAbilities, "Draw"), recall, "CallBlock", 1);
		Calls(Method(companions, recall, "CallBlock"), recall, "CallRemaining", 1);
		Calls(Method(companions, recall, "ReceiveCall"), recall, "CheckCallRange", 1);
		Calls(Method(companions, recall, "ReceiveCall"), recall, "CallRemaining", 1);
		Calls(Method(companions, recall, "CallStaffFollowers"), recall, "ReadyForStaffCall", 1);
		Calls(Method(companions, recall, "CallStaffFollowers"), recall, "FindCallLanding", 1);
		Check(ReadInstructions(Method(companions, recall, "Dispatch"), out _).Any(instruction => instruction.operand is FieldInfo field
			&& field.DeclaringType?.Name == "Arrival" && field.Name == "CallCooldown"), "group calls retain each creature's own cooldown");
		Calls(Method(companions, recall, "Dispatch"), recall, "CheckCallRange", 1);
		Calls(Method(companions, recall, "Dispatch"), recall, "ReadyForTravelMove", 1);
		Calls(Method(companions, recall, "ReceiveTravelBegin"), network, "HasPendingCommand", 0);
		Calls(Method(companions, recall, "ReadyForTravelMove"), network, "HasPendingCommand", 1);
		Calls(Method(companions, recall, "ReadyForTravelMove"), "Kratyr.Companions.RecallRules", "CanRecall", 1);
		Calls(Method(companions, network, "Apply"), "ZDOMan", "ForceSendZDO", 2);
		Calls(Method(companions, recall, "CheckCallRange"), network, "CommandRangeFor", 1);
		Calls(Method(companions, recall, "FallenStaffTarget"), network, "CommandRangeFor", 1);
		Calls(Method(companions, recall, "CallBlock"), network, "LocalCommandRange", 1);
		Calls(Method(companions, "Kratyr.Companions.CommandStaff", "KeepMark"), "Kratyr.Companions.Rules", "LostDistance", 1);
		Calls(Method(companions, "Kratyr.Companions.CommandStaff", "ValidMark"), network, "StaffTarget", 1);
		Calls(Method(companions, "Kratyr.Companions.CommandStaff", "ValidMark"), "Kratyr.Companions.Rules", "LostDistance", 0);
		Calls(Method(companions, recall, "Move"), recall, "VerifyCallLanding", 1);
		Calls(Method(companions, recall, "Move"), network, "ClearStaffGroundOrder", 1);
		Calls(Method(companions, recall, "ReceiveTravelBegin"), recall, "HeldForTravel", 1);
		Calls(Method(companions, recall, "ReceiveTravelBegin"), "Kratyr.Companions.GameAccess", "SavedFollow", 0);
		Calls(Method(companions, recall, "HeldForTravel"), "Kratyr.Companions.LeadershipAbilities", "HoldingForTravel", 1);
		Calls(Method(companions, recall, "AdvanceTravel"), recall, "HeldForTravel", 1);
		Calls(Method(companions, recall, "Move"), recall, "HeldForTravel", 1);
		Calls(Method(companions, recall, "InstallFollowerTravel"), recall, "InstallMagicPluginTravel", 1);
		if (references.TryGetValue("MagicPlugin", out var magicPath))
			{
				var magicTeleport = Method(Load(magicPath), "MagicPlugin.Patches.PlayerPatch", "TeleportTo_Postfix");
				Calls(magicTeleport, "UnityEngine.Transform", "set_position", 1);
				Calls(magicTeleport, "Character", "GetAllCharacters", 1);
			}
		Calls(Method(companions, recall, "TryCallLanding"), "UnityEngine.Physics", "CheckCapsule", 1);
		Calls(Method(companions, network, "ApplyLostMovement"), "Kratyr.Companions.GameAccess", "ApplyMovement", 1);
		var grow = ReadInstructions(Method(game, "Growup", "GrowUpdate"), out _);
		int spawn = grow.FindIndex(i => i.operand is MethodInfo call && call.Name == "Instantiate");
		int setLevel = grow.FindIndex(i => i.operand is MethodInfo call && call.DeclaringType.Name == "Character" && call.Name == "SetLevel");
		Check(spawn >= 0 && setLevel > spawn, "growth must capture the adult before native SetLevel can refresh training");
		const string breeding = "Kratyr.Companions.NaturalBreeding";
		Calls(Method(companions, breeding, "BirthPrefix"), "Kratyr.Companions.TamedProgression", "TryGrowthOrigin", 1);
		Calls(Method(companions, breeding, "OnSpawn"), "Kratyr.Companions.CreatureTraining", "TransferGrowth", 1);
		Calls(Method(companions, breeding, "OnSpawn"), recall, "TransferCallCooldown", 1);
		Calls(Method(companions, breeding, "OnSpawn"), "Kratyr.Companions.CreatureTraining", "SetParentTraits", 1);
		Calls(Method(companions, breeding, "BirthPostfix"), "Kratyr.Companions.CreatureTraining", "TransferGrowth", 0);
		System.Console.WriteLine("PASS native travel entry points and juvenile-to-adult training capture");
	}

	private static void VerifyCompanionEnemyTargeting(Assembly game, Assembly zephyr, Assembly companions)
	{
		var original = ReadInstructions(Method(game, "Aoe", "ShouldHit"), out _);
		var patch = Method(companions, "Kratyr.Companions.BehaviorPatches", "RewriteSameSpeciesHit");
		var rewritten = ((IEnumerable<CodeInstruction>)patch.Invoke(null, new object[] { original })).ToList();
		int species = rewritten.FindIndex(i => i.operand is MethodInfo call && call.Name == "RejectSameSpeciesHit");
		Check(species >= 5 && rewritten[species - 5].opcode == OpCodes.Ldloc_1 && rewritten[species - 4].opcode == OpCodes.Nop
			&& rewritten[species - 3].opcode == OpCodes.Ldarg_0 && rewritten[species - 2].operand is FieldInfo owner && owner.Name == "m_owner"
			&& rewritten[species - 1].opcode == OpCodes.Nop && rewritten[species + 1].opcode.FlowControl == FlowControl.Cond_Branch
			&& rewritten.Skip(species).Any(i => i.operand is MethodInfo call && call.Name == "IsEnemy"),
			"Same-species area hits compare the two creatures before native friendly/enemy, dodge and ownership checks.");
		var senses = game.GetType("BaseAI", true).GetMethod("CanSenseTarget", Members, null,
			new[] { game.GetType("Character", true), typeof(bool) }, null);
		foreach (var native in new[] { Method(game, "MonsterAI", "UpdateAI"), Method(game, "BaseAI", "AvoidFire"),
			Method(game, "BaseAI", "IdleMovement"), Method(game, "MonsterAI", "SetTarget"), Method(game, "MonsterAI", "UpdateTarget"), senses })
		{
			var input = ReadInstructions(native, out _);
			int count = input.Count(i => i.operand is MethodInfo m && m.Name == "IsTamed");
			var result = (IEnumerable<CodeInstruction>)Method(companions, "Kratyr.Companions.BehaviorPatches", "RewriteTameMovement")
				.Invoke(null, new object[] { input });
			Check(count == (native.Name == "UpdateTarget" ? 2 : 1) && result.Count(i => i.operand is MethodInfo m && m.Name == "UsesTameMovement") == count,
				"All companion classes share the native tame movement check in " + native.Name);
		}
		Calls(Method(game, "BaseAI", "FindEnemy"), "BaseAI", "IsEnemy", 1);
		Calls(Method(game, "Attack", "DoMeleeAttack"), "BaseAI", "IsEnemy", 1);
		Calls(Method(game, "Projectile", "OnHit"), "BaseAI", "IsEnemy", 1);
		Calls(Method(game, "Projectile", "DoAOE"), "BaseAI", "IsEnemy", 1);
		Calls(Method(companions, "Kratyr.Companions.BehaviorPatches", "ChooseAggressive"), "Kratyr.Companions.BehaviorPatches", "Senses", 1);
		Calls(Method(companions, "Kratyr.Companions.BehaviorPatches", "ChooseAggressive"), "Character", "GetMaxHealth", 1);
		Calls(Method(companions, "Kratyr.Companions.BehaviorPatches", "ChooseAggressive"), "Kratyr.Companions.Rules", "SwitchCombatTarget", 1);
		const string behaviors = "Kratyr.Companions.BehaviorPatches";
		foreach (var method in new[] { "TargetPrefix", "AttackPrefix", "CanEngage" })
			Calls(Method(companions, behaviors, method), "Kratyr.Companions.LeadershipAbilities", "TacticalTarget", 1);
		Calls(Method(companions, behaviors, "ChooseAggressive"), "BaseAI", "IsEnemy", 0);
		Calls(Method(companions, behaviors, "TargetPrefix"), behaviors, "ChooseAggressive", 1);
		var targetCode = ReadInstructions(Method(game, "MonsterAI", "UpdateTarget"), out _);
		var aggroCode = ((IEnumerable<CodeInstruction>)Method(companions, behaviors, "RewriteFollowAggroRange")
			.Invoke(null, new object[] { targetCode })).ToList();
		int aggro = aggroCode.FindIndex(i => i.operand is MethodInfo call && call.Name == "FollowAggroRange");
		Check(aggro >= 7 && aggroCode.Count == targetCode.Count + 2
			&& aggroCode[aggro - 1].opcode == OpCodes.Ldarg_0
			&& aggroCode[aggro - 2].operand is FieldInfo alert && alert.Name == "m_alertRange"
			&& aggroCode[aggro - 7].operand is FieldInfo follow && follow.Name == "m_follow"
			&& aggroCode[aggro + 1].opcode.FlowControl == FlowControl.Cond_Branch,
			"Only the native follow distance check should use the companion's command range.");
		Calls(Method(companions, behaviors, "EnemyPostfix"), behaviors, "CanEngage", 1);
		Calls(Method(companions, behaviors, "EnemyPostfix"), behaviors, "IsWildCombatTarget", 2);
		Calls(Method(companions, behaviors, "CharacterDamagePrefix"), behaviors, "CanEngage", 1);
		Calls(Method(companions, behaviors, "CanEngage"), behaviors, "IsWildCombatTarget", 1);
		Calls(Method(companions, behaviors, "BlockHeldFollow"), "Kratyr.Companions.LeadershipAbilities", "Holding", 1);
		Calls(Method(companions, behaviors, "Senses"), behaviors, "CanSeeForCombat", 1);
		Calls(Method(companions, behaviors, "TargetPostfix"), behaviors, "CanSeeForCombat", 1);
		Calls(Method(companions, behaviors, "CanSeeForCombat"), "UnityEngine.Physics", "Linecast", 1);
		Calls(Method(companions, behaviors, "CanSeeForCombat"), "ParticleMist", "IsMistBlocked", 1);
		var wildTarget = Method(companions, behaviors, "IsWildCombatTarget");
		Calls(wildTarget, "ZDO", "GetPrefab", 0);
		Calls(wildTarget, behaviors, "SkipCombatTarget", 1);
		Calls(Method(companions, "Kratyr.Companions.StaffEnemies", "Eligible"), behaviors, "SkipCombatTarget", 1);
		Calls(Method(companions, behaviors, "SkipCombatTarget"), "Kratyr.Companions.GameAccess", "IsCompanion", 1);
		Calls(wildTarget, "Character", "GetFaction", 0);
		Calls(Method(companions, "Kratyr.Companions.ConstructPatches", "IsAlly"), "Character", "GetFaction", 0);
		Calls(Method(companions, behaviors, "EnemyPostfix"), "Kratyr.Companions.GameAccess", "IsCompanion", 2);
		Calls(wildTarget, "Character", "IsTamed", 1);
		Calls(wildTarget, "Kratyr.Companions.CompanionFading", "Blocking", 1);
		const string followPlayer = "Kratyr.Companions.FollowPlayerCombat";
		const string combatTraining = "Kratyr.Companions.CombatTraining", network = "Kratyr.Companions.CompanionNetwork";
		Calls(Method(companions, combatTraining, "BeforeDeath"), network, "ReportCombatEncounter", 1);
		Calls(Method(companions, network, "TickSpecializationCombat"), network, "CreditCombatEncounter", 1);
		Calls(Method(companions, network, "CreditCreatureCombat"), network, "QueueCombatTraining", 1);
		Calls(Method(companions, behaviors, "HitPrefix"), "HitData", "GetAttacker", 1);
		Calls(Method(companions, behaviors, "HitPrefix"), followPlayer, "Record", 1);
		Calls(Method(companions, followPlayer, "Record"), "ZDOMan", "ForceSendZDO", 1);
		Calls(Method(companions, followPlayer, "Marked"), followPlayer, "AttackOwner", 1);
		Calls(Method(companions, followPlayer, "Marked"), behaviors, "IsWildCombatTarget", 1);
		Calls(Method(companions, followPlayer, "Target"), "BaseAI", "IsEnemy", 0);
		Calls(Method(companions, followPlayer, "Target"), behaviors, "Senses", 2);
		Calls(Method(companions, behaviors, "TargetPostfix"), behaviors, "RejectNativePursuit", 1);
		Calls(Method(companions, behaviors, "RejectNativePursuit"), behaviors, "IsWildCombatTarget", 1);
		const string retreat = "Kratyr.Companions.FollowerRetreat";
		Calls(Method(game, "MonsterAI", "UpdateAI"), "BaseAI", "Flee", 8);
		Calls(Method(game, "MonsterAI", "UpdateAI"), "BaseAI", "AvoidFire", 1);
		Calls(Method(game, "MonsterAI", "UpdateAI"), "BaseAI", "IdleMovement", 1);
		Calls(Method(companions, behaviors, "IdleCompanion"), "Kratyr.Companions.LeadershipAbilities", "Holding", 1);
		var rewriteIterator = Method(companions, behaviors, "RewriteFollowCall").GetCustomAttribute<IteratorStateMachineAttribute>().StateMachineType;
		Calls(rewriteIterator.GetMethod("MoveNext", Members), retreat, "Observe", 1);
		Calls(Method(companions, retreat, "Flee"), retreat, "Mark", 1);
		Calls(Method(companions, retreat, "Fire"), retreat, "Mark", 1);
		Calls(Method(companions, behaviors, "CanEngage"), followPlayer, "Marked", 1);
		Calls(Method(companions, behaviors, "TargetPrefix"), followPlayer, "Target", 1);
		Calls(Method(companions, behaviors, "AttackPrefix"), followPlayer, "Marked", 1);
		Calls(Method(companions, behaviors, "CharacterDamagePrefix"), followPlayer, "Marked", 1);
		Calls(Method(zephyr, "Zephyrfit.Taming.SmallTameTargetGate", "Postfix"), "Zephyrfit.Taming.SmallTameDefense", "Bind", 1);
		Calls(Method(zephyr, "Zephyrfit.Taming.MountFindThreat", "Prefix"), "Zephyrfit.Taming.BearDefense", "Bind", 1);
		Calls(Method(zephyr, "Zephyrfit.Taming.BearGuardTarget", "Postfix"), "Zephyrfit.Taming.BearDefense", "Bind", 1);
		Calls(Method(zephyr, "Zephyrfit.Taming.BearRejectFriendlyHit", "Prefix"), "Zephyrfit.Taming.BearDefense", "Bind", 1);
		Calls(Method(zephyr, "Zephyrfit.Taming.SmallTameFindThreat", "Prefix"), "Zephyrfit.Taming.SmallTameDefense", "Bind", 1);
		const string provider = "Kratyr.Companions.ProviderCompatibility";
		Calls(Method(companions, provider, "Install"), provider, "PatchZephyrfitDefenseBinding", 2);
		Calls(Method(companions, provider, "YieldDefenseBinding"), provider, "OwnsTameCombat", 1);
		System.Console.WriteLine("PASS Valheim enemy search, tame-versus-wild hostility, and Zephyrfit combat handoff");
	}

	private static void VerifyEggInheritanceAndRename(Assembly game, Assembly star, Assembly companions)
	{
		const string breeding = "Kratyr.Companions.NaturalBreeding";
		Calls(Method(game, "Procreation", "Procreate"), "ItemDrop", "SetQuality", 1);
		Calls(Method(game, "EggGrow", "GrowUpdate"), "Character", "SetLevel", 1);
		Check(Method(star, "StarLevelSystem.API", "SetCreatureLevel").ReturnType == typeof(bool), "StarLevelSystem exposes the level update API");
		Calls(Method(companions, breeding, "BirthPostfix"), breeding, "ApplyInheritedLevel", 2);
		Calls(Method(companions, breeding, "ApplyInheritedLevel"), "Character", "SetLevel", 1);
		var compatible = Method(companions, breeding, "CompatibleOrigin");
		var itemType = game.GetType("ItemDrop+ItemData", true);
		object Egg(string level, string trust = null)
		{
			object egg = RuntimeHelpers.GetUninitializedObject(itemType);
			var data = new Dictionary<string, string> { ["KratyrCompanions.DomesticEgg"] = "1" };
			if (level != null) data["KratyrCompanions.DomesticEggLevel"] = level;
			if (trust != null) data["KratyrCompanions.DomesticEggTrust"] = trust;
			itemType.GetField("m_customData", Members).SetValue(egg, data);
			return egg;
		}
		var highEgg = Egg("7");
		Check((bool)compatible.Invoke(null, new[] { highEgg, Egg("7") })
			&& !(bool)compatible.Invoke(null, new[] { highEgg, Egg("4") })
			&& !(bool)compatible.Invoke(null, new[] { highEgg, Egg(null) }), "distinct inherited levels cannot stack or lose their metadata");
		var bonusEgg = Egg("7", "10");
		Check((bool)compatible.Invoke(null, new[] { bonusEgg, Egg("7", "10") })
			&& !(bool)compatible.Invoke(null, new[] { bonusEgg, highEgg })
			&& !(bool)compatible.Invoke(null, new[] { bonusEgg, Egg("7", "12") }), "egg stacks preserve the same inherited starting Trust");
		Calls(Method(game, "Tameable", "SetName"), "TextInput", "RequestText", 1);
		Calls(Method(companions, "Kratyr.Companions.CreaturePatches", "AddNickname"), "Tameable", "GetText", 1);
		System.Console.WriteLine("PASS egg star data isolation, Valheim rename dialog and filtered nickname paths");
	}

	private static void VerifySpecializationFoundation(Assembly game, Assembly companions, Assembly legendary)
	{
		const string role = "Kratyr.Companions.Specializations", cfg = "Kratyr.Companions.SpecializationConfig";
		const string wire = "Kratyr.Companions.SpecializationSettings", network = "Kratyr.Companions.CompanionNetwork";
		var jotunn = Load(references["Jotunn"]);
		var skillType = jotunn.GetType("Jotunn.Configs.SkillConfig", true);
		var resolve = Method(legendary, "Kratyr.LegendarySkills.KratyrSkillAdmin", "TryResolveExistingSkill");
		var listType = resolve.GetParameters()[0].ParameterType;
		var pairType = listType.GetGenericArguments()[0];
		var (idType, recordType) = (pairType.GetGenericArguments()[0], pairType.GetGenericArguments()[1]);
		var records = (IList)Activator.CreateInstance(listType);
		foreach (var (identifier, id) in new[] { ("kratyr_summoner", 939069446), ("kratyr_beastmaster", 783958857), ("kratyr_warden", 1424368791) })
		{
			var config = Activator.CreateInstance(skillType);
			skillType.GetProperty("Identifier", Members).SetValue(config, identifier);
			Check(Convert.ToInt32(skillType.GetProperty("UID", Members).GetValue(config)) == id, "permanent Jotunn specialization ID for " + identifier);
			Check((bool)skillType.GetMethod("IsFromName", Members).Invoke(config, new object[] { identifier }), "Jotunn developer command identifier resolves " + identifier);
			records.Add(Activator.CreateInstance(pairType, Enum.ToObject(idType, id), RuntimeHelpers.GetUninitializedObject(recordType)));
			var args = new object[] { records, id.ToString(), null, null };
			Check((bool)resolve.Invoke(null, args) && Convert.ToInt32(pairType.GetProperty("Key").GetValue(args[2])) == id,
				"Legendary Skills admin commands can select the exact specialization ID");
		}
		Calls(Method(companions, role, "RegisterJotunn"), "Jotunn.Managers.SkillManager", "AddSkill", 1);
		Calls(Method(companions, role, "Award"), "Character", "RaiseSkill", 1);
		Calls(Method(companions, role, "Classify"), "Kratyr.Companions.GameAccess", "HasNativeSummonOrigin", 1);
		Calls(Method(companions, network, "SaddleActor"), "ZDOID", "get_UserID", 2);
		Calls(Method(companions, network, "FinishSpecializationTravel"), network, "AwardPlayerExperience", 2);
		Calls(Method(companions, "Kratyr.Companions.RecallNetwork", "TeleportStarted"), network, "RecordSpecializationTeleport", 1);
		Check(typeof(System.Collections.IDictionary).IsAssignableFrom(companions.GetType(wire, true).GetField("Overrides", Members).FieldType),
			"specialization overrides are a synchronized mapping");
		Func<string, bool> installed = guid => guid == "sample.provider";
		var parse = Method(companions, cfg, "Parse");
		var settings = parse.Invoke(null, new object[]
		{
			"ConfigVersion: 1\nProviderOverrides: {sample.provider: {Wolf: Warden, Neck: Beastmaster}, absent.provider: {Boar: Warden}}"
			+ "\nPrefabOverrides: {Wolf: Beastmaster}\nSkills: {Beastmaster: {Multiplier: 2}}"
			+ "\nScaling: Linear\nAllowWardenBreeding: true\nSummonTraitWeights: [50, 40, 9, 1]"
			+ "\nBenefits: {Beastmaster: {MountCostReduction: 0.2}}\nEffectLimits: {MountCostReduction: 0.3}",
			installed
		});
		var packageType = game.GetType("ZPackage", true);
		var packet = Activator.CreateInstance(packageType);
		Method(companions, wire, "Write").Invoke(settings, new[] { packet });
		packageType.GetMethod("SetPos").Invoke(packet, new object[] { 0 });
		var synced = Method(companions, wire, "Read").Invoke(null, new[] { packet });
		var overrides = (IDictionary)synced.GetType().GetField("Overrides", Members).GetValue(synced);
		Check(overrides.Count == 2 && overrides["Wolf"].ToString() == "Beast" && overrides["Neck"].ToString() == "Beast"
			&& !overrides.Contains("Boar"), "exact overrides beat provider defaults and absent providers do not sync");
		var weights = (float[])synced.GetType().GetField("Rates", Members).GetValue(synced);
		Check(weights[1] == 2f && weights[0] == 1f, "specialization multipliers sync independently");
		var syncedType = synced.GetType();
		var mountCost = Enum.Parse(companions.GetType("Kratyr.Companions.HandlingEffect", true), "MountCostReduction");
		var beast = Enum.Parse(companions.GetType("Kratyr.Companions.CompanionKind", true), "Beast");
		Check(syncedType.GetField("Scaling", Members).GetValue(synced).ToString() == "Linear"
			&& (bool)syncedType.GetField("AllowWardenBreeding", Members).GetValue(synced)
			&& ((float[])syncedType.GetField("SummonTraitWeights", Members).GetValue(synced)).SequenceEqual(new[] { 50f, 40f, 9f, 1f })
			&& (float)Method(companions, wire, "EffectAtScale").Invoke(synced, new[] { beast, mountCost, 2f }) == 0.3f,
			"specialization benefits, effects limits, trait weights and breeding rules sync together");
		try
		{
			parse.Invoke(null, new object[] { "ConfigVersion: 1\nAdditionalFollowerBonus: NaN", installed });
			throw new InvalidOperationException("non-finite specialization settings accepted");
		}
		catch (TargetInvocationException ex) when (ex.InnerException is FormatException) { }
		System.Console.WriteLine("PASS specialization skill IDs, native XP path, mounted identity, and host config round trip");
	}

	private static void VerifyArtificer(Assembly game, Assembly companions)
	{
		const string ns = "Kratyr.Companions.";
		var kind = companions.GetType(ns + "CompanionKind", true);
		var ability = companions.GetType(ns + "CompanionAbility", true);
		var repair = Enum.Parse(ability, "Repair");
		var construct = Enum.Parse(kind, "Construct");
		Check((int)Enum.Parse(kind, "Enemy") == 2 && (int)construct == 3
			&& (int)Enum.Parse(ability, "RevivalDuty") == 19 && (int)repair == 20, "Artificer appends to existing class and ability IDs");
		Check((int)companions.GetType(ns + "CompanionNetwork", true).GetField("LeadershipAward", Members).GetRawConstantValue() == 3,
			"existing Leadership wire award ID stays reserved");
		Check(Equals(Method(companions, ns + "CompanionAbilities", "Kind").Invoke(null, new[] { repair }), construct)
			&& (int)Method(companions, ns + "CompanionAbilities", "UpgradeCost").Invoke(null, new[] { repair, (object)1 }) == 3
			&& (int)Method(companions, ns + "CompanionAbilities", "UpgradeCost").Invoke(null, new[] { repair, (object)22 }) == 3
			&& (int)Method(companions, ns + "CompanionAbilities", "UpgradeCost").Invoke(null, new[] { repair, (object)23 }) == 0,
			"Artificer Repair upgrades from its free starting rank through rank 23");
		var trollSets = ReadInstructions(Method(companions, ns + "ConstructContent", "RegisterChassis"), out _);
		int sets = trollSets.FindIndex(i => i.opcode == OpCodes.Newarr && i.operand is Type t && t.Name == "ItemSet");
		Check(sets > 0 && trollSets[sets-1].opcode == OpCodes.Ldc_I4_2
			&& trollSets.Count(i => i.opcode == OpCodes.Ldstr && (string)i.operand == "Log") == 1
			&& trollSets.Count(i => i.opcode == OpCodes.Ldstr && (string)i.operand == "Unarmed") == 1,
			"Troll loadouts have exactly one log and one unarmed choice");
		var equip = ReadInstructions(Method(game, "Humanoid", "GiveDefaultItems"), out _);
		int lastSet = equip.FindLastIndex(i => i.operand is FieldInfo field && field.Name == "m_randomSets");
		Check(lastSet >= 0 && equip.Skip(lastSet).Take(5).Any(i => i.operand is MethodInfo roll
			&& roll.DeclaringType.FullName == "UnityEngine.Random" && roll.Name == "Range" && roll.ReturnType == typeof(int))
			&& equip.Any(i => i.operand is MethodInfo seed && seed.Name == "InitState"),
			"Valheim rolls a seeded random equipment set");
		var definitions = companions.GetType(ns + "WoodGreydwarf", true);
		foreach (var (field, id) in new[] { ("SkillIdentifier", "KC_Artificer"), ("Prefab", "KC_Construct_Greydwarf_Wood"),
			("Kit", "KC_Kit_Greydwarf_Wood"), ("Workbench", "KC_ConstructWorkbench"), ("Core", "KC_AnimationCore") })
			Check((string)definitions.GetField(field, Members).GetRawConstantValue() == id, $"migration preserves {field}");
		Calls(Method(companions, ns + "ConstructContent", "Register"), ns + "ConstructFeature", "get_LegacyInstalled", 1);
		Calls(Method(companions, ns + "ConstructContent", "AwardRepairExperience"), ns + "Specializations", "Award", 1);
		Calls(Method(companions, ns + "GameAccess", "Tamed"), ns + "Construct", "IsPrefab", 1);
		Calls(Method(companions, ns + "CompanionNetwork", "RequestAbility"), ns + "Construct", "StartRepair", 1);
		Calls(Method(companions, ns + "Deployment", "Spawn"), ns + "Specializations", "PositiveLevel", 1);
		Calls(Method(companions, ns + "Deployment", "Finish"), ns + "CompanionNetwork", "CanDeployConstruct", 1);
		Calls(Method(companions, ns + "CompanionNetwork", "CanDeployConstruct"), ns + "CompanionNetwork", "CountRoster", 1);
		Calls(Method(companions, ns + "Deployment", "Approve"), "ItemDrop", "DropItem", 2);
		Calls(Method(companions, ns + "Deployment", "Finish"), "ItemDrop", "LoadFromZDO", 1);
		Calls(Method(companions, ns + "Deployment", "Finish"), ns + "ConstructAssembly", "KitCondition", 1);
		Calls(Method(companions, ns + "ConstructPatches", "InteractKit"), ns + "Deployment", "RequestPickup", 1);
		Calls(Method(companions, ns + "Deployment", "ReceiveRecovery"), ns + "Deployment", "ReleaseKit", 1);
		Calls(Method(companions, ns + "Deployment", "Finish"), ns + "Deployment", "ReleaseKit", 1);
		Calls(Method(companions, ns + "Deployment", "UpdatePickup"), "ItemDrop", "Interact", 1);
		Calls(Method(companions, ns + "Deployment", "Tick"), ns + "Deployment", "InFlight", 1);
		Calls(Method(companions, ns + "Deployment", "Finish"), ns + "ConstructPockets", "KitTier", 1);
		Calls(Method(companions, ns + "Construct", "Initialize"), ns + "ConstructPockets", "SetTier", 1);
		Calls(Method(companions, ns + "ConstructAssembly", "CommitKit"), ns + "ConstructModules", "PutInKit", 1);
		Calls(Method(companions, ns + "ConstructModules", "PutInKit"), ns + "ConstructPockets", "SetKitTier", 1);
		Calls(Method(companions, ns + "Deployment", "Spawn"), ns + "ConstructModules", "DeployKit", 1);
		Calls(Method(companions, ns + "ConstructAssembly", "TryKit"), ns + "Deployment", "IsItem", 1);
		Calls(Method(companions, ns + "ConstructRepairSupplies", "Pay"), ns + "ConstructRepairSupplies", "Quote", 1);
		const string service = "Kratyr.Companions.ConstructRepairSupplies";
		Check((float)companions.GetType(service,true).GetField("SwapSeconds", Members).GetRawConstantValue()==5f,
			"Live golem changes take five seconds.");
		Calls(Method(companions, service, "StartChange"), service, "Exchange", 0);
		Calls(Method(companions, service, "Interrupt"), service, "Reset", 1);
		Calls(Method(companions, ns+"BehaviorPatches", "HitPostfix"), service, "Interrupt", 1);
		Calls(Method(companions, service, "Tick"), service, "FinishChange", 1);
		Calls(Method(companions, service, "FinishChange"), ns+"Construct", "ReplacePart", 1);
		Calls(Method(companions, service, "FinishChange"), ns+"ConstructModules", "Install", 1);
		Calls(Method(companions, ns+"ConstructModules", "Install"), ns+"ConstructModules", "CargoBlock", 1);
		Calls(Method(companions, ns+"ConstructModules", "CargoBlock"), ns+"ConstructPockets", "CapacityAfterSwap", 1);
		Calls(Method(companions, ns + "Construct", "RepairPart"), ns + "ConstructRepairSupplies", "Pay", 1);
		Calls(Method(companions, ns + "WardenCargo", "OwnerCapacity"), ns + "ConstructPockets", "Capacity", 1);
		VerifyKitDisassembly(game, companions);
		Calls(Method(game, "Humanoid", "Pickup"), "Inventory", "AddItem", 1);
		Calls(Method(game, "Player", "AutoPickup"), "Inventory", "CanAddItem", 1);
		var storageAbility = Enum.Parse(companions.GetType(ns+"CompanionAbility",true),"PersonalGolemStorage");
		var price = Method(companions, ns+"CompanionAbilities","UpgradeCost");
		Check((int)price.Invoke(null,new object[]{storageAbility,0})==3 &&
			(int)price.Invoke(null,new object[]{storageAbility,49})==3 && (int)price.Invoke(null,new object[]{storageAbility,50})==0,
			"Personal golem storage costs three points per rank and caps at 50.");
		var partType = game.GetType("ItemDrop+ItemData",true);
		var input = Array.CreateInstance(partType,3);
		for(int i=0;i<input.Length;i++)
		{
			var part = RuntimeHelpers.GetUninitializedObject(partType);
			var custom = new Dictionary<string,string>();
			if(i<2) custom["KC.PersonalFilterSlot"]="4";
			partType.GetField("m_customData").SetValue(part,custom);
			input.SetValue(part,i);
		}
		var filtered=(Array)Method(companions,ns+"PersonalGolemStorage","FilteredCells").Invoke(null,new object[]{6,input});
		Check(ReferenceEquals(filtered.GetValue(4),input.GetValue(0)) && ReferenceEquals(filtered.GetValue(0),input.GetValue(1))
			&& ReferenceEquals(filtered.GetValue(1),input.GetValue(2)) && filtered.GetValue(2)==null,
			"A filter preserves custom placement and retains every item when saved positions collide.");
		var clickPack=Method(companions,ns+"PersonalGolemStorage","ClickPackSlot");
		var testInventory=game.GetType("Inventory",true);
		var backpack=Activator.CreateInstance(testInventory,new object[]{"backpack",null,3,1});
		testInventory.GetField("m_temoraryInventory",Members).SetValue(backpack,true);
		var contents=(IList)testInventory.GetMethod("GetAllItems",Type.EmptyTypes).Invoke(backpack,null);
		var carried=input.GetValue(0);
		var sharedData=partType.GetField("m_shared",Members);
		sharedData.SetValue(carried,RuntimeHelpers.GetUninitializedObject(sharedData.FieldType));
		partType.GetField("m_stack",Members).SetValue(carried,3);
		contents.Add(carried);
		object ClickPack(int index,object hand)=>clickPack.Invoke(null,new object[]{backpack,index,hand,false});
		Check(ReferenceEquals(ClickPack(0,null),carried) && ClickPack(0,carried)==null &&
			ReferenceEquals(ClickPack(3,carried),carried) && ClickPack(2,null)==null && contents.Count==1,
			"Backpack click selection holds ordinary stacks, cancels on the source slot and rejects invalid destinations.");
		Calls(clickPack,ns+"WardenCargo","MovePlayerItem",1);
		Calls(Method(companions,ns+"ConstructWorkbench","DrawInventory"),ns+"PersonalGolemStorage","ClickPackSlot",1);
		Calls(Method(companions,ns+"PersonalGolemStorage","ClickAbilityPack"),ns+"PersonalGolemStorage","ClickPackSlot",1);
		var assemblyInput=companions.GetType(ns+"ConstructAssembly+PartInput",true);
		var rosterType = companions.GetType(ns+"ConstructChassis",true);
		var framePart = Enum.Parse(companions.GetType(ns+"ConstructPart",true),"Chassis");
		foreach (object shape in (Array)rosterType.GetField("All",Members).GetValue(null))
		{
			int units = (int)rosterType.GetField("Materials",Members).GetValue(shape);
			var frameBill = new Dictionary<string,int>();
			var slotBill = new Dictionary<string,int>();
			bool QuoteSlots(int count)
			{
				var frameInput = assemblyInput.GetConstructors(Members).Single().Invoke(
					new object[]{null,new string('0',units),"",shape,count,null,null});
				return (bool)Method(companions,ns+"ConstructAssembly","QuotePart").Invoke(null,
					new object[]{backpack,framePart,frameInput,frameBill,null,slotBill,true});
			}
			Check(QuoteSlots(0) && slotBill.Count==0 && frameBill["Wood"]==units && !QuoteSlots(-1),
				"Zero slots cost no extra materials and negative slots are rejected for "+rosterType.GetField("Name",Members).GetValue(shape));
		}
		var greyling = Method(companions,ns+"ConstructChassis","Find").Invoke(null,new object[]{9});
		var greylingInput = assemblyInput.GetConstructors(Members).Single().Invoke(new object[]{null,new string('0',20),"",greyling,3,null,null});
		var greylingBill = new Dictionary<string,int>();
		Check(!(bool)Method(companions,ns+"ConstructAssembly","QuotePart").Invoke(null,new object[]{backpack,
			Enum.Parse(companions.GetType(ns+"ConstructPart",true),"Chassis"),greylingInput,greylingBill,null,null,true}),
			"Greyling rejects more than two purchased slots.");
		greylingInput = assemblyInput.GetConstructors(Members).Single().Invoke(new object[]{null,new string('0',20),"",greyling,1,null,null});
		greylingBill["Resin"]=10;
		Check((bool)Method(companions,ns+"ConstructAssembly","QuotePart").Invoke(null,new object[]{backpack,
			Enum.Parse(companions.GetType(ns+"ConstructPart",true),"Chassis"),greylingInput,greylingBill,null,null,true})
			&& greylingBill["Resin"]==15 && greylingBill["Wood"]==40,"Greyling catalyst adds to existing Resin demand.");
		var jointRecipe = assemblyInput.GetConstructors(Members).Single().Invoke(new object[]{null,"9999","",null,0,null,"11111000"});
		var jointPart = Enum.Parse(companions.GetType(ns+"ConstructPart",true),"Joints");
		var jointBill = new Dictionary<string,int>();
		Check((bool)Method(companions,ns+"ConstructAssembly","QuotePart").Invoke(null,new object[]{backpack,jointPart,jointRecipe,jointBill,null,null,true})
			&& jointBill.Count == 2 && jointBill["BoneFragments"] == 8 && jointBill["DeerHide"] == 4,
			"Five bone bindings and three bone reinforcements require eight distinct units.");
		var repairBill = new Dictionary<string,int>();
		Method(companions,ns+"ConstructAssembly","AddPartCosts").Invoke(null,new object[]{repairBill,jointPart,"9999",2,"",true,0,"11111000"});
		Check(repairBill.Count == jointBill.Count && jointBill.All(entry => repairBill[entry.Key] == entry.Value),
			"Repair and salvage reconstruct the same Joint bill used during fabrication.");
		var reclaim = Enum.Parse(companions.GetType(ns+"CompanionAbility", true), "ReclaimGolem");
		Check(!(bool)Method(companions,ns+"CompanionAbilities","IsPassive").Invoke(null,new[]{reclaim})
			&& Equals(Method(companions,ns+"CompanionAbilities","Kind").Invoke(null,new[]{reclaim}),construct)
			&& (int)price.Invoke(null,new[]{reclaim,(object)0}) == 3 && (int)price.Invoke(null,new[]{reclaim,(object)1}) == 0,
			"Reclaim Golem is a single-rank active Artificer ability");
		var infusionAbility = Enum.Parse(companions.GetType(ns+"CompanionAbility", true), "CoreInfusion");
		Check((bool)Method(companions,ns+"CompanionAbilities","IsPassive").Invoke(null,new[]{infusionAbility})
			&& Equals(Method(companions,ns+"CompanionAbilities","Kind").Invoke(null,new[]{infusionAbility}),construct)
			&& (int)price.Invoke(null,new[]{infusionAbility,(object)1}) == 3 && (int)price.Invoke(null,new[]{infusionAbility,(object)10}) == 0,
			"Core Infusion uses Artificer points, is passive, and caps at rank ten.");
		var corePart = Enum.Parse(companions.GetType(ns+"ConstructPart",true),"Core");
		// Heart and Infusion share Thunder Stones; Structure and Infusion share Crystal.
		var coreRecipe = assemblyInput.GetConstructors(Members).Single().Invoke(new object[]{null,"H33.777.666.6KK","",null,0,null,null});
		var coreBill = new Dictionary<string,int>();
		Check((bool)Method(companions,ns+"ConstructAssembly","QuotePart").Invoke(null,new object[]{backpack,corePart,coreRecipe,coreBill,null,null,true})
			&& coreBill.Count == 3 && coreBill["Thunderstone"] == 3 && coreBill["Crystal"] == 5 && coreBill["Silver"] == 3,
			"Core fabrication charges combined quantities across all four selections.");
		var repairCoreBill = new Dictionary<string,int>();
		Method(companions,ns+"ConstructAssembly","AddPartCosts").Invoke(null,new object[]{repairCoreBill,corePart,"H33.777.666.6KK",3,"",false,0,null});
		Check(coreBill.OrderBy(x=>x.Key).SequenceEqual(repairCoreBill.OrderBy(x=>x.Key)), "Core repair and salvage reconstruct the fabrication bill.");
		var externalPart=assemblyInput.GetConstructors(Members).Single().Invoke(new object[]{carried,"","",null,1,backpack,null});
		Check(ReferenceEquals(assemblyInput.GetField("Source",Members).GetValue(externalPart),backpack) &&
			ReferenceEquals(assemblyInput.GetField("Item",Members).GetValue(externalPart),carried),
			"Staging retains the exact source inventory and item for assembly.");
		Calls(Method(companions,ns+"ConstructStorage","Assemble"),ns+"ConstructStorage","QueueWrite",1);
		Calls(Method(companions,ns+"ConstructStorage","QuickWithdraw"),ns+"ConstructStorage","QueueWrite",1);
		var slots = Method(companions, ns + "ConstructPockets", "Slots");
		Check((int)slots.Invoke(null, new object[] { 0 }) == 0 && (int)slots.Invoke(null, new object[] { 1 }) == 3
			&& (int)slots.Invoke(null, new object[] { 2 }) == 4 && (int)slots.Invoke(null, new object[] { 30 }) == 32,
			"Construct Pockets start at three slots, rise by one per module tier, and keep the existing cargo slot cap.");
		Check(companions.GetManifestResourceInfo("Kratyr.Companions.AnimationCore.png") != null, "Animation Core icon is embedded in the package.");
		Calls(Method(companions, ns + "CreatureNames", "Rename"), "Tameable", "SetText", 1);
		Calls(Method(companions, ns + "Construct", "RefreshTrainingEffects"), ns + "CreatureTraining", "StatBonuses", 1);
		Calls(Method(companions, ns + "Construct", "UpdateTraining"), ns + "CreatureTraining", "Sample", 1);
		Calls(Method(companions, ns + "ConstructAssembly", "Assemble"), ns + "ConstructAssembly", "CommitKit", 1);
		Calls(Method(companions, ns + "ConstructAssembly", "Tinker"), ns + "ConstructAssembly", "CommitKit", 1);
		Calls(Method(companions, ns + "ConstructAssembly", "CommitKit"), ns + "ConstructAssembly", "QuoteAssembly", 1);
		Calls(Method(companions, ns + "ConstructWorkbench", "Update"), ns + "ConstructWorkbench", "UpdateAssembly", 1);
		Calls(Method(companions, ns + "ConstructWorkbench", "UpdateAssembly"), ns + "ConstructAssembly", "Tinker", 1);
		const string constructPatches = ns + "ConstructPatches";
		var inventory = game.GetType("Inventory", true);
		var item = game.GetType("ItemDrop+ItemData", true);
		var automaticSlot = inventory.GetMethod("AddItem", Members, null, new[] { item }, null);
		Calls(automaticSlot, "Inventory", "TopFirst", 2);
		Calls(automaticSlot, "Inventory", "FindEmptySlot", 2);
		Calls(Method(companions, constructPatches, "PreferKitHotbar"), ns + "Deployment", "IsItem", 1);
		foreach (string hook in new[] { "Damage", "ReceiveDamage", "BeforeAppliedDamage" })
			Calls(Method(companions, constructPatches, hook), constructPatches, "AllowsHit", 1);
		Calls(Method(companions, ns + "BehaviorPatches", "EnemyPostfix"), constructPatches, "AlliedPair", 0);
		Calls(Method(companions, ns + "BehaviorPatches", "AttackPrefix"), constructPatches, "AlliedPair", 0);
		Calls(Method(companions, ns + "ConstructContent", "RegisterChassis"), ns + "ConstructContent", "ConfigureConstruct", 1);
		Calls(Method(companions, ns + "Construct", "AllowAI"), "BaseAI", "SetHuntPlayer", 1);
		var configure = ReadInstructions(Method(companions, ns + "ConstructContent", "ConfigureConstruct"), out _);
		Check(new[] { "m_enableHuntPlayer", "m_alertedEffects" }.All(name => configure.Any(i =>
			i.opcode == OpCodes.Stfld && i.operand is FieldInfo field && field.Name == name)), "All construct chassis override native hunt and alert settings.");
		Check(new[] { Method(game, "BaseAI", "Awake"), Method(companions, ns + "Construct", "Start") }.All(method =>
			ReadInstructions(method, out _).Any(i => Equals(i.operand, "DoIdleSound"))), "Constructs cancel the native repeating idle call.");
		var receiveDamage = Method(game, "Character", "RPC_Damage").GetParameters();
		Check(receiveDamage.Length == 2 && receiveDamage[0].ParameterType == typeof(long) && receiveDamage[1].ParameterType.FullName == "HitData",
			"Owner-side construct damage guard matches the network receiver.");
		Calls(Method(companions, ns + "ConstructPatches", "AssemblySlowdown"), ns + "ConstructWorkbench", "IsAssembling", 1);
		Calls(Method(companions, ns + "ConstructAssembly", "QuoteAssembly"), ns + "ConstructAssembly", "QuotePart", 3);
		Calls(Method(companions, ns + "CompanionMenu", "DrawCreaturePage"), ns + "ConstructPage", "DrawRepair", 1);
		Calls(Method(companions, ns + "CompanionMenu", "DrawCreaturePage"), ns + "ConstructPage", "DrawModifications", 1);
		Calls(Method(companions, ns + "CompanionNetwork", "StaffTarget"), ns + "Construct", "Valid", 1);
		const string network = ns + "CompanionNetwork";
		var creatureRange = companions.GetType(network, true).GetMethods(Members)
			.Single(method => method.Name == "CommandRangeFor" && method.GetParameters().Length == 3);
		Calls(creatureRange, network, "CommandRangeFor", 1);
		Calls(creatureRange, ns + "CreatureTraining", "RangeBonus", 1);
		Calls(creatureRange, ns + "Specializations", "BenefitsFor", 1);
		Calls(Method(companions, ns + "Construct", "InRange"), network, "CommandRangeFor", 1);
		Calls(Method(companions, network, "StaffTarget"), network, "CommandRangeFor", 1);
		Calls(Method(companions, network, "Handle"), network, "CommandRangeFor", 1);
		Calls(Method(companions, network, "HandleTraining"), network, "CommandRangeFor", 1);
		Calls(Method(companions, network, "HandleFollowerOrder"), ns + "Construct", "State", 1);
		Calls(Method(companions, ns + "CompanionMenu", "RefreshRoster"), network, "LocalCommandRange", 2);
		const string constructType = ns + "Construct";
		Calls(Method(companions, constructType, "QueueService"), network, "RequestConstructCommand", 1);
		Calls(Method(companions, constructType, "StartStaffRepair"), network, "RequestStaffOrder", 1);
		Calls(Method(companions, constructType, "UpdatePendingService"), constructType, "RepairBlock", 1);
		Calls(Method(companions, constructType, "BeginRepair"), "Inventory", "RemoveItem", 1);
		Calls(Method(companions, ns + "RecallNetwork", "CanCallFollower"), constructType, "Valid", 1);
		Calls(Method(companions, ns + "RecallNetwork", "CanCallFollower"), ns + "CompanionFading", "CanBeCalled", 1);
		Calls(Method(companions, ns + "RecallNetwork", "CallStaffFollowers"), ns + "RecallNetwork", "FallenStaffTarget", 1);
		Calls(Method(companions, ns + "CommandStaff", "ValidMark"), ns + "RecallNetwork", "FallenStaffTarget", 1);
		Calls(Method(companions, ns + "RecallNetwork", "Move"), ns + "RecallNetwork", "CallRemaining", 1);
		Calls(Method(companions, ns + "RecallNetwork", "Move"), constructType, "State", 1);
		Calls(Method(companions, ns + "ConstructContent", "Register"), ns + "ConstructAppearance", "MakeGrayscale", 1);
		Check(!ReadInstructions(Method(companions, ns + "ConstructContent", "Register"), out _)
			.Any(instruction => instruction.operand is FieldInfo field && field.DeclaringType?.FullName == ns + "ConstructMaterial" && field.Name == "All"),
			"Artificer prefab registration must remain independent of optional fitting materials.");
		Calls(Method(companions, ns + "ConstructPatches", "Install"), ns + "ConstructAppearance", "ExcludeExternalColors", 1);
		var finalize = companions.GetType(ns + "CompanionFading", true).GetMethods(Members)
			.Single(method => method.Name == "Finalize" && method.GetParameters().Length == 3);
		Calls(finalize, ns + "SoulEssence", "FinalizedDeath", 1);
		Calls(finalize, ns + "CompanionLoss", "Report", 1);
		Calls(Method(companions, ns + "SoulEssence", "FinishFall"), ns + "CompanionLoss", "Report", 1);
		var noticeType = companions.GetType(ns + "CompanionLoss+Notice", true);
		var notices = Activator.CreateInstance(game.GetType("ZPackage", true));
		for (int i = 1; i <= 2; i++)
		{
			var notice = Activator.CreateInstance(noticeType);
			noticeType.GetField("Sequence", Members).SetValue(notice, (long)i);
			noticeType.GetField("When", Members).SetValue(notice, 6000L + i);
			noticeType.GetField("Id", Members).SetValue(notice, Activator.CreateInstance(game.GetType("ZDOID"), 17L, (uint)i));
			noticeType.GetField("Name", Members).SetValue(notice, "Golem " + i);
			noticeType.GetMethod("Write", Members).Invoke(notice, new[] { notices });
		}
		var reopened = Activator.CreateInstance(notices.GetType(), new[] { notices.GetType().GetMethod("GetBase64").Invoke(notices, null) });
		for (int i = 1; i <= 2; i++)
		{
			var loss = noticeType.GetMethod("Read", Members).Invoke(null, new[] { reopened });
			Check((long)noticeType.GetField("Sequence", Members).GetValue(loss) == i
				&& (string)noticeType.GetField("Name", Members).GetValue(loss) == "Golem " + i
				&& (long)noticeType.GetField("When", Members).GetValue(loss) == 6000L + i, "saved death notice round trip");
		}
		var expire = Method(companions, ns + "CompanionLossPins", "Expired");
		long start = DateTime.UtcNow.Ticks;
		bool Expires(int seconds, int elapsed) => (bool)expire.Invoke(null, new object[] { start, start + elapsed * TimeSpan.TicksPerSecond, seconds });
		Check(!Expires(60, 59) && Expires(60, 60) && !Expires(0, 86400), "one-minute and indefinite death markers");
		string pinsType = ns + "CompanionLossPins";
		var activePin = Method(companions, pinsType, "Fading");
		Calls(activePin, pinsType, "Expired", 0);
		Calls(activePin, pinsType, "Show", 1);
		Check(!ReadInstructions(activePin, out _).Any(i => i.operand is FieldInfo f &&
			(f.Name == "MarkerStarted" || f.Name == "clearedAt" || f.Name == "LossMarkerSeconds")),
			"Death expiry and manual clearing never suppress an active Fading pin");
		Calls(Method(companions, pinsType, "Update"), ns + "CompanionFading", "CollectOwnerFading", 1);
		Calls(Method(companions, pinsType, "Update"), pinsType, "PruneDeaths", 1);
		Calls(Method(companions, pinsType, "Receive"), pinsType, "Expired", 1);
		var pinUpdate = ReadInstructions(Method(companions, pinsType, "Update"), out _);
		int PinCall(string name) => pinUpdate.FindIndex(i => i.operand is MethodInfo call && call.Name == name);
		Check(PinCall("Show") >= 0 && PinCall("Show") < PinCall("CollectOwnerFading"),
			"Final death takes precedence over a delayed Fading update");
		System.Console.WriteLine("PASS Fading pins independent of death expiry and clearing");
		Calls(Method(companions, ns + "SoulEssence", "TryReward"), ns + "CompanionLoss", "Recipient", 1);
		Calls(Method(companions, ns + "CompanionLoss", "Describe"), ns + "CompanionLoss", "Recipient", 1);
		Calls(Method(companions, ns + "CompanionLoss", "Recipient"), ns + "CompanionState", "get_LossRecipient", 1);
		foreach (var entry in new[] { "TryReward", "RecallPreview" })
			Calls(Method(companions, ns + "SoulEssence", entry), ns + "SoulEssence", "CalculateReward", 1);
		Calls(Method(companions, ns + "SoulEssence", "CalculateReward"), ns + "CreatureTrainingRecord", "TrainingXPSince", 1);
		Calls(Method(companions, ns + "SoulEssence", "CalculateReward"), ns + "CompanionBond", "SplitReward", 1);
		Calls(Method(companions, ns + "Loyalty", "Break"), ns + "SoulEssence", "BeforeBondBreak", 1);
		Calls(Method(companions, ns + "SoulEssence", "AfterBondSync"), ns + "SoulEssence", "CreditBond", 1);
		Calls(Method(companions, ns + "SoulEssence", "CalculateReward"), ns + "CreatureTrainingRecord", "UnrecoveredXP", 1);
		Calls(Method(companions, ns + "BehaviorPatches", "EnemyPostfix"), ns + "Loyalty", "BondBroken", 2);
		Calls(Method(companions, ns + "CreatureTraining", "ApplyEssence"), ns + "CreatureTrainingRecord", "ApplyEssence", 1);
		System.Console.WriteLine("PASS Artificer migration IDs, class routing, repair, group orders and Call Follower.");
	}

	private static void VerifyKitDisassembly(Assembly game, Assembly companions)
	{
		const string ns = "Kratyr.Companions.";
		var inventory = game.GetType("Inventory", true);
		var item = game.GetType("ItemDrop+ItemData", true);
		var exchange = Method(companions, ns + "ConstructWorkbench", "ExchangeKit");
		{
			object NewItem() => RuntimeHelpers.GetUninitializedObject(item);
			var original = NewItem();
			var preview = NewItem();
			var custom = item.GetField("m_customData",Members);
			var metadata = new Dictionary<string,string> { ["kit"] = "modified" };
			custom.SetValue(preview,metadata);
			var sources = Array.CreateInstance(inventory,2);
			var incoming = Array.CreateInstance(item,2);
			var outgoing = Array.CreateInstance(item,2);
			var lists = new IList[2];
			for (int i = 0; i < 2; i++)
			{
				var source = Activator.CreateInstance(inventory,new object[]{"test",null,1,1});
				sources.SetValue(source,i);
				lists[i] = (IList)inventory.GetMethod("GetAllItems",Type.EmptyTypes).Invoke(source,null);
				incoming.SetValue(NewItem(),i);
				lists[i].Add(incoming.GetValue(i));
			}
			outgoing.SetValue(NewItem(),0);
			int attempts = 0;
			bool Swap(bool allow) => (bool)exchange.Invoke(null,new object[]{original,preview,sources,incoming,outgoing,
				new Func<bool>(()=>{ attempts++; return allow; })});
			Check(!Swap(false) && custom.GetValue(original)==null && lists[0][0]==incoming.GetValue(0) && lists[1][0]==incoming.GetValue(1),
				"Missing materials must leave all inventories and the kit unchanged.");
			Check(Swap(true) && custom.GetValue(original)==metadata && lists[0][0]==outgoing.GetValue(0) && lists[1].Count==0,
				"Return the old component to its incoming slot and consume the module fitted to an empty slot.");
			Check(!Swap(true) && attempts==2,"Stale inputs must not charge twice.");
		}
		var unpack = Method(companions, ns + "ConstructAssembly", "UnpackKit");
		var findSlot = inventory.GetMethod("FindEmptySlot", Members).CreateDelegate(unpack.GetParameters()[3].ParameterType);
		var position = item.GetField("m_gridPos", Members);
		foreach (int count in new[] { 3, 4, 8, 10 })
		{
			var pack = Activator.CreateInstance(inventory, new object[] { "test", null, count, 1 });
			inventory.GetField("m_temoraryInventory", Members).SetValue(pack, true);
			var contents = (IList)inventory.GetMethod("GetAllItems", Type.EmptyTypes).Invoke(pack, null);
			var kit = RuntimeHelpers.GetUninitializedObject(item);
			var occupied = RuntimeHelpers.GetUninitializedObject(item);
			position.SetValue(occupied, Activator.CreateInstance(position.FieldType, 1, 0));
			contents.Add(kit);
			contents.Add(occupied);
			var parts = Array.CreateInstance(item, count);
			for (int i = 0; i < count; i++) parts.SetValue(RuntimeHelpers.GetUninitializedObject(item), i);
			bool Unpack() => (bool)unpack.Invoke(null, new object[] { pack, kit, parts, findSlot });
			Check(!Unpack() && contents.Count == 2 && contents.Contains(kit) && contents.Contains(occupied),
				"Disassembly with insufficient inventory space preserves the kit and existing items.");
			contents.Remove(occupied);
			Check(Unpack() && contents.Count == count && parts.Cast<object>().All(contents.Contains)
				&& contents.Cast<object>().Select(position.GetValue).Distinct().Count() == count && !contents.Contains(kit),
				$"Disassembly returns {count} distinct parts into {count} slots including the original kit slot.");
			Check(!Unpack() && contents.Count == count, "Repeating disassembly cannot grant parts twice.");
		}
		var disassemble = Method(companions, ns + "ConstructAssembly", "Disassemble");
		Calls(disassemble, ns + "ConstructAssembly", "CreateRemovedPart", 1);
		Calls(disassemble, ns + "ConstructAssembly", "KitCondition", 1);
		Calls(disassemble, ns + "ConstructModules", "Occupied", 1);
		Calls(disassemble, ns + "ConstructModules", "Unpack", 1);
		Calls(Method(companions, ns + "ConstructModules", "Unpack"), ns + "ConstructPockets", "Create", 1);
		Calls(Method(companions, ns + "Construct", "RecordDamage"), ns + "ConstructModules", "Wear", 1);
		// Only container cleanup may preserve a live staff or personal component drag.
		var personal = ns + "PersonalGolemStorage";
		Calls(Method(companions, ns + "StaffSocket", "ContainerCleanup"), personal, "KeepDrag", 1);
		Calls(Method(companions, personal, "KeepDrag"), "Inventory", "ContainsItem", 1);
		Calls(Method(companions, personal, "KeepDrag"), ns + "ComponentStoragePanel", "AttachedTo", 1);
		Calls(Method(companions, personal, "ClickStorageSlot"), ns + "ConstructStorage", "CanDeposit", 1);
		Calls(Method(companions, personal, "SelectNative"), ns + "ConstructStorage", "CanDeposit", 2);
		Calls(Method(companions, personal, "ClickStorageSlot"), "Inventory", "MoveItemToThis", 1);
		foreach (string method in new[] { "UpdateContainer", "CloseContainer", "Hide", "UpdateItemDrag" })
			Calls(Method(game, "InventoryGui", method), "InventoryGui", "SetupDragItem", 1);
		Calls(Method(companions, ns + "StaffSocket", "ContainerCleanup"), "Inventory", "ContainsItem", 1);
		Calls(Method(game, "InventoryGui", "OnDropOutside"), "Humanoid", "DropItem", 1);
		Calls(Method(game, "InventoryGui", "OnSelectedItem"), "Humanoid", "DropItem", 2);
		Calls(Method(game, "Player", "CreateTombStone"), "Humanoid", "DropItem", 0);
		var locked = Method(companions, ns + "PlayerResurrectionPatches", "InventoryLocked");
		Calls(locked, "Character", "IsDead", 1);
		Calls(locked, ns + "PlayerResurrection", "Downed", 1);
		Calls(Method(companions, ns + "PlayerResurrectionPatches", "BeforeDropItem"), ns + "PlayerResurrectionPatches", "InventoryLocked", 1);
	}

	private static void VerifyGolemAugments(Assembly companions)
	{
		const string ns = "Kratyr.Companions.";
		var rules = companions.GetType(ns+"GolemAugments",true);
		var balance = companions.GetType(ns+"AugmentBalance",true);
		var op = companions.GetType(ns+"AugmentOperation",true);
		var form = Enum.Parse(companions.GetType(ns+"ConstructPart",true),"Chassis");
		var rng = new Random(7219);
		var gen = rules.GetMethod("Generate",Members);
		string Roll(string before,string action,int index = -1,double rank=0)
		{
			object[] args = { form,before,Enum.Parse(op,action),index,rng,null,rank };
			return (bool)gen.Invoke(null,args) ? (string)args[5] : null;
		}
		int Price(string action,int count,double rank)=>(int)balance.GetMethod("Price",Members).Invoke(null,new object[]{Enum.Parse(op,action),count,rank});
		Check(Price("Augment",0,1)==90 && Price("Additional",4,100)==1123 && Price("Refine",1,100)==140,"Runesmith prices");
		foreach(var (rank,chance) in new[]{(0d,0d),(1d,.01),(30.5,.069),(100d,.208)})
			Check(Math.Abs((double)balance.GetMethod("LuckyChance",Members).Invoke(null,new object[]{rank})-chance)<.0000001,"fractional lucky crafting");
		int gilded=0;
		for(int i=0;i<4000;i++)
		{
			string quality=Roll("extramodule:1","Refine",0);
			Check(quality=="extramodule:1" || quality=="extramodule:2","Extra Module has only ordinary and gilded outcomes");
			if(quality=="extramodule:2") gilded++;
		}
		Check(gilded>120 && gilded<280,"Extra Module gilding probability");
		var quote=Method(companions,ns+"ConstructAssembly","AddSlotCosts");
		var cost=new Dictionary<string,int>{{"Wood",25},{"TrophyGreydwarf",1}};
		quote.Invoke(null,new object[]{cost,null,0,2,null});
		Check(cost["Wood"]==45 && cost["FineWood"]==20 && cost["Stone"]==40 && cost["TrophyGreydwarf"]==1 &&
			cost["ElderBark"]==10 && cost["LeatherScraps"]==5 && cost["TrollHide"]==3 && cost["Bloodbag"]==5,
			"Two purchased slots add their recipes to an unchanged Form and single trophy.");
		cost.Clear();
		quote.Invoke(null,new object[]{cost,null,2,4,null});
		Check(cost.Count==6 && cost["ElderBark"]==20 && cost["Bloodbag"]==5 && cost["WolfPelt"]==15 &&
			cost["Resin"]==20 && cost["YggdrasilWood"]==20 && cost["BlackMarble"]==20,"Expansion charges exactly the missing tiers.");
		cost.Clear();
		Method(companions,ns+"ConstructAssembly","AllocateSlotCosts").Invoke(null,new object[]{cost,5,6,new Func<string,int>(id=>id is "Frostwood" or "Ice" or "MooseHide" ? 100 : 0),null});
		Check(cost["Frostwood"]==25 && cost["Ice"]==25 && cost["MooseHide"]==13 && cost["Resin"]==13,
			"Sixth slot rounds up tier five ingredients at 125 percent.");
		var reserved=new Dictionary<string,int>{{"Blackwood",8}};
		var bill=new Dictionary<string,int>();
		var stock=new Dictionary<string,int>{{"Blackwood",20},{"Frostwood",8},{"Ice",20},{"SealHide",7},{"MooseHide",3}};
		Method(companions,ns+"ConstructAssembly","AllocateSlotCosts").Invoke(null,new object[]{reserved,4,5,
			new Func<string,int>(id=>stock.GetValueOrDefault(id)),bill});
		Check(bill.Count==6 && bill["Blackwood"]==12 && bill["Frostwood"]==8 && bill["Ice"]==20 &&
			bill["SealHide"]==7 && bill["MooseHide"]==3 && bill["Resin"]==10 && reserved["Blackwood"]==20,
			"Tier five combines alternatives after reserving base ingredients and keeps a separate exact slot bill.");
		Calls(Method(companions,ns+"NearbyBenchCraft","Accessible"),ns+"WardenCargo","CanAccessChest",1);
		Calls(Method(companions,ns+"ConstructAssembly","GatherCosts"),ns+"NearbyBenchCraft","Supplies",1);
		Calls(Method(companions,ns+"CompanionMenu","DrawCreaturePage"),ns+"CompanionMenu","DrawBook",1);
		var overviewMenu = ns+"CompanionMenu";
		var overviewBody = Method(companions,overviewMenu,"DrawOverview");
		Calls(Method(companions,overviewMenu,"DrawCreaturePage"),overviewMenu,"DrawOverview",1);
		Calls(overviewBody,overviewMenu,"DrawOverviewActions",2); // Manage and standard Overview
		foreach (string control in new[] { "DistanceControls", "DrawCombatControls" })
			Calls(overviewBody,overviewMenu,control,1);
		Calls(Method(companions,overviewMenu,"DrawCreaturePage"),overviewMenu,"DrawOverviewHeader",1);
		Calls(Method(companions,overviewMenu,"DrawOverviewHeader"),overviewMenu,"DrawOverviewTrust",1);
		Calls(overviewBody,ns+"CompanionVolume","Set",1);
		Calls(Method(companions,overviewMenu,"DrawCombatControls"),overviewMenu,"DrawCombatGrid",1);
		Calls(Method(companions,overviewMenu,"DrawOverviewTrust"),overviewMenu,"CanSpendTraining",1);
		Calls(Method(companions,overviewMenu,"DrawOverviewActions"),overviewMenu,"DrawTransfer",1);
		Calls(Method(companions,ns+"CreatureBookStats","ReadTypes"),"Character","GetDamageModifiers",1);
		Calls(Method(companions,ns+"CreatureBookStats","ReadTypes"),"HitData","ApplyResistance",1);
		Calls(Method(companions,ns+"CreatureAttackPreview","Append"),ns+"CreatureAttackPreview","Estimate",1);
		Calls(Method(companions,ns+"CreatureAttackPreview","Estimate"),ns+"Construct","ApplyBaseAttack",1);
		Calls(Method(companions,ns+"Construct","ModifyAttack"),ns+"Construct","ApplyBaseAttack",1);
		Calls(Method(companions,ns+"Construct","ApplyBaseAttack"),"UnityEngine.Random","get_value",0);
		Calls(Method(companions,ns+"LeadershipAbilities","CanResize"),ns+"LeadershipAbilities","UnclaimedCommand",1);
		Calls(Method(companions,ns+"LeadershipAbilities","OtherFollower"),ns+"LeadershipAbilities","LoanHandler",1);
		Calls(Method(companions,ns+"LeadershipAbilities","LoanHandler"),ns+"CompanionState","CanOrderLoan",1);
		Calls(Method(companions,ns+"LeadershipAbilities","CanResize"),ns+"LeadershipAbilities","OtherFollower",1);
		Calls(Method(companions,ns+"LeadershipAbilities","BlockOrder"),ns+"LeadershipAbilities","UnclaimedCommand",1);
		int tierOne=0;
		for(int i=0;i<20000;i++) if(Roll("swift:4","Refine",0,100)=="swift:1") tierOne++;
		Check(Math.Abs(tierOne/20000d-.60453)<.019,"Runesmith weighted refinement");
		var weights=(double[])balance.GetField("LossWeights",Members).GetValue(null);
		var pick=rules.GetMethod("Pick",Members);
		int[] losses=new int[3];
		for(int i=0;i<20000;i++) losses[(int)pick.Invoke(null,new object[]{weights,rng})]++;
		Check(Math.Abs(losses[0]/20000d-.2)<.015 && Math.Abs(losses[1]/20000d-.3)<.015 && losses.Sum()==20000,"one weighted catastrophic loss");
		var definitions=(Array)rules.GetField("All",Members).GetValue(null);
		var surefooted = definitions.Cast<object>().Single(d => (string)d.GetType().GetField("Id", Members).GetValue(d) == "surefooted");
		Check(((double[])surefooted.GetType().GetField("Values", Members).GetValue(surefooted)).SequenceEqual(new double[]{10,20,30,40,50,60,75}), "Surefooted strength at all seven tiers");
		var regroup = definitions.Cast<object>().Single(d => (string)d.GetType().GetField("Id", Members).GetValue(d) == "regroup");
		Check(((double[])regroup.GetType().GetField("Values", Members).GetValue(regroup)).SequenceEqual(new double[]{5,10,15,20,25,30,35}), "Regroup speed at all seven tiers");
		var tidewalker=definitions.Cast<object>().Single(d=>(string)d.GetType().GetField("Id",Members).GetValue(d)=="tidewalker");
		Check(((double[])tidewalker.GetType().GetField("Values",Members).GetValue(tidewalker)).SequenceEqual(new double[]{10,20,30,40,50,65,80}),"Tidewalker swim speed by tier");
		Check(definitions.Length==33,"all 33 golem augment definitions registered");
		var catalog = companions.GetType(ns+"AugmentCatalog",true);
		var describeAugment = catalog.GetMethod("Describe",Members);
		var firstChance = catalog.GetMethod("FirstChance",Members);
		var groups = (Array)catalog.GetField("Groups",Members).GetValue(null);
		Check(groups.Length == 4, "Form, Joints, Core and shared elemental sections");
		foreach (object def in definitions)
		{
			string id = (string)def.GetType().GetField("Id", Members).GetValue(def);
			string Tip(double rank) => (string)describeAugment.Invoke(null,new object[]{def,rank});
			string tip = Tip(0);
			Check(tip.Contains("First slot") && tip.Contains("#A3E394"), "Catalog effect and odds for "+id);
			if (id=="wellknit") Check(!tip.Contains("Tier 2"),"Fixed Well Knit");
			else if (id=="extramodule") Check(tip.Contains("Gilded") && tip.Contains("95%"),"Extra Module odds");
			else Check(tip.Contains("Tier 7") && tip.Contains("77%") && !Tip(1).Contains("·  77%  ·"),"Runesmith tier odds for "+id);
			if(id=="compact" || id=="massive") Check(tip.Contains("#FF9E96"),"Size penalty color");
		}
		foreach (var pair in new[]{("Chassis",19),("Core",16),("Joints",8)})
		{
			var part=Enum.Parse(form.GetType(),pair.Item1);
			double sum = definitions.Cast<object>().Sum(d => (double)firstChance.Invoke(null,new[]{d,part}));
			Check(Math.Abs(sum-1)<1e-9, "First-slot odds total 100% for "+pair.Item1);
			Check(definitions.Cast<object>().Count(d=>(bool)d.GetType().GetMethod("Native",Members).Invoke(d,new[]{part}))==pair.Item2,"native pool "+pair.Item1);
		}
		Check(Roll("compact:1;massive:2","Refine",0)==null && Roll("compact:7","Refine",0).StartsWith("compact:"),
			"Opposing builds cannot coexist and refinement preserves the build.");
		foreach (var name in new[]{"Core","Joints"})
			for(int i=0;i<2500;i++)
			{
				object[] args={Enum.Parse(form.GetType(),name),"",Enum.Parse(op,"Augment"),-1,rng,null,0d};
				Check((bool)gen.Invoke(null,args) && !((string)args[5]).Contains("compact:") && !((string)args[5]).Contains("massive:") && !((string)args[5]).Contains("tidewalker:"),"Form-only rolls");
			}
		int[] counts=new int[5],tiers=new int[7]; int n=0,foreign=0;
		bool compact=false,massive=false;
		for (int i=0;i<40000;i++)
		{
			var entries=Roll("","Augment").Split(';');
			counts[entries.Length-1]++;
			var ids=new HashSet<string>();
			foreach (var entry in entries)
			{
				var bits=entry.Split(':'); int tier=int.Parse(bits[1]);
				Check(bits[0] is not ("wellknit" or "regroup" or "surefooted"), "Core- and Joint-exclusive augments cannot roll on a Form");
				Check(ids.Add(bits[0]) && tier>=1 && tier<=7,"unique valid augment tiers");
				if (new[]{"swift","rapid","precise","lethal","evasive","fluid","empowered","accelerated","stabilized","vampiric","attuned"}.Contains(bits[0])) foreign++;
				compact |= bits[0]=="compact";
				massive |= bits[0]=="massive";
				Check(!ids.Contains("compact") || !ids.Contains("massive"),"Exclusive Form builds");
				tiers[tier-1]++; n++;
			}
		}
		Check(compact && massive,"Both size augments roll on Forms");
		Check(Math.Abs(counts[0]/40000d-.82)<.015 && Math.Abs(tiers[0]/(double)n-.77)<.015 && Math.Abs(foreign/(double)n-.05)<.01,
			"independent count, tier and affinity distributions");
		string original="attuned:3:Discharge;rapid:4";
		var refined=Roll(original,"Refine",0).Split(';');
		Check(refined[0].StartsWith("attuned:") && refined[0].EndsWith(":Discharge") && refined[1]=="rapid:4","Refine preserves binding and unaffected rolls");
		Check(Roll("wellknit:1","Refine",0)==null && Roll("wellknit:2","Reaugment")==null,"Well Knit has one fixed tier");
		Check(Roll(original,"Additional").StartsWith(original+";") && Roll(original,"Augment")==null && Roll("","Additional")==null
			&& Roll("rapid:2;rapid:6","Reaugment")==null && Roll("rapid:1;swift:2;lethal:3;burning:4;frozen:5","Additional")==null,"operation and serialization guards");
		Check(((int[])balance.GetField("IntegrityCosts",Members).GetValue(null)).SequenceEqual(new[]{1,1,2,2}),"first roll plus 99 full rerolls per component");
		for (int i=1;i<=4;i++)
			Check((int)balance.GetMethod("Cost",Members).Invoke(null,new object[]{Enum.Parse(op,"Additional"),i})==100*(1<<i),"additional cost");
		foreach(bool dust in new[]{true,false}) foreach(var q in new[]{1,10,100,1000})
			Check((int)balance.GetMethod("Convert",Members).Invoke(null,new object[]{q,dust})==q*9/10,"whole-unit currency conversion");
		var defaults=definitions.Cast<object>().Where(d=>(string)d.GetType().GetField("Id",Members).GetValue(d) is not ("compact" or "massive" or "extramodule" or "wellknit" or "regroup" or "surefooted")).Select(d=>"1,"+d.GetType().GetField("Defaults",Members).GetValue(d)).ToArray();
		var config=new[]{"100,200,200,2","82,14,3.5,.45,.05","77,15,5,2.4,.4,.15,.05","95,5,5,0",".9,.9","90,60,90,80,1.5,5","1,1,2,2"}.Concat(defaults).ToArray();
		void Configure(string[] values)=>balance.GetMethod("Apply",Members).Invoke(null,new object[]{string.Join("|",values)});
		var forced=(string[])config.Clone();
		forced[1]="0,0,0,0,1"; forced[2]="0,0,0,0,0,0,1"; forced[3]="0,1,5,100";
		Configure(forced);
		var crafted=Roll("","Augment").Split(';');
		Check(crafted.Length==5 && crafted.All(v=>v.Split(':')[1]=="7"),"lucky craft generator honors forced count and tier");
		forced[1]="0,0,0,0,0"; forced[2]="NaN,0,0,0,0,0,0"; Configure(forced);
		Check(Roll("","Augment")!=null,"invalid or empty probability weights safely fall back");
		Configure(config);
		Console.WriteLine("PASS golem augment catalog, seeded roll distribution, costs, conversion and refinement.");
	}

	private static void VerifyAugmentIntegrity(Assembly game, Assembly companions)
	{
		const string type = "Kratyr.Companions.AugmentIntegrity", key = "KC.Augment.Integrity";
		var itemType = game.GetType("ItemDrop+ItemData", true);
		var item = RuntimeHelpers.GetUninitializedObject(itemType);
		var fields = new Dictionary<string, string> { ["KC_Construct.PartCondition"] = "1000" };
		itemType.GetField("m_customData", Members).SetValue(item, fields);
		int Read(string field) => (int)Method(companions, type, "Read").Invoke(null, new object[] { item, field });
		void Write(int value, string field) => Method(companions, type, "Write").Invoke(null, new object[] { item, value, field });
		Check(Read(key) == 100, "worn legacy components start at full augment Integrity");
		Write(37, key);
		Write(0, key + ".Part0");
		Check(Read(key) == 37 && Read(key + ".Part0") == 0 && fields["KC_Construct.PartCondition"] == "1000",
			"module and Form Integrity survive independently of combat wear");
		Write(100, key);
		Check(!fields.ContainsKey(key) && Read(key + ".Part0") == 0, "restoring one component preserves the others");
	}

	private static void VerifyDomesticationBalance(Assembly companions)
	{
		const string config = "Kratyr.Companions.TamedProgressionConfig", statRules = "Kratyr.Companions.TamedStatRules";
		using var resource = companions.GetManifestResourceStream("Kratyr.Companions.TamedCreatureStats.yaml");
		Check(resource != null, "the default tame stats are embedded in the plugin");
		using var reader = new StreamReader(resource);
		var parse = Method(companions, config, "Parse");
		var rules = parse.Invoke(null, new object[] { reader.ReadToEnd() });
		var profile = rules.GetType().GetMethod("Profile", Members);
		var profiles = (IDictionary)rules.GetType().GetField("Overrides", Members).GetValue(rules);
		Check(profiles.Count == 82, "the shipped balance has 74 native entries and eight verified mod entries");
		var calculate = Method(companions, statRules, "Calculate");
		var warden = Method(companions, statRules, "WardenDomestication");
		foreach (var (id, hp, damage) in new[]
		{
			("Neck", 3f, 0.40f), ("Deer", 2f, 0.30f), ("Boar", 1f, 0.30f), ("Fox_TW", 1f, 0.30f), ("Bjorn", 0.30f, 0.15f), ("Wolf", 0.50f, 0.20f), ("Troll", 0.25f, 0.10f),
			("StoneGolem", 0.20f, 0.10f), ("GoblinBrute", 0.30f, 0.15f), ("SeekerBrute", 0.25f, 0.15f),
			("Gjall", 0.20f, 0.10f), ("Hare", 1f, 0f), ("SA_Dolphin", 0.75f, 0.25f), ("UnlistedPrefab", 0.50f, 0.20f)
		})
		{
			var stats = profile.Invoke(rules, new object[] { id, null, null });
			stats = warden.Invoke(null, new[] { stats, id });
			var breakdown = calculate.Invoke(null, new[] { stats, 0f, 0f, 0f, 0f, false, false, false, 0f });
			var domestic = Field(breakdown, "Domestic");
			Check(Float(domestic, "Health") == hp && Float(domestic, "Damage") == damage, $"{id} uses its isolated domestication values");
			var summon = calculate.Invoke(null, new[] { stats, 170f, 100f, 0f, 0f, true, false, false, 0f });
			Check(Float(Field(summon, "Domestic"), "Health") == 0f && Float(Field(summon, "Domestic"), "Damage") == 0f,
				$"a summoned {id} receives zero domestication even if its prefab has an override");
		}
		var juvenile = profile.Invoke(rules, new object[] { "Boar_piggy", "Boar", null });
		var base100 = calculate.Invoke(null, new[] { juvenile, 100f, 0f, 0f, 0f, false, false, false, 0f });
		var legendary = calculate.Invoke(null, new[] { juvenile, 170f, 0f, 0f, 0f, false, false, false, 0f });
		Check(Float(Field(base100, "Domestic"), "Health") == 1f && Float(Field(base100, "Taming"), "Health") == 0.50f
			&& Float(Field(legendary, "Taming"), "Health") == 0.50f && Float(juvenile, "StarScalingBlend") == 0.25f,
			"juveniles inherit adult domestication and retain the default star blend and reference-level cap");
		var partial = parse.Invoke(null, new object[] { "ConfigVersion: 1\nDefaults:\n  Domestication: {DamageBonus: 0.24, MovementSpeedBonus: 0.12, AttackSpeedBonus: 0.07}\nCreatures:\n  Neck:\n    Domestication: {HealthBonus: 1.00}\n" });
		var inherited = Field(profile.Invoke(partial, new object[] { "Neck", null, null }), "Domestication");
		Check(Float(inherited, "Health") == 1f && Float(inherited, "Damage") == 0.24f && Float(inherited, "Movement") == 0.12f
			&& Float(inherited, "AttackSpeed") == 0.07f, "a partial override inherits the remaining domestication fields");
		System.Console.WriteLine("PASS species domestication YAML, fallback, juvenile inheritance and summon exclusion");

		static object Field(object value, string name) => value.GetType().GetField(name, Members).GetValue(value);
		static float Float(object value, string name) => (float)Field(value, name);
	}

	private static void VerifySummonSustain(Assembly game, Assembly star, Assembly companions, Assembly legendary)
	{
		const string casts = "Kratyr.Companions.StaffCastingPatches", patches = "Kratyr.Companions.SummonLifetimePatches";
		const string timer = "Kratyr.Companions.SummonLifetime";
		var spawn = Method(game, "SpawnAbility", "Spawn");
		var iterator = spawn.GetCustomAttribute<IteratorStateMachineAttribute>().StateMachineType.GetMethod("MoveNext", Members);
		var rewrite = Method(companions, casts, "SustainTranspiler");
		Calls(Method(companions, casts, "FinishRefill"), timer, "Request", 1);
		Calls(Method(companions, casts, "RefillTrigger"), casts, "FinishRefill", 1);
		Calls(Method(companions, casts, "PaidUpdate"), casts, "FinishRefill", 1);
		Calls(Method(game, "Attack", "Update"), "Character", "UseEitr", 1);
		Calls(Method(game, "Attack", "Update"), "Character", "UseHealth", 1);
		var existing = Method(legendary, "Kratyr.LegendarySkills.SkillEffects", "SummonTranspiler");
		const string starSpawn = "StarLevelSystem.modules.LevelSystem.LevelPatches+SpawnAbilitySpawnPatch";
		var starReplacement = Method(star, starSpawn, "SetSpawnAbilityLevelControl");
		Calls(starReplacement, "Character", "SetLevel", 1);
		foreach (bool legendaryFirst in new[] { false, true })
		foreach (bool starFirst in new[] { false, true })
		{
			IEnumerable<CodeInstruction> code = ReadInstructions(iterator, out var generator);
			if (legendaryFirst) code = (IEnumerable<CodeInstruction>)existing.Invoke(null, new object[] { code, iterator });
			if (starFirst)
			{
				// SLS replaces the native SetLevel call with this same-signature delegate.
				var call = code.Single(i => i.operand is MethodInfo method && method.DeclaringType?.FullName == "Character" && method.Name == "SetLevel");
				call.opcode = OpCodes.Call;
				call.operand = starReplacement;
			}
			var result = ((IEnumerable<CodeInstruction>)rewrite.Invoke(null, new object[] { code, generator })).ToList();
			int hook = result.FindIndex(i => i.operand is MethodInfo method && method.DeclaringType.FullName == casts && method.Name == "TrySustainCast");
			int instantiate = result.FindIndex(i => i.operand is MethodInfo method && method.DeclaringType.FullName == "UnityEngine.Object"
				&& method.Name == "Instantiate" && method.ReturnType.FullName == "UnityEngine.GameObject");
			Check(hook >= 0 && hook < instantiate && result[hook + 1].opcode == OpCodes.Brtrue && result[hook + 1].operand is Label finish
				&& result.FindIndex(i => i.labels.Contains(finish)) is int target && target > instantiate
				&& result[target + 1].operand is FieldInfo field && field.Name == "m_spawnOnAwake",
				"successful sustain bypasses native instantiation and reaches coroutine cleanup");
		}
		var nativeLogout = ReadInstructions(Method(game, "Tameable", "UpdateSavedFollowTarget"), out _);
		var patched = (IEnumerable<CodeInstruction>)Method(companions, patches, "NativeLogoutTranspiler").Invoke(null, new object[] { nativeLogout });
		Check(patched.Count(i => i.opcode == OpCodes.Call && i.operand is MethodInfo method && method.DeclaringType.FullName == patches
			&& method.Name == "NativeLogout") == 1, "only the native logout dismissal is conditionally replaced");
		Calls(Method(game, "Tameable", "RPC_UnSummon"), "ZNetScene", "Destroy", 1);
		Calls(Method(game, "ZNet", "SaveWorld"), "ZDOMan", "PrepareSave", 1);
		Calls(Method(companions, patches, "PrepareSave"), timer, "Checkpoint", 1);
		const string lifetimeLink = "KratyrCompanions.LifetimeSavedLink";
		foreach (var (method, count) in new[] { ("Enroll", 2), ("Checkpoint", 2), ("Index", 2), ("RestoreTimer", 1), ("RetrySavedTimers", 2) })
			Check(ReadInstructions(Method(companions, timer, method), out _).Count(instruction => Equals(instruction.operand, lifetimeLink)) == count,
				$"Summon lifetime {method} uses the durable link for Valheim's remapped ZDO IDs");
		Calls(Method(companions, timer, "Index"), timer, "RestoreTimer", 1);
		Calls(Method(companions, timer, "UpdateOnline"), timer, "RetrySavedTimers", 1);
		Calls(Method(companions, timer, "RetrySavedTimers"), timer, "RestoreTimer", 1);
		Calls(Method(companions, timer, "RestoreTimer"), "Kratyr.Companions.SummonClock", "FromSnapshot", 1);
		Calls(Method(companions, timer, "RestoreTimer"), "Kratyr.Companions.HeldSummonRest", "Restore", 1);
		foreach (string path in new[] { "Checkpoint", "Index", "RestoreTimer" })
			Check(ReadInstructions(Method(companions, timer, path), out _).Any(i => Equals(i.operand, "KC.HeldSustain.FireLink")),
				"Stable fireplace identity on " + path);
		foreach (string path in new[] { "OfflineHeldRest", "RestingNear" })
			Calls(Method(companions, timer, path), timer, "UpdateHeldRest", 1);
		Calls(Method(companions, timer, "Save"), "Kratyr.Companions.SummonClock", "Snapshot", 1);
		Calls(Method(companions, timer, "PeerDisconnected"), "Kratyr.Companions.SummonClock", "Change", 1);
		Calls(Method(companions, timer, "Expire"), "ZDOMan", "DestroyZDO", 1);
		Calls(Method(companions, timer, "Expire"), "ZDO", "SetOwner", 1);
		const string menu = "Kratyr.Companions.CompanionMenu", hud = "Kratyr.Companions.FollowerHud";
		Calls(Method(companions, menu, "DrawWindow"), menu, "DrawWideMenu", 1);
		Calls(Method(companions, menu, "DrawWideMenu"), menu, "DrawWideList", 1);
		Calls(Method(companions, menu, "DrawWideList"), menu, "WithSummonTimer", 1);
		Calls(Method(companions, menu, "WithSummonTimer"), timer, "View", 1);
		Calls(Method(companions, menu, "DrawSummonLifetime"), timer, "View", 1);
		var display = companions.GetType(timer + "+Display", true);
		var displayConstructor = display.GetConstructors(Members).Single();
		var activeSustain = Enum.Parse(companions.GetType("Kratyr.Companions.SustainState", true), "Active");
		var low = display.GetProperty("IsLow", Members);
		var lowTime = displayConstructor.Invoke(new object[] { 120d, false, activeSustain, 1200 });
		var safeTime = displayConstructor.Invoke(new object[] { 121d, false, activeSustain, 1200 });
		Check((bool)low.GetValue(lowTime) && !(bool)low.GetValue(safeTime) && !(bool)low.GetValue(Activator.CreateInstance(display))
			&& (string)display.GetProperty("Countdown", Members).GetValue(lowTime) == "2:00"
			&& (string)display.GetProperty("MaximumLabel", Members).GetValue(lowTime) == "20:00", "Only managed timers at or below two minutes warn, with the remaining and maximum times available separately");
		Calls(Method(companions, hud, "DrawRow"), timer, "View", 1);
		var context = Method(companions, "Kratyr.Companions.CompanionContext", "Read");
		Calls(context, timer + "+Display", "get_Sustained", 1);
		Calls(context, timer + "+Display", "get_OfflinePaused", 1);
		Calls(Method(companions, hud, "DrawRow"), timer + "+Display", "get_Countdown", 1);
		bool Red(double seconds) => (bool)display.GetProperty("RedTimer", Members).GetValue(displayConstructor.Invoke(new object[]{seconds, false, activeSustain, 1200}));
		Check(Red(299d) && !Red(300d), "Red countdown below five minutes");
		Calls(Method(companions, timer, "WriteTiming"), "Kratyr.Companions.CompanionNetwork", "CommandRangeFor", 1);
		Calls(Method(companions, timer, "get_Now"), "UnityEngine.Time", "get_timeAsDouble", 1);
		Calls(Method(companions, timer, "ReadyToSustain"), "Character", "IsSitting", 0);
		Calls(Method(companions, timer, "ReadyToSustain"), "SEMan", "HaveStatusEffect", 1);
		Calls(Method(companions, "Kratyr.Companions.BehaviorPatches", "HitPostfix"), timer, "RecordRestDamage", 1);
		if (references.TryGetValue("MagicPlugin", out var magicPath))
		{
			var magic = Load(magicPath);
			Calls(Method(magic, "MagicPlugin.Patches.ZNetScenePatch", "Postfix"), "MagicPlugin.Functions.SummonHelper", "LinkSummons", 1);
			var provider = ReadInstructions(Method(magic, "MagicPlugin.Patches.SpawnAbilityPatch", "Spawn_Prefix"), out _);
			Check(provider.Any(i => Equals(i.operand, "necktotem_cooldown")) && provider.Any(i => Equals(i.operand, "bjorntotem_cooldown")),
				"MagicPlugin's totem cooldown gate still precedes the summon coroutine");
		}
		const string cfg = "Kratyr.Companions.SpecializationConfig", wire = "Kratyr.Companions.SpecializationSettings";
		var settings = Method(companions, cfg, "Parse").Invoke(null, new object[]
		{
			"ConfigVersion: 1\nSummonSustain: {Defaults: {BaseSeconds: 300}, RefreshRange: 125, CapRefresh: false,"
			+ " Providers: {MagicPlugin: {RefreshSeconds: 40}}, Prefabs: {BMP_NeckFriendly: {MaximumSeconds: 900}}}", (Func<string, bool>)(_ => true)
		});
		var profile = Method(companions, wire, "LifetimeFor").Invoke(settings, new object[] { "MagicPlugin", "BMP_NeckFriendly" });
		Check((double)profile.GetType().GetField("BaseSeconds", Members).GetValue(profile) == 300d
			&& (double)profile.GetType().GetField("RefreshSeconds", Members).GetValue(profile) == 40d
			&& (double)profile.GetType().GetField("MaximumSeconds", Members).GetValue(profile) == 900d
			&& (float)settings.GetType().GetField("SummonRefreshRange", Members).GetValue(settings) == 125f,
			"host sustain settings cascade by provider and prefab with legacy keys");
		System.Console.WriteLine("PASS native sustain branch, MagicPlugin cast gate, logout, save and lifetime configuration");
	}

	private static void VerifyFading(Assembly game, Assembly zephyr, Assembly companions)
	{
		const string network = "Kratyr.Companions.CompanionFading", patches = "Kratyr.Companions.FadingPatches";
		const string cfg = "Kratyr.Companions.SpecializationConfig", lifetime = "Kratyr.Companions.SummonLifetime";
		Calls(Method(game, "Character", "CustomFixedUpdate"), "Character", "CheckDeath", 1);
		Calls(Method(game, "Humanoid", "CustomFixedUpdate"), "Character", "CustomFixedUpdate", 1);
		Calls(Method(game, "Pickable", "RPC_Pick"), "Character", "GetZDOID", 1);
		Calls(Method(game, "Character", "CheckDeath"), "Character", "OnDeath", 1);
		Calls(Method(game, "Character", "ApplyDamage"), "Character", "SetHealth", 1);
		Calls(Method(game, "Character", "UseHealth"), "Character", "SetHealth", 1);
		Calls(Method(game, "ZDO", "Load"), "ZDOID", "SetID", 1);
		var fadingIndex = Method(companions, network, "Index");
		var checkpoint = Method(companions, network, "Checkpoint");
		Calls(fadingIndex, "ZDO", "GetZDOID", 0);
		Check(new[] { fadingIndex, checkpoint }.All(method => ReadInstructions(method, out _)
			.Any(i => Equals(i.operand, "KratyrCompanions.FadingSavedLink"))), "Fading save and reload share an ID-independent companion link");
		Calls(Method(game, "EnemyHud", "UpdateHuds"), "Character", "GetHoverName", 1);
		Calls(Method(zephyr, "Zephyrfit.Taming.OverheadSex", "Postfix"), "Character", "GetHoverName", 1);
		Calls(Method(game, "Tameable", "Interact"), "Character", "Message", 1);
		Calls(Method(companions, "Kratyr.Companions.CreaturePatches", "ShowPetMessage"), "Kratyr.Companions.Loyalty", "Pet", 1);
		Calls(Method(companions, patches, "Health"), network, "Fatal", 1);
		var physics = Method(companions, patches, "FixedUpdate");
		Calls(physics, network, "PhysicsState", 1);
		Calls(physics, network, "Inspect", 0);
		Calls(physics, network, "FailedFatalOnOwner", 1);
		Calls(physics, "Kratyr.Companions.WardenRations", "Update", 1);
		Calls(physics, "Kratyr.Companions.WardenRevivalDuty", "ReportPayment", 1);
		Calls(Method(companions, patches, "CheckDeath"), network, "Blocking", 1);
		Calls(Method(companions, patches, "CheckDeath"), network, "NativeDeathAllowed", 0);
		Calls(Method(companions, patches, "CheckDeath"), network, "Fatal", 1);
		var fadingHooks = ReadInstructions(Method(companions, patches, "Install"), out _);
		foreach (string name in new[] { "AddFireDamage", "AddSpiritDamage", "AddPoisonDamage", "AddFrostDamage", "AddLightningDamage" })
		{
			Check(fadingHooks.Any(instruction => Equals(instruction.operand, name)), $"Fading guards the lethal hit's {name} follow-up");
			Calls(Method(game, "Character", name), "SEMan", "AddStatusEffect", 1);
		}
		var localHold = Method(companions, network, "LocalValid");
		var startHold = Method(companions, network, "Interact");
		var storedTarget = companions.GetType(network + "+Hold", true).GetField("LocalTarget", Members);
		Check(ReadInstructions(startHold, out _).Any(i => i.opcode == OpCodes.Stfld && Equals(i.operand, storedTarget))
			&& ReadInstructions(localHold, out _).Any(i => i.opcode == OpCodes.Ldfld && Equals(i.operand, storedTarget)),
			"revival captures the pressed companion and keeps it while holding");
		var nativeInteraction = Method(game, "Player", "Update");
		var presses = ReadInstructions(nativeInteraction, out _);
		int[] calls = presses.Select((i, index) => i.operand is MethodInfo called && called.DeclaringType?.Name == "Player"
			&& called.Name == "Interact" ? index : -1).Where(index => index >= 2).ToArray();
		Check(calls.Length == 2 && presses[calls[0] - 2].opcode == OpCodes.Ldc_I4_0 && presses[calls[1] - 2].opcode == OpCodes.Ldc_I4_1,
			"Valheim distinguishes the initial Interact press from repeat calls");
		Calls(localHold, "Kratyr.Companions.GameAccess", "Target", 0);
		Calls(localHold, network, "InRevivalReach", 1);
		Calls(Method(companions, network, "Validate"), network, "InRevivalReach", 3);
		Calls(Method(companions, network, "SyncRevivalPosition"), "ZSyncTransform", "SyncNow", 1);
		Calls(localHold, network, "RevivalInputBlocked", 1);
		Calls(Method(companions, network, "RevivalInputBlocked"), "Kratyr.Companions.CompanionMenu", "NativeUiOpen", 1);
		Calls(Method(companions, patches, "FixedUpdate"), "Kratyr.Companions.TamedProgression", "Refresh", 1);
		Calls(Method(companions, patches, "FixedUpdate"), "Character", "GetMaxHealth", 1);
		Calls(Method(companions, network, "ReceivePay"), "Character", "UseHealth", 1);
		Calls(Method(companions, network, "TickRevival"), network, "RestoreCompanion", 1);
		Calls(Method(companions, network, "TryDutyRevive"), network, "RestoreCompanion", 1);
		Calls(Method(companions, network, "RestoreCompanion"), "Kratyr.Companions.FadingParameters", "HealthAt", 1);
		Calls(Method(companions, network, "Tick"), network, "TickEntry", 1);
		Calls(Method(companions, network, "TickEntry"), lifetime, "RestoreFromFading", 1);
		Calls(Method(companions, network, "RestoreCompanion"), lifetime, "RestoreFromFading", 1);
		Calls(Method(companions, lifetime, "RestoreFromFading"), network, "EnsureHostLedger", 1);
		Calls(Method(companions, network, "RestoreCompanion"), network, "EnsureHostLedger", 1);
		Calls(Method(companions, network, "TickRevival"), network, "EnsureHostLedger", 1);
		Calls(Method(companions, network, "EnsureHostLedger"), "ZDO", "SetOwner", 1);
		Calls(Method(companions, lifetime, "Tick"), network, "ExpiredSummon", 1);
		Calls(Method(companions, "Kratyr.Companions.SummonLifetimePatches", "PrepareSave"), network, "Checkpoint", 1);
		Calls(Method(zephyr, "Zephyrfit.Taming.RecoverMountPacks", "Prefix"), "Zephyrfit.Taming.MountPackStorage", "Drop", 1);
		var parse = Method(companions, cfg, "Parse");
		var settings = parse.Invoke(null, new object[] { "ConfigVersion: 1\nFading: { MinHealth: 0.08, MaxHealth: 0.75, HoldSeconds: 4, RestoreFullSummonLifetime: true }",
			(Func<string, bool>)(_ => true) });
		var fading = settings.GetType().GetField("Fading", Members).GetValue(settings);
		Check((float)fading.GetType().GetField("HoldSeconds", Members).GetValue(fading) == 4f, "host Fading overrides load with legacy keys");
		try
		{
			parse.Invoke(null, new object[] { "ConfigVersion: 1\nFading: { MinHealth: 0.8, MaxHealth: 0.7 }", (Func<string, bool>)(_ => true) });
			throw new InvalidOperationException("inverted Fading health limits were accepted");
		}
		catch (TargetInvocationException ex) when (ex.InnerException is FormatException) { }
		var packageType = game.GetType("ZPackage", true);
		var zdoType = game.GetType("ZDOID", true);
		var package = Activator.CreateInstance(packageType);
		packageType.GetMethod("Write", new[] { typeof(int) }).Invoke(package, new object[] { 0 });
		packageType.GetMethod("Write", new[] { zdoType }).Invoke(package, new[] { Activator.CreateInstance(zdoType) });
		for (int i = 0; i < 3; i++) packageType.GetMethod("Write", new[] { typeof(long) }).Invoke(package, new object[] { 1L });
		Check((int)packageType.GetMethod("Size").Invoke(package, null) == 40, "hold transaction packet matches the installed ZPackage wire size");
		System.Console.WriteLine("PASS Fading before native death, Zephyrfit cargo recovery, direct health payment, save checkpoint and host validation");
	}

	// One executable compares shipped and candidate assemblies, in separate processes.
	private static void MeasureRelease(Assembly game,Assembly companions)
	{
		const string root="Kratyr.Companions.";
		var chance=(Func<float,float,float,int,int,bool,float>)Method(companions,root+"MoodRules","Chance")
			.CreateDelegate(typeof(Func<float,float,float,int,int,bool,float>));
		foreach(int stars in new[]{0,1,5,11,20,30})
			System.Console.WriteLine($"Legacy {stars} stars: {100*chance(20,25,1,stars,10,false):F4}% per opportunity");
		var summary=companions.GetType(root+"FollowerSummary");
		if(summary==null) return; // Phase 0 predates this wire record.
		typeof(CompatibilityContracts).GetMethod(nameof(MeasureSummaryReads),Members)
			.MakeGenericMethod(game.GetType("ZPackage",true),summary).Invoke(null,null);
	}

	private static void MeasureSummaryReads<TPacket,TRow>()
	{
		var read=(Func<TPacket,TRow>)typeof(TRow).GetMethod("Decode",Members).CreateDelegate(typeof(Func<TPacket,TRow>));
		var rewind=(Action<TPacket,int>)typeof(TPacket).GetMethod("SetPos",Members).CreateDelegate(typeof(Action<TPacket,int>));
		const int rows=20, iterations=2000;
		var fixture=new byte[rows*12];
		for(int i=0;i<rows;i++) { fixture[12*i+8]=3; fixture[12*i+9]=10; }
		var packet=(TPacket)Activator.CreateInstance(typeof(TPacket),new object[]{fixture});
		void ReadParty()
		{
			rewind(packet,0);
			for(int i=0;i<rows;i++) read(packet);
		}
		for(int i=0;i<500;i++) ReadParty();
		var samples=new long[iterations];
		long before=GC.GetAllocatedBytesForCurrentThread();
		for(int i=0;i<iterations;i++)
		{
			long start=System.Diagnostics.Stopwatch.GetTimestamp();
			ReadParty();
			samples[i]=System.Diagnostics.Stopwatch.GetTimestamp()-start;
		}
		long allocated=GC.GetAllocatedBytesForCurrentThread()-before;
		Array.Sort(samples);
		double Us(int index)=>samples[index]*1000000d/System.Diagnostics.Stopwatch.Frequency;
		System.Console.WriteLine($"20 summary reads: {iterations} batches, p50/p95/p99 {Us(999):F2}/{Us(1899):F2}/{Us(1979):F2} us, {allocated/iterations} B/batch");
	}

	private static void VerifyAbsentAdapters(Assembly companions)
	{
		string[] absent={"StarLevelSystem","EliteCreaturesReborn","Wizardry","MagicPlugin"};
		Check(absent.All(name=>!references.ContainsKey(name)), "fallback fixture must omit optional DLLs");
		Check(companions.GetReferencedAssemblies().All(a=>!absent.Contains(a.Name,StringComparer.OrdinalIgnoreCase)), "optional providers are late bound");
		const string root="Kratyr.Companions.";
		var origin=companions.GetType(root+"OriginRuntime",true);
		// A standalone process has no Doorstop bootstrap to populate the BepInEx core config path.
		var paths=Load(references["BepInEx"]).GetType("BepInEx.Paths",true);
		string coreConfig=Path.Combine(Path.GetTempPath(),"kratyr-fallback-"+Guid.NewGuid().ToString("N")+".cfg");
		paths.GetProperty("BepInExConfigPath",Members).SetValue(null,coreConfig);
		try { origin.GetMethod("Probe",Members).Invoke(null,null); }
		finally { if(File.Exists(coreConfig)) File.Delete(coreConfig); }
		Check(Convert.ToInt32(origin.GetProperty("Installed",Members).GetValue(null))==0,"no registered provider after probe");
		var flags=companions.GetType(root+"OriginSources",true);
		var affinity=origin.GetMethod("Affinities",Members).Invoke(null,new object[]{null,Enum.ToObject(flags,15)});
		Check(Convert.ToInt32(affinity)==0,"no affinity in a provider-free assembly environment");
		System.Console.WriteLine("PASS optional-free assembly load, startup probe and affinity fallback");
	}

	private static void VerifyOriginProfiles(Assembly star,Assembly companions)
	{
		const string root="Kratyr.Companions.";
		var stars=Method(companions,root+"OriginRuntime","BindStars");
		var elites=Method(companions,root+"OriginRuntime","BindElites");
		var supports=Method(companions,root+"OriginRuntime","Supported");
		Check((bool)supports.Invoke(null,new object[]{"MidnightsFX.StarLevelSystem","1.37.1"}) &&
			!(bool)supports.Invoke(null,new object[]{"MidnightsFX.StarLevelSystem","1.37.2"}) &&
			!(bool)supports.Invoke(null,new object[]{"com.EliteCreaturesPack","3.36.2"}),"optional version and identity pins");
		foreach(var binder in new[]{stars,elites})
		{
			Check(binder.Invoke(null,new object[]{null})==null && binder.Invoke(null,new object[]{typeof(string).Assembly})==null,"absent or unsupported API");
		}
		Check(stars.Invoke(null,new object[]{star}) is Delegate,"installed SLS typed receiver");
		if(references.TryGetValue("EliteCreaturesReborn",out var path))
		{
			Check(elites.Invoke(null,new object[]{Load(path)}) is Delegate,"installed ECR controller and mutations");
			System.Console.WriteLine("PASS Phase 7 EliteCreaturesReborn adapter binds");
		}
		var visit=Method(companions,root+"ShadowTemperament","VisitOrigin");
		Calls(visit,root+"SummonLifetime","View",0);
		Calls(visit,root+"OriginRuntime","Affinities",1);
		Calls(Method(companions,root+"OriginRuntime","WithTiming"),root+"SummonLifetime","View",1);
		Calls(Method(companions,root+"Construct","OnDisable"),root+"DriveHesitation","Cancel",1);
		Calls(Method(companions,root+"Construct","CommitCondition"),root+"DriveHesitation","OnService",1);
		Calls(Method(companions,root+"CompanionNetwork","Reset"),root+"CompanionNetwork","ClearState",1);
		Calls(Method(companions,root+"CompanionNetwork","ClearState"),root+"DriveHesitation","Reset",1);
		var apply=Method(companions,root+"DriveHesitation","Apply");
		Calls(apply,"ZDO","IsOwner",1);
		Calls(apply,"ZDO","get_OwnerRevision",1);
		Calls(apply,root+"OriginRules","WithinDriveWindow",1);
		Calls(apply,root+"DriveHesitation","Cancel",1);
		Calls(apply,root+"CompanionFading","Blocking",1);
		Calls(Method(companions,root+"BondSpeedPatches","ModifyMovement"),root+"DriveHesitation","Apply",1);
		var admit=Method(companions,root+"OriginRuntime","Admitted");
		Calls(admit,root+"GameAccess","SummonerId",1);
		Calls(admit,root+"SummonActions","IsRetiring",1);
		Calls(admit,root+"Loyalty","BondBroken",1);
		Calls(admit,root+"CompanionFading","Blocking",1);
		Calls(Method(companions,root+"ShadowTemperament","Visit"),root+"CompanionTemperament","CanEat",1);
		Calls(Method(companions,root+"Construct","CaptureKit"),root+"Construct","CopyProfileToKit",1);
		System.Console.WriteLine("PASS Phase 7 provider contracts, presentation-only lifetime, kit capture and malfunction cleanup hooks");
	}

	private static void VerifyNamedHudPresets(Assembly companions,object config,object initial,string path)
	{
		var type=initial.GetType();
		object Field(object target,string name)=>type.GetField(name,Members).GetValue(target);
		var entries=(IList)Field(initial,"Hud");
		var baseType=entries.GetType().GetGenericArguments()[0];
		var testEntries=(IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(baseType));
		foreach(var e in entries) testEntries.Add(e);
		var bind=config.GetType().GetMethods(Members).Single(m=>m.Name=="Bind" && m.IsGenericMethod && m.GetParameters().Length==4
			&& m.GetParameters()[0].ParameterType==typeof(string) && m.GetParameters()[3].ParameterType==typeof(string)).MakeGenericMethod(typeof(bool));
		object Add(string key,bool value) => bind.Invoke(config,new object[]{"Interface",key,value,"test setting"});
		var visibility=Add("ShowFollowerHud",true);var letters=Add("SimpleFollowerHud",false);
		testEntries.Add(visibility);testEntries.Add(letters);
		var boxed=baseType.GetProperty("BoxedValue");
		var profiles=Field(initial,"Profiles");
		var methods=profiles.GetType();
		bool Save(string name)=>(bool)methods.GetMethod("Save",Members).Invoke(profiles,new object[]{name,testEntries});
		bool LoadProfile(object library,string name)=>(bool)methods.GetMethod("Load",Members).Invoke(library,new object[]{name,testEntries});
		Check(!Save("  "),"blank HUD preset rejected");
		var direction=Field(initial,"GrowDown");
		Check(!(bool)boxed.GetValue(Field(initial, "DirectHud")), "HUD keeps the cached canvas by default");
		Check(!(bool)boxed.GetValue(direction),"HUD starts bottom-first");
		boxed.SetValue(direction,true);
		boxed.SetValue(Field(initial,"Width"),600);boxed.SetValue(Field(initial,"FontSize"),18);
		boxed.SetValue(Field(initial,"BorderWidth"),5);
		boxed.SetValue(Field(initial,"PositionX"),2370);boxed.SetValue(Field(initial,"PositionY"),8590);
		boxed.SetValue(visibility,false);boxed.SetValue(letters,true);
		const string name="Wide & bright";
		Check(Save(name),"save complete HUD preset");
		type.GetMethod("Reset",Members).Invoke(null,new object[]{entries});
		boxed.SetValue(visibility,true);boxed.SetValue(letters,false);
		Check(Save("Default") && !LoadProfile(profiles,"unknown"),"multiple named HUD presets");
		config.GetType().GetMethod("Save",Members).Invoke(config,null);
		var reopened=Activator.CreateInstance(config.GetType(),new object[]{path,false});
		config.GetType().GetProperty("SaveOnConfigSet").SetValue(reopened,false);
		var restored=Activator.CreateInstance(type,Members,null,new[]{reopened},null);
		var library=Field(restored,"Profiles");
		Check(LoadProfile(library,name.ToUpperInvariant()) && (bool)boxed.GetValue(direction) && (int)boxed.GetValue(Field(initial,"Width"))==600 &&
			(int)boxed.GetValue(Field(initial,"FontSize"))==18 && (int)boxed.GetValue(Field(initial,"BorderWidth"))==5 &&
			(int)boxed.GetValue(Field(initial,"PositionX"))==2370 && (int)boxed.GetValue(Field(initial,"PositionY"))==8590 &&
			!(bool)boxed.GetValue(visibility) && (bool)boxed.GetValue(letters),"named HUD config round trip after reset");
		methods.GetMethod("Remove",Members).Invoke(library,new object[]{name});
		Check(!LoadProfile(library,name) && LoadProfile(library,"Default"),"delete one preset and restore another");
		var oldLibrary=methods.GetField("storage",Members).GetValue(library);
		boxed.SetValue(oldLibrary,"<hud version='1'><preset name='Earlier' FirstRowAtTop='true' /></hud>");
		var legacy=Activator.CreateInstance(methods,Members,null,new[]{reopened},null);
		Check(!(bool)boxed.GetValue(direction) && LoadProfile(legacy,"Earlier") && (bool)boxed.GetValue(direction),"legacy HUD preset preserves explicit fill direction");
		System.Console.WriteLine("Named HUD presets passed save, reset, reload, legacy direction and delete checks.");
	}

	private static void VerifyLeadershipMilestones(Assembly companions)
	{
		const string ns="Kratyr.Companions.";
		var type=companions.GetType(ns+"AbilityMilestones",true);
		var abilities=companions.GetType(ns+"CompanionAbility",true);
		var milestones=new[]{
			(5,"Shrink Sustain SoulWard PackHunt Conditioning Intimidate Stockpile StorageModule PersonalGolemStorage"),
			(10,"Target Regroup Forage Guardian Soulbond TreasureHunter RevivalDuty DefenseMode SpeedMode AttackMode"),
			(15,"BloodScent DeployGolem MaintainGolem Recharge ReclaimGolem"),
			(20,"Console Conduit SoulAnchor Rally Discharge Overdrive"),(25,"Cripple"),(30,"Enrage SpiritRecall"),(40,"FocusFire Subsume")};
		foreach(string name in Enum.GetNames(abilities).Concat(new[]{"Resize","Shrink"}))
		{
			int id=name=="Resize" || name=="Shrink" ? (int)type.GetField(name,Members).GetValue(null) : Convert.ToInt32(Enum.Parse(abilities,name));
			int required=(int)type.GetMethod("Default",Members).Invoke(null,new object[]{id});
			int expected=milestones.Where(x=>x.Item2.Split(' ').Contains(name)).Select(x=>x.Item1).FirstOrDefault();
			Check(required==expected,"default Leadership requirement for "+name);
			bool Meets(int level)=>(bool)type.GetMethod("Meets",Members).Invoke(null,new object[]{level,required});
			Check(Meets(required) && (required==0 || !Meets(required-1)),"exact milestone boundary for "+name);
		}
		var order=companions.GetType(ns+"AbilityDisplayOrder",true);
		var levels=(int[])order.GetField("levels",Members).GetValue(null);
		int Id(string name)=>Convert.ToInt32(Enum.Parse(abilities,name));
		for(int i=0;i<levels.Length;i++) levels[i]=(int)type.GetMethod("Default",Members).Invoke(null,new object[]{i});
		void VerifyOrder()
		{
			order.GetMethod("Rebuild",Members).Invoke(null,null);
			int Position(string name)=>(int)order.GetMethod("Position",Members).Invoke(null,new object[]{Id(name)});
			Check(Position("SpiritRecall")<Position("Subsume"),"action groups stay stable across host thresholds");
			var unlocks=((int[][])order.GetProperty("Branches",Members).GetValue(null)).Single(row=>row.Contains(Id("SpiritRecall")));
			Check(unlocks.Contains(Id("Subsume")) && (Array.IndexOf(unlocks,Id("SpiritRecall"))<Array.IndexOf(unlocks,Id("Subsume")))==(levels[Id("SpiritRecall")]<levels[Id("Subsume")]),"host Leadership thresholds order Summoner cards");
			Check(Position("NormalMode")==Position("DefenseMode")+3 && Position("AttackMode")==Position("DefenseMode")+2
				&& Position("SpeedMode")==Position("DefenseMode")+1,"golem modes remain a single ordered block");
			var branches=(int[][])order.GetProperty("Branches",Members).GetValue(null);
			Check(branches.SelectMany(x=>x).Distinct().Count()==levels.Length,"all abilities and size cards retained");
		}
		VerifyOrder();
		levels[Id("Subsume")]=5; levels[Id("DefenseMode")]=60;
		VerifyOrder();
		foreach(string method in new[]{"Upgrade","UnlockResize","UnlockShrink"})
			Calls(Method(companions,ns+"LeadershipAbilities",method),ns+"AbilityPurchase","Allow",1);
		Calls(Method(companions,ns+"CompanionAbilities","Upgrade"),ns+"AbilityPurchase","Allow",1);
		Calls(Method(companions,ns+"AbilityPurchase","Receive"),ns+"AbilityMilestones","Meets",1);
		Calls(Method(companions,ns+"SummonActions+SacrificeJournal","CreditEssence"),ns+"SoulEssence","CreditSubsume",1);
		Calls(Method(companions,ns+"SoulEssence","CreditSubsume"),ns+"SoulEssence","Credit",1);
		Console.WriteLine("PASS milestone table, exact gates, host purchase dispatch and shared Subsume wallet receipt.");
	}

	private static void VerifyAbilityCardStates(Assembly companions)
	{
		var abilities=companions.GetType("Kratyr.Companions.CompanionAbilities",true);
		var stateType=companions.GetType("Kratyr.Companions.AbilityCardState",true);
		var price=abilities.GetMethod("UpgradeCost",Members);
		var abilityType=price.GetParameters()[0].ParameterType;
		var cases=new[]{("Hold",1),("SoulLink",3),("Conditioning",3),("WorkDetail",3),("NormalMode",1)};
		foreach(var (name,rank) in cases)
		foreach(int current in new[]{0,rank})
		foreach(bool ready in new[]{false,true})
		foreach(int points in new[]{0,99})
		{
			int cost=(int)price.Invoke(null,new[]{Enum.Parse(abilityType,name),(object)current});
			object model=Activator.CreateInstance(stateType,Members,null,new object[]{current>0,ready,cost,points},null);
			bool Field(string key)=>(bool)stateType.GetField(key,Members).GetValue(model);
			Check(Field("Acquired")==(current>0) && Field("CanUse")==(current>0 && ready)
				&& Field("CanUpgrade")==(cost>0 && points>=cost),"ability card "+name);
			string caption=(string)stateType.GetMethod("UpgradeLabel",Members).Invoke(model,new object[]{current,cost});
			Check(cost==0 ? caption==(current>0 ? "Maximum rank" : "Missing prerequisites") :
				points<cost ? caption=="Insufficient points" : caption.Contains("pts"),"progression caption "+name);
		}
		// Resize and Shrink use independent acquired flags with no conventional rank.
		foreach(bool acquired in new[]{false,true})
		{
			object model=Activator.CreateInstance(stateType,Members,null,new object[]{acquired,false,acquired ? 0 : 1,1},null);
			Check((bool)stateType.GetField("Acquired",Members).GetValue(model)==acquired,"unranked size ability");
		}
		Console.WriteLine("PASS Player ability acquisition, readiness and progression matrix for five branches and unranked size abilities.");
	}

	private static void VerifyReleaseDefaults(Assembly companions)
	{
		var configType=Load(references["BepInEx"]).GetType("BepInEx.Configuration.ConfigFile",true);
		const string root="Kratyr.Companions.";
		string path=Path.Combine(Path.GetTempPath(),"kratyr-config-"+Guid.NewGuid().ToString("N")+".cfg");
		string[] gates={"EnableFoundation","EnableShadowSimulation","EnableDynamicEpisodes","EnableResponsiveCare","EnableImmersion","EnableOriginProfiles"};
		try
		{
			foreach(string mode in new[]{"fresh","partial","old-off","adopt"})
			{
				string input=mode=="old-off" ? "[Loyalty]\nBaseMisbehaviorChance = 0\n[Temperament]\n"+string.Join("\n",gates.Select(k=>k+" = false"))+"\n[Interface.HUD]\nTemperamentPresentation = false" :
					mode=="partial" ? "[Temperament]\nEnableResponsiveCare = false" :
					mode=="adopt" ? File.ReadAllText(path).Replace(" = false"," = true") : "";
				File.WriteAllText(path,input);
				var file=Activator.CreateInstance(configType,new object[]{path,false});
				configType.GetProperty("SaveOnConfigSet").SetValue(file,false);
				object Bind(string type)=>Activator.CreateInstance(companions.GetType(root+type,true),Members,null,new[]{file},null);
				Bind("LoyaltyConfig"); var presentation=Bind("PresentationSettings");
				if(mode=="fresh") VerifyNamedHudPresets(companions,file,presentation,path);
				var entries=(IEnumerable)file;
				var values=new Dictionary<string,object>();
				foreach(var pair in entries)
				{
					var entry=pair.GetType().GetProperty("Value").GetValue(pair);
					var def=entry.GetType().GetProperty("Definition").GetValue(entry);
					values[(string)def.GetType().GetProperty("Key").GetValue(def)]=entry.GetType().GetProperty("BoxedValue").GetValue(entry);
				}
				foreach(var key in gates.Append("TemperamentPresentation"))
					Check((bool)values[key]==(mode!="old-off" && (mode!="partial" || key!="EnableResponsiveCare")),"release defaults "+mode+" "+key);
				Check((float)values["StarRiskCoefficient"]==.30f && (mode!="adopt" || (float)values["BaseMisbehaviorChance"]==0),"preserve approved coefficient and existing chance");
			}
		}
		finally { if(File.Exists(path)) File.Delete(path); }
		System.Console.WriteLine("PASS BepInEx clean, partial, development opt-out and adopted release defaults");
	}

	private static void VerifyTemperamentSettings(Assembly game, Assembly companions)
	{
		const string root = "Kratyr.Companions.";
		var rulesType = companions.GetType(root + "LoyaltyRules", true);
		var profileType = companions.GetType(root + "TemperamentProfiles", true);
		var packageType = game.GetType("ZPackage", true);
		var profiles = Activator.CreateInstance(profileType, Members, null, new object[] { "PackWolf=Wolf", .30f, true, true }, null);
		var foundationOnly = Activator.CreateInstance(profileType, Members, null, new object[] { "PackWolf=Wolf", .30f, false, false }, null);
		var moods = Activator.CreateInstance(companions.GetType(root + "MoodOptions", true));
		var rules = Activator.CreateInstance(rulesType, Members, null, new object[] { true, "", .35f,.75f,.4f,600,.8f,6f,120,1f,180,12f,moods,profiles }, null);
		var immersionType=companions.GetType(root+"ImmersionPolicy",true);
		var immersionProperty=rulesType.GetProperty("Immersion",Members);
		var careType=companions.GetType(root+"CarePolicy",true);
		rulesType.GetProperty("Care",Members).SetValue(rules,Activator.CreateInstance(careType,Members,null,new object[]{true,64,15,800},null));
		var write = Method(companions, root + "LoyaltyConfig", "Write");
		var read = Method(companions, root + "LoyaltyConfig", "Read");
		var set = Method(companions, root + "TamedProgression", "SetFoundation");
		var visit = set.DeclaringType.GetField("visit", Members);
		int offBytes = 0;
		foreach (var setting in new[] { null, foundationOnly, profiles, null })
		{
			bool enabled = setting != null;
			bool shadow = ReferenceEquals(setting,profiles);
			rulesType.GetProperty("OriginProfiles",Members).SetValue(rules,shadow);
			rulesType.GetProperty("DriveFaults",Members).SetValue(rules,shadow);
			var sourceType=companions.GetType(root+"OriginSources",true);
			rulesType.GetProperty("Sources",Members).SetValue(rules,Enum.ToObject(sourceType,15));
			immersionProperty.SetValue(rules,Activator.CreateInstance(immersionType,Members,null,new object[]{shadow,70,25,5,false,5,2,75},null));
			var packet = Activator.CreateInstance(packageType);
			write.Invoke(null, new[] { packet, rules, setting });
			byte[] bytes = (byte[])packageType.GetMethod("GetArray").Invoke(packet,null);
			var incoming = Activator.CreateInstance(packageType,new object[] { bytes });
			var copy = read.Invoke(null,new[] { incoming });
			Check((bool)rulesType.GetProperty("OriginProfiles",Members).GetValue(copy)==shadow && (bool)rulesType.GetProperty("DriveFaults",Members).GetValue(copy)==shadow && Convert.ToInt32(rulesType.GetProperty("Sources",Members).GetValue(copy))==0,"origin gate round trip and absent provider filtering");
			var immersion=immersionProperty.GetValue(copy);
			Check((bool)immersionType.GetField("Enabled",Members).GetValue(immersion)==shadow && (!shadow ||
				(int)immersionType.GetField("Rate",Members).GetValue(immersion)==70 && (int)immersionType.GetField("Noise",Members).GetValue(immersion)==25 &&
				(int)immersionType.GetField("Capacity",Members).GetValue(immersion)==5 && (int)immersionType.GetField("Severity",Members).GetValue(immersion)==2 &&
				!(bool)immersionType.GetField("Natural",Members).GetValue(immersion) && (int)immersionType.GetField("FamilyMask",Members).GetValue(immersion)==5 && (int)immersionType.GetField("CareRelief",Members).GetValue(immersion)==75),"host immersion settings round trip");
			var policy=rulesType.GetProperty("Care",Members).GetValue(copy);
			Check((bool)careType.GetField("Enabled",Members).GetValue(policy) && (int)careType.GetField("Strength",Members).GetValue(policy)==64
				&& (int)careType.GetField("Chance",Members).GetValue(policy)==15 && (int)careType.GetField("Cooldown",Members).GetValue(policy)==800,"host care settings round trip");
			var synced = rulesType.GetField("Foundation",Members).GetValue(copy);
			Check((synced != null) == enabled && (int)rulesType.GetField("CheckSeconds",Members).GetValue(copy) == 180,
				"temperament sync preserves existing interval and host gate");
			if (enabled) Check((string)profileType.GetField("Overrides",Members).GetValue(synced) == "PackWolf=Wolf"
				&& (bool)profileType.GetField("Shadow",Members).GetValue(synced) == shadow
				&& (bool)profileType.GetField("Episodes",Members).GetValue(synced) == shadow
				&& (float)profileType.GetField("StarCoefficient",Members).GetValue(synced) == .30f, "host temperament override round trip");
			Check((bool)rulesType.GetProperty("DynamicSelected",Members).GetValue(copy), "missing peer readiness cannot enable legacy rolls on a dynamically configured host");
			set.Invoke(null,new[] { synced });
			Check(((Delegate)visit.GetValue(null)).Method.Name == (shadow ? "VisitShadow" : enabled ? "VisitWithTemperament" : "VisitProgression"), "disabled dispatch bypasses all temperament work");
			if (!enabled) offBytes = bytes.Length;
			else if (shadow) Console.WriteLine($"Temperament loyalty settings payload {offBytes} B off, {bytes.Length} B enabled with one override.");
		}
		Calls(Method(companions,root+"TamedProgression","VisitShadow"),root+"TamedProgression","VisitWithTemperament",1);
		Calls(Method(companions,root+"SummonLifetimePatches","PrepareSave"),root+"TamedProgression","CheckpointShadow",1);
		Calls(Method(companions,root+"CreaturePatches","ConsumePostfix"),root+"ShadowTemperament","Meal",1);
		Calls(Method(companions,root+"BehaviorPatches","HitPostfix"),root+"ShadowTemperament","Hurt",1);
		var relationship = Method(companions, root + "Loyalty", "TryTemperamentRelationship");
		Calls(relationship, root + "CompanionNetwork", "HandlingActor", 1);
		Calls(relationship, root + "CompanionBond", "Value", 1);
		Calls(relationship, root + "Loyalty", "DisobedienceMultiplier", 1);
		Calls(Method(companions,root+"Loyalty","Update"), root+"TemperamentRules","Risk",0);
		var tick = Method(companions,root+"DynamicEpisodes","Tick");
		Calls(tick,root+"EpisodeRules","Opportunity",1);
		Calls(tick,root+"TemperamentRelationship","Risk",1);
		Calls(tick,root+"Loyalty","TryTemperamentRelationship",1);
		Calls(tick,root+"CompanionState","Write",0);
		Calls(tick,"Character","GetAllCharacters",0);
		Calls(tick,root+"CompanionMood","Start",0);
		Calls(tick,root+"EpisodeRules","EmergencyRisk",1);
		Calls(Method(companions,root+"DynamicEpisodes","Current"),root+"DynamicEpisodes","Published",1);
		Calls(Method(companions,root+"CreatureTraining","Award"),root+"CompanionCare","Victory",1);
		Calls(Method(companions,root+"ProgressionPatches","ApplyLevelDamage"),root+"CompanionCare","Bonus",1);
		Calls(Method(companions,root+"TamedProgression","BondSpeed"),root+"CompanionCare","Bonus",1);
		Calls(Method(companions,root+"SpecializationPatches","HealthRecoveryFactor"),root+"CompanionCare","Bonus",1);
		Calls(Method(companions,root+"CompanionCare","Reassure"),root+"CompanionCare","Earn",0);
		Console.WriteLine("PASS temperament settings round trip, disabled dispatch, growth and owner-only initialization contracts.");
	}

	private static void VerifyShadowAuthority(Assembly game, Assembly companions)
	{
		const string root = "Kratyr.Companions.";
		var idType = game.GetType("ZDOID",true);
		var id = Activator.CreateInstance(idType,new object[] { 71L,49u });
		var shadow = companions.GetType(root + "ShadowTemperament",true);
		var sample = RuntimeHelpers.GetUninitializedObject(shadow);
		shadow.GetField("id",Members).SetValue(sample,id);
		shadow.GetField("epoch",Members).SetValue(sample,(ushort)31);
		var owns = shadow.GetMethod("Owns",Members);
		bool Valid(ushort epoch, bool owner) => (bool)owns.Invoke(sample,new[] {id,(object)epoch,owner});
		Check(Valid(31,true) && !Valid(31,false) && !Valid(33,true),"owned epoch, loss and reacquisition");
		var same = shadow.GetMethod("Same",Members);
		byte[] bytes = { 1,2,3 };
		Check((bool)same.Invoke(null,new object[] { bytes,(byte[])bytes.Clone() })
			&& !(bool)same.Invoke(null,new object[] { bytes,new byte[] { 1,2,4 } }),"identical replay vs changed checkpoint");
		Calls(Method(companions,root+"ShadowTemperament","Matches"),"ZDO","get_OwnerRevision",1);
		Calls(Method(companions,root+"ShadowTemperament","Matches"),"ZDO","IsOwner",1);
		Calls(Method(companions,root+"ShadowTemperament","Flush"),root+"ShadowTemperament","Current",1);
		Calls(Method(game,"ZDO","SetOwner"),"ZDO","SetOwnerInternal",1);
		Calls(Method(companions,root+"SummonLifetimePatches","BeforeOwnerChange"),root+"TamedProgression","FlushShadow",1);
		Console.WriteLine("PASS shadow owner epoch and replay predicates, native ownership guards and release checkpoint contracts.");
	}

	private static void VerifyTemperamentInspection(Assembly game, Assembly companions)
	{
		const string type = "Kratyr.Companions.CompanionInspection";
		var idType=game.GetType("ZDOID",true);
		object id=Activator.CreateInstance(idType,17L,1u), other=Activator.CreateInstance(idType,17L,2u);
		var accept=Method(companions,type,"Accepts");
		bool Accept(bool open,object selection,int token,long peer)=>(bool)accept.Invoke(null,new[]{open,id,selection,token,42,peer,7L});
		Check(Accept(true,id,42,7) && !Accept(false,id,42,7) && !Accept(true,other,42,7)
			&& !Accept(true,id,41,7) && !Accept(true,id,42,6),"detail selection, close, obsolete token and owner handoff");
		var package=game.GetType("ZPackage",true);
		byte[] valid={50,12,22,15,13,7,0,2,45,4,1,0,0,0,0,0};
		bool Decode(byte[] bytes)=>(bool)Method(companions,type,"DecodeSample").Invoke(null,new object[]{Activator.CreateInstance(package,new object[]{bytes}),null,null,null});
		Check(Decode(valid) && !Decode(valid.Take(15).ToArray()),"bounded 16-byte detail sample");
		byte[] detail=valid.Concat(new byte[]{1,1,1,100,0,0,0}).ToArray();
		Check(Decode(detail) && !Decode(detail.Take(21).ToArray()) && !Decode(valid.Concat(new byte[50]).ToArray()),"private experience detail length and malformed tails");
		detail[17]=255; Check(!Decode(detail),"invalid experience ID");
		foreach(var field in new[]{0,9,10,11,15}) {var invalid=(byte[])valid.Clone();invalid[field]=255;Check(!Decode(invalid),"invalid detail field");}
		Calls(Method(companions,type,"ReceiveSample"),type,"CanRead",1);
		Calls(Method(companions,"Kratyr.Companions.ExperienceArchive","Store"),"Kratyr.Companions.ExperienceArchive","Allowed",1);
		Calls(Method(companions,"Kratyr.Companions.ExperienceArchive","Fetch"),"Kratyr.Companions.ExperienceArchive","Allowed",1);
		foreach (var gate in new[]{"NearbyLiving","BiologicalTame"}) {
			Calls(Method(companions,type,"Receive"),type,gate,gate=="NearbyLiving" ? 2 : 1);
			Calls(Method(companions,type,"CanRead"),type,gate,1);
		}
		Calls(Method(companions,type,"Receive"),type,"CanPause",1);
		Calls(Method(companions,type,"CanRead"),type,"CanPause",0);
		Calls(Method(companions,"Kratyr.Companions.CompanionMenu","Close"),type,"Inspect",1);
		Console.WriteLine("PASS selected-book sample codec, stale reply guards and owner/reader access contracts.");
	}

	private static void VerifyMemorial(Assembly companions)
	{
		const string ns="Kratyr.Companions.";
		var snapshot=companions.GetType(ns+"HallSnapshot",true);
		var h=Activator.CreateInstance(snapshot,true);
		snapshot.GetField("Species",Members).SetValue(h,"KC_Construct_Neck");
		snapshot.GetField("Branch",Members).SetValue(h,3);
		var form=Method(companions,ns+"CompanionMenu","HallForm").Invoke(null,new[]{h});
		Check((string)form?.GetType().GetField("Catalyst",Members).GetValue(form)=="TrophyNeck","Hall uses the saved Neck form");
		var facts=Activator.CreateInstance(companions.GetType(ns+"HallFacts",true),true);
		var add=Method(companions,ns+"HallFacts","Add");
		foreach(var pair in new[]{("Cause of death","Blunt damage"),("Killed by","Boar"),("Final moments","Faded before revival")})
			add.Invoke(facts,new object[]{0,pair.Item1,pair.Item2});
		snapshot.GetField("Details",Members).SetValue(h,Method(companions,ns+"HallFacts","Pack").Invoke(facts,null));
		var loss=Method(companions,ns+"MemorialLoss","Read").Invoke(null,new[]{h});
		var tip=(string)loss.GetType().GetProperty("Tip",Members).GetValue(loss);
		Check(tip.Contains("Killed by Boar") && tip.Contains("Blunt damage") && tip.Contains("Faded before revival"),"Hall cause round trip");
		Calls(Method(companions,ns+"FadingPatches","Health"),ns+"MemorialLoss","Capture",1);
		Calls(Method(companions,ns+"FadingPatches","FixedUpdate"),ns+"MemorialLoss","Clear",1);
		Console.WriteLine("PASS Hall form, fatal hit, archive detail round trip and revival cleanup.");
	}

	private static void VerifyFollowerHud(Assembly game, Assembly companions)
	{
		const string network = "Kratyr.Companions.CompanionNetwork";
		const string followerHud = "Kratyr.Companions.FollowerHud";
		Calls(Method(companions, followerHud, "Draw"), followerHud, "DrawScreenCards", 1);
		Calls(Method(companions, followerHud, "Draw"), followerHud, "DrawPresentation", 1);
		Calls(Method(companions, followerHud, "DrawPlacement"), followerHud, "DrawScreenCards", 1);
		var hud = game.GetType("EnemyHud", true);
		var hudData = hud.GetNestedType("HudData", Members);
		Check(hudData?.GetField("m_name", Members)?.FieldType.Name == "TextMeshProUGUI"
			&& hud.GetField("m_huds", Members)?.FieldType.GetGenericArguments()[1] == hudData, "native overhead name anchor");
		Calls(Method(companions, "Kratyr.Companions.CompanionOverhead", "Update"), "Kratyr.Companions.CompanionContext", "Read", 1);
		Calls(Method(companions, "Kratyr.Companions.FadingPatches", "FixedUpdate"), "Kratyr.Companions.SummonActions", "UpdateHealing", 1);
		Calls(Method(companions, "Kratyr.Companions.CompanionNetwork", "RosterName"), "Kratyr.Companions.Construct", "DisplayName", 1);
		const string picker = "Kratyr.Companions.FollowerMapPicker";
		Calls(Method(companions, "Kratyr.Companions.CompanionOverhead", "Update"), picker, "OutlineColor", 1);
		Calls(Method(companions, picker, "MarkerColor"), picker, "SharedNameColor", 1);
		Calls(Method(companions, picker, "MarkerColor"), picker, "get_OwnMapColor", 1);
		Calls(Method(companions, picker, "SharedNameColor"), "Kratyr.Companions.Specializations", "PlayerRecord", 1);
		Calls(Method(companions, picker, "SyncColor"), "ZDO", "Set", 1);
		Calls(Method(companions, picker, "ReceiveChoice"), "ZDO", "GetOwner", 1);
		Calls(Method(companions, picker, "ReceiveSharedColor"), "ZNet", "GetServerPeer", 1);
		Calls(Method(companions, "Kratyr.Companions.FollowerMap", "MarkerSprite"), "UnityEngine.Sprite", "Create", 1);
		var entryType = companions.GetType(network + "+FollowerHudEntry", true);
		var constructor = entryType.GetConstructors(Members).Single();
		var parameters = constructor.GetParameters();
		var position = Activator.CreateInstance(parameters[2].ParameterType);
		var moodType = parameters[5].ParameterType;
		var modeType = Nullable.GetUnderlyingType(parameters[7].ParameterType);
		var modeField = entryType.GetField("Mode", Members);
		var kindField = entryType.GetField("Kind", Members);
		var effectsType = parameters[9].ParameterType;
		var effectsConstructor = effectsType.GetConstructors(Members).Single();
		var taskType = effectsConstructor.GetParameters()[0].ParameterType;
		var retreat = effectsType.GetField("Retreat", Members);
		var effectsField = entryType.GetField("Effects", Members);
		var zdoType = game.GetType("ZDOID", true);
		var followers = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(entryType));
		var letters = new[] { ("Aggressive", "A"), ("Defensive", "D"), ("Passive", "P"), ("Guard", "GP"), ("FollowPlayer", "AS") };
		var toLetter = Method(companions, "Kratyr.Companions.FollowerHud", "CombatModeLetter");
		var guardFollowers = Enum.Parse(modeType, "GuardFollowers");
		var decodeMode = Method(companions, network, "DecodeFollowerHudCombatMode");
		Check(Equals(decodeMode.Invoke(null, new object[] { Convert.ToInt64(guardFollowers) }), guardFollowers)
			&& (string)toLetter.Invoke(null, new[] { guardFollowers }) == "GF", "Guard Followers survives HUD mode decoding");
		object MakeSummary(int i)
		{
			var constructor=parameters[10].ParameterType.GetConstructors(Members).Single(c=>!c.IsStatic);
			var fields=constructor.GetParameters();
			return constructor.Invoke(new object[]{45,i+2,Enum.ToObject(fields[2].ParameterType,4),Enum.ToObject(fields[3].ParameterType,52),
				Enum.ToObject(fields[4].ParameterType,0),(byte)(5 | (i%6+1)<<4), i==0 ? (1000L<<4)|2L : 0L});
		}
		for (int i = 0; i < letters.Length; i++)
		{
			var mode = Enum.Parse(modeType, letters[i].Item1);
			Check((string)toLetter.Invoke(null, new[] { mode }) == letters[i].Item2, "HUD displays the expected combat letter");
			var id = Activator.CreateInstance(zdoType, 17L, (uint)(i + 1));
			// An unreadable row in the middle must not shift the modes of later rows.
			var mood = Enum.ToObject(moodType, i == 1 ? int.MaxValue : 0);
			var effects = effectsConstructor.Invoke(new object[] { Enum.ToObject(taskType, 0), 0L, 0L, 0L, 0L, 100L + i, false, 150L + i,
				Enum.ToObject(retreat.FieldType, i % 4), Enum.ToObject(effectsType.GetField("Care", Members).FieldType, 1 << i) });
			followers.Add(constructor.Invoke(new[] { id, "Follower " + i, position, 5f, 10f, mood, false, mode,
				Enum.ToObject(kindField.FieldType, i == 1 ? 0 : (i + 1) % 3), effects, MakeSummary(i) }));
		}
		var packageType = game.GetType("ZPackage", true);
		var packet = Activator.CreateInstance(packageType);
		Method(companions, network, "WriteFollowerHud").Invoke(null, new[] { packet, followers });
		var payload = (byte[])packageType.GetMethod("GetArray").Invoke(packet, null);
		var read = Method(companions, network, "ReadFollowerHud");
		var remote = read.DeclaringType.GetField("remoteFollowerHud", Members);
		var previous = remote.GetValue(null);
		try
		{
			var updated = Activator.CreateInstance(packageType, new object[] { payload });
			read.Invoke(null, new[] { updated });
			var rows = (IList)remote.GetValue(null);
			Check(rows.Count == 4 && rows.Cast<object>().Select(row => modeField.GetValue(row)?.ToString())
				.SequenceEqual(new[] { "Aggressive", "Passive", "Guard", "FollowPlayer" }), "HUD modes survive the wire round trip and stay aligned with their rows");
			Check(rows.Cast<object>().Select(row => kindField.GetValue(row)?.ToString()).SequenceEqual(new[] { "Beast", "Summon", "Beast", "Enemy" }),
				"HUD creature kinds survive the wire round trip and stay aligned with their rows");
			var guardian = effectsType.GetField("Guardian", Members);
			Check(rows.Cast<object>().Select(row => (long)guardian.GetValue(effectsField.GetValue(row))).SequenceEqual(new[] { 100L, 102L, 103L, 104L }),
				"HUD effect deadlines stay aligned with their rows");
			var climb = effectsType.GetField("IronClimb", Members);
			Check(rows.Cast<object>().Select(row => (long)climb.GetValue(effectsField.GetValue(row))).SequenceEqual(new[] { 150L, 152L, 153L, 154L }),
				"Iron Climb deadlines stay aligned with their HUD rows");
			Check(rows.Cast<object>().Select(row => retreat.GetValue(effectsField.GetValue(row)).ToString())
				.SequenceEqual(new[] { "None", "Fire", "Lava", "None" }), "retreats stay aligned with their HUD rows");

			Check(rows.Cast<object>().Select(row => Convert.ToByte(effectsType.GetField("Care", Members).GetValue(effectsField.GetValue(row)))).SequenceEqual(new byte[] { 1, 4, 8, 16 }), "concurrent care flags survive the HUD wire format");
			int effectBytes = (int)effectsType.GetField("Bytes", Members).GetRawConstantValue();
			int prefix = payload.Length - effectBytes * followers.Count;
			using (var stream = new System.IO.MemoryStream())
			{
				stream.Write(payload, 0, prefix);
				for (int i = 0; i < followers.Count; i++)
					stream.Write(payload, prefix + i * effectBytes, effectBytes - sizeof(long) - 2 * sizeof(byte));
				read.Invoke(null, new[] { Activator.CreateInstance(packageType, new object[] { stream.ToArray() }) });
			}
			rows = (IList)remote.GetValue(null);
			Check(rows.Count == 4 && rows.Cast<object>().All(row => (long)climb.GetValue(effectsField.GetValue(row)) == 0L),
				"legacy effect snapshots remain readable without Iron Climb");
			using (var stream = new System.IO.MemoryStream())
			{
				stream.Write(payload, 0, prefix);
				for (int i = 0; i < followers.Count; i++)
					stream.Write(payload, prefix + i * effectBytes, effectBytes - 2 * sizeof(byte));
				read.Invoke(null, new[] { Activator.CreateInstance(packageType, new object[] { stream.ToArray() }) });
			}
			rows = (IList)remote.GetValue(null);
			Check(rows.Count == 4 && rows.Cast<object>().All(row => (long)climb.GetValue(effectsField.GetValue(row)) > 0L
				&& retreat.GetValue(effectsField.GetValue(row)).ToString() == "None"), "Iron Climb snapshots without retreat remain readable");
			Array.Resize(ref payload, payload.Length - (effectBytes + 1) * followers.Count);
			var modesOnly = Activator.CreateInstance(packageType, new object[] { payload });
			read.Invoke(null, new[] { modesOnly });
			rows = (IList)remote.GetValue(null);
			Check(rows.Count == 4 && rows.Cast<object>().All(row => modeField.GetValue(row) != null), "mode-only HUD snapshots remain readable");
			Array.Resize(ref payload, payload.Length - followers.Count);
			var older = Activator.CreateInstance(packageType, new object[] { payload });
			read.Invoke(null, new[] { older });
			rows = (IList)remote.GetValue(null);
			Check(rows.Count == 4 && rows.Cast<object>().All(row => modeField.GetValue(row) == null), "older HUD snapshots remain readable without combat modes");
		}
		finally { remote.SetValue(null, previous); }
		var peer = RuntimeHelpers.GetUninitializedObject(game.GetType("ZNetPeer", true));
		var writeDelta = Method(companions, network, "WriteHudChanges");
		var readDelta = Method(companions, network, "ReadHudChanges");
		var reset = Method(companions, network, "ResetHudChanges");
		var revision = read.DeclaringType.GetField("remoteHudRevision", Members);
		byte[] Delta(int known)
		{
			var outgoing = Activator.CreateInstance(packageType);
			writeDelta.Invoke(null, new[] { outgoing, peer, known, followers });
			return (byte[])packageType.GetMethod("GetArray").Invoke(outgoing, null);
		}
		void Apply(byte[] bytes) => readDelta.Invoke(null, new[] { Activator.CreateInstance(packageType, new object[] { bytes }) });
		try
		{
			reset.Invoke(null, null);
			followers.RemoveAt(1);
			var full = Delta(0);
			Apply(full);
			var rows=(IList)remote.GetValue(null);
			var summaryField = entryType.GetField("Summary",Members);
			Check(rows.Cast<object>().Select(row => Convert.ToInt32(summaryField.FieldType.GetProperty("Stage",Members).GetValue(summaryField.GetValue(row))))
				.SequenceEqual(new[]{1,3,4,5}),"dynamic warning and intensity remain aligned in the existing HUD byte budget");
			var summary=entryType.GetField("Summary",Members).GetValue(((IList)remote.GetValue(null))[0]);
			Check((int)summary.GetType().GetField("Stars",Members).GetValue(summary)==2 &&
				summary.GetType().GetField("Primary",Members).GetValue(summary).ToString()=="Frightened","HUD summary matches its identity after a full snapshot");
			Check((long)summary.GetType().GetField("Exceptional",Members).GetValue(summary)==((1000L<<4)|2L),"earned effect and absolute expiry round trip");
			int baseline = (int)revision.GetValue(null);
			var unchanged = Delta(baseline);
			Apply(unchanged);
			Check(baseline != 0 && unchanged.Length == 8 && ((IList)remote.GetValue(null)).Count == 4, "four unchanged rows need only two revision integers");
			var savedRow=followers[0];
			followers.RemoveAt(0); followers.Add(savedRow);
			Check(Delta(baseline).Length==8,"reordered identical IDs keep the same baseline");
			followers.RemoveAt(followers.Count-1); followers.Insert(0,savedRow);
			var changedRow=constructor.Invoke(new[]{Activator.CreateInstance(zdoType,17L,(uint)1),"Renamed follower",position,3f,10f,
				Enum.ToObject(moodType,0),false,guardFollowers,Enum.ToObject(kindField.FieldType,0),Activator.CreateInstance(effectsType),MakeSummary(0)});
			followers[0]=changedRow;
			var changed=Delta(baseline); Apply(changed);
			Check(changed.Length>8 && ((IList)remote.GetValue(null)).Count==4 && (int)revision.GetValue(null)!=baseline,"same-sized party publishes changed row");
			baseline=(int)revision.GetValue(null);
			followers[0]=savedRow; Apply(Delta(baseline)); baseline=(int)revision.GetValue(null);
			followers.RemoveAt(0);
			var removed = Delta(baseline);
			Apply(removed);
			Check(((IList)remote.GetValue(null)).Count == 3 && (int)revision.GetValue(null) != baseline, "HUD delta removes a follower");
			Apply(removed);
			Check((int)revision.GetValue(null) == 0, "stale baseline requests a complete snapshot");
			var resync = Delta(0);
			bool rejected = false;
			try { Apply(resync.Take(resync.Length - 1).ToArray()); }
			catch (TargetInvocationException ex) when (ex.InnerException is FormatException) { rejected = true; }
			Check(rejected && (int)revision.GetValue(null) == 0, "truncated effect footer keeps recovery pending");
			Apply(Delta(0));
			Check(((IList)remote.GetValue(null)).Count == 3, "full snapshot restores remaining followers");
			foreach(int party in new[]{1,5,10,12,20,21})
			{
				followers.Clear();
				for(int i=0;i<party;i++) followers.Add(constructor.Invoke(new[]{Activator.CreateInstance(zdoType,17L,(uint)i+1),"Follower "+i,position,5f,10f,
					Enum.ToObject(moodType,0),false,guardFollowers,Enum.ToObject(kindField.FieldType,0),Activator.CreateInstance(effectsType),MakeSummary(i)}));
				var initial=Delta(0);Apply(initial);int rev=(int)revision.GetValue(null);
				for(int i=0;i<16;i++) Delta(rev);
				long[] durations=new long[128]; long before=GC.GetAllocatedBytesForCurrentThread();
				for(int i=0;i<durations.Length;i++)
				{
					long start=System.Diagnostics.Stopwatch.GetTimestamp();
					var bytes=Delta(rev);durations[i]=System.Diagnostics.Stopwatch.GetTimestamp()-start;
					Check(bytes.Length==8,"stable party keeps delta constant");
				}
				long allocated=GC.GetAllocatedBytesForCurrentThread()-before;
				Array.Sort(durations);
				double Us(long ticks)=>ticks*1e6/System.Diagnostics.Stopwatch.Frequency;
				Console.WriteLine($"HUD codec {party} rows: {initial.Length} B full, stable 8 B, p95/p99 {Us(durations[121]):F2}/{Us(durations[126]):F2} us, harness {allocated/128} B/call.");
			}
			Console.WriteLine($"PASS four-row HUD payload {full.Length} bytes full, {unchanged.Length} unchanged, {removed.Length} for one removal.");
		}
		finally { reset.Invoke(null, null); remote.SetValue(null, previous); }
		System.Console.WriteLine("PASS follower HUD combat letters and mixed-version snapshots");
	}

	private static void VerifySummonActions(Assembly game, Assembly companions)
	{
		const string actions = "Kratyr.Companions.SummonActions", staff = "Kratyr.Companions.StaffCastingPatches";
		const string lifetime = "Kratyr.Companions.SummonLifetime", fading = "Kratyr.Companions.CompanionFading";
		const string network = "Kratyr.Companions.CompanionNetwork", cfg = "Kratyr.Companions.SpecializationConfig";
		CheckSummonDamage(game, companions);
		Check((float)companions.GetType(network, true).GetField("DefaultBackstabLimit", Members).GetRawConstantValue() == 1.5f,
			"Companion backstabs default to at most 1.5 times normal damage");
		Calls(Method(companions, network, "StaffCapacityFull"), actions, "ReservedSlots", 1);
		Calls(Method(companions, lifetime, "Apply"), actions, "ReservedSlots", 1);
		Calls(Method(companions, lifetime, "Tick"), lifetime, "RestingNear", 1);
		Calls(Method(companions, network, "RequestBounds"), lifetime, "get_ActiveSustain", 1);
		Calls(Method(companions, network, "ReceiveBoundsRequest"), lifetime, "ReportResting", 1);
		Calls(Method(companions, lifetime, "ReportResting"), "ZDO", "GetOwner", 1);
		Calls(Method(companions, lifetime, "UpdateRemoteResting"), "Kratyr.Companions.CompanionAbilities", "Rank", 1);
		Calls(Method(companions, lifetime, "RequestRestSustain"), network, "RequestSustainSync", 1);
		Calls(Method(companions, lifetime, "RecordRestDamage"), lifetime, "StopLocalSustain", 1);
		var displayType = companions.GetType(lifetime + "+Display", true);
		var sustainType = companions.GetType("Kratyr.Companions.SustainState", true);
		var packageType = game.GetType("ZPackage", true);
		var createDisplay = displayType.GetConstructor(Members, null, new[] { typeof(double), typeof(bool), sustainType, typeof(int) }, null);
		foreach (string state in new[] { "None", "Active", "Offline", "SoulAnchor", "HeldOffline" })
		{
			var sent = createDisplay.Invoke(new[] { (object)75d, false, Enum.Parse(sustainType, state), 120 });
			var packet = Activator.CreateInstance(packageType);
			displayType.GetMethod("Write", Members).Invoke(sent, new[] { packet });
			var payload = (byte[])packageType.GetMethod("GetArray").Invoke(packet, null);
			using var legacy = new System.IO.BinaryReader(new System.IO.MemoryStream(payload));
			Check(legacy.ReadInt32() == 75 && !legacy.ReadBoolean() && legacy.ReadBoolean() == (state != "None") && legacy.ReadInt32() == 120,
				$"Legacy timing readers display {state} without changing packet alignment or countdown");
			var received = displayType.GetMethod("Read", Members).Invoke(null, new[] { Activator.CreateInstance(packageType, new object[] { payload }) });
			Check((bool)displayType.GetProperty("ActivelySustained", Members).GetValue(received) == (state == "Active")
				&& (bool)displayType.GetProperty("OfflinePaused", Members).GetValue(received) == (state is "Offline" or "HeldOffline")
				&& (bool)displayType.GetProperty("Sustained", Members).GetValue(received) == (state is "Active" or "HeldOffline")
				&& (bool)displayType.GetProperty("Anchored", Members).GetValue(received) == (state == "SoulAnchor"),
				$"Current timing readers distinguish {state}");
		}
		Calls(Method(companions, lifetime, "FadingRateAt"), lifetime, "AnchorRate", 1);
		var rateAt = Method(companions, lifetime, "AnchorRate");
		var sources = (System.Collections.IList)rateAt.DeclaringType.GetField("anchors", Members).GetValue(null);
		var pairType = sources.GetType().GetGenericArguments()[0];
		var vectorType = rateAt.GetParameters()[0].ParameterType;
		object Position(float x) => Activator.CreateInstance(vectorType, x, 0f, 0f);
		float RateAt(float x) => (float)rateAt.Invoke(null, new[] { Position(x) });
		try
		{
			var radius = Method(companions, lifetime, "AnchorRadius");
			float Radius(int rank) => (float)radius.Invoke(null, new object[] { rank });
			Check(Radius(1) == 7f && Radius(2) == 8.5f && Radius(3) == 10f, "Soul Anchor radius gains 1.5 m per rank from 7 m");
			sources.Add(Activator.CreateInstance(pairType, Position(0f), Radius(1) * Radius(1)));
			sources.Add(Activator.CreateInstance(pairType, Position(10f), Radius(2) * Radius(2)));
			Check(RateAt(-7.1f) == 1f && RateAt(-7) == .5f && RateAt(7) == .25f && RateAt(18.5f) == .5f && RateAt(18.6f) == 1f,
				"Soul Anchor stacks only inside overlapping radii, including the boundary");
		}
		finally { sources.Clear(); }
		Calls(Method(companions, lifetime, "UpdateRestSustain"), lifetime, "StopLocalSustain", 1);
		Calls(Method(companions, lifetime, "RestingNear"), "Kratyr.Companions.SummonRestMark", "Sustains", 1);
		Calls(Method(companions, lifetime, "RestingNear"), "Kratyr.Companions.SummonRestMark", "Matches", 1);
		Calls(Method(companions, lifetime, "SampleHeldRestArea"), lifetime, "FindLitFire", 1);
		Calls(Method(companions, lifetime, "FindLitFire"), "UnityEngine.Physics", "OverlapSphereNonAlloc", 1);
		Calls(Method(companions, lifetime, "FindLitFire"), "Fireplace", "IsBurning", 1);
		Calls(Method(companions, lifetime, "InHeldRestArea"), "Fireplace", "IsBurning", 1);
		Calls(Method(companions, lifetime, "InHeldRestArea"), "Kratyr.Companions.SummonLifetimeRules", "HasRestFuel", 1);
		Calls(Method(companions, "Kratyr.Companions.WardenRevivalDuty", "ReceivePaid"), "Kratyr.Companions.PlayerResurrection", "ApplyDuty", 1);
		Calls(Method(companions, "Kratyr.Companions.WardenRevivalDuty", "ReceivePaid"), "Kratyr.Companions.CompanionFading", "TryDutyRevive", 1);
		Calls(Method(companions, "Kratyr.Companions.BehaviorPatches", "HitPostfix"), "Kratyr.Companions.LeadershipAbilities", "ResumeHoldAfterDamage", 1);
		Calls(Method(companions, actions, "ReceiveDismiss"), actions, "Dismiss", 1);
		Calls(Method(companions, actions, "StaffDismiss"), actions, "Dismiss", 1);
		Calls(Method(companions, actions, "Dismiss"), actions, "ReserveDismissal", 1);
		Calls(Method(companions, network, "HandleStaffOrder"), actions, "StaffSummonSpell", 1);
		Calls(Method(companions, actions, "StaffSummonSpell"), actions, "BeginBindCircle", 1);
		Calls(Method(companions, actions, "StaffSummonSpell"), actions, "StaffSpellTarget", 1);
		Calls(Method(companions, actions, "BeginSpell"), actions, "StaffCost", 1);
		Calls(Method(companions, actions, "Finish"), "Kratyr.Companions.AbilityCost", "UnusedShare", 1);
		var spellType = companions.GetType("Kratyr.Companions.CompanionAbility", true);
		var slots = Method(companions, "Kratyr.Companions.PlayerClasses", "Slots");
		var fee = Method(companions, "Kratyr.Companions.AugmentBalance", "EditCost");
		foreach (var (level, count) in new[] { (9,0), (10,1), (29,1), (30,2), (59,2), (60,3), (500,3) })
			Check((int)slots.Invoke(null, new object[] { level }) == count, $"subclass slots at Leadership {level}");
		foreach(var (level,cost) in new[]{(0,100),(19,99),(20,98),(500,50),(1000,0),(1200,0)})
			Check((int)fee.Invoke(null,new object[]{level})==cost,"rounded subclass edit fee");
		var classes=companions.GetType("Kratyr.Companions.PlayerClasses",true);
		bool Valid(int old,int next,int level)=>(bool)classes.GetMethod("ValidEdit",Members).Invoke(null,new object[]{old,next,level});
		int Cost(int old,int next,int level)=>(int)classes.GetMethod("Fee",Members).Invoke(null,new object[]{old,next,level});
		Check(Valid(1,0x21,30) && Cost(1,0x21,30)==0 && !Valid(1,0x21,10),"free unlocked slots");
		Check(Valid(0x21,0x43,60) && Cost(0x21,0x43,60)==94 && !Valid(0x21,0x11,60) && !Valid(0x21,0x21,60),"single fee and duplicate/no-op guards");
		var auraCost = Method(companions, actions, "AuraCost");
		foreach (var (rank, count, eitr, hp) in new[] { (1,1,40f,.20f), (2,2,48f,.29f), (16,1,10f,.05f), (50,3,30f,.25f) })
		{
			var price = auraCost.Invoke(null, new object[] { Enum.Parse(spellType,"Soulbond"), rank, count, null });
			Check(Math.Abs((float)price.GetType().GetField("Eitr", Members).GetValue(price)-eitr) < .001f &&
				Math.Abs((float)price.GetType().GetField("Health", Members).GetValue(price)-hp) < .001f, "Soulbond group costs and floors");
		}
		var conduitCast = auraCost.Invoke(null, new object[] { Enum.Parse(spellType, "Conduit"), 3, 3, null });
		Check(Math.Abs((float)conduitCast.GetType().GetField("Eitr", Members).GetValue(conduitCast) - 31f) < .001f &&
			Math.Abs((float)conduitCast.GetType().GetField("Health", Members).GetValue(conduitCast) - .20f) < .001f, "Conduit multi-summon surcharge");
		var auraPower = Method(companions, actions, "AuraPower");
		Check(Math.Abs((float)auraPower.Invoke(null, new object[] {Enum.Parse(spellType,"Conduit"), 2, 1f})-.132f) < .0001f,
			"Channeler amplifies rank two Conduit regeneration");
		var stack = Method(companions, "Kratyr.Companions.SummonAuras", "CombinedRegen");
		foreach (var (total, best, expected) in new[] { (0f,0f,0f), (.1f,.1f,.1f), (.2f,.1f,.15f), (.3f,.1f,.2f), (.38f,.16f,.27f) })
			Check(Math.Abs((float)stack.Invoke(null, new object[] { total, best }) - expected) < .0001f, "strongest Conduit plus half of each additional aura");
		Console.WriteLine("PASS subclass unlocks, paid edit validation, Soulbond costs and Conduit scaling");
		var groupCost = Method(companions, actions, "StaffCost");
		foreach (var (spell, multiplier) in new[] { ("SoulWard", 3f), ("Subsume", 3f), ("BindCircle", 1f) })
		{
			var ability = Enum.Parse(spellType, spell);
			var single = groupCost.Invoke(null, new[] { ability, 40f, 1 });
			var group = groupCost.Invoke(null, new[] { ability, 40f, 3 });
			foreach (string resource in new[] { "Eitr", "Health" })
			{
				var amount = single.GetType().GetField(resource, Members);
				Check(Math.Abs((float)amount.GetValue(group) - multiplier * (float)amount.GetValue(single)) < 0.001f,
					$"{spell} scales {resource} according to whether it is a per-summon or area cast");
			}
		}
		Calls(Method(companions, fading, "ReceiveAbandon"), actions, "ReserveDismissal", 1);
		Calls(Method(companions, actions, "ReceiveSoulApply"), "Character", "SetHealth", 1);
		foreach (string pulse in new[] { "ReceiveSoulApply", "UpdateHealing" })
		{
			var instructions = ReadInstructions(Method(companions, actions, pulse), out _);
			int recovery = instructions.FindIndex(i => i.operand is MethodInfo m && m.Name == "Recover"
				&& m.DeclaringType.FullName == "Kratyr.Companions.CreatureTraining");
			Check(recovery > 0 && instructions[recovery - 1].opcode == OpCodes.Ldc_I4_1,
				"Soul Link shows actual healing on " + pulse);
		}
		Calls(Method(companions, "Kratyr.Companions.CreatureTraining", "Recover"), "DamageText", "ShowText", 2);
		Calls(Method(companions, actions, "ReceiveSoulPay"), "Character", "UseEitr", 1);
		Calls(Method(companions, actions, "ReceiveSoulPay"), "Character", "UseHealth", 1);
		Calls(Method(companions, actions, "ReceiveSoulResult"), "Character", "AddEitr", 1);
		Calls(Method(companions, actions, "ReceiveSoulResult"), "Character", "SetHealth", 1);
		Calls(Method(companions, actions, "ApplySubsume"), "ZRoutedRpc", "InvokeRoutedRPC", 1);
		var ownerSample=ReadInstructions(Method(companions,actions,"ApplySubsume"),out _);
		Check(!ownerSample.Any(i=>Equals(i.operand,"RPC_UnSummon")), "disconnect before host acceptance preserves the summon");
		Calls(Method(companions, actions, "ReceiveSubsumeReceipt"),actions,"FinishSacrifice",1);
		Calls(Method(companions, actions, "TickSoulLink"),actions,"FinishSacrifice",1);
		var hostCommit=ReadInstructions(Method(companions,actions,"FinishSacrifice"),out _);
		int settle=hostCommit.FindIndex(i=>i.operand is MethodInfo m && m.Name=="SettleSacrifice");
		int remove=hostCommit.FindIndex(i=>Equals(i.operand,"RPC_UnSummon"));
		Check(settle>=0 && remove>settle, "owner disconnect after removal cannot precede reward commitment");
		Calls(Method(companions,actions,"Tick"), actions, "SettleSacrifice", 1);
		Calls(Method(companions, actions, "ReceiveSubsumeReceipt"), actions, "ReserveStaffSlot", 1);
		Calls(Method(companions, "Kratyr.Companions.LeadershipAbilities", "ApplySize"), "UnityEngine.Transform", "set_localScale", 3);
		Calls(Method(companions, "Kratyr.Companions.LeadershipAbilities", "ApplySize"), "Character", "SetLevel", 0);
		Calls(Method(companions, "Kratyr.Companions.SummonLifetimePatches", "PrepareSave"), actions, "Checkpoint", 1);
		Calls(Method(companions, network, "ReceiveBoundsRequest"), lifetime, "WriteTiming", 1);
		if (references.TryGetValue("MagicPlugin", out var magic))
		{
			var source = ReadInstructions(Method(Load(magic), "MagicPlugin.Plugin", "Update"), out _);
			var patched = (IEnumerable<CodeInstruction>)Method(companions, staff, "MagicDismissTranspiler").Invoke(null, new object[] { source });
			Check(patched.Count(i => i.opcode == OpCodes.Call && i.operand is MethodInfo method
				&& method.DeclaringType.FullName == staff && method.Name == "MagicDismiss") == 1,
				"MagicPlugin's shortcut uses managed dismissal instead of raw unsummon");
		}
		var settings = Method(companions, cfg, "Parse").Invoke(null, new object[]
		{
			"ConfigVersion: 1\nSummonActions: { SoulLinkEitr: 12, SoulLinkHealFraction: 0.4, DismissalSlotHoldSeconds: 180 }",
			(Func<string, bool>)(_ => true)
		});
		var profile = settings.GetType().GetField("SummonActions", Members).GetValue(settings);
		Check((float)profile.GetType().GetField("Eitr", Members).GetValue(profile) == 12f
			&& (float)profile.GetType().GetField("DismissalHold", Members).GetValue(profile) == 180f, "summon action host overrides load");
		var oldDefaults = Method(companions, cfg, "Parse").Invoke(null, new object[]
		{
			"ConfigVersion: 1\nSummonActions: { SoulLinkEitr: 20, SoulLinkHealFraction: 0.25, SoulLinkCooldownSeconds: 20 }",
			(Func<string, bool>)(_ => true)
		});
		profile = oldDefaults.GetType().GetField("SummonActions", Members).GetValue(oldDefaults);
		Check((float)profile.GetType().GetField("Eitr", Members).GetValue(profile) == 25f
			&& (float)profile.GetType().GetField("HealFraction", Members).GetValue(profile) == 0.08f
			&& (float)profile.GetType().GetField("Cooldown", Members).GetValue(profile) == 40f, "generated Soul Link defaults migrate");
		try
		{
			Method(companions, cfg, "Parse").Invoke(null, new object[] { "ConfigVersion: 1\nSummonActions: { SoulLinkHealFraction: 0 }", (Func<string, bool>)(_ => true) });
			throw new InvalidOperationException("zero Soul Link healing was accepted");
		}
		catch (TargetInvocationException ex) when (ex.InnerException is FormatException) { }
		System.Console.WriteLine("PASS Soul Link debit, owner heal and refund, staff capacity reservations, MagicPlugin shortcut and timing snapshot integration");
	}

	private static void VerifyScaleWriters(Assembly game, Assembly star, Assembly zephyr, Assembly companions)
	{
		const string bridge = "Kratyr.Companions.LeadershipAbilities";
		const string sizes = "StarLevelSystem.modules.Sizes.SizeModifications";
		var refit = Method(star, sizes, "UpdateRidingCreaturesForSizeScaling");
		Check(refit.IsStatic && refit.ReturnType == typeof(void) && refit.GetParameters().Length == 1
			&& refit.GetParameters()[0].ParameterType.FullName == "UnityEngine.GameObject", "StarLevelSystem mount refit signature");
		Calls(Method(companions, bridge, "ApplySize"), bridge, "RefitMount", 2);
		Calls(Method(companions, bridge, "RefreshTrainedScale"), bridge, "RefitMount", 1);
		var resizeStar = Method(star, sizes, "SetSizeModification");
		Check(resizeStar.IsStatic && resizeStar.ReturnType == typeof(void)
			&& resizeStar.GetParameters().Select(p => p.ParameterType.Name).SequenceEqual(new[] { "GameObject", "ZNetView", "CharacterCacheEntry", "Boolean" })
			&& resizeStar.GetParameters()[3].Name == "update", "StarLevelSystem forced size refresh contract");
		Calls(Method(companions, "Kratyr.Companions.ProgressionPatches", "RefreshTrainedSize"),
			"Kratyr.Companions.LeadershipAbilities", "RefreshTrainedScale", 1);
		foreach (var (target, filter, replacement, writes) in new[]
		{
			(Method(zephyr, "Zephyrfit.Taming.SexBody", "Refresh"), "FilterBodyScale", "SetBodyScale", 1),
			(Method(zephyr, "Zephyrfit.Taming.SexBody", "ReceiveNativeScale"), "FilterBodyScale", "SetBodyScale", 1),
			(Method(star, sizes, "SetSizeModification"), "FilterNaturalScale", "SetNaturalScale", 2),
			(Method(star, sizes, "ApplyStoredSize"), "FilterNaturalScale", "SetNaturalScale", 1),
			(Method(game, "LevelEffects", "SetupLevelVisualization"), "FilterNaturalScale", "SetNaturalScale", 1),
			(Method(game, "ZSyncTransform", "ClientSync"), "FilterNetworkScale", "SetNetworkScale", 2),
			(Method(game, "ZNetView", "SetLocalScale"), "FilterNetworkScale", "SetNetworkScale", 1)
		})
		{
			var original = ReadInstructions(target, out _);
			var rewritten = (IEnumerable<CodeInstruction>)Method(companions, bridge, filter).Invoke(null, new object[] { original });
			Check(rewritten.Count(instruction => instruction.Calls(Method(companions, bridge, replacement))) == writes,
				$"{target.DeclaringType.Name}.{target.Name} writes scale through Resize");
		}
		System.Console.WriteLine("PASS native and StarLevelSystem scale writers route through Resize");
	}

	private static void VerifyAbilityOrders(Assembly game, Assembly companions)
	{
		const string network = "Kratyr.Companions.CompanionNetwork";
		var abilityType = companions.GetType("Kratyr.Companions.CompanionAbility", true);
		var supportsMarks = Method(companions, "Kratyr.Companions.StaffEnemies", "Supports");
		foreach (var ability in Enum.GetValues(abilityType))
			Check((bool)supportsMarks.Invoke(null, new[] { ability }) == (ability.ToString() is "Cripple" or "PackHunt" or "BloodScent" or "Intimidate" or "Enrage" or "Target" or "FocusFire"),
				"only enemy-targetable abilities advertise the staff target symbol");
		var supportsFriendly = Method(companions, "Kratyr.Companions.StaffFriendlies", "Supports");
		foreach (var ability in Enum.GetValues(abilityType))
			Check((bool)supportsFriendly.Invoke(null, new[] { ability }) == (ability.ToString() is "Guardian" or "RevivalDuty"),
				"only abilities that accept a friendly recipient advertise the friendly mark");
		var planType = companions.GetType(network + "+TacticalPlan", true);
		var orderType = companions.GetType("Kratyr.Companions.TacticalOrder", true);
		var packetType = game.GetType("ZPackage", true);
		var id = Activator.CreateInstance(game.GetType("ZDOID", true), 11L, 3U);
		foreach (var (name, rank, size, stamp) in new[] { ("Hold", 0, 24, 0L), ("Rest", 27, 28, 0L), ("WorkDetail", 3, 28, 0L),
			("Cripple", 2, 28, 0L), ("BloodScent", 3, 28, 0L), ("Intimidate", 4, 28, 0L),
			("PackHunt", 6, 36, 17L), ("Haul", 1, 28, 0L), ("Forage", 10, 28, 0L), ("PreventBreeding", 1, 28, 0L), ("AllowBreeding", 1, 28, 0L), ("TreasureHunter", 5, 28, 0L), ("IronClimb", 1, 28, 0L) })
		{
			var plan = planType.GetConstructors(Members).Single().Invoke(new[] { Enum.Parse(orderType, name), 7L, id, rank, stamp, null });
			var packet = Activator.CreateInstance(packetType);
			Method(companions, planType.FullName, "Write").Invoke(plan, new[] { packet });
			Check((int)packetType.GetMethod("Size").Invoke(packet, null) == size, "ability ranks are present only in ability orders");
			packetType.GetMethod("SetPos").Invoke(packet, new object[] { 0 });
			var copy = Method(companions, planType.FullName, "Read").Invoke(null, new[] { packet });
			Check((int)planType.GetField("Rank", Members).GetValue(copy) == rank
				&& Equals(planType.GetField("Target", Members).GetValue(copy), id), "ability orders preserve rank and marked target");
			Check((long)planType.GetField("Stamp", Members).GetValue(copy) == stamp, "all Pack Hunt participants receive the same cast stamp");
		}
		var workIds = Array.CreateInstance(id.GetType(), 3);
		for (int i = 0; i < workIds.Length; i++) workIds.SetValue(Activator.CreateInstance(id.GetType(), 11L, (uint)(i + 3)), i);
		var work = planType.GetConstructors(Members).Single().Invoke(new[] { Enum.Parse(orderType, "WorkDetail"), 7L, id, 3, 0L, workIds });
		var workPacket = Activator.CreateInstance(packetType);
		Method(companions, planType.FullName, "Write").Invoke(work, new[] { workPacket });
		Check((int)packetType.GetMethod("Size").Invoke(workPacket, null) == 68, "rank-three staff Work Detail includes three ordered resource IDs");
		packetType.GetMethod("SetPos").Invoke(workPacket, new object[] { 0 });
		var receivedWork = Method(companions, planType.FullName, "Read").Invoke(null, new[] { workPacket });
		Check(((Array)planType.GetField("WorkQueue", Members).GetValue(receivedWork)).Cast<object>().SequenceEqual(workIds.Cast<object>()),
			"a staff work queue survives routing to the creature's network owner");
		var haul = planType.GetConstructors(Members).Single().Invoke(new[] { Enum.Parse(orderType, "Haul"), 7L, id, 1, 0L, workIds });
		var haulPacket = Activator.CreateInstance(packetType);
		Method(companions, planType.FullName, "Write").Invoke(haul, new[] { haulPacket });
		packetType.GetMethod("SetPos").Invoke(haulPacket, new object[] { 0 });
		var receivedHaul = Method(companions, planType.FullName, "Read").Invoke(null, new[] { haulPacket });
		Check(((Array)planType.GetField("WorkQueue", Members).GetValue(receivedHaul)).Cast<object>().SequenceEqual(workIds.Cast<object>()),
			"Haul preserves all three staff marks when routed to the network owner");
		var controls = Method(game, "Player", "SetControls");
		var staffControls = Method(companions, "Kratyr.Companions.CommandStaff", "BlockAttacks");
		Check(staffControls.GetParameters().Where(parameter => parameter.ParameterType == typeof(bool).MakeByRefType())
			.All(parameter => controls.GetParameters().Any(native => native.Name == parameter.Name && native.ParameterType == typeof(bool))),
			"Command Staff suppresses the native attack and block input parameters");
		Check(staffControls.GetParameters().Any(parameter => parameter.Name == "dodge" && parameter.ParameterType == typeof(bool).MakeByRefType()),
			"Command Staff can submit the native dodge control");
		const string trough = "Kratyr.Companions.FeedingTroughCompatibility", cargo = "Kratyr.Companions.WardenCargo";
		Calls(Method(companions, cargo, "CanMark"), trough, "IsBait", 1);
		Calls(Method(companions, cargo, "AvailableDrop"), trough, "IsBait", 1);
		Calls(Method(companions, cargo, "Update"), cargo, "AvailableDrop", 2);
		const string menu = "Kratyr.Companions.CompanionMenu";
		Calls(Method(companions, "Kratyr.Companions.CreaturePatches", "CameraCapturePrefix"), menu, "get_CapturesCursor", 1);
		Calls(Method(companions, menu, "get_CapturesCursor"), menu, "get_StaffMenuOpen", 1);
		const string marking = "Kratyr.Companions.CommandStaff";
		Calls(Method(companions, marking, "Update"), "Kratyr.Companions.AbilityUi", "RefreshTargets", 2);
		Calls(Method(companions, marking, "Update"), marking, "ToggleMark", 1);
		Calls(Method(companions, marking, "MountedSelection"), marking, "ToggleMark", 1);
		Calls(Method(companions, marking, "ToggleMark"), "Kratyr.Companions.AbilityUi", "RefreshTargets", 2);
		Calls(Method(companions, "Kratyr.Companions.CommandStaff", "Update"), "Kratyr.Companions.CommandStaff", "MarkFollowers", 1);
		Calls(Method(companions, "Kratyr.Companions.CommandStaff", "MarkFollowers"), network, "StaffTarget", 1);
		const string leadershipOrders = "Kratyr.Companions.LeadershipAbilities";
		Calls(Method(companions, network, "HandleStaffOrder"), leadershipOrders, "StaffLeadership", 1);
		Calls(Method(companions, network, "HandleTactical"), leadershipOrders, "StaffLeadership", 1);
		Calls(Method(companions, leadershipOrders, "StaffLeadership"), leadershipOrders, "DispatchOrders", 1);
		Calls(Method(companions, leadershipOrders, "DispatchOrder"), leadershipOrders, "DispatchOrders", 1);
		Calls(Method(companions, leadershipOrders, "DispatchOrders"), leadershipOrders, "ApplyHold", 1);
		Calls(Method(companions, leadershipOrders, "DispatchOrders"), "Kratyr.Companions.StaffFriendlies", "GuardTarget", 1);
		Calls(Method(companions, leadershipOrders, "ReceiveOrderApply"), "Kratyr.Companions.StaffFriendlies", "GuardTarget", 1);
		Calls(Method(companions, leadershipOrders, "DispatchOrders"), "Kratyr.Companions.Loyalty", "RefusesHold", 1);
		Calls(Method(companions, leadershipOrders, "ReceiveOrderApply"), "Kratyr.Companions.Loyalty", "RefusesHold", 0);
		Calls(Method(companions, leadershipOrders, "ReceiveOrderApply"), leadershipOrders, "ApplyHold", 1);
		Calls(Method(companions, leadershipOrders, "ApplyHold"), leadershipOrders, "SyncNativeHold", 1);
		Calls(Method(companions, "Kratyr.Companions.BehaviorPatches", "RestorePrefix"), leadershipOrders, "SyncNativeHold", 1);
		Calls(Method(companions, "Kratyr.Companions.CommandStaff", "PlaceGroundOrder"), network, "RequestStaffGroundOrder", 1);
		Calls(Method(companions, network, "DispatchStaffGround"), network, "StaffTarget", 1);
		Calls(Method(companions, network, "DispatchStaffGround"), network, "ApplyStaffGround", 1);
		Calls(Method(companions, network, "ReceiveStaffGroundApply"), network, "ApplyStaffGround", 1);
		Calls(Method(companions, network, "ApplyStaffGround"), network, "CanTakeStaffGroundOrder", 1);
		Calls(Method(companions, network, "ApplyStaffGround"), leadershipOrders, "OnStaffMoveAccepted", 1);
		Calls(Method(companions, leadershipOrders, "OnStaffMoveAccepted"), leadershipOrders, "MovementOverridesHold", 1);
		Calls(Method(companions, leadershipOrders, "OnStaffMoveAccepted"), leadershipOrders, "ApplyHold", 1);
		Calls(Method(companions, leadershipOrders, "ResetHoldOptions"), leadershipOrders, "MovementOverridesHold", 1);
		Calls(Method(companions, network, "ApplyStaffGround"), "Pathfinding", "FindValidPoint", 0);
		Calls(Method(companions, leadershipOrders, "ReceiveOrderApply"), leadershipOrders, "TryClearOrders", 1);
		var clear = Method(companions, leadershipOrders, "TryClearOrders");
		Calls(clear, "Kratyr.Companions.Loyalty", "RefusesHold", 1);
		Calls(clear, network, "ClearAssignedTasks", 1);
		Calls(clear, network, "CancelStaffTravel", 1);
		Calls(Method(companions, leadershipOrders, "HasCancelableOrder"), network, "HasGroundOrderFrom", 1);
		var cancelTravel=Method(companions,network,"CancelStaffTravel");
		Calls(cancelTravel,network,"ClearStaffGroundOrder",1);
		Calls(cancelTravel,"Kratyr.Companions.FollowerNavigation","ForgetStaffRoute",1);
		Calls(cancelTravel,"BaseAI","StopMoving",1);
		var cancelable = Method(companions, network, "CancelableTactic");
		foreach (var (task,expected) in new[] { ("Attack",true), ("Retreat",true), ("Rest",true), ("Haul",true),
			("WorkDetail",true), ("Stockpile",true), ("TreasureHunter",true), ("PackHunt",true), ("Cripple",true),
			("Trailblaze",false), ("IronClimb",false), ("BloodScent",false), ("WardenRally",false), ("Follow",false) })
			Check((bool)cancelable.Invoke(null,new[]{Enum.Parse(cancelable.GetParameters()[0].ParameterType,task)})==expected,"Clear orders eligibility for "+task);
		var applies = Method(companions, network, "TaskApplies");
		var taskType = applies.GetParameters()[0].ParameterType;
		var kindType = applies.GetParameters()[1].ParameterType;
		foreach (var (task, kind, eligible) in new[] { ("Rest", "Beast", true), ("Rest", "Enemy", false), ("Rest", "Construct", false),
			("Rest", "Summon", false), ("WorkDetail", "Enemy", true), ("WorkDetail", "Beast", false), ("Haul", "Construct", true), ("Attack", "Beast", true) })
			Check((bool)applies.Invoke(null, new[] { Enum.Parse(taskType, task), Enum.Parse(kindType, kind) }) == eligible, $"{task} applicability for {kind}");
		Calls(Method(companions, "Kratyr.Companions.CompanionContext", "Read"), network, "TaskApplies", 1);
		Calls(Method(companions, network, "AbilityFollower"), network, "AbilityApplies", 1);
		Calls(Method(companions, network, "TacticEnd"), network, "TaskApplies", 1);
		Calls(Method(companions, "Kratyr.Companions.SummonActions", "ReceiveSoulResult"), "Kratyr.Companions.PlayerAbilityCooldowns", "Record", 1);
		Calls(Method(companions, leadershipOrders, "ReceiveOrderCooldown"), "Kratyr.Companions.PlayerAbilityCooldowns", "Record", 1);
		const string gateNav = "Kratyr.Companions.FollowerNavigation";
		Check(Method(game,"Door","SetState").GetParameters().Single().ParameterType == typeof(int)
			&& game.GetType("BaseAI",true).GetField("m_lastFindPathTime",Members)?.FieldType == typeof(float),
			"Open gate hook and path cache match Valheim");
		Calls(Method(companions, network, "UpdateStaffGroundOrder"), gateNav, "StaffGate", 1);
		Calls(Method(companions, network, "UpdateStaffGroundOrder"), gateNav, "StaffGateBetween", 1);
		Calls(Method(companions,gateNav,"StaffGate"),gateNav,"SteerGate",1);
		Calls(Method(companions,gateNav,"Follow"),gateNav,"Navigate",1);
		Calls(Method(companions,gateNav,"StaffMove"),gateNav,"Navigate",1);
		Calls(Method(companions,gateNav,"Navigate"),gateNav,"SteerGate",1);
		Calls(Method(companions,gateNav,"Navigate"),gateNav,"Recover",1);
		Calls(Method(companions,network,"UpdateStaffGroundOrder"),gateNav,"StaffBlocked",1);
		Calls(Method(companions,network,"UpdateStaffGroundOrder"),network,"CancelStaffTravel",1);
		Calls(Method(companions,gateNav,"SteerGate"),gateNav,"TryGate",1);
		Calls(Method(companions,gateNav,"WalkGate"),gateNav,"IsOpen",2);
		Calls(Method(companions,gateNav,"ClearGateLeg"),"UnityEngine.Physics","CapsuleCast",1);
		Calls(Method(companions,gateNav,"ClearGateLeg"),"UnityEngine.Physics","Raycast",1);
		Calls(Method(companions, "Kratyr.Companions.FollowerNavigation", "FindWaypoint"), "Pathfinding", "GetPath", 1);
		Calls(Method(companions, "Kratyr.Companions.BehaviorPatches", "FollowCompanion"), gateNav, "BelowDrake", 1);
		Calls(Method(companions, gateNav, "BelowDrake"), "ZoneSystem", "GetGroundHeight", 1);
		Calls(Method(companions, gateNav, "BelowDrake"), gateNav, "DrakeFlight", 1);
		Calls(Method(companions, gateNav, "HopLedge"), "Character", "OnAutoJump", 1);
		Calls(Method(companions, gateNav, "WalkDungeonStep"), gateNav, "HopLedge", 1);
		Calls(Method(companions, gateNav, "TryRise"), gateNav, "HopLedge", 1);
		Calls(Method(companions, gateNav, "TryRise"), gateNav, "ApproachEdge", 1);
		Calls(Method(companions, "Kratyr.Companions.FadingPatches", "FixedUpdate"), leadershipOrders, "ReleaseFadingHold", 1);
		Calls(Method(companions, "Kratyr.Companions.FadingPatches", "DriftDown"), "UnityEngine.Rigidbody", "MovePosition", 1);
		Calls(Method(companions, "Kratyr.Companions.BehaviorPatches", "FollowCompanion"), gateNav, "TryRise", 1);
		Calls(Method(companions, "Kratyr.Companions.BehaviorPatches", "UpdatePostfix"), gateNav, "TryRise", 1);
		Calls(Method(companions, network, "UpdateStaffGroundOrder"), gateNav, "TryRise", 1);
		Calls(Method(companions, "Kratyr.Companions.FollowerNavigation", "LocalDungeonPath"), "Pathfinding", "GetPath", 1);
		foreach (string check in new[] { "Senses", "TargetPostfix", "RejectNativePursuit" })
			Calls(Method(companions, "Kratyr.Companions.BehaviorPatches", check), "Kratyr.Companions.FollowerNavigation", "DungeonPursuit", 1);
		Calls(Method(companions, network, "CanTakeStaffGroundOrder"), "Kratyr.Companions.CompanionMood", "Current", 1);
		Calls(Method(companions, network, "UpdateStaffGroundOrder"), leadershipOrders, "SetHoldPosition", 1);
		var aiUpdate = Method(companions, "Kratyr.Companions.BehaviorPatches", "UpdatePostfix");
		// Manual riding cancels queued ground travel. Both riders and held tames check Rest.
		Calls(aiUpdate, network, "CancelStaffTravel", 1);
		Calls(aiUpdate, network, "UpdateStaffGroundOrder", 1);
		Calls(aiUpdate, network, "Resting", 2);
		Calls(aiUpdate, network, "UpdateAbilityOrder", 3);
		Calls(aiUpdate, network, "TryForage", 1);
		const string packType = "Kratyr.Companions.WardenCargo";
		var breedingToggle = Enum.Parse(abilityType, "PreventBreeding");
		const string abilitiesClass = "Kratyr.Companions.CompanionAbilities";
		Check(Method(companions, abilitiesClass, "Kind").Invoke(null, new[] { breedingToggle }).ToString() == "Beast"
			&& (int)Method(companions, abilitiesClass, "UpgradeCost").Invoke(null, new object[] { breedingToggle, 0 }) == 0
			&& (int)Method(companions, abilitiesClass, "LocalRank").Invoke(null, new[] { breedingToggle }) == 1
			&& (int)Method(companions, abilitiesClass, "UpgradeCost").Invoke(null, new object[] { breedingToggle, 1 }) == 0
			&& (int)Method(companions, network, "AbilityRemaining").Invoke(null, new object[] { null, breedingToggle }) == 0,
			"Prevent Breeding is a free, already-unlocked Beastmaster toggle without a cooldown");
		const string chronicle = "Kratyr.Companions.Chronicle";
		Calls(Method(companions, network, "Tick"), chronicle, "Confirm", 1);
		Calls(Method(companions, network, "ReceiveSpecializationEncounter"), network, "CaptureChronicleKill", 1);
		Calls(Method(companions, "Kratyr.Companions.CombatTraining", "BeforeDeath"), network, "CaptureChronicleKill", 1);
		Calls(Method(companions, "Kratyr.Companions.SummonActions", "Finish"), chronicle, "Cast", 1);
		Calls(Method(companions, "Kratyr.Companions.LeadershipAbilities", "FinishOrder"), chronicle, "Cast", 1);
		Calls(Method(companions, "Kratyr.Companions.Deployment", "Spawn"), chronicle, "Animated", 1);
		Calls(Method(companions, "Kratyr.Companions.SoulEssence", "FinishFall"), chronicle, "Terminal", 1);
		Calls(companions.GetType("Kratyr.Companions.CompanionFading", true).GetMethod("Finalize", Members | BindingFlags.DeclaredOnly), chronicle, "Terminal", 1);
		Calls(Method(companions, "Kratyr.Companions.CompanionLoss", "Receive"), chronicle, "Loss", 1);
		var groupState = Method(companions, "Kratyr.Companions.AbilitySwitch", "FromCounts");
		foreach (var (paused, total, expected) in new[] { (0, 0, "Unavailable"), (0, 2, "Off"), (1, 2, "Mixed"), (2, 2, "On") })
			Check(groupState.Invoke(null, new object[] { paused, total }).ToString() == expected, "staff toggle state " + expected);
		var forage = Enum.Parse(abilityType, "Forage");
		Check((int)Method(companions, network, "AbilityCooldown").Invoke(null, new object[] { forage, 1 }) == 0
			&& (int)Method(companions, network, "AbilityRemaining").Invoke(null, new object[] { null, forage }) == 0,
			"Forage is independent of cooldowns, including old saved recovery times");
		Calls(Method(companions, packType, "Gather"), "Kratyr.Companions.BehaviorPatches", "HasCombatTarget", 1);
		Calls(Method(companions, packType, "Gather"), network, "CanGather", 1);
		Calls(Method(companions, packType, "Harvest"), network, "ValidHarvest", 1);
		Calls(Method(companions, packType, "Collect"), packType, "Write", 1);
		Calls(Method(companions, packType, "Collect"), network, "ReportForage", 1);
		Calls(Method(companions, packType, "RequestCargoEdit"), packType, "AllowedInPack", 1);
		Calls(Method(companions, packType, "UpdateCargo"), packType, "AllowedInPack", 1);
		Calls(Method(companions, packType, "AllowedInPack"), packType, "Edible", 1);
		Calls(Method(companions, packType, "AllowedInPack"), packType, "RefreshFoods", 0);
		Calls(Method(companions, leadershipOrders, "DispatchOrders"), leadershipOrders, "BlockOrder", 1);
		Calls(Method(companions, leadershipOrders, "ReceiveOrderApply"), leadershipOrders, "BlockOrder", 1);
		Calls(Method(companions, leadershipOrders, "ReceiveOrderResult"), leadershipOrders, "Cooldown", 1);
		Calls(Method(companions, network, "ValidateAbilityOrder"), "Kratyr.Companions.AbilityWork", "TryTarget", 1);
		const string harvesting = "Kratyr.Companions.AbilityWork";
		Calls(Method(companions, harvesting, "ReceiveFollowWork"), "ZDO", "IsOwner", 1);
		Calls(Method(companions, harvesting, "Assist"), "MonsterAI", "GetFollowTarget", 1);
		Calls(Method(companions, harvesting, "Assist"), harvesting, "TryTarget", 1);
		Calls(Method(companions, harvesting, "Assist"), harvesting, "Update", 1);
		Calls(Method(companions, "Kratyr.Companions.AbilityWork", "Update"), "IDestructible", "Damage", 1);
		Calls(Method(companions, harvesting, "Update"), harvesting, "FindSurface", 1);
		Calls(Method(companions, harvesting, "FindSurface"), harvesting, "TryStrikePoint", 1);
		Calls(Method(companions, harvesting, "FindSurface"), harvesting, "Live", 1);
		Calls(Method(companions, harvesting, "FindSurface"), "Kratyr.Companions.AbilityProgression", "WorkSectionCost", 1);
		Calls(Method(companions, network, "UpdateWorkQueue"), harvesting, "Update", 1);
		Calls(Method(companions, network, "StartAbilityOrder"), harvesting, "BeginOrder", 1);
		Calls(Method(companions, harvesting, "Update"), harvesting, "WorkerTool", 1);
		Calls(Method(companions, harvesting, "Update"), harvesting, "HasAccess", 1);
		Calls(Method(companions, "Kratyr.Companions.Loyalty", "Update"), "Kratyr.Companions.CompanionMood", "Repair", 1);
		Calls(Method(companions, "Kratyr.Companions.CompanionMood", "Repair"), "ZDO", "IsOwner", 1);
		Calls(Method(companions, "Kratyr.Companions.CompanionMood", "Repair"), "Kratyr.Companions.CompanionMood", "Clear", 1);
		Calls(Method(companions, network, "UpdateAbilityOrder"), "Kratyr.Companions.CreatureTraining", "Recover", 1);
		Calls(Method(companions, network, "UpdateAbilityOrder"), "Kratyr.Companions.AbilityProgression", "RestHeal", 1);
		Calls(Method(companions, "Kratyr.Companions.WardenCargo", "Update"), "ItemDrop", "RequestOwn", 1);
		Calls(Method(companions, "Kratyr.Companions.WardenCargo", "Spill"), "ItemDrop", "DropItem", 1);
		Calls(Method(companions, "Kratyr.Companions.WardenCargo", "OnDeath"), "Kratyr.Companions.CompanionFading", "NativeDeathAllowed", 1);
		Calls(Method(companions, menu, "DrawFadingPage"), "Kratyr.Companions.WardenCargoUi", "Draw", 1);
		Calls(Method(companions, "Kratyr.Companions.WardenCargo", "Stockpile"), "Container", "GetInventory", 1);
		Calls(Method(companions, "Kratyr.Companions.WardenCargo", "ShareChest"), "ZDO", "SetOwner", 1);
		Calls(Method(companions, "Kratyr.Companions.ProgressionPatches", "ApplyTrainedLevel"), "Character", "SetLevel", 1);
		Calls(Method(companions, "Kratyr.Companions.ProgressionPatches", "SyncReplicatedLevel"), "Character", "SetLevel", 0);
		var remoteLevel = Method(companions, "Kratyr.Companions.ProgressionPatches", "SyncReplicatedLevel");
		Calls(remoteLevel, "Kratyr.Companions.CreatureTraining", "Read", 0);
		Calls(remoteLevel, "ZDO", "Set", 0);
		Calls(remoteLevel, "Kratyr.Companions.ProgressionPatches", "UpdateStarCache", 1);
		Calls(remoteLevel, "Kratyr.Companions.GameAccess", "TryGetRemoteLevel", 1);
		Check(ReadInstructions(Method(companions, "Kratyr.Companions.GameAccess", "TryGetRemoteLevel"), out _).Any(i => i.operand is MethodInfo m && m.Name == "GetInt"
			&& m.DeclaringType.Name == "ZDO" && m.GetParameters().Last().IsOut), "Remote levels require an explicit replicated value.");
		System.Console.WriteLine("PASS ability order packets, resource damage, Rest recovery, and native cargo pickup and drops");
	}

	private static void VerifyMountMobility(Assembly game, Assembly zephyr, Assembly companions)
	{
		var controls = Method(game, "Player", "SetControls");
		Check(controls.GetParameters().Count(parameter => parameter.Name is "jump" or "run" && parameter.ParameterType == typeof(bool)) == 2,
			"native input exposes named jump and run controls");
		Calls(Method(game, "Sadle", "RPC_RequestControl"), "ZDO", "SetOwner", 1);
		Calls(Method(game, "Character", "Jump"), "Character", "ForceJump", 1);
		Calls(Method(game, "Character", "UpdateMotion"), "Character", "UpdateSwimming", 1);
		Method(game, "Character", "UpdateWater");
		Method(game, "Sadle", "UseStamina");
		var zephyrControls = Method(zephyr, "Zephyrfit.Taming.CommonMountActions", "Prefix");
		Check(zephyrControls.GetParameters().Any(parameter => parameter.Name == "jump" && parameter.ParameterType == typeof(bool).MakeByRefType()),
			"Zephyrfit reads the shared jump input after the Kratyr prefix");
		Calls(Method(companions, "Kratyr.Companions.MountMobility", "ControlsPrefix"), "Character", "Jump", 1);
		const string handling = "Kratyr.Companions.SpecializationPatches", breeding = "Kratyr.Companions.NaturalBreeding";
		foreach (var (type, target, transpiler, hook, expected) in new[]
		{
			("Sadle", "UpdateStamina", "MountRecoveryTranspiler", "ScaleMountRecovery", 2),
			("Tameable", "IsHungry", "HungerTranspiler", "FedDuration", 1),
			("BaseAI", "UpdateRegeneration", "RecoveryTranspiler", "HealOutOfCombat", 1)
		})
		{
			var code = ReadInstructions(Method(game, type, target), out _);
			var patched = (IEnumerable<CodeInstruction>)Method(companions, handling, transpiler).Invoke(null, new object[] { code });
			Check(patched.Count(i => i.operand is MethodInfo called && called.DeclaringType.FullName == handling && called.Name == hook) == expected,
				"specialization rewrites the installed " + target + " exactly once per supported path");
		}
		Calls(Method(game, "Sadle", "UseStamina"), "Sadle", "HaveStamina", 0);
		Method(zephyr, "Zephyrfit.Taming.MatingAuthority", "Ready");
		Calls(Method(companions, breeding, "BreederCanUpdate"), "Kratyr.Companions.Beastmaster", "BreedingPaused", 1);
		Calls(Method(companions, "Kratyr.Companions.Specializations", "BreedingAllowed"), "Kratyr.Companions.Beastmaster", "BreedingPaused", 1);
		Calls(Method(companions, breeding, "ProviderReadinessPostfix"), "Kratyr.Companions.Specializations", "BreedingAllowed", 1);
		System.Console.WriteLine("PASS saddle ownership, mount jump, swimming and Zephyrfit input contracts");
	}

	private static void VerifyPackContracts(Assembly game, Assembly companions)
	{
		if (references.TryGetValue("ExpandWorldPrefabs", out var expandPath) &&
			companions.GetType("Kratyr.Companions.Plugin", true).GetField("Version", Members).GetRawConstantValue() is not "0.4.2")
		{
			var expand = Load(expandPath);
			var release = Method(game, "ZDOMan", "ReleaseNearbyZDOS");
			var protect = Method(companions, "Kratyr.Companions.RecallContent", "PinBankOwnership");
			var delayedPatch = Method(expand, "ExpandWorld.Prefab.DelayedOwnerReleasePatch", "Transpiler");
			var delayedSetter = Method(expand, "ExpandWorld.Prefab.DelayedOwner", "ReleaseSetOwner");
			var nativeSetter = Method(game, "ZDO", "SetOwner");
			var install = Method(companions, "Kratyr.Companions.RecallContent", "Install");
			Check(ReadInstructions(install, out _).Any(i => Equals(i.operand, "expand_world_prefabs")),
				"recall bank orders after Expand World Prefabs");

			var native = Rewrite(protect, ReadInstructions(release, out _));
			Check(native.Count(i => (i.operand as MethodInfo)?.Name == "SetSectorOwner") == 2,
				"both native sector assignments guard the recall bank");
			Check(ReadInstructions(delayedPatch, out _).Any(i => Equals(i.operand, "ReleaseSetOwner")),
				"Expand World Prefabs uses its delayed setter");
			var expanded = ReadInstructions(release, out _);
			foreach (var instruction in expanded.Where(i => i.Calls(nativeSetter)))
			{
				instruction.opcode = OpCodes.Call;
				instruction.operand = delayedSetter;
			}
			var combined = Rewrite(protect, expanded);
			Check(combined.Count(i => (i.operand as MethodInfo)?.Name == "SetDelayedSectorOwner") == 2,
				"both delayed sector assignments guard the recall bank");
			Check(ReadInstructions(Method(companions, "Kratyr.Companions.RecallContent", "SetDelayedSectorOwner"), out _)
				.Any(i => (i.operand as MethodInfo)?.Name == "Invoke"), "guard delegates ordinary assignments to Expand World Prefabs");
			System.Console.WriteLine("PASS recall bank with native and Expand World Prefabs ownership");
		}

		if (references.TryGetValue("NetworkPerformanceSystem", out var networkPath) &&
			references.TryGetValue("SteadyFrame", out var steadyPath))
		{
			var network = Load(networkPath);
			var steady = Load(steadyPath);
			var send = Method(game, "ZDOMan", "SendZDOs");
			var window = Method(network, "NetworkPerformanceSystem.Patches.SendWindowPatches", "SizeWindowByRtt");
			var windowFor = Method(network, "NetworkPerformanceSystem.Runtime.SendWindow", "For");
			Check(ReadInstructions(window, out _).Any(i => Equals(i.operand, "For")), "NPS uses adaptive window sizing");
			var nativeCode = ReadInstructions(send, out _);
			var adaptiveCode = ReadInstructions(send, out _);
			foreach (var instruction in adaptiveCode.Where(i => Equals(i.operand, 10240)))
			{
				instruction.opcode = OpCodes.Call;
				instruction.operand = windowFor;
			}
			const string boost = "SteadyFrame.Transitions.Patch_ZDOMan_SendZDOs_Boost";
			var queue = Method(steady, boost, "QueueLocal");
			var budget = Method(steady, boost, "BudgetSite");
			Check(FindBudget(nativeCode) >= 0, "SteadyFrame can find the native budget");
			Check(FindBudget(adaptiveCode) < 0, "NPS adaptive sizing replaces the budget SteadyFrame expects");
			System.Console.WriteLine("PASS SteadyFrame budget with and without NPS's send-window rewrite");

			int FindBudget(List<CodeInstruction> code) =>
				(int)budget.Invoke(null, new[] { (object)code, queue.Invoke(null, new object[] { code }) });
		}

		static List<CodeInstruction> Rewrite(MethodInfo method, List<CodeInstruction> code) =>
			((IEnumerable<CodeInstruction>)method.Invoke(null, new object[] { code })).ToList();
	}

	private static void VerifyMultiplayerStability(Assembly companions)
	{
		const string ns = "Kratyr.Companions.";
		var registration = ReadInstructions(Method(companions, ns + "CompanionNetwork", "Register"), out _);
		int clear = registration.FindIndex(i => i.operand is MethodInfo m && m.Name == "ClearState");
		int bind = registration.FindIndex(i => i.operand is MethodInfo m && m.Name == "Register" && m.DeclaringType.Name == "SoulEssence");
		Check(clear >= 0 && bind > clear && registration.FindLastIndex(i => i.operand is MethodInfo m && m.Name == "ClearState") == clear,
			"world reset must precede wallet registration");
		var receipt = Method(companions, ns + "SoulEssence", "HasDeathReceipt");
		bool Paid(string wallet, string stable, string id) => (bool)receipt.Invoke(null, new object[] { wallet, stable, id });
		Check(Paid("|1:42|", "f.7", "1:42") && Paid("|1:42~f.7|", "f.7", "1:99")
			&& Paid("|1:42~f.7|", "1:42", "1:42") && !Paid("|1:42~f.7|", "f.8", "1:42")
			&& !Paid("|1:420~f.70|", "f.7", "1:42") && !Paid("|", "f.7", "1:42"),
			"legacy, remapped, duplicate, partial split and unrelated Soul Essence receipts");
		Calls(Method(companions, ns + "Plugin", "Update"), "HarmonyLib.Harmony", "UnpatchSelf", 0);
		Calls(Method(companions, ns + "RecallNetwork", "TeleportStarted"), ns + "CompanionFading", "SyncRevivalPosition", 1);
		Calls(Method(companions, ns + "RecallNetwork", "TeleportUpdated"), ns + "CompanionFading", "SyncRevivalPosition", 1);
		System.Console.WriteLine("PASS multiplayer initialization, death receipts, portal synchronization and update fault isolation.");
	}

	private static void VerifyZephyrfitMountRegistry(Assembly zephyr)
	{
		var tweaks = Load(Path.GetFullPath("KratyrTweaks/bin/Release/net48/KratyrTweaks.dll"));
		var compatibility = tweaks.GetType("KratyrTweaks.Features.ZephyrfitMountRegistryCompatibility");
		if (compatibility == null) return;

		const string ns = "Zephyrfit.Taming.";
		var snapshotType = zephyr.GetType(ns + "MountRegistrySnapshot", true);
		var recordType = zephyr.GetType(ns + "MountSpeciesRecord", true);
		var speciesField = snapshotType.GetField("species", Members);
		var prefabField = recordType.GetField("prefab", Members);
		var nameField = recordType.GetField("name", Members);
		var serialize = Method(zephyr, ns + "PresetJson", "ToJson").MakeGenericMethod(snapshotType);
		var snapshotValid = Method(zephyr, ns + "MountRegistrySnapshot", "Valid");
		var recordValid = Method(zephyr, ns + "MountSpeciesRecord", "Valid");
		var nativeReceive = Method(zephyr, ns + "MountRegistry", "Receive");
		var tick = Method(zephyr, ns + "MountRegistry", "Tick");
		var originalTick = ReadInstructions(tick, out _);
		var guardedTick = ((IEnumerable<CodeInstruction>)compatibility.GetMethod("GuardClientQuery", Members)
			.Invoke(null, new object[] { originalTick, tick })).ToList();
		var guard = compatibility.GetMethod("WaitForWorldOrPeer", Members);
		Check(guardedTick.Count == originalTick.Count + 1 &&
			guardedTick.Count(i => Equals(i.operand, guard)) == 1 &&
			guardedTick.Where(i => !Equals(i.operand, guard)).SequenceEqual(originalTick),
			"installed Zephyrfit mount query is deferred without changing registration or snapshot processing");
		Check(snapshotValid.GetMethodBody().ExceptionHandlingClauses.Count == 0,
			"Zephyrfit snapshot validator has no exception blocks to re-emit");
		Check(ReadInstructions(snapshotValid, out _).Count(i => i.opcode == OpCodes.Ldc_I4 && Equals(i.operand, 256)) == 1,
			"Zephyrfit native registry limit");
		Check(ReadInstructions(nativeReceive, out _).Count(i => i.opcode == OpCodes.Ldc_I4 && Equals(i.operand, 262144)) == 1,
			"Zephyrfit native registry transfer limit");

		foreach (var (field, value) in new (string, object)[]
		{
			("speciesField", speciesField), ("prefabField", prefabField), ("serialize", serialize),
			("speciesValid", recordValid)
		}) compatibility.GetField(field, Members).SetValue(null, value);
		var limit = compatibility.GetMethod("SpeciesLimit", Members);
		var filter = compatibility.GetMethod("RemoveInvalidSpecies", Members);
		var snapshot = Activator.CreateInstance(snapshotType, nonPublic: true);
		snapshotType.GetField("scope", Members).SetValue(snapshot, "0123456789abcdef0123456789abcdef:123");
		var species = (IList)speciesField.GetValue(snapshot);

		object AddSpecies(string name = "")
		{
			var record = Activator.CreateInstance(recordType, nonPublic: true);
			prefabField.SetValue(record, "Mount_" + species.Count);
			nameField.SetValue(record, name);
			species.Add(record);
			return record;
		}

		for (int i = 0; i < 256; i++) AddSpecies();
		Check((bool)snapshotValid.Invoke(snapshot, null), "a valid native mount snapshot");
		var invalid = AddSpecies();
		recordType.GetField("levelCap", Members).SetValue(invalid, 0);
		var rejected = (List<string>)filter.Invoke(null, new object[] { species });
		Check(rejected.SequenceEqual(new[] { "Mount_256" }) && (bool)snapshotValid.Invoke(snapshot, null) &&
			species.Count == 256 && !species.Contains(invalid),
			"the host isolates invalid entries without losing the valid registry");
		AddSpecies();
		Check(!(bool)snapshotValid.Invoke(snapshot, null) && (int)limit.Invoke(null, new[] { snapshot }) == 1024,
			"the pack can exceed 256 mount species within Zephyrfit's transfer limit");
		while (species.Count < 1024) AddSpecies(new string('x', 256));
		Check((int)limit.Invoke(null, new[] { snapshot }) == 256, "large registry payloads respect the original receiver limit");
		AddSpecies();
		Check((int)limit.Invoke(null, new[] { snapshot }) == 256, "mount registry count remains bounded");
		System.Console.WriteLine("PASS Zephyrfit mount registry limits and invalid host entries");
	}

	private static void VerifyHealth(Assembly game, Assembly zephyr, Assembly star, Assembly companions)
	{
		Calls(Method(game, "Character", "SetLevel"), "Character", "SetupMaxHealth", 1);
		Calls(Method(game, "Character", "SetMaxHealth"), "Character", "SetHealth", 1);
		Calls(Method(companions, "Kratyr.Companions.ProgressionPatches", "SetSlsMaximum"), "Kratyr.Companions.ConstructPatches", "AllowPrefabHealth", 1);
		Calls(Method(game, "Character", "SetupMaxHealth"), "Character", "GetMaxHealthBase", 1);
		Calls(Method(game, "Character", "SetupMaxHealth"), "Character", "SetMaxHealth", 1);
		Calls(Method(game, "Attack", "ModifyDamage"), "Attack", "GetLevelDamageFactor", 1);
		var damage = ReadInstructions(Method(game, "Attack", "ModifyDamage"), out _);
		int levelFactor = damage.FindIndex(i => i.operand is MethodInfo method && method.Name == "GetLevelDamageFactor");
		Check(levelFactor > 0 && damage[levelFactor + 1].operand is MethodInfo scale && scale.DeclaringType.Name == "DamageTypes" && scale.Name == "Modify"
			&& damage.FindIndex(i => i.operand is MethodInfo method && method.Name == "GetHealthPercentage") > levelFactor,
			"the creature damage bonus has a native entry point after weapon scaling and before health-based scaling");
		Calls(Method(game, "Tameable", "TameAllInArea"), "Tameable", "Tame", 1);
		Calls(Method(game, "Tameable", "Tame"), "MonsterAI", "MakeTame", 1);
		Calls(Method(game, "Tameable", "Tame"), "Character", "SetMaxHealth", 0);
		Calls(Method(game, "Character", "RPC_Heal"), "Character", "SetHealth", 1);
		const string sexStats = "Zephyrfit.Taming.SexStats";
		Calls(Method(zephyr, sexStats, "Refresh"), "Character", "GetMaxHealth", 1);
		Calls(Method(zephyr, sexStats, "NativeHealth"), sexStats, "HealthFactor", 1);
		foreach (var name in new[] { "GetMaxHealth", "GetHealth", "SetMaxHealth", "SetHealth" })
			Calls(Method(zephyr, sexStats, "NativeHealth"), "Character", name, 1);
		var spawnRoll = Method(star, "StarLevelSystem.modules.Spawnrate", "CheckSetApplySpawnrate");
		var guard = Method(companions, "Kratyr.Companions.ProgressionPatches", "AllowSpawnRoll");
		Check(spawnRoll.IsStatic && spawnRoll.ReturnType == typeof(bool) && spawnRoll.GetParameters().Length == 2
			&& spawnRoll.GetParameters()[0].ParameterType == guard.GetParameters()[0].ParameterType
			&& spawnRoll.GetParameters()[1].ParameterType.FullName == "StarLevelSystem.common.DataObjects+CharacterCacheEntry"
			&& guard.GetParameters()[1].ParameterType == typeof(bool).MakeByRefType(),
			"StarLevelSystem golem spawn guard matches the installed spawn multiplier");
		const string starHealth = "StarLevelSystem.modules.Health.HealthModifications";
		const string progression = "Kratyr.Companions.StarHealthContract";
		var versionCheck = Method(companions, progression, "SupportsStarHealthVersion");
		Check((bool)versionCheck.Invoke(null, new object[] { "1.36.1" }) && (bool)versionCheck.Invoke(null, new object[] { "1.37.1" })
			&& !(bool)versionCheck.Invoke(null, new object[] { "1.37.2" }) && !(bool)versionCheck.Invoke(null, new object[] { "1.36.2" }),
			"the inspected StarLevelSystem release is supported and unknown releases still fail closed");
		var healthCode = ReadInstructions(Method(star, starHealth, "ApplyHealthModifications"), out _);
		var contract = Method(companions, progression, "ValidStarHealthContract");
		Check((bool)contract.Invoke(null, new object[] { healthCode }), "the installed StarLevelSystem DLL matches the runtime health contract");
		healthCode.RemoveAll(i => i.operand is MethodInfo called && called.Name == "SetMaxHealth");
		Check(!(bool)contract.Invoke(null, new object[] { healthCode }), "a changed StarLevelSystem health write is rejected");
		const string tamed = "Kratyr.Companions.TamedProgression", network = "Kratyr.Companions.CompanionNetwork";
		Calls(Method(companions, network, "ReceiveBoundsRequest"), tamed, "NotePeer", 1);
		Calls(Method(companions, tamed, "NotePeer"), tamed, "CheckPeers", 1);
		Calls(Method(companions, tamed, "CheckPeers"), "ZNetPeer", "IsReady", 1);
		foreach (var name in new[] { "GetMaxHealth", "SetMaxHealth", "GetHealth", "SetHealth", "Heal" })
			Calls(Method(star, starHealth, "ApplyHealthModifications"), "Character", name, 1);
		const string starCache = "StarLevelSystem.Data.CompositeLazyCache";
		var zdoId = Method(game, "Character", "GetZDOID").ReturnType;
		var lookup = star.GetType(starCache, true).GetMethod("GetCacheEntry", Members, null, new[] { zdoId }, null);
		Check(lookup?.IsStatic == true && lookup.ReturnType == Method(star, starHealth, "ApplyHealthModifications").GetParameters()[1].ParameterType,
			"health recheck uses the existing SLS cache entry");
		var cacheMethods = star.GetType(starCache, true).GetMethods(Members)
			.Where(method => method.Name is "StartZOwnerCreatureRoutines" or "ApplyRolledLevel");
		Check(cacheMethods.Any(method => ReadInstructions(method, out _)
			.Any(i => i.opcode == OpCodes.Stfld && i.operand is FieldInfo field && field.DeclaringType.Name == "Character" && field.Name == "m_level")),
			"StarLevelSystem can assign a level directly without native health setup");
		Calls(Method(star, "StarLevelSystem.modules.Damage.DamagePatches+ModifyDamagePerLevel", "Prefix"),
			"StarLevelSystem.modules.Damage.DamagePatches+ModifyDamagePerLevel", "DetermineDamageFactor", 1);
		if (references.TryGetValue("EpicLoot", out var epic))
		{
			var epicAssembly = Load(epic);
			var prefix = Method(epicAssembly, "EpicLoot.MagicItemEffects.ModifySummonHealth", "Prefix");
			var epicSetup = Method(epicAssembly, "EpicLoot.MagicItemEffects.ModifySummonDamage+SetupSummonDamagePatch", "Postfix");
			Calls(epicSetup, "Character", "SetMaxHealth", 1);
			Check(ReadInstructions(epicSetup, out _).Any(i => Equals(i.operand, "el-msh")), "Epic Loot initializes its summon health key before the maximum write");
			Check(ReadInstructions(prefix, out _).Any(i => Equals(i.operand, "el-msh")), "Epic Loot persisted summon multiplier contract");
		}
		System.Console.WriteLine("PASS native, Zephyrfit, StarLevelSystem and optional Epic Loot stat contracts");
	}

	private static void VerifyNames(Assembly game, Assembly zephyr, Assembly star, Assembly companions)
	{
		Calls(Method(zephyr, "Zephyrfit.Taming.DeerHoverName", "Postfix"), "Zephyrfit.Taming.DeerTraits", "NameKey", 1);
		Calls(Method(zephyr, "Zephyrfit.Taming.DeerTameName", "Postfix"), "Zephyrfit.Taming.DeerTraits", "NameKey", 1);
		Calls(Method(zephyr, "Zephyrfit.Taming.OverheadSex", "Postfix"), "Zephyrfit.Taming.BreedingPresentation", "Sex", 1);
		Calls(Method(zephyr, "Zephyrfit.Taming.BreedingPresentation", "Hover"), "Zephyrfit.Taming.BreedingPresentation", "Sex", 1);
		Calls(Method(game, "Tameable", "GetHoverText"), "Tameable", "GetName", 1);
		const string starModifiers = "StarLevelSystem.modules.Modifiers.CreatureModifiers";
		Calls(Method(star, starModifiers, "BuildCreatureLocalizableName"), starModifiers, "CustomOrDefaultName", 2);
		const string bridge = "Kratyr.Companions.StarLevelNameCompatibility";
		var native = Method(star, "StarLevelSystem.modules.UI.UIPatches+DisplayCreatureNameChanges", "Prefix");
		var original = ReadInstructions(native, out _);
		var patched = ((IEnumerable<CodeInstruction>)Method(companions, bridge, "PreserveModifiers").Invoke(null, new object[] { original })).ToList();
		int nickname = patched.FindIndex(i => i.operand is MethodInfo m && m.DeclaringType.FullName == bridge && m.Name == "ReadDecoratedNickname");
		Check(nickname > 4 && patched[nickname - 1].opcode == OpCodes.Ldarg_0
			&& patched[nickname - 4].operand is FieldInfo key && key.Name == "s_tamedName",
			"StarLevelSystem nickname read receives the decorated name and source creature");
		var starReader = Method(star, "StarLevelSystem.API", "GetCreaturesModifiers");
		Check(starReader.IsStatic && starReader.ReturnType == typeof(Dictionary<string, int>)
			&& starReader.GetParameters().Single().ParameterType == game.GetType("Character"), "StarLevelSystem active modifier API");
		const string creaturePage = "Kratyr.Companions.CompanionMenu";
		Calls(Method(companions, creaturePage, "RefreshDetails"), "Kratyr.Companions.CreaturePageModifiers", "Read", 1);
		Calls(Method(companions, creaturePage, "DrawCreaturePage"), creaturePage, "DrawModifiers", 1);
		if (references.TryGetValue("EliteCreaturesReborn", out var elite))
		{
			var eliteAssembly = Load(elite);
			const string traitsType = "EliteCreaturesReborn.Traits.CreatureTraits";
			Calls(Method(eliteAssembly, "EliteCreaturesReborn.Patches.HoverNamePatch", "Decorate"), "EliteCreaturesReborn.Display.NameMemo", "Decorate", 1);
			Calls(Method(eliteAssembly, "EliteCreaturesReborn.Display.Naming", "Decorate"), traitsType, "Active", 1);
			var traits = Activator.CreateInstance(eliteAssembly.GetType(traitsType), 2, 0);
			var add = Method(eliteAssembly, traitsType, "Add");
			var mutation = add.GetParameters().Single().ParameterType;
			add.Invoke(traits, new[] { Enum.Parse(mutation, "Blinking") });
			add.Invoke(traits, new[] { Enum.Parse(mutation, "Plated") });
			var active = ((IEnumerable)Method(eliteAssembly, traitsType, "Active").Invoke(traits, null)).Cast<object>().Select(value => value.ToString());
			Check(new HashSet<string>(active).SetEquals(new[] { "Blinking", "Plated" }), "active mutation enumeration uses the selected creatureâ€™s traits");
		}
		System.Console.WriteLine("PASS naming and decorator contracts");
	}

	private static void Calls(MethodInfo target, string owner, string name, int count)
		=> Check(ReadInstructions(target, out _).Count(i => i.operand is MethodInfo called
			&& called.DeclaringType.FullName == owner && called.Name == name) == count, $"{target.DeclaringType.Name}.{target.Name} -> {owner}.{name}");

	private static void VerifyNativeReferences(Assembly plugin, string nativeAssembly)
	{
		using var module = ModuleDefinition.ReadModule(plugin.Location);
		int count = 0;
		foreach (var type in AllTypes(module.Types))
		foreach (var method in type.Methods.Where(method => method.HasBody))
		foreach (var reference in method.Body.Instructions.Select(i => i.Operand).OfType<MemberReference>())
		{
			if (reference is TypeReference || reference.DeclaringType?.Scope.Name != nativeAssembly) continue;
			var context = plugin.ManifestModule.ResolveMethod(method.MetadataToken.ToInt32());
			plugin.ManifestModule.ResolveMember(reference.MetadataToken.ToInt32(), context.DeclaringType.GetGenericArguments(),
				context is MethodInfo generic ? generic.GetGenericArguments() : Type.EmptyTypes);
			count++;
		}
		System.Console.WriteLine($"PASS {plugin.GetName().Name} links to {count} native method and field references.");
	}

	private static IEnumerable<TypeDefinition> AllTypes(IEnumerable<TypeDefinition> roots)
	{
		foreach (var root in roots)
		{
			yield return root;
			foreach (var nested in AllTypes(root.NestedTypes)) yield return nested;
		}
	}

	private static Assembly Load(string path) => AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
	private static MethodInfo Method(Assembly assembly, string type, string name)
		=> assembly.GetType(type, true).GetMethod(name, Members) ?? throw new MissingMethodException(type, name);

	private static List<CodeInstruction> ReadInstructions(MethodInfo method, out ILGenerator generator)
	{
		using var module = ModuleDefinition.ReadModule(method.Module.FullyQualifiedName);
		var definition = (MethodDefinition)module.LookupToken(method.MetadataToken);
		var emit = new DynamicMethod("Labels", typeof(void), Type.EmptyTypes).GetILGenerator();
		generator = emit;
		var opcodes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
			.Where(f => f.FieldType == typeof(OpCode)).Select(f => (OpCode)f.GetValue(null)).ToDictionary(op => op.Value);
		var labels = new Dictionary<Mono.Cecil.Cil.Instruction, Label>();
		var locals = method.GetMethodBody().LocalVariables.Select(local => emit.DeclareLocal(local.LocalType, local.IsPinned)).ToArray();
		Label Target(Mono.Cecil.Cil.Instruction instruction)
		{
			if (!labels.TryGetValue(instruction, out var label)) labels[instruction] = label = emit.DefineLabel();
			return label;
		}
		var code = definition.Body.Instructions.Select(instruction => new CodeInstruction(opcodes[instruction.OpCode.Value], instruction.Operand switch
		{
			Mono.Cecil.Cil.Instruction target => Target(target),
			Mono.Cecil.Cil.Instruction[] targets => targets.Select(Target).ToArray(),
			Mono.Cecil.Cil.VariableDefinition local => locals[local.Index],
			ParameterDefinition parameter => parameter.Index + (method.IsStatic ? 0 : 1),
			MethodReference member => method.Module.ResolveMethod(member.MetadataToken.ToInt32()),
			FieldReference member => method.Module.ResolveField(member.MetadataToken.ToInt32()),
			TypeReference member => method.Module.ResolveType(member.MetadataToken.ToInt32()),
			_ => instruction.Operand
		})).ToList();
		foreach (var (instruction, label) in labels) code[definition.Body.Instructions.IndexOf(instruction)].labels.Add(label);
		return code;
	}

	private static void Check(bool supported, string description)
	{
		if (!supported) throw new InvalidOperationException(description);
	}
}
