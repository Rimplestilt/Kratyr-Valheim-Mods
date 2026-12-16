using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Kratyr.Taming;

internal static class Program
{
	private static int checks;
	private static void Check(bool value, string name)
	{
		if (!value) throw new Exception(name);
		checks++;
	}

	private static void Reject(string yaml, string name)
	{
		try { SpeciesDocument.Parse(yaml); }
		catch (Exception) { Check(true, name); return; }
		throw new Exception("Accepted invalid input: " + name);
	}

	private static void CheckTack()
	{
		var assembly = typeof(MountEquipment).Assembly;
		foreach (var name in new[] { "KT_Hide.png", "KT_MakeshiftSaddle_Icon.png", "KT_Saddlebags_Icon.png" })
		{
			using var image = assembly.GetManifestResourceStream("KratyrTaming." + name);
			Check(image != null && image.ReadByte() == 137 && image.ReadByte() == 80, "embedded tack texture " + name);
		}
		using var stream = assembly.GetManifestResourceStream("KratyrTaming.Tack.meshes");
		using var reader = new BinaryReader(stream);
		foreach (var spec in new[] { (1464,.695,.585,.770), (1192,1.024,.396,.382) })
		{
			int vertices = reader.ReadUInt16(), indices = reader.ReadUInt16();
			Check(vertices > 0 && indices == spec.Item1 * 3, "tack triangle counts");
			var min = new[] { 1f,1f,1f };
			var max = new[] { -1f,-1f,-1f };
			bool valid = true;
			for (int i=0;i<vertices;i++)
			{
				for (int axis=0;axis<3;axis++)
				{
					float point = reader.ReadSingle();
					min[axis] = Math.Min(min[axis],point);
					max[axis] = Math.Max(max[axis],point);
				}
				float x=reader.ReadSingle(), y=reader.ReadSingle(), z=reader.ReadSingle();
				valid &= Math.Abs(x*x+y*y+z*z-1)<.001;
				for (int u=0;u<2;u++) valid &= Math.Abs(reader.ReadSingle()-.5f)<.501f;
			}
			for (int i=0;i<indices;i++) valid &= reader.ReadUInt16()<vertices;
			Check(valid, "tack normals, atlas coordinates and indices");
			Check(Math.Abs(max[0]-min[0]-spec.Item2)<.002 && Math.Abs(max[1]-min[1]-spec.Item3)<.002 &&
				Math.Abs(max[2]-min[2]-spec.Item4)<.002, "tack metre dimensions");
			Check(spec.Item1==1464 ? min[1]<-.35 && max[1]>.2 : max[2]<-.13, "stirrups below seat and bags behind saddle");
		}
		Check(stream.Position==stream.Length,"complete tack mesh library");
	}

	private static void CheckJumpRise()
	{
		foreach (var species in new[] {"Wolf","Bjorn"})
		{
			var p=MountProfiles.For(species);
			Check(p.JumpMomentum(0,0,1,0,.02f)==(0f,0f), species+" stationary jump stays in place");
			Check(p.JumpMomentum(1,2,0,1,.02f)==(1f,2f), species+" slow jump preserves movement");
			Check(p.JumpMomentum(-2,1,1,0,.02f)==(-2f,1f), species+" jumping never reverses momentum");
			Check(p.JumpMomentum(9,2,1,0,.02f)==(p.JumpSpeed,2f), species+" sprint only capped forward");
		}
		foreach (float gravity in new[] {-9.81f,-20f})
		foreach (float dt in new[] {1f/30,1f/50,1f/60})
		foreach (float target in new[] {.71f,1.58f,.01f,3f})
		{
			float v=MountProfile.UpwardSpeed(target,gravity,dt), peak=0, y=0;
			for (int i=0;i<300 && v>0;i++)
			{
				v+=gravity*dt;
				y+=v*dt;
				peak=Math.Max(peak,y);
			}
			Check(Math.Abs(target-peak)<.0001f, "fixed-step vertical rise " + target);
		}
		Check(MountProfile.UpwardSpeed(0,-9.81f,.02f)==0 && MountProfile.UpwardSpeed(1,0,.02f)==0 &&
			MountProfile.UpwardSpeed(1,-9.81f,0)==0, "no launch without height, gravity and physics step");
	}

	private static void CheckTroughArt()
	{
		var recipe=FeedingTrough.Recipe();
		Check(recipe.Enabled && recipe.PieceTable==Jotunn.Configs.PieceTables.Hammer && recipe.Category=="Misc" &&
			recipe.Usage.SequenceEqual(new[]{"Misc","Storage","Furniture"}),"trough hammer category and explicit usage filters");
		var wood=recipe.Requirements.Single();
		Check(string.IsNullOrEmpty(recipe.CraftingStation) && wood.Item=="Wood" && wood.Amount==12 && wood.Recover,
			"trough without workbench and recoverable wood cost");
        Check(!TroughArt.IsWood("snow_flat") && TroughArt.IsWood("woodchest") &&
            TroughArt.IsWood("woodchest (Instance)"),"trough wood excludes displaced metallic snow");
		Check(Math.Abs(FeedingTrough.HalfLength-.8f)<.001f && Math.Abs(FeedingTrough.HalfWidth-.392f)<.001f,
            "compact feeding trough footprint and approach edges");
        var assembly = typeof(FeedingTrough).Assembly;
		foreach (var name in new[] { "KT_Atlas.png", "KT_Icon.png" })
		{
			using var image = assembly.GetManifestResourceStream("KratyrTaming." + name);
			Check(image != null && image.ReadByte() == 137 && image.ReadByte() == 80, "embedded trough texture " + name);
		}
		using var stream = assembly.GetManifestResourceStream("KratyrTaming.Trough.meshes");
		using var reader = new BinaryReader(stream);
		foreach (int triangles in new[] { 1068, 120, 240, 240, 240, 180, 120, 140 })
		{
			int vertices = reader.ReadUInt16(), indices = reader.ReadUInt16();
			Check(vertices > 0 && indices == triangles * 3, "trough mesh counts and sample order");
			float min = float.MaxValue, max = float.MinValue;
			for (int i = 0; i < vertices; i++)
			{
				reader.ReadSingle();
				float y = reader.ReadSingle();
				min = Math.Min(min, y);
				max = Math.Max(max, y);
				stream.Position += 24;
			}
			Check(Math.Abs(min) < .0001 && max > .1f, "trough base and sample height");
			bool valid = true;
			for (int i = 0; i < indices; i++) valid &= reader.ReadUInt16() < vertices;
			Check(valid, "valid mesh indices");
		}
		Check(stream.Position == stream.Length, "complete trough mesh library");
		foreach (int count in new[] { 0, 1, 25, 26, 50, 51, 75, 76, 100 })
			Check(TroughFoodDisplay.Encode(TroughFoodDisplay.Kind.Meat, count, 100) ==
				(count == 0 ? 0 : 4 + (count - 1) / 25), "trough stack height " + count);
		Check(TroughFoodDisplay.Category("NeckTail") == TroughFoodDisplay.Kind.Meat &&
			TroughFoodDisplay.Category("CustomFood") == TroughFoodDisplay.Kind.Mixed, "visual food categories");
	}

	private static void Main(string[] args)
	{
		string game = args.Length > 0 ? args[0] : @"C:\Program Files (x86)\Steam\steamapps\common\Valheim";
		string profile = args.Length > 1 ? args[1] : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
			@"com.kesomannen.gale\valheim\profiles\1.0-modded");
		string managed = Path.Combine(game, @"valheim_Data\Managed");
		string be = Path.Combine(profile, "BepInEx");
		AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
		{
			string file = new AssemblyName(e.Name).Name + ".dll";
			foreach (string root in new[] { managed, Path.Combine(be, "core") })
			{
				string path = Path.Combine(root, file);
				if (File.Exists(path)) return Assembly.LoadFrom(path);
			}
			string plugin = Directory.EnumerateFiles(Path.Combine(be, "plugins"), file, SearchOption.AllDirectories).FirstOrDefault();
			return plugin == null ? null : Assembly.LoadFrom(plugin);
		};
		if (args.Length==3 && args[2]=="--ride-policy")
		{
			string dir=Path.Combine(be,"config","KratyrTaming");
			var mounts=MountDocument.Parse(File.ReadAllText(Path.Combine(dir,"Mounts.yaml")));
			SpeciesDocument.Parse(File.ReadAllText(Path.Combine(dir,"Species.yaml")));
			Check(mounts.Enabled && mounts.Riding.GroundTrial,"active v2 policy");
			System.Console.WriteLine($"Verified host settings. Authored profiles {mounts.Species.Count}, trial {mounts.Riding.GroundTrial}.");
			return;
		}
		if (args.Length == 4 && args[2] == "--coverage") { CoverageDraft.Export(be, args[3]); return; }
		if (args.Length >= 3 && args[2] == "--preview-profile") { PrintProfile(be,args.Length>3 ? args[3] : null); return; }
		if (args.Length > 2 && args[2].EndsWith("-policy",StringComparison.Ordinal)) { PolicyCommand(args.Skip(2).ToArray()); return; }
		if (args.Length >= 3 && args[2] == "--stress") { Phase8Checks.Run(be); return; }
		if (args.Length==3 && args[2]=="--rig-replay") { StandaloneTests.Rigs(be); return; }
		if (args.Length==3 && args[2]=="--standalone") { StandaloneTests.Replay(be); return; }
		CheckMagicRiding(be);
		StandaloneTests.Run(Check);
		CoverageTests.Run(Check);
		Run();
		System.Console.WriteLine(checks + " checks passed.");
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void PrintProfile(string be,string path)
	{
		string report=MigrationPreview.Profile(be);
		if (path==null) { System.Console.Write(report); return; }
		using var stream=new FileStream(path,FileMode.CreateNew,FileAccess.Write,FileShare.None);
		using var writer=new StreamWriter(stream);
		writer.Write(report);
		System.Console.WriteLine("Profile preview saved to "+path);
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void PolicyCommand(string[] a)
	{
		string result=a[0] switch
		{
			"--prepare-policy" when a.Length>=5 => PolicyMigration.Prepare(a[1],a[2],a[3],a.Skip(4).ToArray()),
			"--apply-policy" when a.Length==3 => PolicyMigration.Commit(a[1],a[2],false),
			"--rollback-policy" when a.Length==3 => PolicyMigration.Commit(a[1],a[2],true),
			_ => throw new ArgumentException("Invalid policy migration command.")
		};
		System.Console.WriteLine(result);
	}

	private static void PolicyChecks()
	{
		string dir=Path.Combine(Path.GetTempPath(),"KT-policy-"+Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(dir);
		string legacy=Path.Combine(dir,"legacy.yml"), target=Path.Combine(dir,"Species.yaml"), bundle=Path.Combine(dir,"review");
		try
		{
			string original="# preserve on rollback\nschemaVersion: 1\nspecies:\n  Wolf:\n    taming: {policy: enable, durationSeconds: 100}\n";
			File.WriteAllText(target,original);
			File.WriteAllText(legacy,"Wolf:\n  tamingTime: 150\n  egg: mystery\n");
			string diff=PolicyMigration.Prepare(legacy,target,bundle,new[]{"Wolf"});
			Check(diff.Contains("durationSeconds") && !diff.Contains("mystery") && File.ReadAllText(target)==original,"timer preparation leaves original untouched");
			PolicyMigration.Commit(target,bundle,false);
			Check(SpeciesDocument.Parse(File.ReadAllText(target))["Wolf"].DurationSeconds==150 && PolicyMigration.Commit(target,bundle,false).StartsWith("Already"),"apply and replay reviewed policy");
			PolicyMigration.Commit(target,bundle,true);
			Check(File.ReadAllText(target)==original && PolicyMigration.Commit(target,bundle,true).StartsWith("Already"),"byte-exact policy rollback and replay");
			File.AppendAllText(target,"# concurrent edit\n");
			bool rejected=false;
			try { PolicyMigration.Commit(target,bundle,false); } catch (InvalidDataException) { rejected=true; }
			Check(rejected && File.ReadAllText(target).EndsWith("# concurrent edit\n"),"unrelated policy revision protected");
		}
		finally { Directory.Delete(dir,true); }
	}

	private static void CheckMagicRiding(string be)
    {
        string file=Directory.EnumerateFiles(Path.Combine(be,"plugins"),"MagicPlugin.dll",SearchOption.AllDirectories).FirstOrDefault();
        if (file==null) return;
        using var magic=Mono.Cecil.AssemblyDefinition.ReadAssembly(file);
        var module=magic.MainModule;
        void Callback(string type,string name,string host,string method)
        {
            var cb=module.GetType("MagicPlugin.Patches."+type).Methods.Single(x=>x.Name==name);
            Check(cb.CustomAttributes.Any(attr=>attr.AttributeType.Name=="HarmonyPatch" &&
                attr.ConstructorArguments.Any(a=>a.Value.ToString()==host) &&
                attr.ConstructorArguments.Any(a=>a.Value.ToString()==method)), "MagicPlugin callback "+name);
        }
        Callback("PlayerPatch","SetControls_Prefix","Player","SetControls");
        Callback("SaddlePatch","ApplyControls_Prefix","Sadle","ApplyControlls");
        Callback("SaddlePatch","ResetControls_Postfix","Sadle","ResetControlls");
        Callback("SaddlePatch","GetHoverText_Postfix","Sadle","GetHoverText");

        var codes=typeof(System.Reflection.Emit.OpCodes).GetFields(BindingFlags.Static|BindingFlags.Public)
            .Select(f=>(System.Reflection.Emit.OpCode)f.GetValue(null)).ToDictionary(c=>c.Value);
        var body=module.GetType("MagicPlugin.Plugin").Methods.Single(m=>m.Name=="Update").Body.Instructions;
        var original=body.Select(i=>{
            object operand=i.Operand;
            if (operand is Mono.Cecil.MethodReference call && call.DeclaringType.Name=="Player" && call.Name=="GetDoodadController")
                operand=typeof(Player).GetMethod(call.Name);
            if (operand is Mono.Cecil.TypeReference type && type.Name=="Sadle") operand=typeof(Sadle);
            return new CodeInstruction(codes[i.OpCode.Value],operand);
        }).ToList();
        var rewritten=MagicRiding.WithoutRiding(original).ToList();
        var changes=rewritten.Where((op,i)=>op.opcode.Value!=body[i].OpCode.Value).ToArray();
        Check(rewritten.Count==body.Count && changes.Length==1 && changes[0].operand is MethodInfo noMount &&
            noMount.Name=="NoSaddle" && noMount.ReturnType==typeof(Sadle) && noMount.Invoke(null,new object[]{new object()})==null,
            "Only the MagicPlugin saddle check changes, preserving unsummoning");
    }

    private static void MountNativeChecks()
	{
		using var game=Mono.Cecil.AssemblyDefinition.ReadAssembly(typeof(Sadle).Assembly.Location);
		PassiveChecks.Verify(game,Check);
        var use=game.MainModule.GetType("Player").Methods.Single(m=>m.Name=="Update").Body.Instructions;
        var keyboard=use.Where(i=>i.Operand is string key && key=="Use")
            .Select(i=>i.Next.Operand as Mono.Cecil.MethodReference).ToArray();
        Check(keyboard.Length==2 && keyboard.All(f=>f?.DeclaringType.Name=="ZInput" && f.Parameters.Count==1)
            && keyboard[0].Name=="GetButtonDown" && keyboard[1].Name=="GetButton","native mounted keyboard hook sites");
        Check(Calls("Procreation","Procreate").Contains("Tameable.IsTamed") &&
            Calls("Procreation","Procreate").Contains("Character.SetTamed"),"native live births pass parent tame state");
        Check(Calls("Growup","GrowUpdate").Contains("Character.IsTamed") &&
            Calls("Growup","GrowUpdate").Contains("Character.SetTamed"),"native growth passes juvenile tame state");
		string[] Calls(string type,string method)
		{
			var target=game.MainModule.GetType(type).Methods.Single(m=>m.Name==method);
			return target.Body.Instructions.Select(i=>i.Operand).OfType<Mono.Cecil.MethodReference>().Select(m=>m.DeclaringType.Name+"."+m.Name).ToArray();
		}
		Check(Calls("Character","GetRunSpeedFactor").Contains("BaseAI.GetRiderSkill") &&
			Calls("Sadle","UpdateRiding").Contains("Sadle.UseStamina"),"separate vanilla speed and stamina skill paths");
		CheckTroughArt();
		CheckTack();
		CheckJumpRise();
		Check(FeedingTrough.Columns==4 && FeedingTrough.Rows==2 && FeedingTrough.Wood==12,"trough capacity and cost");
        Check(Calls("Container","OnDestroyed").Contains("Container.DropAllItems") &&
            Calls("Tameable","OnConsumedItem").Contains("Tameable.ResetFeedingTimer"),"trough destruction and feeding callbacks");
        Check(RideView.Permitted(ItemDrop.ItemData.ItemType.Bow,Attack.AttackType.Projectile,true,Skills.SkillType.Bows) &&
            RideView.Permitted(ItemDrop.ItemData.ItemType.OneHandedWeapon,Attack.AttackType.Horizontal,false,Skills.SkillType.Swords),"rider bows and swings");
        Check(RideView.Permitted(ItemDrop.ItemData.ItemType.TwoHandedWeapon,Attack.AttackType.Horizontal,false,Skills.SkillType.Axes) &&
            !RideView.Permitted(ItemDrop.ItemData.ItemType.OneHandedWeapon,Attack.AttackType.Projectile,false,Skills.SkillType.Spears) &&
            RideView.Permitted(ItemDrop.ItemData.ItemType.TwoHandedWeapon,Attack.AttackType.Area,false,Skills.SkillType.Clubs),"allow heavy primary attacks but exclude thrown attacks");
        Check(Calls("Sadle","UpdateStamina").Contains("Tameable.IsHungry") &&
            Calls("Sadle","FixedUpdate").Contains("Character.IsTamed") && Calls("Sadle","UpdateRiding").Contains("Character.IsTamed"),
            "construct saddle adapts hunger and riding without adding tame biology");
        Check(Calls("ZNetScene","Destroy").Contains("ZDOMan.DestroyZDO"),"permanent network removal releases tack");
        Check(Calls("Character","OnDeath").Contains("Action.Invoke") && Calls("Tameable","Awake").Contains("Tameable.OnDeath"),
            "native death dispatches the tameable callback");
        Check(Calls("Player","FindHoverObject").Contains("Physics.RaycastNonAlloc"),"mounted hover uses the native nonallocating ray");
        Check(Calls("Player","AutoPickup").Contains("Physics.OverlapSphereNonAlloc") && Calls("Player","AutoPickup").Contains("Vector3.get_up"),"mounted pickup keeps native overlap and origin");
        Check(RideView.Permitted(ItemDrop.ItemData.ItemType.Bow,Attack.AttackType.Projectile,false,Skills.SkillType.Crossbows),"rider crossbow primary");
        var follow=Calls("Player","UpdateAttach");
		Check(follow.Contains("Transform.set_position") && follow.Contains("Transform.set_rotation") &&
			!follow.Contains("Transform.SetParent") && !follow.Contains("Transform.set_localScale"),"native seat preserves rider scale");
		Check(Calls("Player","AttachStop").Contains("Transform.TransformPoint"),"native exit uses seat-local coordinates");
		Check(Calls("MonsterAI","UpdateAI").Contains("Sadle.UpdateRiding") && Calls("Sadle","UpdateRiding").Contains("BaseAI.MoveTowards"),"native ground locomotion dispatch");
		Check(Calls("Sadle","ApplyControlls").Contains("ZNetView.InvokeRPC"),"native rider input flow");
		Check(Calls("Container","RPC_RequestOpen").Contains("ZDO.SetOwner") && Calls("Container","RPC_RequestOpen").Contains("ZDOMan.ForceSendZDO"),"native cargo ownership transfer");
		Check(Calls("InventoryGui","OnStackAll").Contains("Inventory.StackAll") && Calls("InventoryGui","OnTakeAll").Contains("Inventory.MoveAll"),"native open-inventory stack and take-all paths");
		Check(Calls("EnemyHud","UpdateHuds").Contains("Sadle.GetStamina") && Calls("Hud","UpdateMount").Contains("Sadle.GetStamina"),"mounted stamina uses native HUD");
		Check(Calls("Humanoid","StartAttack").Contains("Attack.Start") && Calls("MonsterAI","DoAttack").Contains("Character.StartAttack"),"native creature attack dispatch");
		Check(typeof(Player).GetField("m_detachOffset",BindingFlags.NonPublic|BindingFlags.Instance)?.FieldType==typeof(UnityEngine.Vector3),"native exit field");
		string kp=Path.Combine(Path.GetDirectoryName(typeof(Harmony).Assembly.Location),"..","plugins");
		if(Directory.Exists(kp))
		{
			var path=Directory.EnumerateFiles(kp,"KratyrCompanions.dll",SearchOption.AllDirectories).FirstOrDefault();
			if(path!=null)
			{
				using var kc=Mono.Cecil.AssemblyDefinition.ReadAssembly(path);
				bool Hook(string type,string method,int args)=>kc.MainModule.GetType("Kratyr.Companions."+type)?.Methods.Any(m=>m.Name==method && m.Parameters.Count==args)==true;
				Check(Hook("CompanionMenu","get_BlockInput",0) && Hook("CompanionMenu","DrawOverviewHeader",2),"installed KC wheel gate and equipment row");
				Check(Hook("CompanionState","Read",2) && Hook("CompanionState","CanControl",1),"installed KC access methods");
				Check(Hook("CompanionActivity","Interrupt",1) && Hook("CompanionFading","Blocking",1),"installed KC activity methods");
				Check(Hook("BehaviorPatches","UpdatePostfix",3) && Hook("LeadershipAbilities","RefitMount",1),"installed KC movement and committed size hooks");
			}
		}
	}

	private static void SeedDistribution()
	{
		var clock=System.Diagnostics.Stopwatch.StartNew();
		int axisCount=RidingPolicy.Axes.Length;
		double[] means=new double[axisCount],squares=new double[axisCount];
		double[,] cross=new double[axisCount,axisCount];
		int middle=0,tail=0;
		const int count=100000;
		double samples=count*axisCount;
		for(int i=0;i<count;i++)
		{
			var a=RidingPolicy.Roll(i.ToString("x32"));
			for(int j=0;j<axisCount;j++)
			{
				if(Math.Abs(a[j])>1) throw new Exception("roll bound");
				means[j]+=a[j]; squares[j]+=a[j]*a[j];
				if(Math.Abs(a[j])<=.5) middle++;
				if(a[j]>.8) tail++;
				for(int k=0;k<j;k++) cross[j,k]+=a[j]*a[k];
			}
		}
		for(int j=0;j<axisCount;j++)
		{
			Check(Math.Abs(means[j]/count)<.005,"axis mean");
			for(int k=0;k<j;k++) Check(Math.Abs(cross[j,k]/Math.Sqrt(squares[j]*squares[k]))<.015,"independent axes");
		}
		Check(Math.Abs(middle/samples-.75)<.005 && Math.Abs(tail/samples-.02)<.002,"triangular distribution");
		System.Console.WriteLine($"100k seeds {clock.ElapsedMilliseconds} ms, middle {middle/samples:P2}, upper tail {tail/samples:P2}");
	}
	private static void MountChecks()
	{
		var companionBuild=Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,@"..\..\..\..\..\KratyrCompanions\bin\Release\net48\KratyrCompanions.dll"));
		if (File.Exists(companionBuild))
		{
			var bridge=Assembly.LoadFrom(companionBuild).GetType("Kratyr.Companions.KratyrTamingIntegration",true);
			RideMobility.Bind(bridge);
			Check(RideMobility.Linked,"paired mobility delegates match compiled KC");
			Check(RideBridge.Bind(bridge) && RideBridge.Practice!=null,"KC v1 gear, distance, practice and effects contract");
			var skillsBuild=companionBuild.Replace("KratyrCompanions","KratyrLegendarySkills");
			if (File.Exists(skillsBuild))
			{
				var api=Assembly.LoadFrom(skillsBuild).GetType("Kratyr.LegendarySkills.KratyrLegendarySkills",true);
				Check(api.GetMethod("TryGetRidingEffectsV1").CreateDelegate(typeof(Func<Player,(int,float,float,float,float,float,string)>))!=null,
					"compiled KLS provides rider policy");
			}
			var kc=bridge.Assembly;
			const BindingFlags internalStatic=BindingFlags.NonPublic|BindingFlags.Static;
			var sizing=kc.GetType("Kratyr.Companions.AbilitySwitch").GetMethod("Sizing",internalStatic);
			var mode=sizing.GetParameters()[0].ParameterType;
			foreach (string size in new[]{"Normal","Half"})
			{
				foreach (var item in new[]{(0,1,"Off"),(1,1,"On"),(1,2,"Mixed"),(0,0,"Unavailable")})
				{
					var result=(ITuple)sizing.Invoke(null,new object[]{Enum.Parse(mode,size),item.Item1,item.Item2});
					Check(result[0].ToString()==(size=="Half" ? "Shrink" : "Resize") &&
						result[2].ToString()==(item.Item3=="On" ? "True" : size) &&
						result[3].ToString()==item.Item3,size+" toggle "+item.Item3);
				}
			}
			var group=kc.GetType("Kratyr.Companions.AbilityDisplayOrder").GetMethod("ActionGroup",internalStatic);
			var ability=kc.GetType("Kratyr.Companions.CompanionAbility");
			int Position(int id)=>(int)group.Invoke(null,new object[]{id});
			int total=Enum.GetValues(ability).Length;
			Check(Position((int)Enum.Parse(ability,"CallFollower"))==0 && Position(total)==1 && Position(total+1)==2,
				"common leadership first with adjacent size actions");
			Check(Enumerable.Range(0,total).All(id=>Position(id)<100),"every current action has an explicit group");
		}
		Check(RideFooting.RadiusScale(1,1,1,1)==1 && RideFooting.RadiusScale(1,2,2,2)==2 &&
			RideFooting.RadiusScale(2,1,2,3)==2 && RideFooting.RadiusScale(0,3,1,2)==2,"capsule radius follows perpendicular scale");
		Check(RideMobility.Eligible(false,false,false,false,true) && RideMobility.Eligible(false,true,true,true,false),
			"standalone fitted and paired native rides");
		Check(!RideMobility.Eligible(false,true,false,true,true) && !RideMobility.Eligible(true,true,true,true,true) &&
			!RideMobility.Eligible(false,false,false,false,false),"fallback when contract, provider or fit prevents ownership");
		var wolfMovement=MountProfiles.For("Wolf");
		Check(!new GroundReference{Jog=7,Run=6}.Valid() && !new GroundReference{Jog=float.NaN,Run=10}.Valid(),"reject invalid gait calibration");
		Check(!new RidingPolicy{Equipment=new(){{"other",new GearBonus()}}}.Valid(),"unknown equipment rejected");
		var policy=new RidingPolicy { GroundTrial=true };
		policy.References["Wolf"]=new GroundReference{Jog=5,Run=10};
		var wolfBase=RideStats.Resolve(new MountDocument(),"Wolf","Horizontal");
		var axes=RidingPolicy.Roll("000102030405060708090a0b0c0d0e0f");
		int[] words={13632-54093,56571-28246,54430-50976,15726-15131,28421-12830,62492-43759,36653-24465,8699-29580,62304-3567,16799-50076};
		for(int i=0;i<words.Length;i++) Check(Math.Abs(axes[i]-words[i]/65535f)<1e-7f,"seed vector "+i);
		float[] e=new float[12]; e[0]=.34f; e[8]=2;
		axes=new[]{.04f/.06f,0,-.015f/.04f,.25f,2f/3,.11f/.12f,-.5f,0,0,1f,1f};
		RidingResult Sample(string gear) => new(wolfBase,wolfMovement,policy,axes,e,gear,true,"Wolf",RiderProfile.Neutral);
		var plain=Sample(MountEquipment.Makeshift);
		var upgradedSaddle=Sample(MountEquipment.Riding);
		bool CloseTo(float? number,float target) => Math.Abs(number.Value-target)<.00001;
		Check(!RideMobility.CanJump(0,5) && !RideMobility.CanJump(0,0) && !RideMobility.CanJump(3,4) &&
			RideMobility.CanJump(4,4) && !RideHandling.CanSprint(0) && RideHandling.CanSprint(.5f),"exhaustion gates and exact debit");
		var handler=typeof(RideMobility.JumpInput).GetMethod("Prefix",BindingFlags.NonPublic|BindingFlags.Static);
		Check(handler.GetCustomAttribute<HarmonyBefore>().info.before.Contains("blacks7ar.MagicPlugin") &&
			handler.GetCustomAttribute<HarmonyPriority>().info.priority==Priority.First &&
			handler.GetParameters().Single(x=>x.Name=="jump").ParameterType==typeof(bool).MakeByRefType(),
			"KT claims mounted jump before MagicPlugin can consume it");
		Check(CloseTo(plain.Protection.Value,.2f) && CloseTo(upgradedSaddle.Protection.Value,.2f),"wolf protection independent of saddle");
        RiderProtection Guard(string id,float roll,RidingPolicy rules=null,RideStats stats=null) =>
            new(id,GroundCurve.Class(id),stats ?? new RideStats(),rules ?? new RidingPolicy(),roll);
        Check(CloseTo(Guard("Lox",-1).Value,.3f) && CloseTo(Guard("Lox",1).Value,.6f),"lox protection endpoints");
        Check(CloseTo(Guard("Deer",-1).Value,.05f) && CloseTo(Guard("Fox_TW",1).Value,.1f),"light mounts");
        Check(CloseTo(Guard("Bjorn",1).Value,.4f) && CloseTo(Guard("Lox",1,new RidingPolicy{Innate=false}).Value,.45f),"heavy and neutral protection");
        Check(!new RideStats{ProtectionMin=.1f}.Valid() && !new RideStats{ProtectionMin=.2f,ProtectionMax=.1f}.Valid() &&
            !new RideStats{ProtectionMin=.1f,ProtectionMax=.61f}.Valid(),"reject incomplete, reversed and excessive ranges");
        var custom=new RideStats{ProtectionMin=.04f,ProtectionMax=.08f};
        Check(custom.Valid() && CloseTo(Guard("ModWolf",1,null,custom).Value,.08f),"custom species protection");
        Check(RiderDamage.Eligible(HitData.HitType.EnemyHit) && !RiderDamage.Eligible(HitData.HitType.Self) &&
            !RiderDamage.Eligible(HitData.HitType.EdgeOfWorld),"rider protection hit types");
        var damage=new HitData.DamageTypes { m_blunt=50,m_fire=30,m_damage=20 };
        damage.Modify(1-Guard("Lox",1).Value);
        Check(CloseTo(damage.GetTotalDamage(),40),"60 percent reduction on mixed damage");
        Check(CloseTo(plain.JumpEfficiency,.1f) && CloseTo(plain.JumpFraction,.045f),"individual efficient jump");
		axes[9]=-1f;
		Check(CloseTo(Sample(null).JumpFraction,.055f),"individual costly jump");
		axes[9]=1f;
		Check(policy.Metres==20 && MountDocument.Parse(MountDocument.Defaults()).Riding.Metres==20,"20 metres per Riding XP");
		Check(CloseTo(MountProfile.JumpFraction(0),.05f) && CloseTo(MountProfile.JumpFraction(50),.04f) &&
			CloseTo(MountProfile.JumpFraction(100),.03f) && CloseTo(MountProfile.JumpFraction(200),.02f),"Agility jump cost range");
		Check(CloseTo(MountProfile.JumpFraction(100,.08f,-.08f),.03f*.92f*.92f),"jump efficiency and Tireless each applied once");
		Check(CloseTo(plain.Ground.Sprint,9.241648f) && CloseTo(plain.Ground.Response,17.512512f) &&
			CloseTo(plain.Ground.Brake,35.387472f) && CloseTo(upgradedSaddle.Ground.Response,18.21301248f) &&
			CloseTo(upgradedSaddle.Ground.Brake,36.427872f) && upgradedSaddle.Ground.Climb==57,"Wolf steering, braking, pace and slope");
		Check(CloseTo(upgradedSaddle.Motion.Height(0,50,.08f),1.44768f) && CloseTo(upgradedSaddle.Motion.Swimming(.1f),2.01465f),"legacy stages applied once");
		e[0]=.35f;
		Check(CloseTo(Sample(MountEquipment.Carrier).Ground.Sprint,9.25652f),"TP change before rounding");
		foreach (var v in new[]{(0f,0f,.9f,.84f,3.96f,7.056f),(0f,0f,.975f,.96f,4.29f,8.064f),
			(0f,0f,.999f,.9984f,4.3956f,8.38656f),(0f,0f,1f,1f,4.4f,8.4f),(1f,0f,1f,1f,4.76f,9.57f),
			(0f,1f,1f,1f,4.84f,9.83f),(.5f,.5f,1f,1f,4.8f,9.7f),(1f,1f,1f,1f,5.2f,11f)})
		{
			var values=new float[12]; values[0]=v.Item2;
			var rider=new RiderProfile(1,v.Item1,v.Item3,v.Item4,1,1,"test");
			var sample=new RidingResult(wolfBase,wolfMovement,policy,new float[RidingPolicy.Axes.Length],values,null,false,"Wolf",rider);
			Check(CloseTo(sample.Ground.Jog,v.Item5) && CloseTo(sample.Ground.Sprint,v.Item6),"signed skill Wolf calibration");
		}
		Check(RideTraining.ValidSample(true,true,true,.25f,250,10) &&
			!RideTraining.ValidSample(false,true,true,.25f,250,10) && !RideTraining.ValidSample(true,false,true,.25f,250,10) &&
			!RideTraining.ValidSample(true,true,false,.25f,250,10) && !RideTraining.ValidSample(true,true,true,2f,250,10) &&
			!RideTraining.ValidSample(true,true,true,.25f,0,10) && !RideTraining.ValidSample(true,true,true,.25f,10000,10),
			"validate movement windows, standing, input, mode, pauses and teleport skips");
		SeedDistribution();
		var trial=new RidingPolicy { GroundTrial=true };
		foreach(var line in File.ReadLines(Path.Combine(AppContext.BaseDirectory,"Ground_Profiles.csv")).Skip(1))
		{
			var fields=line.Split(',');
			string name=fields[0];
			float Expected(int i)=>float.Parse(fields[i],System.Globalization.CultureInfo.InvariantCulture);
			var stats=RideStats.Resolve(new MountDocument(),name,fields[2]=="4.5" && fields[4]=="265"?"Vertical":"Horizontal");
			foreach(float rank in new[]{0f,.5f,1f})
			{
				var values=new float[12]; values[0]=rank;
				var v=new RidingResult(stats,default,trial,new float[RidingPolicy.Axes.Length],values,null,false,name,new RiderProfile(1,rank,1,1,1,1,"fixture"));
				Check(v.Curve.Family==fields[1] && CloseTo(v.Ground.Sprint,Expected(12+(int)(rank*2))),"CSV sprint "+name+" "+rank);
				if(rank==0)
				{
					Check(CloseTo(v.Ground.Jog,Expected(10)) && CloseTo(v.Ground.Acceleration,Expected(15)) &&
						Math.Abs(v.Ground.Turn.Value-Expected(16))<.0001f && CloseTo(v.Ground.Response,Expected(17)) &&
						CloseTo(v.Ground.Brake,Expected(18)),"CSV handling "+name);
					Check(Math.Abs(v.Ground.Sprint.Value*.96f-Expected(11))<.0006f,"CSV player -25 "+name);
				}
			}
		}
		Check(wolfMovement.JumpHeight==1.45f && wolfMovement.JumpSpeed==5.5f && wolfMovement.JumpReach==5.6f &&
			RideMobility.Swim(wolfMovement,1f,default).Speed==1.65f,"standalone wolf defaults");
		Check(MountProfiles.For("Deer").JumpHeight==2.05f && MountProfiles.For("Greydwarf_Elite").JumpHeight==0f &&
			MountProfiles.For("StoneGolem").JumpHeight==0f,"baseline deer, carrier and non-jumper");
		Check(MountProfiles.For("BlobElite").JumpHeight==3f && MountProfiles.For("Seal").Aquatic,"blob and aquatic fallbacks");
		Check(MountProfiles.TryParse("Wolf=2,3;Deer=0,0,7,8",out var old) &&
			old["Wolf"].JumpReach==wolfMovement.JumpReach && old["Deer"].JumpSpeed==7 && old["Deer"].JumpReach==8 &&
			old["Deer"].JumpHeight==0 && RideMobility.Swim(old["Deer"],1.25f,default).Speed==1.25f,"two and four value overrides preserve zeros");
		var water=RideMobility.Swim(new MountProfile(1,2),1f,(.25f,.25f,.125f,.5f));
		Check(water.Speed==2.5f && water.Acceleration==.75f &&
			RideMobility.Swim(default,0f,(0f,0f,.25f,.5f)).Speed==1.25f,"swimming modifiers only once and amphibious fallback");
		Check(wolfMovement.ForwardLimit(5.61f,.02f)==0 && wolfMovement.ForwardLimit(0,.02f)==5.5f,"remaining reach limits forward speed");
		var defaults=MountDocument.Parse(MountDocument.Defaults());
        Check(RideHandling.Mode(false,false)==1 && RideHandling.Mode(false,true)==2 &&
            RideHandling.Mode(true,true)==2 && RideHandling.Mode(true,false)==0,"manual parks, auto resumes, steering wins");
        Check(RideView.Shortcut(false,false)==0 && RideView.Shortcut(false,true)==1 &&
            RideView.Shortcut(true,false)==2 && RideView.Shortcut(true,true)==2,"staff mark, mode toggle and dismount priority");
        Check(RideStats.Resolve(defaults,"Lox","Horizontal").Valid() &&
            RideStats.Resolve(defaults,"Asksvin","Horizontal").Turn>RideStats.Resolve(defaults,"Lox","Horizontal").Turn,
            "native saddle handling profiles");
        var fast=RideStats.Resolve(defaults,"Wolf","Horizontal");
        var heavy=RideStats.Resolve(defaults,"Troll","Vertical");
        Check(fast.Valid() && heavy.Valid() && fast.Sprint>heavy.Sprint && fast.Turn>heavy.Turn &&
            fast.Response>heavy.Response && fast.Steps<heavy.Steps && fast.Climb>heavy.Climb,"riding differences");
        Check(!RideHandling.HasInput(0,0,false) && RideHandling.HasInput(-1,0,false) &&
            RideHandling.HasInput(0,-1,false) && RideHandling.HasInput(0,0,true),"release stops, steering and autorun");
        double settle=1-RideHandling.Blend(.02f,fast.Response.Value);
        Check(Math.Abs(settle*settle-(1-RideHandling.Blend(.04f,fast.Response.Value)))<.0001,"frame independent response");
        var customRide=MountDocument.Parse("schemaVersion: 1\nspecies: {}\nhandling:\n  Wolf: {sprint: 14, steps: 0.25}\n");
        var editedRide=RideStats.Resolve(MountDocument.Parse(MountDocument.Encode(customRide)),"Wolf","Horizontal");
        Check(editedRide.Sprint==14 && editedRide.Steps==.25f && editedRide.Jog==fast.Jog,"partial handling override sync");
        Check(!new RideStats {Jog=7,Sprint=6}.Valid() && !new RideStats{Turn=float.NaN}.Valid() &&
            !new RideStats{Climb=88}.Valid() && !new RideStats{Steps=2}.Valid(),"handling safety bounds");
		Check(defaults.Enabled && defaults.Riding.GroundTrial && defaults.IndividualOverrides && defaults.Species.Count==6,"mount test defaults");
		Check(defaults.Species["Greydwarf_Elite"].Posture=="Vertical" && defaults.Species["Fox_TW"].Posture=="Custom","upright and modded profiles");
		Check(!defaults.Species.ContainsKey("Lox") && !defaults.Species.ContainsKey("GrizzlyBear_TW"),"native mount ownership");
		string copy=MountDocument.Encode(defaults);
		var loaded=MountDocument.Parse(copy);
		var wolf=loaded.Species["Wolf"];
		string saved=MountDocument.Encode(wolf);
		var preview=MountDocument.Decode(saved);
		preview.Seat[1]+=1;
		Check(preview.Seat[1]!=wolf.Seat[1] && MountDocument.Encode(wolf)==saved,"preview cancel leaves profile byte-identical");
		string individual=MountDocument.Encode(preview);
		Check(MountDocument.Resolve(wolf,individual,true).Seat[1]==preview.Seat[1] &&
			MountDocument.Resolve(wolf,individual,false)==wolf && MountDocument.Resolve(wolf,"",true)==wolf,"species and individual precedence");
		Check(MountSettings.Signature(saved)!=MountSettings.Signature(individual),"stale editor revision");
		void Invalid(Action action,string name)
		{
			bool rejected=false;
			try { action(); } catch(Exception){rejected=true;}
			Check(rejected,name);
		}
		Invalid(()=>MountDocument.Parse(copy.Replace("schemaVersion: 1","schemaVersion: 7")),"mount schema version");
		Invalid(()=>MountDocument.Decode(saved+"unknownProfileField: true\n"),"unrecognized placement field");
		preview.Saddle[0]=float.NaN; Invalid(preview.Validate,"nonfinite saddle position");
		preview=MountDocument.Decode(saved); preview.Exit=new[]{0f,0f,0f}; Invalid(preview.Validate,"unsafe exit distance");
		preview=MountDocument.Decode(saved); preview.Scale=new[]{1f,0f,1f}; Invalid(preview.Validate,"zero model scale");
		preview=MountDocument.Decode(saved); preview.Bone="../body"; Invalid(preview.Validate,"invalid bone path");
		preview=MountDocument.Decode(saved); preview.MinHeight=preview.MaxHeight; Invalid(preview.Validate,"inverted height range");
		preview=MountDocument.Decode(saved); preview.Posture="Vertical"; Invalid(()=>MountDocument.Resolve(wolf,MountDocument.Encode(preview),true),"individual cannot change equipment category");
		Check(MountEquipment.Fits(MountEquipment.Carrier,"Vertical") && !MountEquipment.Fits(MountEquipment.Riding,"Vertical") &&
			MountEquipment.Fits(MountEquipment.Makeshift,"Horizontal"),"posture and equipment");
		Check(GroundMount.EquipmentSlot(MountEquipment.Bags,"","")==null && GroundMount.EquipmentSlot(MountEquipment.Bags,MountEquipment.Riding,"")==GroundMount.Bags,"bags require fitted saddle");
		Check(GroundMount.EquipmentSlot(MountEquipment.Riding,MountEquipment.Makeshift,"")==null &&
			GroundMount.EquipmentSlot(MountEquipment.Bags,MountEquipment.Riding,MountEquipment.Bags)==null,"second equipment request preserves both slots");
		string first=Guid.NewGuid().ToString("N"),second=Guid.NewGuid().ToString("N");
		Check(GroundMount.ValidRequest(first,0,0,0) && !GroundMount.ValidRequest(second,0,1,42) &&
			!GroundMount.ValidRequest(first,0,1,0) && !GroundMount.ValidRequest("bad",0,0,0),"simultaneous mount and stale request");
		Check(GroundMount.MayRelease(42,42,second,second) && !GroundMount.MayRelease(42,42,first,second) &&
			!GroundMount.MayRelease(19,42,second,second),"old release cannot clear a new ride");
		foreach(float rig in new[]{1.5f,75f,100f,130f})
		{
			var inv=new UnityEngine.Matrix4x4 {m01=1/rig,m10=-1/rig,m22=1/rig,m33=1};
			Check(MountFit.BindAxes(inv,out var x,out var y,out var z) && Math.Abs(x.magnitude*rig-1)<.0001f &&
				Math.Abs(y.magnitude*rig-1)<.0001f && Math.Abs(z.magnitude*rig-1)<.0001f,"rotated reference frame "+rig);
			var offset=new UnityEngine.Vector3(.2f,.45f,-.1f);
			var local=inv.MultiplyVector(offset);
			foreach(float size in new[]{.5f,1.98f,.5f,1f})
			{
				var live=new UnityEngine.Matrix4x4 {m01=-rig*size,m10=rig*size,m22=rig*size,m03=5,m13=10,m33=1};
				var fitted=live.MultiplyPoint3x4(local);
				Check(Math.Abs(fitted.x-(5+size*.2f))<.0001f && Math.Abs(fitted.y-(10+size*.45f))<.0001f,"repeat absolute fit "+rig+"/"+size);
			}
		}
		var gear=new ItemDrop.ItemData {m_stack=1,m_quality=2,m_crafterID=42,m_crafterName="Crafter"};
		gear.m_customData["fit-note"]="one item";
		string gearBytes=GroundMount.EncodeEquipment(gear);
		var restoredGear=new ItemDrop.ItemData();
		GroundMount.DecodeEquipment(gearBytes,restoredGear);
		Check(restoredGear.m_quality==2 && restoredGear.m_crafterID==42 && restoredGear.m_customData["fit-note"]=="one item","native fitted item metadata preserved");
		Invalid(()=>GroundMount.DecodeEquipment(gearBytes+"AAAA",new ItemDrop.ItemData()),"damaged equipment cannot be silently accepted");
		var nonuniform=new UnityEngine.Matrix4x4 {m01=.02f,m10=-.01f,m22=.04f,m33=1};
		Check(MountFit.BindAxes(nonuniform,out _,out _,out _),"rotated nonuniform orthogonal bind");
		nonuniform.m00=.03f;
		Check(!MountFit.BindAxes(nonuniform,out _,out _,out _) && !MountFit.BindAxes(new UnityEngine.Matrix4x4(),out _,out _,out _),"sheared and singular bind rejected");
	}

	private static void BiologyChecks(string prefix)
	{
		Check(!OffspringProviders.BreedingPaused(null), "custom breeding remains available without the optional Companions adapter");
		using var plugin = Mono.Cecil.AssemblyDefinition.ReadAssembly(typeof(OffspringProviders).Assembly.Location);
		foreach (var (type, method) in new[] { ("Reproduction", "Eligible"), ("Reproduction", "Check"), ("BirthTransactions", "Commit") })
		{
			var entry = plugin.MainModule.GetType("Kratyr.Taming." + type).Methods.Single(m => m.Name == method);
			Check(entry.Body.Instructions.Any(i => i.Operand is Mono.Cecil.MethodReference call && call.DeclaringType.Name == "OffspringProviders"
				&& call.Name == "BreedingPaused"), "custom breeding observes prevention in " + type + "." + method);
		}
		SpeciesDocument.Parse(prefix + "    breeding: {mode: EggLaying, count: 3}\n", out var biology);
		var neck = biology["Neck"];
		Check(neck.Custom && neck.Offspring == "Kratyr_NeckYoung" && neck.Adult == "Neck" && neck.Group == "Neck", "Neck egg defaults");
		Check(biology["Wolf"].Mode == BirthMode.Native && biology["Skeleton"].Sex == SexMode.Sexless &&
			!biology.ContainsKey("Hen") && !biology.ContainsKey("Asksvin"), "native exceptions");
		SpeciesDocument.Parse(prefix + "    breeding: {mode: Disabled}\n", out var disabled);
		Check(!disabled["Neck"].Custom && disabled["Neck"].Mode == BirthMode.Disabled, "disabled profile");
		foreach (string mode in new[] {"LiveBirth", "DirectOffspring"})
		{
			SpeciesDocument.Parse("schemaVersion: 1\nspecies:\n  Wolf:\n    breeding: {mode: " + mode + ", offspring: Wolf_cub}\n", out var parsed);
			Check(parsed["Wolf"].Custom && parsed["Wolf"].Adult == "Wolf", mode);
		}
		Reject(prefix + "    breeding: {mode: LiveBirth}", "missing juvenile");
		Reject(prefix + "    breeding: {mode: EggLaying, count: 8, populationCap: 3}", "impossible litter");
		Reject(prefix + "    sex: {mode: Sexless}\n    breeding: {mode: EggLaying}", "incompatible sexes");
		Reject(prefix + "    sex: {maleChance: .nan}", "invalid sex ratio");
		Reject(prefix + "    breeding: {incubationSeconds: 0}", "invalid incubation");
		int males = 0;
		bool stable = true;
		for (uint i = 0; i < 10000; i++)
		{
			var sex = BiologyProfile.Choose(SexMode.MaleFemale,.5f,77,91,i);
			stable &= sex == BiologyProfile.Choose(SexMode.MaleFemale,.5f,77,91,i);
			if (sex == BiologicalSex.Male) males++;
		}
		Check(stable && males == 5002, "stable 5002/4998 distribution");
		Check(BiologyProfile.Choose(SexMode.MaleFemale,0,1,2,3) == BiologicalSex.Female &&
			BiologyProfile.Choose(SexMode.MaleFemale,1,1,2,3) == BiologicalSex.Male, "sex ratio boundaries");
		Check(BiologyProfile.Choose(SexMode.Sexless,.5f,1,2,3) == BiologicalSex.None &&
			BiologyProfile.Choose(SexMode.Unassigned,.5f,1,2,3) == BiologicalSex.Unknown, "sexless and unassigned");
		var mother = new ZDOID(100L,1U);
		var father = new ZDOID(100L,2U);
		var pregnancy = new Lineage { World = 45, Token = "000000003333dddd4444eeee5555ffff", Species = "Neck",
			Mother = mother, Father = father, Child = neck.Offspring, Adult = neck.Adult, Count = 3, MaleChance = .77f,
			Level = 4, Traits = "parent candidates", Egg = true, Incubation = 120, Growth = 180, Sex = BiologicalSex.Female };
		var child = pregnancy.Individual(2);
		string encoded = child.Encode();
		Check(Lineage.TryRead(encoded,45,out var restored) && restored.Token == child.Token && restored.Mother == mother &&
			restored.Father == father && restored.Traits == child.Traits && restored.Encode() == encoded, "saved child identity and snapshots");
		Check(restored.Output(LifeStage.Birth) == "Kratyr_NeckEgg" && restored.Output(LifeStage.Hatch) == "Kratyr_NeckYoung" &&
			restored.Output(LifeStage.Growth) == "Neck", "three stage outputs");
		Check(pregnancy.Individual(2).Encode() == encoded && pregnancy.Individual(0).Token != child.Token &&
			pregnancy.Individual(1).Token != child.Token, "litter replay and sibling identity");
		Check(!Lineage.TryRead(encoded,46,out _) && !Lineage.TryRead("broken",45,out _) &&
			!Lineage.TryRead(Convert.ToBase64String(Convert.FromBase64String(encoded).Concat(new byte[]{0}).ToArray()),45,out _), "world and record bounds");
		var request = BirthTransactions.Packet(mother,LifeStage.Hatch,child.Token);
		request.SetPos(0);
		Check(BirthTransactions.TryReadPacket(request,out var source,out var stage,out var token) &&
			source == mother && stage == LifeStage.Hatch && token == child.Token, "owner lifecycle wire round trip");
		var stale = BirthTransactions.Packet(father,(LifeStage)88,child.Token); stale.SetPos(0);
		Check(!BirthTransactions.TryReadPacket(stale,out _,out _,out _), "unknown request stage");
		Check(!BirthTransactions.TryReadPacket(new ZPackage(),out _,out _,out _), "incomplete request");
		var modifiers = new ZPackage(); modifiers.Write(1); modifiers.Write("test modifier"); modifiers.Write(2);
		Check(OffspringProviders.TryReadModifiers(modifiers.GetBase64(),out var values) && values["test modifier"] == 2, "SLS growth snapshot");
		modifiers.Write(0);
		Check(!OffspringProviders.TryReadModifiers(modifiers.GetBase64(),out _), "trailing modifier data");
		var duplicates = new ZPackage(); duplicates.Write(2);
		for (int i = 0; i < 2; i++) { duplicates.Write("duplicate"); duplicates.Write(i); }
		Check(!OffspringProviders.TryReadModifiers(duplicates.GetBase64(),out _), "duplicate modifier snapshot");
		var item = new ItemDrop.ItemData {m_stack = 1};
		item.m_customData[Lineage.ItemKey] = encoded;
		var packet = new ZPackage();
		item.Save(packet); packet.SetPos(0);
		var copy = new ItemDrop.ItemData();
		ItemDrop.ItemData.Load(packet, copy, global::Version.Item.NewCheats);
		Check(copy.m_stack == 1 && copy.m_customData[Lineage.ItemKey] == encoded, "native egg item serialization");
		string path = Path.Combine(Path.GetTempPath(), "KT-" + Guid.NewGuid().ToString("N") + ".receipt");
		try
		{
			BirthLedger.Reserve(path,mother,father,encoded);
			Check(BirthLedger.Lookup(path,mother,encoded) == father, "recover reserved output after restart");
			Check(BirthLedger.Lookup(path,father,encoded) == ZDOID.None, "reject restored duplicate source");
			Check(BirthLedger.Lookup(path,null,encoded) == father && BirthLedger.Lookup(path,null,pregnancy.Encode()) == ZDOID.None, "host authenticates portable egg snapshot");
			Check(BirthLedger.Reconcile(path,mother,encoded,id => id == father), "same materialized result acknowledges repeated source request");
			Check(!BirthLedger.Reconcile(path,mother,encoded,id => false), "preserve source after interrupted activation or missing output");
			Check(!BirthLedger.Reconcile(path,father,encoded,id => true), "competing source cannot consume a restored egg");
			bool rejected = false;
			try { BirthLedger.Reserve(path,mother,new ZDOID(300,4),encoded); } catch (IOException) { rejected = true; }
			Check(rejected && BirthLedger.Lookup(path,mother,encoded) == father, "reservation cannot be overwritten");
			File.WriteAllBytes(path,new byte[4]);
			rejected = false;
			try { BirthLedger.Lookup(path,mother,encoded); } catch (InvalidDataException) { rejected = true; }
			Check(rejected, "damaged receipt holds stage");
		}
		finally { if (File.Exists(path)) File.Delete(path); }
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static void Run()
	{
		using (var reader = new StreamReader(typeof(SpeciesDocument).Assembly.GetManifestResourceStream("KratyrTaming.Species.yaml")))
		{
			var docs = SpeciesDocument.Parse(reader.ReadToEnd());
			Check(docs.Count == 1 && docs["Neck"].DurationSeconds == 900, "reviewed Neck");
			Check(docs["Neck"].WildFoods.SequenceEqual(new[] { "FishRaw", "Raspberry" }), "wild foods");
			Check(docs["Neck"].MaintenanceFoods.SequenceEqual(new[] { "FishRaw" }), "maintenance foods");
		}
		string prefix = "schemaVersion: 1\ndefaults:\n  taming: {policy: inherit, maximumStars: 3}\ngroups:\n  one:\n    taming: {wildFoods: [FishRaw], durationSeconds: 90}\n  two:\n    taming: {wildFoods: [Carrot], durationSeconds: 60}\nspecies:\n  Neck:\n    groups: [one, two]\n";
		var rule = SpeciesDocument.Parse(prefix + "    taming: {policy: deny, maintenanceFoods: [], durationSeconds: 15}\n")["Neck"];
		Check(rule.Policy == "deny" && rule.DurationSeconds == 15 && rule.MaximumStars == 3, "override precedence");
		Check(rule.WildFoods.Single() == "Carrot" && rule.MaintenanceFoods.Length == 0, "ordered groups and empty list");
		Check(SpeciesDocument.Parse(prefix)["Neck"].Policy == "inherit", "explicit inheritance");
		Reject(prefix.Replace("one, two", "missing"), "unknown group");
		Reject(prefix.Replace("one, two", "two, two"), "duplicate group");
		Reject(prefix.Replace("schemaVersion: 1", "schemaVersion: 99"), "schema version");
		Reject(prefix + "    taming: {fedSeconds: .nan}\n", "nonfinite time");
		Reject(prefix + "    taming: {maximumStars: -2}\n", "star gate");
		Reject(prefix + "    taming: {wildFoods: [Carrot, Carrot]}\n", "duplicate food");
		Reject(prefix + "    taming: {policy: deny, policy: enable}\n", "duplicate key");
		Reject(prefix + "    taming: {breeding: true}\n", "unknown field");
		Check(Math.Abs("kratyr_natural_taming".GetStableHashCode()) == SkillProvider.KratyrSkill, "stable Jötunn fallback ID");
		Check(SkillProvider.EarnedPractice(0, 1, 1, true) == 25f, "one full fallback award");
		Check(SkillProvider.EarnedPractice(2, 1, 1, true) == 0f, "replayed completion");
		Check(SkillProvider.EarnedPractice(.75f, .5f, .25f, false) == 0f, "stale progress observation");
		Check(SkillProvider.EarnedPractice(0, .75f, .25f, false) == 3.75f, "no retrospective XP");
		BiologyChecks(prefix);
		MountChecks();
		MountNativeChecks();
		PolicyChecks();
		Check(SexHud.Visible(BiologicalSex.Male) && SexHud.Visible(BiologicalSex.Female) &&
            !SexHud.Visible(BiologicalSex.None) && !SexHud.Visible(BiologicalSex.Unknown),"overhead sex visibility");
        SpeciesDocument.Parse("schemaVersion: 1\nreadKnownLegacySex: true\nspecies: {}",out var knownLegacy);
        Check(knownLegacy["Boar"].ReadZephyrfitSex && knownLegacy["Deer"].ReadZephyrfitSex &&
            !knownLegacy["Neck"].ReadZephyrfitSex,"wild legacy mappings with expansion disabled");
        Check(BiologyRuntime.SavedSex(0,2,true,out var legacySex) && legacySex==BiologicalSex.Female,"opt-in legacy sex read-through");
		Check(BiologyRuntime.SavedSex(1,2,true,out legacySex) && legacySex==BiologicalSex.Male,"KT sex wins an existing collision");
		Check(!BiologyRuntime.SavedSex(0,2,false,out _) && !BiologyRuntime.SavedSex(0,0,true,out _),"inactive or absent legacy records use normal assignment");
		Check(BiologyRuntime.SavedSex(0,91,true,out legacySex) && legacySex==BiologicalSex.Unknown,"unrecognized legacy value holds assignment");
		SpeciesDocument.Parse("schemaVersion: 1\nspecies:\n  Wolf:\n    sex: {mode: MaleFemale, readZephyrfitSex: true}",out var mappedSex);
		Check(mappedSex["Wolf"].ReadZephyrfitSex && !mappedSex["Boar"].ReadZephyrfitSex,"sex compatibility scoped to selected species");
		var triggers = new HashSet<string>{"bite","claw0","claw1"};
		Check(MountedControls.HasAnimation("bite",1,1,triggers),"single native attack trigger");
		Check(MountedControls.HasAnimation("claw",2,1,triggers) && MountedControls.HasAnimation("claw",1,2,triggers),"all native random and chain animations");
		Check(!MountedControls.HasAnimation("claw",3,1,triggers) && !MountedControls.HasAnimation("",1,1,triggers),"missing attack variant denied");
		Check(MountCargo.Valid(Guid.NewGuid().ToString("N")) && !MountCargo.Valid(Guid.Empty.ToString("N")) && !MountCargo.Valid("../bag"),"cargo tokens");
		var starts = MountRuntime.Spawn.TargetMethods().ToArray();
		foreach (Type body in new[] { typeof(Character), typeof(Humanoid) })
			Check(starts.Count(method => method?.DeclaringType == body && method.Name == "Start" &&
				method.GetParameters().Length == 0) == 1, "restore saved gear at " + body.Name + " startup");
		var mountId = new ZDOID(135L, 47U);
		string bagToken = Guid.NewGuid().ToString("N");
		var openBag = MountCargo.RequestPacket(mountId,bagToken);
		foreach (var input in new[] {openBag, new ZPackage(openBag.GetArray())})
			Check(input.GetPos()==0 && input.ReadZDOID()==mountId && input.ReadString()==bagToken &&
				input.GetPos()==input.Size(), "direct host and network cargo readers receive the same full request");
		Check(!MountCargo.ShowRecovery(false,0), "removed empty bags leave no visible or solid recovery container");
		Check(MountCargo.ShowRecovery(false,1), "stranded cargo remains recoverable");
		Check(!MountCargo.ShowRecovery(true,1) && !MountCargo.ShowRecovery(true,0), "fitted bags use the mount model only");
		Check(!MountRuntime.CanDrop(true,false,true) && !MountRuntime.CanDrop(false,true,false) &&
            !MountRuntime.CanDrop(false,true,true),"fading and remote copies cannot release equipment");
        Check(MountRuntime.CanDrop(true,true,true) && MountRuntime.CanDrop(true,true,false),"post-fading and normal final death release equipment");
        var aliases=MountDocument.Parse("schemaVersion: 1\nsummonSources: {CustomBear: Bjorn}\nspecies: {}");
        Check(MountIdentity.Counterpart("BMP_BjornFriendly","BMP_BjornFriendly",aliases)=="Bjorn" &&
            MountIdentity.Counterpart("CustomBear","CustomBear",aliases)=="Bjorn","managed summon source and host addition");
        Check(MountIdentity.Counterpart("KC_Construct_Wolf","Wolf",aliases)=="Wolf" &&
            MountIdentity.Counterpart("CustomBear",null,aliases)=="CustomBear" &&
            MountIdentity.Counterpart("CustomBear","",aliases)=="","chassis source, unmanaged and invalid forms");
        Check(!GroundMount.PersistentIssue(0,12) && !GroundMount.PersistentIssue(12,11.9f) && GroundMount.PersistentIssue(12,12),"retry moving seat before dismount");
        Check(TackArt.Supports(MountEquipment.Carrier) && !TackArt.Supports(MountEquipment.Riding),"carrier uses tack art");
        using (var mesh=typeof(TackArt).Assembly.GetManifestResourceStream("KratyrTaming.BackCarrier.meshes"))
        using (var icon=typeof(TackArt).Assembly.GetManifestResourceStream("KratyrTaming.KT_BackCarrier_Icon.png"))
            Check(mesh?.Length==136140 && icon?.Length>0,"carrier resources shipped");
        Check(MountFit.CarryFactor(.54f,.55f)==0 && MountFit.CarryFactor(.55f,.55f)==.35f,"minimum ride height");
        Check(MountFit.CarryFactor(.7f,.55f)>.35f && MountFit.CarryFactor(.7f,.55f)<1,"small mount slowdown");
        Check(MountFit.CarryFactor(1,.55f)==1 && MountFit.CarryFactor(24,.55f)==1,"no upper height cutoff");
        foreach (string kind in new[]{"Troll","Greydwarf_Elite","Skeleton","Draugr","StoneGolem","ModdedGround"})
        {
            var jump=RideMobility.GroundJump(kind,MountProfiles.For(kind));
            Check(jump.JumpHeight>0 && jump.JumpSpeed>0 && jump.JumpReach>0 && (kind!="Troll" || jump.JumpHeight<=.05f),"ground hop "+kind);
        }
        Check(RideMobility.GroundJump("Bjorn",MountProfiles.For("Bjorn")).JumpHeight==.65f,"existing mount jump preserved");
        var recoverBag = MountCargo.RequestPacket(mountId);
		Check(recoverBag.Size()==12 && recoverBag.ReadZDOID()==mountId && recoverBag.GetPos()==recoverBag.Size(),
			"direct host recovery reads the physical bag identity");
		var capacity = MountDocument.Parse(MountDocument.Defaults()).Species["Wolf"];
		Check(MountCargo.Columns * capacity.CargoRows == 8,"existing profiles default to eight cargo slots");
		capacity.CargoRows = 5;
		bool invalidCapacity = false;
		try { capacity.Validate(); } catch (FormatException) { invalidCapacity=true; }
		Check(invalidCapacity,"invalid cargo capacity rejected");
		var grants=new Dictionary<long,float> { [1]=5, [2]=7, [3]=10 };
		CargoRecovery.RemoveExpired(grants,7);
		Check(grants.Count==1 && grants.ContainsKey(3),"recovery cleanup drops abandoned and boundary-expired entries only");
		CargoRecovery.RemoveExpired(grants,40);
		Check(grants.Count==0,"recovery cleanup releases dormant sessions on subsequent activity");
		Check(CargoRecovery.Permitted(0,0,70,70) && CargoRecovery.Permitted(1,71,70,71),"stranded or transferred cargo recovery");
		Check(!CargoRecovery.Permitted(1,71,70,70) && !CargoRecovery.Permitted(2,70,70,70) && !CargoRecovery.Permitted(0,0,0,0),"previous owner, duplicate binding and anonymous recovery refused");
		string rules=MigrationPreview.Rules("group_Diet:\n  consumeItems: RawMeat,FishRaw\nWolf,Boar:\n  groups: Diet,Absent\n  tamingTime: 900\n  egg: custom\n");
		Check(rules.Contains("distinct species identifiers\t2") && rules.Contains("unresolved-group\tWolf\tAbsent"),"combined species and missing group reported");
		Check(rules.Contains("consumeItems\twildFoods") && rules.Contains("manual-field\tspecies\tBoar\tegg") && !rules.Contains("maintenanceFoods"),"candidate mappings and manual egg review");
		Check(!LegacyGuard.Pending(-1,false) && LegacyGuard.Pending(0,false) && LegacyGuard.Pending(-1,true),
			"legacy pregnancy sentinels, including signed clock");
		var stamp = new ItemDrop.ItemData { m_stack=1, m_quality=2 };
		stamp.m_customData.Add("ticket","one");
		stamp.m_customData.Add("owner","same");
		string originalStamp = MigrationPreview.Fingerprint(stamp);
		stamp.m_customData.Clear();
		stamp.m_customData.Add("owner","same");
		stamp.m_customData.Add("ticket","one");
		Check(MigrationPreview.Fingerprint(stamp)==originalStamp,"metadata order independent");
		stamp.m_customData["ticket"]="two";
		Check(MigrationPreview.Fingerprint(stamp)!=originalStamp,"same-count metadata change detected");
		Check(MigrationPreview.Seal("abc")=="abcsha256\tBA7816BF8F01CFEA414140DE5DAE2223B00361A396177A9CB410FF61F20015AD\n",
			"migration report digest");
		var emptyInventory = new ZPackage(); emptyInventory.Write(110); emptyInventory.Write((ushort)0);
		Check(MigrationPreview.InventoryItems(emptyInventory.GetArray(),out var entries) && entries.Count==0,"read-only native inventory decoding");
		var native = new ZPackage(); native.Write(110); native.Write((ushort)1);
		native.Write(4125); native.Write((byte)0); native.Write((byte)0); native.Write((byte)0);
		native.Write((byte)(4|8|64)); native.Write((ushort)3); native.Write((ushort)7); native.Write("WolfFang".GetStableHashCode()); native.Write((byte)0);
		var envelope = new ZPackage(); envelope.Write(1514557511); envelope.Write(1); envelope.Write(4); envelope.Write(2); envelope.Write(native.GetArray());
		Check(MigrationPreview.UnpackCargo(envelope.GetBase64(),out var pack) && pack[0].item.m_stack==7 && pack[0].item.m_quality==3 &&
			Math.Abs(pack[0].item.m_durability-41.25f)<.001f,"native cargo stack attributes survive read-only Zephyr envelope inspection");
		envelope.Write((byte)1);
		Check(!MigrationPreview.UnpackCargo(envelope.GetBase64(),out _) && !MigrationPreview.UnpackCargo("broken",out _),"damaged cargo remains unresolved");
		emptyInventory.Write((byte)1);
		Check(!MigrationPreview.InventoryItems(emptyInventory.GetArray(),out _),"trailing inventory data held");
		Check(!MigrationPreview.InventoryItems(new byte[11],out _) && !MigrationPreview.InventoryItems(null,out _),"unknown inventory format held");
		var prior = new ZPackage();
		prior.Write(2); prior.Write(2);
		prior.Write(SkillProvider.BesSkill); prior.Write(23.5f); prior.Write(4.75f);
		prior.Write(SkillProvider.KratyrSkill); prior.Write(7f); prior.Write(0.125f);
		prior.SetPos(0);
		var old = SkillArchive.Read(prior);
		Check(prior.GetPos() == 0 && old.Count == 2, "native parser preserves package cursor");
		var saved = new ZPackage();
		saved.Write(101); int start = saved.GetPos();
		saved.Write(2); saved.Write(1);
		saved.Write(SkillProvider.KratyrSkill); saved.Write(8f); saved.Write(0.25f);
		SkillArchive.AppendDormant(saved, start, old, SkillProvider.KratyrSkill);
		int end = saved.GetPos(); saved.SetPos(start);
		var roundtrip = SkillArchive.Read(saved);
		Check(roundtrip.Count == 2 && roundtrip[SkillProvider.BesSkill].Accumulator == 4.75f, "dormant fraction");
		Check(roundtrip[SkillProvider.KratyrSkill].Level == 8 && roundtrip[SkillProvider.KratyrSkill].Accumulator == .25f, "active progression preserved");
		saved.SetPos(end);
		SkillArchive.AppendDormant(saved, start, old, SkillProvider.KratyrSkill);
		Check(saved.GetPos() == end && saved.Size() == end, "idempotent archive");
		var reset = new ZPackage(); reset.Write(2); reset.Write(0);
		SkillArchive.AppendDormant(reset, 0, old, SkillProvider.KratyrSkill);
		reset.SetPos(0);
		Check(!SkillArchive.Read(reset).ContainsKey(SkillProvider.KratyrSkill), "active reset respected");
		var v1 = new ZPackage(); v1.Write(1); v1.Write(1); v1.Write(SkillProvider.BesSkill); v1.Write(5f); v1.SetPos(0);
		Check(SkillArchive.Read(v1)[SkillProvider.BesSkill].Accumulator == 0, "older skill record");
		foreach (Type t in typeof(SpeciesDocument).Assembly.GetTypes())
		{
			var attr = t.GetCustomAttributes(typeof(HarmonyPatch), false).Cast<HarmonyPatch>().FirstOrDefault();
			if (attr?.info.declaringType == null) continue;
			var method = attr.info;
			var target = method.declaringType.GetMethod(method.methodName, BindingFlags.Instance | BindingFlags.Static |
				BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly, null, method.argumentTypes ?? Type.EmptyTypes, null);
			Check(target != null, "native method " + method.methodName);
		}
		Check(typeof(BaseAI).GetField("m_tamable", BindingFlags.Instance | BindingFlags.NonPublic)?.FieldType == typeof(Tameable), "cached native tame field");
		Check(typeof(MonsterAI).GetField("m_consumeTarget", BindingFlags.Instance | BindingFlags.NonPublic)?.FieldType == typeof(ItemDrop), "cached native food target");
	}
}
