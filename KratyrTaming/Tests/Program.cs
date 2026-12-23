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

	private static void FlightDistribution()
    {
        int n=1000000;
        var cuts=new[]{.03f,.06f,.09f,.12f,.20f};
        var targets=new[]{.2929,.0479,.011,.00419,.00058};
        var counts=new int[9,5];
        var signs=new int[9];
        var square=new double[9];
        var cross=new double[9,9];
        for(int i=1;i<=n;i++)
        {
            var a=FlightStats.Roll(i.ToString("x32"));
            for(int j=0;j<a.Length;j++)
            {
                if(a[j]>0) signs[j]++;
                for(int k=0;k<5;k++) if(Math.Abs(a[j])>=cuts[k]) counts[j,k]++;
                square[j]+=a[j]*a[j];
                for(int k=0;k<j;k++) cross[j,k]+=a[j]*a[k];
            }
        }
        for(int j=0;j<9;j++)
        {
            Check(Math.Abs(signs[j]-.5*n)<3000,"flight signs");
            for(int k=0;k<5;k++) Check(Math.Abs(counts[j,k]-targets[k]*n)<6*Math.Sqrt(n*targets[k]),"flight distribution");
            for(int k=0;k<j;k++) Check(Math.Abs(cross[j,k])/Math.Sqrt(square[j]*square[k])<.006,"flight correlation");
            System.Console.WriteLine($"{FlightStats.Keys[j]} positive {signs[j]}, tails {counts[j,0]} {counts[j,1]} {counts[j,2]} {counts[j,3]} {counts[j,4]}");
        }
    }

    private static void CheckLab()
	{
		var yaml=MountDocument.Defaults().Replace("\r","").Replace("pose: native","pose: native  # keep this");
		var doc=MountDocument.Parse(yaml);
		var wolf=doc.Species["Wolf"];
		var d=new LabDraft { Original=MountDocument.Encode(wolf),Draft=MountDocument.Encode(wolf) };
		LabDraft.Set(wolf,0,2,.05f,true);
		Check(wolf.Seat[2]==.05f && wolf.Saddle[2]==.05f,"linked seat");
		LabDraft.Set(wolf,0,2,.15f,false);
		Check(wolf.Seat[2]==.05f,"independent seat");
		d.Edit(MountDocument.Encode(wolf)); d.Staged=d.Draft;
		d.Edit(d.Original);
		Check(d.State=="stale","stale after edit");
		d.Undo(false); Check(!d.Dirty,"undo stage"); d.Undo(true); Check(d.Dirty,"redo stage");
		Check(!LabDraft.Arguments("confirm",2,"junk") && !LabDraft.Arguments("apply",1,""),"confirmation arity");
		Check(LabDraft.Arguments("addon",3,"guard") && !LabDraft.Arguments("addon",2,"guard"),"guard arity");
		Check(LabDraft.Arguments("move",4,"saddle") && !LabDraft.Arguments("move",3,"rider"),"axis arity");
		Check(LabView.NearerJoint(9,4,100,1) && !LabView.NearerJoint(101,1,100,5) &&
			LabView.NearerJoint(9,1,9,4) && !LabView.NearerJoint(9,4,9,1) && !LabView.NearerJoint(0,-1,100,1),
			"bone picking radius, depth ties and behind-camera rejection");
		var aligned=new MountPlacement { Bone="@Spine1",CargoRows=0 };
		LabDraft.Align(aligned,true);
		Check(Math.Abs(aligned.Seat[1]-.385f)<.0001f && Math.Abs(aligned.Seat[2]-.515f)<.0001f && aligned.CargoRows==0,"horizontal preview preset");
		aligned.Saddle[1]=.31f;
		LabDraft.Align(aligned,false);
		Check(Math.Abs(aligned.Seat[1]-.445f)<.0001f && aligned.Saddle[1]==.31f,"align rider independently");
		var carrier=new MountPlacement { Bone="@Spine2",Posture="Vertical",Saddle=new[]{0f,.2f,-.5f} };
		LabRider.Align(carrier,null);
		Check(Math.Abs(carrier.Seat[1]-.08f)<.0001f && Math.Abs(carrier.Seat[2]+.28f)<.0001f,"carrier initial offset");
		LabDraft.Set(carrier,1,1,90f,true);
		Check(Math.Abs(carrier.Seat[0]-.22f)<.0001f && Math.Abs(carrier.Seat[2]+.5f)<.0001f,"linked right angle rotation");
		LabDraft.Set(carrier,2,2,2f,true);
		Check(Math.Abs(carrier.Seat[0]-.44f)<.0001f,"linked length scales rider offset");
		LabDraft.Set(carrier,1,0,-24f,true);
		LabDraft.Set(carrier,1,2,8f,true);
		var another=new MountPlacement { Bone="@Chest",Posture="Vertical",Saddle=new[]{0f,.25f,-1f} };
		LabRider.Align(another,carrier);
		Check(Math.Abs(another.Seat[2]+.78f)<.0001f && Math.Abs(another.Seat[1]-.13f)<.0001f &&
			another.Bone=="@Chest" && another.Saddle[2]==-1f,"transfer rider across rotations without copying gear");
		Check(another.SeatRotation.All(n=>Math.Abs(n)<.001f),"transfer relative seat rotation across three axes");
		another.SeatRotation=new[]{12f,30f,5f};
		var fixedSeat=another.Seat.ToArray();
		LabDraft.Set(another,1,1,60,false,true);
		Check(fixedSeat.SequenceEqual(another.Seat) && Math.Abs(another.SeatRotation[1]-90)<.001f,"rotation link only");
		var priorFacing=another.SeatRotation.ToArray();
		LabDraft.Set(another,1,1,90,true,false);
		Check(priorFacing.SequenceEqual(another.SeatRotation) && !fixedSeat.SequenceEqual(another.Seat),"position link only");
		fixedSeat=another.Seat.ToArray();
		LabDraft.Set(another,2,2,1.5f,false);
		Check(fixedSeat.SequenceEqual(another.Seat),"unlinked rider remains independent");
		var suggested=new LabDraft { Original=d.Original,Draft=MountDocument.Encode(another),Suggested=MountDocument.Encode(another) };
		var savedLab=new LabSession(); savedLab.Drafts.Add("Test",suggested);
		var loadedLab=MountDocument.ReadLab(MountDocument.Encode(savedLab)).Drafts["Test"];
		Check(!loadedLab.Dirty && loadedLab.Staged==null && loadedLab.State=="aligned","preview is clean and unstaged after resume");
		loadedLab.Edit(MountDocument.Encode(carrier));
		Check(loadedLab.Dirty,"edited preview must be saved");
		Check(LabSession.CanSave("missing profile") && LabSession.CanSave("Vertical") &&
			LabSession.CanSave("native saddle") && LabSession.CanSave("mounts disabled") && !LabSession.CanSave("juvenile") &&
			LabSession.Compatible("0.7.22"),"save generated fits without enabling host mounts");
		Check(LabSession.Compatible("0.7.19") && LabSession.Compatible("0.7.20") && !LabSession.Compatible("0.7.18"),"compatible lab versions");
		bool locked=false;
		for(int frame=0;frame<240;frame++)
		{
			bool modal=LabView.TextOpen(locked,locked,false);
			locked=!modal;
			Check(locked,"ignore synthetic visibility at "+frame);
		}
		Check(LabView.TextOpen(true,true,true) && LabView.TextOpen(false,true,false),"respect external text dialogs");
		Check(LabView.Distance(3,.18f,1.8f,1) >= 2.75f && LabView.Distance(0,.18f,1.8f,.1f)>=1.8f,"no abrupt zoom into body");
		var history=new LabDraft { Original="0",Draft="0" };
		for(int i=1;i<=64;i++) history.Edit(i.ToString());
		for(int i=0;i<64;i++) history.Undo(false);
		Check(history.Draft=="0","64-step undo");
		history.Edit("1"); history.Edit("2",true); history.Undo(false);
		Check(history.Draft=="0","one undo per drag");
		var s=new LabSession { Queue=new(){"Wolf:0"},Drafts=new(){{"Wolf",d}} };
		Check(MountDocument.ReadLab(MountDocument.Encode(s)).Drafts["Wolf"].Draft==d.Draft,"resume round trip");
		foreach(string input in new[]{"NaN","Infinity","-Infinity","1,2","x"})
		{
			bool bad=false;
			try { LabDraft.Number(input); } catch (FormatException) { bad=true; }
			Check(bad,"reject "+input);
		}
		foreach(var input in new[]{yaml,yaml.Replace("\n","\r\n"),MountDocument.Encode(doc)})
		{
			var merged=MountSettings.MergeLab(input,new(){{"Wolf",wolf},{"ExtraWolf",wolf}});
			var result=MountDocument.Parse(merged);
			Check(result.Species["Wolf"].Saddle[2]==.15f && result.Species["ExtraWolf"].Seat[2]==.05f,"merged placement");
			Check(result.Species["Wolf"].CargoRows==wolf.CargoRows,"preserve cargo");
			Check(!input.Contains("# keep this") || merged.Contains("# keep this"),"preserve inline comments");
		}
	}

	private static void CheckTack()
	{
		var assembly = typeof(MountEquipment).Assembly;
		foreach (var (id,name,vertices,triangles,width,height,depth) in new[]{
			("Kratyr_RidingSaddle","KT_WayfarerSaddle",766,300,.695,.623,.770),
			("Kratyr_MistboundSaddle","KT_MistboundSaddle",756,300,.695,.644,.770),
			("Kratyr_WayfarerBackCarrier","KT_WayfarerBackCarrier",554,264,.586,.5785,.5955),
			("Kratyr_MistboundBackCarrier","KT_MistboundBackCarrier",586,284,.586,.6035,.6035)})
		{
			Check(TackArt.TierName(id)==name,"tier model "+id);
			using var data=assembly.GetManifestResourceStream("KratyrTaming."+name+".meshes");
			using var mesh=new BinaryReader(data);
			Check(data.Length==4+32*vertices+6*triangles,"tier mesh size "+name);
			CheckMesh(mesh,(triangles,width,height,depth),MountFit.UsesCarrierPair(id,"Vertical")?"carrier":"saddle");
			Check(data.Position==data.Length,"one complete model "+name);
		}
		foreach (var item in RidingGear.All.Where(g=>g.Tier==RidingGear.Grade.Makeshift || RidingGear.Accessory(g.Id)))
			Check(TackArt.TierName(item.Id)==null,"original art "+item.Id);
		using (var image=new BinaryReader(assembly.GetManifestResourceStream("KratyrTaming.KT_TierTack.png")))
			Check(image.ReadUInt32()==0x474E5089 && image.ReadBytes(12).Length==12 && image.ReadUInt32()==0x20000 &&
				image.ReadUInt32()==0x10000,"512 x 256 tier atlas");
		Check(TackArt.Names.Length==20 && TackArt.Names[0]=="Royal Blue" && TackArt.Names.Distinct().Count()==20 &&
			!TackArt.ValidVariant(-1) && !TackArt.ValidVariant(20),"seat palette defaults and bounds");
		Check(!TackArt.Dyeable(MountEquipment.Bags) && !TackArt.Dyeable("SaddleLox"),"exclude bags and native gear");
		foreach (string seat in RidingGear.All.Where(g=>!RidingGear.Accessory(g.Id)).Select(g=>g.Id))
			for (int i=0;i<20;i++)
			{
				string file=TackArt.IconFile(seat,i);
				using var png=assembly.GetManifestResourceStream("KratyrTaming."+file);
				using var header=new BinaryReader(png);
				Check(TackArt.Dyeable(seat) && header.ReadUInt32()==0x474E5089 && header.ReadBytes(12).Length==12 &&
					header.ReadUInt32()==0x80000000 && header.ReadUInt32()==0x80000000,"128px seat icon "+file);
			}
		void GuardImage(string file,int color)
		{
			using var png=assembly.GetManifestResourceStream("KratyrTaming."+file+".png");
			using var header=new BinaryReader(png);
			Check(header.ReadUInt32()==0x474E5089 && header.ReadBytes(12).Length==12 &&
				header.ReadUInt32()==65536 && header.ReadUInt32()==65536 &&
				header.ReadByte()==8 && header.ReadByte()==color,"256px guard art "+file);
		}
		GuardImage("KT_Guards",2);
		foreach (var (tier,triangles,rate) in new[]{("Hide",176,10),("Bronze",272,20),("Iron",188,30),
			("Silver",200,40),("BlackMetal",200,60),("Carapace",224,75)})
		{
			string id="Kratyr_RiderGuard_"+tier;
			string name=TackArt.GuardName(id);
			Check(Math.Abs(RidingGear.Get(id).Guard*100-rate)<.0001f && name=="KT_Guard_"+tier,"guard identity "+tier);
			GuardImage(name+"_Icon",6);
			foreach (string fit in new[]{"_H","_V"})
			{
				using var binary=assembly.GetManifestResourceStream("KratyrTaming."+name+fit+".meshes");
				using var meshReader=new BinaryReader(binary);
				CheckMesh(meshReader,(triangles,0,0,0),fit);
				Check(binary.Position==binary.Length,"one complete guard pair "+name+fit);
			}
		}
		Check(MountFit.UsesCarrierPair("Kratyr_MasterworkBackCarrier","Vertical") &&
			MountFit.UsesCarrierPair("Kratyr_TrailBackCarrier","Vertical") &&
			!MountFit.UsesCarrierPair(MountEquipment.Makeshift,"Custom") &&
			!MountFit.UsesCarrierPair("Kratyr_TrailSaddle","Horizontal"),"guard orientation follows fitted geometry");
		foreach (var name in new[] { "KT_Hide.png", "KT_MakeshiftSaddle_Icon.png", "KT_Saddlebags_Icon.png" })
		{
			using var image = assembly.GetManifestResourceStream("KratyrTaming." + name);
			Check(image != null && image.ReadByte() == 137 && image.ReadByte() == 80, "embedded tack texture " + name);
		}
		using var stream = assembly.GetManifestResourceStream("KratyrTaming.Tack.meshes");
		using var reader = new BinaryReader(stream);
		CheckMesh(reader,(292,.695,.575,.770),"saddle");
		CheckMesh(reader,(280,.965,.389,.376),"bags");
		Check(stream.Position==stream.Length,"complete tack mesh library");
		using var pair=assembly.GetManifestResourceStream("KratyrTaming.CarrierBags.meshes");
		using var pairReader=new BinaryReader(pair);
		CheckMesh(pairReader,(248,.969,.305,.346),"carrier bags");
		using var carrier=assembly.GetManifestResourceStream("KratyrTaming.BackCarrier.meshes");
		using var carrierReader=new BinaryReader(carrier);
		CheckMesh(carrierReader,(240,.600,.5655,.5955),"carrier");
		Check(carrier.Position==carrier.Length,"one complete carrier");
		Check(pair.Position==pair.Length,"single carrier bag pair");
		Check(MountFit.UsesCarrierPair(MountEquipment.Carrier,"Vertical") &&
			!MountFit.UsesCarrierPair(MountEquipment.Carrier,"Horizontal") &&
			!MountFit.UsesCarrierPair(MountEquipment.Riding,"Vertical") &&
			!MountFit.UsesCarrierPair(MountEquipment.Makeshift,"Horizontal"),"carrier bags only for upright Back Carriers");
	}

	private static void CheckMesh(BinaryReader reader,(int,double,double,double) spec,string fit)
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
		if (fit is "_H" or "_V")
		{
			Check(min[0]<-.30f && max[0]>.30f && Math.Abs(min[0]+max[0])<.001f &&
				(fit=="_H" ? max[2]<.10f && min[2]<-.35f : max[2]>.13f && min[2]>-.28f),"paired guard orientation "+fit);
			return;
		}
		Check(Math.Abs(max[0]-min[0]-spec.Item2)<.002 && Math.Abs(max[1]-min[1]-spec.Item3)<.002 &&
			Math.Abs(max[2]-min[2]-spec.Item4)<.002, "tack metre dimensions");
		Check(fit switch
		{
			"carrier bags" => min[0]<-.48 && max[0]>.48,
			"carrier" => min[1]<-.16 && max[1]>.39,
			"saddle" => min[1]<-.35 && max[1]>.2,
			"bags" => max[2]<-.13,
			_ => false
		}, "mounted orientation "+fit);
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
		foreach (int triangles in new[] { 52, 32, 32, 32, 24, 32, 32, 32 })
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
			if (triangles==52) Check(Math.Abs(min)<.0001 && Math.Abs(max-.545f)<.0001,"trough base and rim");
			else for (int tier=0;tier<4;tier++)
			{
				float height=.125f+.08f*tier;
				float scale=height/(max-min);
				float pos=TroughFoodDisplay.PileY(min,scale);
				Check(max>min && Math.Abs(pos+min*scale-.19f)<.0001 && Math.Abs(pos+max*scale-.19f-height)<.0001,"scaled pile rests on floor");
			}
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

	private static void ImpactChecks()
	{
		var rules=new RidingPolicy();
		var encoded=MountDocument.Encode(new MountDocument());
		var prior=MountSettings.PriorImpactSchema(encoded);
		Check(!prior.Contains("preserveMomentum") && !prior.Contains("impactRanges") && prior.Contains("balanceVersion"),"old lab default signature");
		foreach(var (animal,speed,reach) in new[]{("Wolf",6f,5.6f),("Neck",2.6f,1.35f),("Troll",2.2f,1.1f),("Deer",6.4f,6.3f)})
		{
			var profile=new MountProfile(1,1,speed,reach);
			foreach (float step in new[]{.02f,.016f})
			{
				float distance=0,legacy=0,oldSpeed=speed;
				for (int tick=0;tick<150;tick++)
				{
					float force=RideMobility.Brake(profile,speed,distance,step,rules.PreserveMomentum);
					Check(force==0,"no reach impulse");
					distance+=speed*step;
					oldSpeed-=RideMobility.Brake(profile,oldSpeed,legacy,step,false);
					legacy+=oldSpeed*step;
				}
				Check(Math.Abs(legacy-reach)<.001 && distance>legacy && oldSpeed<.001,"legacy brake isolated");
				System.Console.WriteLine($"Synthetic {animal}, dt {step}: former stop {legacy:F2} m, new velocity {speed:F2} m/s after {150*step:F2} s");
			}
		}
		var example=new System.Collections.Generic.SortedDictionary<string,MountPlacement>(StringComparer.Ordinal) {
			["Wolf"]=new MountPlacement{Bone="Spine"},["Neck"]=new MountPlacement{Bone="Chest"} };
		string export=MountDocument.Encode(example);
		Check(export.Contains("Neck:") && export.Contains("Wolf:") && !export.Contains("!!"),"saved fits library YAML");
		var allocated=(Func<long>)typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread",Type.EmptyTypes).CreateDelegate(typeof(Func<long>));
		var motion=new Trajectory();
		allocated();
		long before=allocated();
		float sum=0;
		for(int tick=0;tick<100000;tick++)
		{
			motion.Sample(true,12,0,true);
			motion.Sample(false,9,-6,true);
			sum+=motion.Sample(true,0,0,true)+ImpactRules.Drag(tick%1000,200,50);
		}
		long bytes=allocated()-before;
		System.Console.WriteLine($"100k synthetic contact sequences with load math: {bytes} allocated bytes, checksum {sum}.");
		var owned=new HitData(); var other=new HitData();
		Landings.Active=owned;
		Check(ImpactDamage.Scalar(.8f,owned)==1 && ImpactDamage.Scalar(.8f,other)==.8f &&
			ImpactDamage.Threshold(.1f,owned)==0 && ImpactDamage.Threshold(.1f,other)==.1f,"isolated fall hit");
		Landings.Active=null;
		var drakeRange=ImpactRules.Range("Hatchling",rules);
        var seekerRange=ImpactRules.Range("Seeker",rules);
        Check(Math.Abs(ImpactRules.Loss(12,(drakeRange[0]+drakeRange[1])/2,100)-.025f)<.0001 &&
            Math.Abs(ImpactRules.Loss(20,(seekerRange[0]+seekerRange[1])/2,100)-.09f)<.0001,"uncontrolled flyer falls");
        Check(ImpactRules.Range("SeekerBrute",rules)[1]==0 && ImpactRules.Range("SeekerBrood",rules)[0]>0,"exact immunity");
		Check(ImpactRules.Range("KC_Construct_Neck",rules)[2]==40 && ImpactRules.Range("Wolf",rules)[3]==88,"catalog");
		Check(ImpactRules.Loss(4,1,100)==0 && ImpactRules.Loss(12,.5f,100)==.25f &&
			ImpactRules.Loss(12,.5f,200)==.125f && ImpactRules.Loss(20,1.06f,100)==1,"reference fall curve");
		var path=new Trajectory();
		path.Sample(false,200,-10,false);
		Check(path.Sample(true,12,0,true)==0,"spawn");
		path.Sample(false,11,-5,false);
		Check(path.Mounted && path.Sample(true,0,0,false)==12 && path.Sample(true,0,0,false)==0,"one dismounted landing");
		path.Free=2; path.Sample(false,6,0,true); path.Sample(false,3,-5,true);
		Check(path.Sample(true,0,0,true)==4,"high hop allowance");
		Check(ImpactRules.Size(0,600)==0 && ImpactRules.Size(.72f,50)==.72f,"raw size gate");
		var stats=new ImpactStats{Carry=50,Fall=.5f};
		stats.Resolve(new float[]{0,0,0,0,1,1,.10f},null,null);
		Check(Math.Abs(stats.Effective-.45f)<.00001f,"full Ranger landing protection");
		Check(RideMobility.RangerSpeed(null)==1f,"no speed bonus without a rider");
		stats.Resolve(new float[]{100,100,100,100,1,1,0},null,null);
		Check(Math.Abs(stats.Strength-95)<.00002f && Math.Abs(stats.Effective-.25f)<.00001f,"attribute factors");
		stats.Resolve(null,"Kratyr_RidingSaddle","Kratyr_RiderGuard_Hide");
		Check(Math.Abs(stats.Effective-.5f*.96f*.97f)<.00001f,"cushioning");
		int[] weights={0,50,100,200,400,800};
		float[,] table={{100,97.8f,95,89.3f,46,10.3f},{100,97.8f,95,89.3f,78.4f,39.5f},{100,97.8f,95,89.3f,78.4f,61.2f}};
		for(int i=0;i<3;i++)
		{
			int rating=200<<i;
			for(int j=0;j<weights.Length;j++)
				Check(Math.Abs(ImpactRules.Drag(weights[j],rating,50)*100-table[i,j])<.1,"cargo parity");
			for(int w=0;w<=1200;w++)
			{
				float b=ImpactRules.Drag(w,rating,50);
				Check(b>=ImpactRules.Drag(w+1,rating,50) && b<=ImpactRules.Drag(w,rating,100) &&
					b<=ImpactRules.Drag(w,rating*2,50) && b>=.08f && b<=1,"cargo monotonic");
			}
		}
		double x=0,y=0,xy=0;
		for(int i=1;i<=10000;i++)
		{
			string seed=i.ToString("x32");
			double f=ImpactRules.Roll(seed,"fallDamage"),c=ImpactRules.Roll(seed,"carryStrength");
			if(i==1) Check(Math.Abs(f*.025+.15-.14428195718808848)<1e-10 && Math.Abs(c*5+50-53.03914512546172)<1e-9,"SHA parity");
			Check(Math.Abs(f)<2 && Math.Abs(c)<2 && f==ImpactRules.Roll(seed.ToUpperInvariant(),"fallDamage"),"canonical extra axes");
			x+=f;y+=c;xy+=f*c;
		}
		Check(Math.Abs(x)<300 && Math.Abs(y)<300 && Math.Abs(xy)<300,"centered and independent");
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
		if (args.Length==5 && args[2]=="--lab-session")
		{
			var saved=MountDocument.ReadLab(File.ReadAllText(args[3]));
			Check(LabSession.Compatible(saved.Version),"compatible session");
			var draft=saved.Drafts[args[4]];
			Check(draft.Addon!=null && draft.Trim!="","normalized optional fields");
			var placement=MountDocument.Encode(MountDocument.Decode(draft.Draft));
			Check(placement==draft.Draft,"stable placement");
			System.Console.Write(placement);
			return;
		}
		if (args.Length==3 && args[2]=="--mount-fit-check")
		{
			string text=File.ReadAllText(Path.Combine(be,"config","KratyrTaming","Mounts.yaml"));
			string brute="Greydwarf_Elite";
			var ids=new[]{brute,"Prowler_TW","GrizzlyBear_TW"};
			var expanded=Standalone.ExpandMounts(text,ids,(id,posture)=>Standalone.SavedFit(id)
				?? throw new Exception("Requested a nonexistent preset: "+id),msg=>throw new Exception(msg));
			var result=MountDocument.Parse(expanded);
			var live=result.Species[brute];
			Check(result.Species["Prowler_TW"].Saddle[1]==.224f && result.Species["Prowler_TW"].Seat[2]==.2515788f,"authored Prowler placement selected");
			Check(MountDocument.Encode(live)==MountDocument.Encode(Standalone.SavedFit(brute)),"authored Brute fit selected");
			System.Console.WriteLine($"Brute {live.Bone}: saddle {string.Join(",",live.Saddle)}, seat {string.Join(",",live.Seat)}");
			return;
		}
		if (args.Length==3 && args[2]=="--lab-check")
		{
			string text=File.ReadAllText(Path.Combine(be,"config","KratyrTaming","Mounts.yaml"));
			var doc=MountDocument.Parse(text);
			var p=doc.Species["Wolf"];
			p.Saddle[2]+=.01f;
			var result=MountSettings.MergeLab(text,new(){{"Wolf",p},{"LabCheckWolf",p}});
			Check(MountDocument.Parse(result).Species.Count==doc.Species.Count+1,"profile simulation");
			System.Console.WriteLine("Profile placement merge passed in memory.");
			return;
		}
		if (args.Length==3 && args[2]=="--ride-policy")
		{
			string dir=Path.Combine(be,"config","KratyrTaming");
			var mounts=MountDocument.Parse(File.ReadAllText(Path.Combine(dir,"Mounts.yaml")));
			SpeciesDocument.Parse(File.ReadAllText(Path.Combine(dir,"Species.yaml")));
			Check(mounts.Enabled && mounts.Riding.GroundTrial,"active riding policy");
			System.Console.WriteLine($"Verified host settings. Authored profiles {mounts.Species.Count}, trial {mounts.Riding.GroundTrial}, balance {mounts.Riding.BalanceVersion}.");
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
        var codes=typeof(System.Reflection.Emit.OpCodes).GetFields(BindingFlags.Static|BindingFlags.Public)
            .Select(f=>(System.Reflection.Emit.OpCode)f.GetValue(null)).ToDictionary(c=>c.Value);
        var sprintInput=game.MainModule.GetType("PlayerController").Methods.Single(m=>m.Name=="FixedUpdate").Body.Instructions
            .Select(i=>new CodeInstruction(codes[i.OpCode.Value],
                i.Operand is Mono.Cecil.MethodReference call && call.DeclaringType.Name=="Player" && call.Name=="GetStamina"
                    ? (object)typeof(Player).GetMethod("GetStamina",Type.EmptyTypes)
                    : i.Operand is Mono.Cecil.FieldReference field && field.DeclaringType.Name=="PlayerController"
                        ? typeof(PlayerController).GetField(field.Name,BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic)
                        : i.Operand));
        Check(RideView.SprintInput.Transpiler(sprintInput).Count(i=>i.operand is MethodInfo method &&
            method.DeclaringType==typeof(RideView.SprintInput) && method.Name=="Available")==3,
            "Mount stamina gates both toggle and held sprint input");
        var rewritten=sprintInput.Where(i=>!(i.operand is string)).ToList();
        var outside=new CodeInstruction(System.Reflection.Emit.OpCodes.Callvirt,typeof(Player).GetMethod("GetStamina",Type.EmptyTypes));
        rewritten.Insert(0,outside);
        Check(RideView.SprintInput.Transpiler(rewritten).Count(i=>i.operand is MethodInfo method &&
            method.DeclaringType==typeof(RideView.SprintInput) && method.Name=="Available")==3 &&
            ((MethodInfo)outside.operand).DeclaringType==typeof(Player),
            "Rewritten input names preserve mount sprint and unrelated player stamina checks");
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
		CheckLab();
		Check(TamingTick.StarTime(900,1)==900 && TamingTick.StarTime(900,5)==1080,"star duration is additive");
		foreach(string name in new[]{"Boar","Wolf","Lox","Asksvin","Hen","Neck"})
			Check(BreedingPolicy.Reviewed(name),"reviewed "+name);
		foreach(string name in new[]{"Skeleton","Wolf_cub","Wolf_TW","Troll","Draugr","KC_Construct_Neck","Fenring","Seeker","Deer"})
			Check(!BreedingPolicy.Reviewed(name),"excluded "+name);
		Check(!BreedingPolicy.CustomAllowed("Neck","Troll"),"foreign adult");
		SpeciesDocument.Parse("schemaVersion: 1\nspecies:\n  Neck: {taming: {policy: inherit}}",out var oldNeck);
		Check(oldNeck["Neck"].Mode==BirthMode.EggLaying,"old Neck route");
		SpeciesDocument.Parse("schemaVersion: 1\nspecies:\n  Neck: {breeding: {mode: Disabled}}",out var disabledNeck);
		Check(disabledNeck["Neck"].Mode==BirthMode.Disabled,"explicit override");
		CheckJumpRise();
		Check(FeedingTrough.Columns==4 && FeedingTrough.Rows==2 && FeedingTrough.Wood==12,"trough capacity and cost");
        Check(Calls("Container","OnDestroyed").Contains("Container.DropAllItems") &&
            Calls("Tameable","OnConsumedItem").Contains("Tameable.ResetFeedingTimer"),"trough destruction and feeding callbacks");
        var directPanel=new RideHud(true);
        Check(directPanel.Direct && ReferenceEquals(directPanel.Canvas,null),"direct mount HUD does not create a Unity canvas");
        var bounds=RideHud.ScreenRect(new UnityEngine.Rect(165,26,319,20),new UnityEngine.Vector2(400,750),1.5f);
        Check(bounds.x==647.5f && bounds.y==789 && bounds.width==478.5f && bounds.height==30,"direct mount HUD scales and offsets labels and bars together");
        Check(RideHud.BarLift(1,118,184,220,1440)==0 && RideHud.BarLift(1,160,120,164,1080)==80 &&
            RideHud.BarLift(1.5f,160,145,210,1080)==155,"fixed mount HUD lifts overlapping player bars");
        Check(RideMobility.Wade(.6f,.55f,.8f) && !RideMobility.Wade(2,.55f,.8f) &&
            !RideMobility.Wade(.3f,.55f,.2f),"shore needs shallow walkable footing");
        var fastSwim=RideMobility.SwimFactors(true,true,1);
        Check(RideHandling.Pace(true)==.5f && RideHandling.Pace(false)==1f &&
            RideHandling.SprintCost(true,false)==1f && RideHandling.SprintCost(false,true)==1f &&
            RideHandling.SprintCost(true,true)==2f && fastSwim.Drain*RideHandling.SprintCost(true,true)==3f &&
            fastSwim.Speed*RideHandling.Pace(true)==.65f,"Rider weight halves travel and doubles only fast travel costs");
        Check(Math.Abs(fastSwim.Speed/fastSwim.Drain-13f/15f)<.00001f,"fast swim range per stamina bar");
        Check(fastSwim==(1.3f,1.5f) &&
            RideMobility.SwimFactors(true,false,1)==(1f,1f) &&
            RideMobility.SwimFactors(false,true,1)==(1f,1f) &&
            RideMobility.SwimFactors(true,true,0)==(1f,1f),"mounted swim sprint requires steering, sprint and stamina");
        Check(RideHandling.BearSwingScale(.01f,10f)==1f &&
            Math.Abs(RideHandling.BearSwingScale(4f,10f)*110f-12f)<.0001f &&
            Math.Abs(RideHandling.BearSwingScale(4f,15f)*110f-18f)<.0001f &&
            RideHandling.BearSwingScale(float.NaN,10f)==0 && RideHandling.BearSwingScale(float.PositiveInfinity,10f)==0,
            "bear attack motion preserves small lunges and limits animation spikes");
        Check(RideHandling.DrakeWalk(0,1)==0 && RideHandling.DrakeWalk(.1f,1)==0 &&
            RideHandling.DrakeWalk(2,.8f)==4.5f && RideHandling.DrakeWalk(6,1)==6,"Drake walk blend and idle");
        Check(RideFlight.Exhausted(0) && !RideFlight.Exhausted(.01f) && RideFlight.Exhausted(float.NaN),"flight requires positive stamina");
        Check(RideFlight.CanCatch(true,false,.1f) && !RideFlight.CanCatch(true,false,0) &&
            !RideFlight.CanCatch(true,true,10) && !RideFlight.CanCatch(false,false,10),"catch free fall with stamina only while airborne");
        Check(RideFlight.Drop(true,true,false) && !RideFlight.Drop(true,true,true) && !RideFlight.Drop(false,true,false)
            && !RideFlight.Drop(true,false,false),"Ctrl drops only from glide and must be released after catching");
        Check(Landings.TrackImpact(false,true,true) && !Landings.TrackImpact(false,true,false) &&
            !Landings.TrackImpact(false,false,true) && Landings.TrackImpact(true,false,false),"mounted flying summons participate in impact tracking");
        foreach (var flyer in new[]{"Hatchling","Seeker"})
        {
            var fall=new Trajectory{Armed=true,Peak=18,Mounted=true};
            fall.Sample(false,14,-8,true);
            float drop=fall.Sample(true,6,0,true);
            float factor=ImpactRules.Range(flyer,new RidingPolicy())[0];
            Check(drop==12 && ImpactRules.Loss(drop,factor,100)>0 && ImpactRules.Loss(4,factor,100)==0 &&
                fall.Sample(true,6,0,true)==0,"one damaging exhausted fall and safe short drop "+flyer);
        }
        Check(RideHandling.StrideFactor(.5f)==1 && RideHandling.StrideFactor(1)==1 &&
            RideHandling.StrideFactor(2)<1 && RideHandling.StrideFactor(4)>.55f &&
            RideHandling.StrideFactor(float.NaN)==1,"visual stride compensation only for oversized mounts");
        Check(RideView.RemoteMatch(41,41,41,true) && !RideView.RemoteMatch(0,0,0,true) &&
            !RideView.RemoteMatch(41,42,41,true) && !RideView.RemoteMatch(41,41,42,true) &&
            !RideView.RemoteMatch(41,41,41,false),"observer requires matching rider, seat and attachment");
        Check(RideView.Correctable(.01f) && !RideView.Correctable(0) && !RideView.Correctable(float.NaN) &&
            !RideView.Correctable(1f),"rider compensation ignores tiny movements and discontinuities");
        Check(RideView.RemoteCorrection(.63f) && RideView.RemoteCorrection(.65f) &&
            RideView.RemoteCorrection(9f) && RideView.RemoteCorrection(144f),"remote saddle alignment survives large offsets");
        Check(!RideView.RemoteCorrection(0) && !RideView.RemoteCorrection(float.PositiveInfinity) &&
            !RideView.RemoteCorrection(float.NaN),"skip invalid remote corrections");
        Check(GroundMount.ShowLanded(41,41,41) && !GroundMount.ShowLanded(41,41,0) &&
            !GroundMount.ShowLanded(0,41,41) && !GroundMount.ShowLanded(41,42,41) &&
            !GroundMount.ShowLanded(42,42,41),"Drake landing ends on launch, dismount or handoff");
        Check(RideView.Permitted(ItemDrop.ItemData.ItemType.Bow,Attack.AttackType.Projectile,true,Skills.SkillType.Bows) &&
            RideView.Permitted(ItemDrop.ItemData.ItemType.OneHandedWeapon,Attack.AttackType.Horizontal,false,Skills.SkillType.Swords),"rider bows and swings");
        Check(RideView.Permitted(ItemDrop.ItemData.ItemType.TwoHandedWeapon,Attack.AttackType.Horizontal,false,Skills.SkillType.Axes) &&
            !RideView.Permitted(ItemDrop.ItemData.ItemType.OneHandedWeapon,Attack.AttackType.Projectile,false,Skills.SkillType.Spears) &&
            RideView.Permitted(ItemDrop.ItemData.ItemType.TwoHandedWeapon,Attack.AttackType.Area,false,Skills.SkillType.Clubs),"allow heavy primary attacks but exclude thrown attacks");
        Check(Calls("Sadle","UpdateDrown").Count(x=>x=="Mathf.Ceil")==1 && Calls("Sadle","UpdateDrown").Contains("Character.Damage"),"single native saddle drowning calculation");
        var recovery=game.MainModule.GetType("Sadle").Methods.Single(m=>m.Name=="UpdateStamina").Body.Instructions;
        foreach(var field in new[]{"m_staminaRegen","m_staminaRegenHungry"})
            Check(recovery.Count(op=>op.OpCode.Code==Mono.Cecil.Cil.Code.Ldfld && op.Operand is Mono.Cecil.FieldReference f &&
                f.DeclaringType.Name=="Sadle" && f.Name==field)==1,"single recovery read for "+field);
        Check(RideHandling.WalkRecovery(false,true,false,4)==.8f,"manual walking");
        Check(RideHandling.Protect(0,10,false)==15 && RideHandling.Protect(0,10,true)==20 &&
            RideHandling.Protect(20,12,false)==20 && RideHandling.Protect(20,19,false)==24,"rider input protection never shortens attack window");
        Check(RideHandling.Reaction(0,false)==1 && RideHandling.Reaction(0,true)==0 &&
            RideHandling.Reaction(1,false)==0 && RideHandling.Reaction(1,true)==0 &&
            RideHandling.Reaction(2,false)==2 && RideHandling.Reaction(2,true)==0 &&
            RideHandling.Reaction(3,true)==2 && RideHandling.Reaction(3,false)==2 && RideHandling.Reaction(9,false)==0,"per-mount damage response");
        Check(RideHandling.WalkRecovery(true,true,false,4)==.8f,"steering overrides Auto");
        Check(RideHandling.WalkRecovery(true,false,false,4)==1f,"creature-controlled Auto");
        Check(RideHandling.WalkRecovery(false,false,false,0)==1f && RideHandling.WalkRecovery(false,true,false,.001f)==1f,"rest and stationary jitter");
        Check(RideHandling.WalkRecovery(false,true,true,16)==1f,"preserve sprint rules");
        Check(Calls("Sadle","UpdateStamina").Contains("Tameable.IsHungry") &&
            Calls("Sadle","FixedUpdate").Contains("Character.IsTamed") && Calls("Sadle","UpdateRiding").Contains("Character.IsTamed"),
            "construct saddle adapts hunger and riding without adding tame biology");
        Check(Calls("ZNetScene","Destroy").Contains("ZDOMan.DestroyZDO"),"permanent network removal releases tack");
        Check(Calls("Character","OnDeath").Contains("Action.Invoke") && Calls("Tameable","Awake").Contains("Tameable.OnDeath"),
            "native death dispatches the tameable callback");
        Check(Calls("Player","FindHoverObject").Contains("Physics.RaycastNonAlloc"),"mounted hover uses the native nonallocating ray");
        Check(Calls("Player","AutoPickup").Contains("Physics.OverlapSphereNonAlloc") && Calls("Player","AutoPickup").Contains("Vector3.get_up"),"mounted pickup keeps native overlap and origin");
        Check(RideView.Permitted(ItemDrop.ItemData.ItemType.Bow,Attack.AttackType.Projectile,false,Skills.SkillType.Crossbows),"rider crossbow primary");
        Check(Calls("EnemyHud","UpdateHuds").Count(call=>call=="Character.GetHeadPoint")==1,
            "remote rider name and health bar use the native HUD head point");
        Check(Calls("EnemyHud","UpdateHuds").Contains("Player.GetHoverCreature") &&
			typeof(Player).GetField("m_hoveringCreature",BindingFlags.NonPublic|BindingFlags.Instance)?.FieldType==typeof(Character),
			"mounted hover restores the creature reference used by health bars");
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
            !new RideStats{ProtectionMin=.1f,ProtectionMax=1.01f}.Valid(),"reject incomplete, reversed and excessive ranges");
        var covered=new RideStats{ProtectionMin=.8f,ProtectionMax=.8f};
        Check(covered.Valid() && CloseTo(new RiderProtection("ModWolf","Quick",covered,new RidingPolicy(),0,.75f).Value,.95f),
            "species and combined protection can exceed sixty percent");
        var custom=new RideStats{ProtectionMin=.04f,ProtectionMax=.08f};
        Check(custom.Valid() && CloseTo(Guard("ModWolf",1,null,custom).Value,.08f),"custom species protection");
        Check(RiderDamage.Eligible(HitData.HitType.EnemyHit) && !RiderDamage.Eligible(HitData.HitType.Self) &&
            !RiderDamage.Eligible(HitData.HitType.Drowning) && !RiderDamage.Eligible(HitData.HitType.EdgeOfWorld),"rider protection hit types");
        var damage=new HitData.DamageTypes { m_blunt=50,m_fire=30,m_damage=20 };
        damage.Modify(1-Guard("Lox",1).Value);
        Check(CloseTo(damage.GetTotalDamage(),40),"60 percent reduction on mixed damage");
        Check(CloseTo(RidingResult.SwimFactor(0,0),1) && CloseTo(RidingResult.SwimFactor(100,0),.8f) &&
            CloseTo(RidingResult.SwimFactor(0,100),.9f) && CloseTo(RidingResult.SwimFactor(100,100),.7f),"swim training reductions");
        Check(CloseTo(RidingResult.SwimFactor(125,100),.65f) && CloseTo(RidingResult.SwimFactor(400,100),.5f),"swim overflow and cap");
        Check(DrowningDisplay.Tick(50,1000)=="50 HP (5%)" &&
            DrowningDisplay.Tick(50*RidingResult.DrownFactor(100),1000)=="35 HP (3.5%)","drowning tick before and after Fortitude");
        Check(DrowningDisplay.Tick(39,773)=="39 HP (5.05%)" && DrowningDisplay.Tick(0,0)=="-","rounded drowning tick and absent health");
        Check(CloseTo(RidingResult.DrownFactor(0),1) && CloseTo(RidingResult.DrownFactor(100),.7f) &&
            CloseTo(RidingResult.DrownFactor(125),.625f) && CloseTo(RidingResult.DrownFactor(300),.4f),"fortitude drowning and cap");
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
			CloseTo(upgradedSaddle.Ground.Brake,36.427872f) && CloseTo(upgradedSaddle.Ground.Climb,57.68f),"Wolf steering, braking, pace and slope");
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
			foreach (float mode in new[]{.70f,.90f,1.05f,1.20f,1.22f})
			{
				var adjusted=new RidingResult(wolfBase,wolfMovement,policy,new float[RidingPolicy.Axes.Length],values,null,true,"Wolf",rider,modeSpeed:mode);
				Check(CloseTo(adjusted.Ground.Jog,sample.Ground.Jog.Value*mode) && CloseTo(adjusted.Ground.Sprint,sample.Ground.Sprint.Value*mode) &&
					CloseTo(adjusted.Motion.SwimSpeed,sample.Motion.SwimSpeed*mode) && adjusted.Motion.JumpHeight==sample.Motion.JumpHeight,
					"golem mode applies once to travel speed only");
			}
			Check(CloseTo(sample.Ground.Jog,v.Item5) && CloseTo(sample.Ground.Sprint,v.Item6),"signed skill Wolf calibration");
		}
		{
			var values=new float[15]; var zeros=new float[RidingPolicy.Axes.Length];
			var rider=new RiderProfile(1,0,1,1,1,1,"test");
			RidingResult Resolve(float[] x)=>new RidingResult(wolfBase,wolfMovement,policy,zeros,values,null,false,"Wolf",rider,null,x);
			var x=new float[13]; x[0]=1;
			var start=Resolve(x);
			values[11]=-.08f;
			Check(CloseTo(start.Swim,Resolve(x).Swim),"Tireless excludes swimming");
			x[8]=-.12f; x[9]=-.20f; x[4]=.14f; x[10]=.12f; x[11]=-.10f;
			var modified=Resolve(x);
			Check(CloseTo(modified.Swim,start.Swim*.88f) && CloseTo(modified.Drown,start.Drown*.80f) &&
				CloseTo(modified.Fed,1.12f) && CloseTo(modified.Delay,.9f),"Deep Lungs and fed effects");
			Check(Math.Abs(ImpactRules.Drag(400,200,50,.60f)-.551f)<.002,"Heavy Hauler excess only");
		}
		Check(RideTraining.ValidSample(true,true,true,.25f,250,10) &&
			!RideTraining.ValidSample(false,true,true,.25f,250,10) && !RideTraining.ValidSample(true,false,true,.25f,250,10) &&
			!RideTraining.ValidSample(true,true,false,.25f,250,10) && !RideTraining.ValidSample(true,true,true,2f,250,10) &&
			!RideTraining.ValidSample(true,true,true,.25f,0,10) && !RideTraining.ValidSample(true,true,true,.25f,10000,10),
			"validate movement windows, standing, input, mode, pauses and teleport skips");
		SeedDistribution();
		var trial=new RidingPolicy { GroundTrial=true };
		var next=MountDocument.Parse(MountDocument.Defaults());
		next.Riding.BalanceVersion=3;
		next=MountDocument.Parse(MountDocument.Encode(next));
		Check(next.Riding.BalanceVersion==3 && !new RidingPolicy { BalanceVersion=4 }.Valid(),"host v3 round trip");
		float carry=0;
		Check(RideMobility.Accumulate(.1f,ref carry)==0 && CloseTo(RideMobility.Accumulate(.1f,ref carry),.2f) && carry==0,"tiny ticks survive damage threshold");
		Check(Standalone.SavedFit("Prowler_TW")?.Seat[2]==.2515788f && Standalone.SavedFit("GrizzlyBear_TW")!=null &&
			Standalone.SavedFit("Greydwarf_Elite").Bone=="@spine2","Prowler and Brute saddle presets load together");
		Check(RideView.ResizeDistance(5,1,8,2,1)<5 && RideView.ResizeDistance(5,1,8,2,2)==5 &&
			RideView.ResizeDistance(5,1,8,2,6)==8 && RideView.ResizeDistance(1,1,8,4,1)==1,"resize zoom bounds and restoration");
		Check(RidingV3.Find("Prowler_TW")==RidingV3.Find("Wolf") && RidingV3.Find("GrizzlyBear_TW")==RidingV3.Find("Bjorn")
			&& !MountSettings.MonstrumMount("GrizzlyBearCub_TW") && !MountSettings.MonstrumMount("ProwlerCub_TW"),"adult Monstrum mount profiles");
		Check(GroundMount.SeatedLoad(0,true)==.35f && GroundMount.SeatedLoad(0,false)==0 && GroundMount.SeatedLoad(.8f,true)==.8f,"resized seat minimum");
		Check(RidingV3.Find("Kratyr_NeckYoung")==null && RidingV3.Find("KC_Construct_Neck")!=RidingV3.Find("Neck"),"Neck family boundaries");
		Check(MountIdentity.Counterpart("KC_Construct_Neck","Neck",new MountDocument { Species=new() { ["Neck"]=new(),["KC_Construct_Neck"]=new() } })=="KC_Construct_Neck","explicit chassis wins");
		Check(RidingGear.All.Count(g=>!g.Legacy)==15 && RidingGear.All.Count(g=>g.Guard>0)==6 &&
			RidingGear.All.Count(g=>g.Legacy)==4,"15 recipes and four saved seat aliases");
		Check(RidingGear.All.Where(g=>!g.Legacy).Select(g=>g.Id.GetStableHashCode()).Distinct().Count()==15,"unique craftable IDs");
		foreach (var item in RidingGear.All)
		{
			Check(item.Legacy ? item.Materials.Length==0 : item.Materials.Length>=3 && item.Materials.All(m=>m.Count>0) && item.Level>0,"valid recipe "+item.Title);
			if (RidingGear.Accessory(item.Id)) Check(GroundMount.EquipmentSlot(item.Id,MountEquipment.Riding,"")==GroundMount.Bags &&
				GroundMount.EquipmentSlot(item.Id,MountEquipment.Riding,MountEquipment.Bags)==null &&
				GroundMount.EquipmentSlot(MountEquipment.Bags,MountEquipment.Carrier,item.Id)==null,"exclusive accessory "+item.Title);
			else Check(MountEquipment.Fits(item.Id,"Horizontal")!=MountEquipment.Fits(item.Id,"Vertical"),"one seat geometry "+item.Title);
		}
		var comparisons=File.ReadAllLines(Path.Combine(AppContext.BaseDirectory,"Kratyr_Speed_Comparison.csv"));
		Check(comparisons.Length==40,"comparison coverage");
		foreach (var line in comparisons.Skip(1))
		{
			var f=line.Split(',');
			string id=f[0];
			var profile=RidingV3.Find(id);
			var values=new float[17];
			var rolls=new float[12];
			RidingResult Sim(float mastery=0,string seat=null,float penalty=1) =>
				new(profile.Stats(),default,next.Riding,rolls,values,seat,true,id,new RiderProfile(1,mastery,penalty,penalty,1,1,"test"));
			void Verify(int col,float? actual)
			{
				float expected=float.Parse(f[col],System.Globalization.CultureInfo.InvariantCulture);
				Check(actual.HasValue && Math.Abs(actual.Value-expected)<.005f,$"{id} col {col}: {actual} vs {expected}");
			}
			var fresh=Sim();
			if (id=="Wolf")
			{
				values[2]=1; Check(Sim().Ground.Climb==54,"strength slope");
				values[2]=0; values[0]=1; Check(Sim().Ground.Climb==54,"riding slope");
				values[2]=1; Check(Sim().Ground.Climb==56,"combined slope");
				values[8]=2; rolls[4]=.1f;
				Check(Sim().Ground.Climb==60,"terrain cap");
				values[0]=values[2]=values[8]=rolls[4]=0;
			}
			Verify(5,fresh.Ground.Jog); Verify(7,fresh.Ground.Sprint);
			Verify(9,Sim(0,MountEquipment.Makeshift).Ground.Sprint);
			Verify(12,Sim(1).Ground.Sprint);
			Verify(18,profile.RunSeconds/fresh.Run); Verify(20,100*fresh.JumpSpend(1));
			if (id=="Wolf") Check(CloseTo(Sim(0,MountEquipment.Makeshift,.92f).Ground.Sprint,7.01592f),"signed rider");
			values[0]=1;
			Verify(10,Sim().Ground.Sprint);
			Verify(11,100*(Sim().Ground.Sprint/profile.Sprint-1));
			Verify(6,Sim(1).Ground.Jog); Verify(8,Sim(1).Ground.Sprint);
			values[1]=values[2]=values[3]=1;
			var trained=Sim(1);
			Verify(13,trained.Ground.Sprint);
			Verify(19,profile.RunSeconds/trained.Run); Verify(21,100*trained.JumpSpend(1));
			const string seat="Kratyr_MasterworkSaddle";
			Verify(14,Sim(1,seat).Ground.Sprint);
			values[15]=.08f;
			rolls[0]=.1f; Verify(15,Sim(1,seat).Ground.Sprint);
			rolls[0]=.2f; Verify(16,Sim(1,seat).Ground.Sprint);
			rolls[0]=.25f; Verify(17,Sim(1,seat).Ground.Sprint);
			values[16]=-.04f;
			var penalized=Sim(1,seat,.92f);
			Check(CloseTo(penalized.Ground.Sprint,penalized.BeforeSprint*.96f*.92f),"post curve penalties");
			rolls[7]=.25f;
			Check(CloseTo(Sim().Run,.585f) && CloseTo(Sim().Swim,trained.Swim),"independent endurance");
		}
		Check(CloseTo(RidingResult.Soften(10,15),15) && CloseTo(RidingResult.Soften(10,20),18.465736f),"soft limit");
		var deer=RidingV3.Find("Deer");
		var low=new float[12]; low[9]=.28f;
		var full=new float[17]; full[0]=full[1]=full[2]=full[3]=1;
		var efficient=new RidingResult(deer.Stats(),default,next.Riding,low,full,null,false,"Deer",RiderProfile.Neutral);
		Check(CloseTo(efficient.JumpSpend(.8f),.015f),"deer minimum cost");
		next.Riding.AptitudeScales["pace"]=0;
		Check(MountDocument.Parse(MountDocument.Encode(next)).Riding.Scale(0)==0,"disable axis over sync");
		next.Riding.AptitudeScales["pace"]=1;
		int rare=0,positive=0;
		for (int i=0;i<5000;i++)
		{
			string seed=i.ToString("x32");
			var v1Rolls=RidingPolicy.Roll(seed);
			var modern=RidingPolicy.RollV2(seed,v1Rolls);
			Check(v1Rolls.Length==11 && modern[8]==v1Rolls[8] && modern[10]==v1Rolls[10],"unrelated axes preserved");
			if (i<10) Check(modern.SequenceEqual(RidingPolicy.RollV2(seed.ToUpperInvariant(),v1Rolls)),"stable generation");
			for(int j=0;j<10;j++) if(j!=8)
			{
				Check(Math.Abs(modern[j])<.29f,"smooth tails");
				if(Math.Abs(modern[j])>=.2f) rare++;
				if(modern[j]>0) positive++;
			}
		}
		Check(rare>5 && rare<60 && positive>21800 && positive<23200,"signed distribution");
		var baseline=File.ReadAllLines(Path.Combine(AppContext.BaseDirectory,"RidingV3Baseline.csv"));
		Check(baseline.Length==156 && RidingV3.Count==155,"v3 catalog size");
		foreach (var line in baseline.Skip(1))
		{
			var f=line.Split(',');
			float Number(int index)=>float.Parse(f[index],System.Globalization.CultureInfo.InvariantCulture);
			string id=f[0];
			var stats=RideStats.Resolve(next,id,"Horizontal");
			var values=new float[20];
			var rolls=new float[11];
			RidingResult Sim(string gear=null, float skill=0,float penalty=1) => new(stats,default,next.Riding,rolls,values,gear,true,id,new RiderProfile(1,skill,penalty,penalty,penalty,penalty,"test"));
			var start=Sim();
			if (id=="Neck")
			{
				Check(CloseTo(start.AttackFactor,1f) && CloseTo(start.AttackPower,1f),"manual attack baseline");
				var combatRanks=new float[19];
				combatRanks[2]=combatRanks[17]=combatRanks[18]=1;
				var combat=new RidingResult(stats,default,next.Riding,rolls,combatRanks,null,false,id,RiderProfile.Neutral);
				Check(CloseTo(combat.AttackFactor,.75f) && CloseTo(combat.AttackPower,1f),"manual attack attributes");
				Check(RidingResult.AttackScale(0,40)==0 && RidingResult.AttackScale(20,40)==.5f &&
					RidingResult.AttackScale(80,40)==1,"manual attack exhaustion and partial power");
			}
			if (id!="Neck")
			{
				var prior=new GroundCurve(id,RideStats.Resolve(new MountDocument(),id,f[12]),trial,RiderProfile.Neutral,0);
				Check(CloseTo(prior.RunStart,Number(1)) && CloseTo(prior.RunEnd,Number(2)),"v2 regression "+id);
			}
			Check(CloseTo(start.Ground.Sprint,Number(3)) && CloseTo(start.Motion.JumpHeight,Number(5)) &&
				CloseTo(start.JumpSpend(1),Number(6)/100) && CloseTo(start.Motion.SwimSpeed,Number(7)) &&
				CloseTo(start.V3.SwimSeconds,Number(8)) && CloseTo(start.Tick(100),Number(9)) &&
				CloseTo(start.Protection.Minimum,Number(10)/100) && CloseTo(start.Protection.Maximum,Number(11)/100),"v3 midpoint "+id);
			Check(CloseTo(Sim(null,0,.96f).Ground.Sprint,Number(3)*.96f),"v3 signed rider "+id);
			RidingResult WithGuard(string material)=>new(stats,default,next.Riding,rolls,values,null,false,id,RiderProfile.Neutral,"Kratyr_RiderGuard_"+material);
			if (id=="Wolf")
			{
				foreach (var seat in RidingGear.All.Where(g=>!RidingGear.Accessory(g.Id)))
				{
					var actual=Sim(seat.Id);
					Check(CloseTo(actual.Ground.Sprint,start.Ground.Sprint.Value*(1+seat.Speed)) &&
						CloseTo(actual.Ground.Jog,start.Ground.Jog.Value*(1+seat.Speed)) &&
						CloseTo(actual.Ground.Acceleration,start.Ground.Acceleration.Value*(1+seat.Accel)) &&
						CloseTo(actual.Ground.Turn,start.Ground.Turn.Value*(1+seat.Turn)) &&
						CloseTo(actual.Ground.Response,start.Ground.Response.Value*(1+seat.Response)) &&
						CloseTo(actual.Ground.Brake,start.Ground.Brake.Value*(1+seat.Brake)) &&
						CloseTo(actual.Protection.Value,start.Protection.Value),"one seat effect "+seat.Id);
				}
				Check(CloseTo(Sim("Kratyr_TrailSaddle").Ground.Sprint,8.2f) && CloseTo(Sim("Kratyr_MasterworkSaddle").Ground.Sprint,8.528f),"seat speeds");
				rolls[0]=1; values[5]=.3f;
				Check(CloseTo(Sim("Kratyr_MasterworkSaddle").Ground.Sprint,8.2f*1.06f*1.30f*1.04f),"seat stacks before soft threshold");
				rolls[0]=values[5]=0;
				var rates=start.V3.Rates(100,0,0);
				Check(CloseTo(rates.Hungry,rates.Fed*.5f) && CloseTo(rates.Run,4),"base bar and hungry rate");
				rolls[6]=rolls[9]=1; next.Riding.Innate=false;
				Check(CloseTo(Sim().Motion.JumpHeight,1.45f) && CloseTo(Sim().JumpSpend(1),.05f),"midpoints without innate effects");
				next.Riding.Innate=true; rolls[6]=rolls[9]=0;
			}
			if (id=="Greydwarf_Elite")
			{
				var baseCover=WithGuard("Iron").Protection;
				Check(CloseTo(baseCover.Value,.468f),"Brute iron residual");
				values[14]=100;
				Check(CloseTo(Sim().Protection.Value,1-(1-start.Protection.Individual)*.9f),"Fortitude without a guard");
				values[19]=100;
				var trainedCover=WithGuard("Iron").Protection;
				Check(CloseTo(trainedCover.Value,.5478f) && CloseTo(trainedCover.GuardBonus,baseCover.GuardBonus) &&
					CloseTo(trainedCover.FortitudeBonus,.0532f) && CloseTo(trainedCover.IngenuityBonus,.0266f),"guard and attribute breakdown");
				values[14]=values[19]=125;
				Check(CloseTo(WithGuard("Iron").Protection.Value,1-.532f*.8125f),"extra TP protection");
				values[14]=values[19]=500;
				Check(CloseTo(WithGuard("Iron").Protection.Value,.6276f),"attribute ceilings allow total cover above 60 percent");
				values[14]=values[19]=0;
			}
			if (id=="StoneGolem")
			{
				rolls[10]=1;
				Check(CloseTo(WithGuard("Carapace").Protection.Value,.865f),"max stone cover");
				rolls[10]=0;
			}
			if (id=="Wolf") Check(CloseTo(WithGuard("Iron").Ground.Sprint,8.036f) && CloseTo(WithGuard("Iron").Run,1.04f) &&
				CloseTo(WithGuard("Iron").JumpFraction,start.JumpFraction) && CloseTo(WithGuard("Iron").Tick(100),start.Tick(100)),"guard drag without extra jump or drowning cost");
			if (id=="Wolf") Check(CloseTo(Sim(MountEquipment.Makeshift).Ground.Sprint,7.626f),"makeshift speed");
			if (id=="Neck") Check(CloseTo(start.Tick(50),.25f) && CloseTo(start.Ground.Sprint*RidingV3.NeckLoad(1),6.35f*.72f) &&
				CloseTo(RidingV3.NeckLoad(1.35f),1) && CloseTo(start.V3.Rates(130,10,4).Swim,2),"river scout");
			values[14]=100; values[0]=1; values[1]=1; values[12]=100;
			var trained=Sim(null,1);
			Check(CloseTo(trained.Ground.Sprint,Number(4)*1.03f) && CloseTo(trained.Tick(200),Number(9)*1.4f) &&
				CloseTo(trained.JumpSpend(.01f),.015f),"trained v3 "+id);
			rolls[6]=rolls[9]=1;
			Check(CloseTo(Sim().Motion.JumpHeight,start.V3.HopHigh) && CloseTo(Sim().JumpFraction,start.V3.CostLow*.0086f),"persistent roll endpoints "+id);
		}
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
		ImpactChecks();
		bool select=true;
		Check(LabInput.Edit("0.23","-0.4",ref select,true,14)=="-0.4","replace coordinate");
		Check(LabInput.Edit("-0.4","\b",ref select,true,14)=="-0.","delete coordinate");
		Check(LabInput.Edit("","-",ref select,true,14)=="-","temporary minus");
		Check(LabInput.Edit("","0,25",ref select,true,14)=="0.25","decimal input");
		Check(LabInput.Slide(.25f,0,.01f,0)==.25f && LabInput.Slide(.25f,2,.01f,0)==.26f,"relative slider no drift");
		Check(LabInput.Slide(1,-1000,.01f,2)==.05f && LabInput.Slide(0,5000,1,1)==180,"slider bounds");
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
        for (int angle=-180;angle<=180;angle+=5)
        {
            float middle=RideHandling.RoamAngle(angle,6);
            float edge=RideHandling.RoamAngle(angle,8);
            Check(RideHandling.RoamAngle(angle,4)==angle && Math.Abs(edge)<55 && Math.Abs(RideHandling.RoamAngle(angle,7.4f))<90 &&
                Math.Abs(edge)<=Math.Abs(middle) && Math.Abs(middle)<=Math.Abs(angle) &&
                RideHandling.RoamAngle(angle,12)==edge,"soft roaming edge bends headings inward");
        }
        Check(Math.Abs(RideHandling.DriftStep(.02f)*3000-3)<.0001f && RideHandling.DriftStep(0)==0,
            "Auto drifts up to three metres per minute, never during pause");
        Check(!RideHandling.Recenter(17*17,0,10,true) && RideHandling.Recenter(19*19,0,6,true),"wider airborne wandering");
        Check(!RideHandling.Recenter(64,0,60) && !RideHandling.Recenter(81,0,5) &&
            RideHandling.Recenter(81,0,6) && RideHandling.Recenter(257,0,0) &&
            RideHandling.Recenter(0,-7,0),"Auto keeps the stop point until blocked or displaced");
        Check(RidingResult.AttackScale(.1f,40)>0 && RidingResult.AttackScale(-1,40)==0,"even a sliver of stamina allows a weak swing");
        Check(RideHandling.Mode(false,false)==1 && RideHandling.Mode(false,true)==2 &&
            RideHandling.Mode(true,true)==2 && RideHandling.Mode(true,false)==0,"manual parks, auto resumes, steering wins");
        Check(RideView.Shortcut(false,false,true)==3 && RideView.Shortcut(true,false,true)==2,"mounted Alt bags and Ctrl dismount priority");
        Check(RideView.Permitted(ItemDrop.ItemData.ItemType.TwoHandedWeaponLeft,Attack.AttackType.Projectile,false,Skills.SkillType.ElementalMagic) &&
            RideView.Permitted(ItemDrop.ItemData.ItemType.TwoHandedWeapon,Attack.AttackType.None,false,Skills.SkillType.BloodMagic),"mounted staff casts");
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
        Check(editedRide.Sprint==14 && editedRide.Steps==.25f && editedRide.Jog==5.8f && customRide.Riding.BalanceVersion==0,"legacy partial handling override sync");
		customRide.Riding.BalanceVersion=3;
		var editedV3=RideStats.Resolve(MountDocument.Parse(MountDocument.Encode(customRide)),"Wolf","Horizontal");
		Check(editedV3.Jog==fast.Jog && editedV3.Sprint==14 && editedV3.Steps==.25f,"v3 partial handling override sync");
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
		Check(GroundMount.MayShare(42,42,0,3,3) && !GroundMount.MayShare(0,0,0,3,3) &&
			!GroundMount.MayShare(17,42,0,3,3) && !GroundMount.MayShare(42,42,17,3,3) &&
			!GroundMount.MayShare(42,42,0,2,3),"only the owner can change guest riding on an empty current session");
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
		var sideways=new UnityEngine.Vector3(1,.08f,0);
		var upAxis=UnityEngine.Vector3.up;
		var forwardAxis=UnityEngine.Vector3.forward;
		Check(!MountFit.LiveAxes(sideways,upAxis,forwardAxis,false) && MountFit.LiveAxes(sideways,upAxis,forwardAxis,true)
			&& !MountFit.LiveAxes(sideways,sideways,forwardAxis,true) && !MountFit.LiveAxes(sideways,upAxis,new UnityEngine.Vector3(0,0,-1),true)
			&& !MountFit.LiveAxes(sideways,upAxis,new UnityEngine.Vector3(),true),"animated bear permits mild spine stretch only");
		Check(MountFit.ReachLimit(2,1,2,true)==3 && MountFit.ReachLimit(2,1,2,false)==1.5f &&
			MountFit.ReachLimit(2,2,2,true)==3,"bear seat reach follows visual scale once");
		var gear=new ItemDrop.ItemData {m_stack=1,m_quality=2,m_crafterID=42,m_crafterName="Crafter"};
		gear.m_customData["fit-note"]="one item";
		for(int variant=0;variant<20;variant++)
		{
			gear.m_variant=variant;
			gear.m_gridPos=new Vector2i(3,4);
			var seatCopy=new ItemDrop.ItemData();
			GroundMount.DecodeEquipment(GroundMount.EncodeEquipment(gear),seatCopy);
			Check(seatCopy.m_variant==variant && seatCopy.m_gridPos.x==3 && seatCopy.m_gridPos.y==4,"native variant and slot 20 round trip");
		}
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
		foreach(string method in new[]{"Eligible","Native","Describe"})
			Check(plugin.MainModule.GetType("Kratyr.Taming.Reproduction").Methods.Single(m=>m.Name==method).Body.Instructions
				.Any(i=>i.Operand is Mono.Cecil.MethodReference call && call.DeclaringType.Name=="BreedingPolicy" && call.Name=="Veto"),
				"shared breeding restrictions in "+method);
		foreach (var (type, method) in new[] { ("BreedingPolicy", "Veto"), ("Reproduction", "Check"), ("BirthTransactions", "Commit") })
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
		foreach (bool air in new[]{false,true})
		{
			Check(!MountedControls.Available("Seeker","attack_takeoff",air) &&
				!MountedControls.Available("Seeker","attack_land",air),"never offer Seeker transitions");
			Check(MountedControls.Available("Seeker","attack_flyingslam",air)==air &&
				MountedControls.Available("Seeker","attack_bite",air)!=air,"Seeker flight attack selection");
			Check(MountedControls.Available("Hatchling","attack_spit",air)==air,"Drake attacks only in flight");
		}
		foreach (var id in new[]{"Wraith","KC_Construct_Wraith"})
			Check(RideFlight.Hoverer(id) && MountedControls.Available(id,"attack",false) && MountedControls.Available(id,"attack",true),"Wraith can strike grounded and flying");
		foreach (var id in new[]{"Blob","BlobLava","BlobTar","BlobFrost","BlobMork","BlobMorkMini","BlobAspect","BlobElite","Oozer",
			"KC_Construct_Blob","KC_Construct_BlobLava","BMP_FierySlime_Friendly","BMP_IcycleSlime_Friendly","BMP_ToxicSlime_Friendly","BMP_LightningSlime_Friendly"})
			Check(RideMobility.Blob(id),"slime mounted movement "+id);
		Check(!RideMobility.Blob("Wolf") && !RideMobility.Blob(null),"non-slime movement unaffected");
		for (int mask=0;mask<16;mask++)
			Check(RideMobility.AllowSlimeHop((mask&1)!=0,(mask&2)!=0,(mask&4)!=0,(mask&8)!=0)==(mask==9),
				"only grounded Auto without steering or a rider jump can hop");
		Check(MountedControls.Available("Wolf","bite",false),"ground mounts retain attacks");
		Check(MountedControls.HasAnimation("bite",1,1,triggers),"single native attack trigger");
		Check(MountedControls.HasAnimation("claw",2,1,triggers) && MountedControls.HasAnimation("claw",1,2,triggers),"all native random and chain animations");
		Check(!MountedControls.HasAnimation("claw",3,1,triggers) && !MountedControls.HasAnimation("",1,1,triggers),"missing attack variant denied");
		Check(MountCargo.Valid(Guid.NewGuid().ToString("N")) && !MountCargo.Valid(Guid.Empty.ToString("N")) && !MountCargo.Valid("../bag"),"cargo tokens");
		var starts = MountRuntime.Spawn.TargetMethods().ToArray();
		foreach (Type body in new[] { typeof(Character), typeof(Humanoid) })
			Check(starts.Count(method => method?.DeclaringType == body && method.Name == "Start" &&
				method.GetParameters().Length == 0) == 1, "restore saved gear at " + body.Name + " startup");
		var mountId = new ZDOID(135L, 47U);
        Check(MountedPortal.AllowCargo(1,true) && MountedPortal.AllowCargo(2,false) && !MountedPortal.AllowCargo(1,false),"saddlebags respect world and individual portal settings");
        Check(MountedPortal.Depart(true,true) && !MountedPortal.Depart(false,true) && !MountedPortal.Depart(true,false),"no dismount until teleport accepted and underway");
        Check(MountedPortal.ExitAngles[0]==0 && MountedPortal.ExitDistance(.8f,6)==7.5f && MountedPortal.ExitDistance(4,0)>4,"portal exit front and expanded search");
        Check(MountedPortal.ExitWindow(1,3,3,false,0,0) && MountedPortal.ExitWindow(1,3,4,true,1,1) &&
            !MountedPortal.ExitWindow(1,3,4,false,0,0) && !MountedPortal.ExitWindow(1,3,3,false,5,0) &&
            !MountedPortal.ExitWindow(1,3,3,false,0,5) && !MountedPortal.ExitWindow(TimeSpan.TicksPerSecond*11,3,3,false,0,0),
            "portal reach expires and follows only the original ride handoff");
        var tripPacket=MountedPortal.ArrivalPacket(new MountedPortal.Trip { Mount=mountId, Cargo=ZDOID.None, Stamp=37, Epoch=2, Gear=3 },new UnityEngine.Vector3(15,2,17));
        foreach (var sent in new[]{tripPacket,new ZPackage(tripPacket.GetArray())})
        {
            Check(sent.Size()==72 && sent.ReadZDOID()==mountId && sent.ReadZDOID()==ZDOID.None && sent.ReadLong()==37 &&
                sent.ReadLong()==2 && sent.ReadLong()==3,"mounted travel identity packet for host and client");
            sent.ReadVector3();
            Check(sent.GetPos()==60 && sent.ReadVector3().z==17,"mounted travel landing packet");
        }
		string bagToken = Guid.NewGuid().ToString("N");
		var openBag = MountCargo.RequestPacket(mountId,bagToken);
		foreach (var input in new[] {openBag, new ZPackage(openBag.GetArray())})
			Check(input.GetPos()==0 && input.ReadZDOID()==mountId && input.ReadString()==bagToken &&
				input.GetPos()==input.Size(), "direct host and network cargo readers receive the same full request");
		Check(MountCargo.InRange(100,0,42) && !MountCargo.InRange(100.1f,0,42) &&
			MountCargo.InRange(144,42,42) && !MountCargo.InRange(0,42,43),"cargo follows creature range and rider");
		Check(RideHandling.Shore.Risk(.25f,false) && !RideHandling.Shore.Risk(.25f,true) &&
            RideHandling.Shore.Risk(.6f,true) && !RideHandling.Shore.Risk(-1,false),"dry wander, limited pursuit");
        Check(MountedControls.HitEstimate(62.5f,1f)==63 &&
            MountedControls.HitEstimate(62.5f,.5f)==31 &&
            MountedControls.HitEstimate(62.5f,0)==0 &&
            MountedControls.HitEstimate(-1,1)==-1,"mounted hit preview rounding, power, fatigue and missing value");
        Check(MountedControls.AttackId("claw",false,"attack")!=MountedControls.AttackId("claw",true,"attack") &&
            MountedControls.AttackId("claw",false,"attack")!=MountedControls.AttackId("bite",false,"attack"),"persistent attack identity");
        bool CloseTo(float x,float y)=>Math.Abs(x-y)<.0001f;
        MovePrice Price(string id,string item,string anim="attack",bool air=false)=>new MovePrice(id,id,item,false,anim,air,new RidingPolicy());
        var punch=Price("Troll","troll_punch");
        var slam=Price("Troll","troll_groundslam");
        var combo=Price("BMP_BjornFriendly","bjorn_swipe_combo","double");
        Check(CloseTo(punch.Quote(null,100,1),50) && CloseTo(slam.Quote(null,100,1),60) &&
            CloseTo(slam.Power(50,60),5f/6) && CloseTo(punch.Power(40,50),.8f) && CloseTo(slam.Power(40,60),2f/3) &&
            CloseTo(combo.Quote(null,100,1),50) && CloseTo(combo.Power(10,50),.2f),"per start prices and partial power");
        Check(Price("GoblinBrute","GoblinBrute_Taunt").Power(14,15)==0 && Price("Troll","unknown").Base==.50f &&
            Price("unknown","unknown").Base==.24f && Price("Wolf","Wolf_Attack2").Base==.18f,"utility and price fallback");
        var attributes=new float[20];
        attributes[17]=attributes[18]=1;
        foreach (float strength in new[]{0f,.5f,1f})
        {
            attributes[2]=strength;
            var trainedTroll=new RidingResult(RideStats.Resolve(new MountDocument(),"Troll","Vertical"),default,new RidingPolicy(),
                new float[11],attributes,null,false,"Troll",RiderProfile.Neutral);
            Check(trainedTroll.AttackPower==1 && CloseTo(slam.Quote(trainedTroll,100,1),45) &&
                CloseTo(slam.Quote(trainedTroll,100,.8f),36) && CloseTo(slam.Power(30,60),.5f),"Strength independent, stacked discounts once");
        }
        Check(slam.Power(1,60)>0 && slam.Power(0,60)==0 && slam.Power(1,slam.Quote(null,100,float.NaN))==0,"partial, exhausted and invalid");
        var free=new MovePrice("Wolf","Wolf","Wolf_Attack1",false,"attack",false,new RidingPolicy{FreeMountAttacks=true});
        Check(free.Quote(null,100,1)==0 && free.Power(1,0)==1 && free.Power(0,0)==0,"explicit server free mode");
        RideBridge.SourceWeapon=key=>key=="KC_Construct_Wolf_Melee_2"?"Wolf_Attack3":key;
        Check(Price("KC_Construct_Wolf","KC_Construct_Wolf_Melee_2").Base==.22f,"clone metadata");
        RideBridge.SourceWeapon=null;
        using (var file=new System.IO.StreamReader(typeof(MovePrice).Assembly.GetManifestResourceStream("KratyrTaming.AttackCosts.csv")))
        {
            while(file.ReadLine() is string line)
            {
                string[] row=line.Split(',');
                if(row[0]=="Unmapped") continue;
                bool airborne=row[0]=="Hatchling" || row[1]=="attack_flyingslam";
                var price=Price(row[0],row[1],row[1].Length==0?row[2].Replace(" ","_"):row[1],airborne);
                Check(CloseTo(price.Base*100,float.Parse(row[3],System.Globalization.CultureInfo.InvariantCulture)),line);
            }
        }
        var overrideRules=new RidingPolicy();
        overrideRules.AttackPrices[slam.Key]=31;
        Check(overrideRules.Valid() && new MovePrice("Troll","Troll","troll_groundslam",false,"attack",false,overrideRules).Base==.31f,"exact host attack price");
        overrideRules.AttackPrices[slam.Key]=float.NaN;
        Check(!overrideRules.Valid(),"invalid attack price");
        Check(CreatureCargo.Same(new byte[]{1,2},new byte[]{1,2}) && !CreatureCargo.Same(new byte[]{1,2},new byte[]{1,3}),"spill confirmation compares inventory contents");
        Check(CreatureCargo.Confirmed(true,true,true,1) && !CreatureCargo.Confirmed(true,false,true,1) &&
			!CreatureCargo.Confirmed(true,true,true,0) && !CreatureCargo.Confirmed(false,true,true,1),"spill needs fresh confirmation");
		Check(MountCargo.Conflicts(false,false,true,false) && MountCargo.Conflicts(false,false,false,true) &&
			!MountCargo.Conflicts(true,false,false,true) && !MountCargo.Conflicts(false,true,true,false),"reject duplicate vault or source");
		Check(MountCargo.ReleaseProblem(false,true,0)==null && MountCargo.ReleaseProblem(true,true,0)!=null &&
			MountCargo.ReleaseProblem(false,true,-1)!=null && MountCargo.ReleaseProblem(false,true,1)!=null &&
			MountCargo.ReleaseProblem(false,false,0)!=null,"only closed verified empty owned bags can be removed");
		Check(!MountCargo.ShowRecovery(false,0), "removed empty bags leave no visible or solid recovery container");
		Check(MountCargo.ShowRecovery(false,1), "stranded cargo remains recoverable");
		Check(!MountCargo.ShowRecovery(true,1) && !MountCargo.ShowRecovery(true,0), "fitted bags use the mount model only");
		Check(!MountRuntime.CanDrop(true,false,true) && !MountRuntime.CanDrop(false,true,false) &&
            !MountRuntime.CanDrop(false,true,true),"fading and remote copies cannot release equipment");
        Check(MountRuntime.CanDrop(true,true,true) && MountRuntime.CanDrop(true,true,false),"post-fading and normal final death release equipment");
        static bool NearRatio(float a,float b)=>Math.Abs(a-b)<.0001f;
        Check(NearRatio(MountFit.BearRatio(.15f,.2f),.75f) && NearRatio(MountFit.BearRatio(.2f,.2f),1f)
			&& NearRatio(MountFit.BearRatio(.3f,.2f),1.5f) && MountFit.BearRatio(0,.2f)==1f
			&& MountFit.BearRatio(.2f,0)==1f,"summon base fit tracks relative spine length, independent of live scale");
		Check(NearRatio(MountFit.InheritedScale(.5f,false)*-.85f,-.425f) &&
			NearRatio(MountFit.InheritedScale(.5f,false)*.35f,.175f) &&
			NearRatio(MountFit.InheritedScale(.8f,false),.8f),"Troll, Abomination and stone chassis inherit scaled offsets");
		Check(MountFit.InheritedScale(.5f,true)==1f && MountFit.InheritedScale(1f,false)==1f &&
			MountFit.InheritedScale(float.NaN,false)==1f,"explicit construct profiles and standard mounts stay unchanged");
		var trollSeat=new MountPlacement { Posture="Vertical", Saddle=new[]{0f,0f,-.85f}, Seat=new[]{0f,.05f,-1.12f} };
		var center=new float[3]; var rear=new float[3];
		LabRider.SeatContact(trollSeat,center);
		LabRider.SeatContact(trollSeat,rear,true);
		foreach(float live in new[]{.5f,1f,1.25f,2f,3f})
		{
			float scale=MountFit.InheritedScale(.5f,false)*live;
			float hip=MountFit.RiderAxis(center[2],rear[2],trollSeat.Seat[2],scale)*scale;
			float oldHip=MountFit.SeatAxis(center[2],trollSeat.Seat[2],scale)*scale;
			Check(scale<1f ? NearRatio(hip+1.065f*scale,-.055f) : hip==oldHip,"small carrier backrest clearance and original adult fit");
			Check(scale!=.5f || NearRatio(hip-oldHip,.1175f),"half-size Troll sits 11.75 cm forward");
			Check(center[1]==rear[1],"upright carrier preserves hip height");
		}
		trollSeat.Rotation[1]=90f;
		LabRider.SeatContact(trollSeat,rear,true);
		Check(NearRatio(rear[0],-.215f),"rear contact follows carrier rotation");
		trollSeat.Posture="Horizontal";
		LabRider.SeatContact(trollSeat,center);
		LabRider.SeatContact(trollSeat,rear,true);
		Check(center.SequenceEqual(rear),"horizontal saddle pivot unchanged");
        var bearDoc=MountDocument.Parse("schemaVersion: 1\nspecies:\n  Bjorn:\n    bone: Spine\n");
        var bearFit=MountIdentity.BearPlacement();
        const string friendly=MountIdentity.BearSummon;
        Check(MountIdentity.FitKey(friendly,"Bjorn",bearDoc)=="Bjorn","bear geometry fallback");
        string mergedBear=MountSettings.MergeLab(MountDocument.Encode(bearDoc),new Dictionary<string,MountPlacement>{{friendly,bearFit}});
        var applied=MountDocument.Parse(mergedBear);
        Check(MountIdentity.FitKey(friendly,"Bjorn",applied)==friendly &&
            MountIdentity.FitKey("Bjorn","Bjorn",applied)=="Bjorn" &&
            MountIdentity.FitKey(friendly,"Wolf",applied)=="Wolf" &&
            MountIdentity.Counterpart(friendly,friendly,applied)=="Bjorn" &&
            MountIdentity.Counterpart(friendly,"Bjorn",applied)=="Bjorn" &&
            applied.Species["Bjorn"].Bone=="Spine" &&
            applied.Species[friendly].Bone=="Visual/Armature/Root/CoG" &&
            applied.Species[friendly].Saddle[1]==.67f && applied.Species[friendly].Seat[1]==.8607848f &&
            applied.Species[friendly].SeatRotation[0]==-7f && applied.Species[friendly].Scale[0]==1.6f,
            "lab applies summon placement without affecting ordinary bears or handling");
        var aliases=MountDocument.Parse("schemaVersion: 1\nsummonSources: {CustomBear: Bjorn}\nspecies: {}");
        Check(MountIdentity.Counterpart("BMP_BjornFriendly","BMP_BjornFriendly",aliases)=="Bjorn" &&
            MountIdentity.Counterpart("CustomBear","CustomBear",aliases)=="Bjorn","managed summon source and host addition");
        const string summonDrake="BMP_HatchlingFriendly";
        var rolled=new UnityEngine.Vector3(1f,1.6f,1.12f);
        MagicRiding.SummonScale("Hatchling","OtherDrake",ref rolled);
        Check(rolled.x==1f && rolled.y==1.6f && rolled.z==1.12f,"other clones keep their proportions");
        MagicRiding.SummonScale("Hatchling",summonDrake,ref rolled);
        Check(rolled.x==1.3f && rolled.y==rolled.x && rolled.z==rolled.x,"Drake uniform scale before size caching");
        bool TurnedNeck(float x,float y) => MountFit.LiveAxes(new UnityEngine.Vector3(x,y,0),
            new UnityEngine.Vector3(-x,y,0), UnityEngine.Vector3.forward,false);
        Check(!TurnedNeck(1f,1.6f) && TurnedNeck(rolled.x,rolled.y),"rotated Drake saddle passes strict live axes");
        MagicRiding.SummonScale("Bjorn",MountIdentity.BearSummon,ref rolled);
        Check(rolled.x==.65f && rolled.y==rolled.x && rolled.z==rolled.x,"summoned bear midpoint unchanged");
        var drakeSpecies=MountIdentity.Counterpart(summonDrake,summonDrake,aliases);
        Check(drakeSpecies=="Hatchling" && MountIdentity.FitKey(summonDrake,drakeSpecies,aliases)=="Hatchling" &&
            RideFlight.Supported(drakeSpecies) && MountedControls.Available(drakeSpecies,"attack_spit",true) &&
            !MountedControls.Available(drakeSpecies,"attack_spit",false),"summoned Drake shares saddle, flight and airborne attack");
        Check(MountIdentity.Counterpart(summonDrake,null,aliases)==summonDrake &&
            MountIdentity.Counterpart(summonDrake,"",aliases)=="","do not enable unmanaged or denied Drake forms");
        aliases.SummonSources[summonDrake]="CustomDrake";
        Check(MountIdentity.Counterpart(summonDrake,summonDrake,aliases)=="CustomDrake","host Drake override takes precedence");
        Check(MountIdentity.Counterpart("KC_Construct_Wolf","Wolf",aliases)=="Wolf" &&
            MountIdentity.Counterpart("CustomBear",null,aliases)=="CustomBear" &&
            MountIdentity.Counterpart("CustomBear","",aliases)=="","chassis source, unmanaged and invalid forms");
        aliases.Species["KC_Construct_Neck"]=new MountPlacement();
        Check(MountIdentity.Counterpart("KC_Construct_Neck","Neck",aliases)=="KC_Construct_Neck" &&
            MountIdentity.Counterpart("Neck",null,aliases)=="Neck","construct-only fallback stays separate");
        Check(MountSettings.ChassisPosture("Neck")=="Horizontal" && MountSettings.ChassisPosture("Greyling")=="Vertical" &&
            MountSettings.ChassisPosture("Lox")==null,"golem seat and native handling");
        Check(MountedPortal.Arrived(64,1) && !MountedPortal.Arrived(0,0) && !MountedPortal.Arrived(64,300),"portal arrival, cancellation and wrong destination");
        Check(MountedPortal.Current(7,7,0,4,4,0,2,2) && !MountedPortal.Current(7,0,0,4,4,0,2,2),"one use portal stamp");
        Check(!MountedPortal.Current(7,7,0,4,3,0,2,2) && !MountedPortal.Current(7,7,0,4,4,9,2,2) && !MountedPortal.Current(7,7,0,4,4,0,2,3),"portal rider and remount checks");
        Check(!MountedPortal.Current(7,7,TimeSpan.TicksPerMinute+1,4,4,0,2,2),"stale portal trip");
        string rideId = System.Guid.NewGuid().ToString("N");
        Check(MountOwnership.ProtectSession(42,42,true,rideId) &&
            !MountOwnership.ProtectSession(0,0,true,rideId) && !MountOwnership.ProtectSession(42,13,true,rideId) &&
            !MountOwnership.ProtectSession(42,42,false,rideId) && !MountOwnership.ProtectSession(42,42,true,""),
            "only rider-owned equipped Kratyr sessions are exempt from redistribution");
        var savedRide = new MountRuntime.LoginRide { Actor = 14, Peer = 51,
			Session = Guid.NewGuid().ToString("N"), Epoch = 7, Prefab = 21 };
		string savedSeat = savedRide.Encode();
		Check(MountRuntime.LoginRide.Decode(savedSeat,14)?.Session == savedRide.Session && MountRuntime.LoginRide.Decode(savedSeat,14)?.Epoch == 7 && MountRuntime.LoginRide.Decode(savedSeat,15)==null
			&& MountRuntime.LoginRide.Decode("bad",14)==null, "ride record round-trip and identity");
		Check(MountRuntime.LoginRide.InRange(9,1) && !MountRuntime.LoginRide.InRange(9.1f,0)
			&& !MountRuntime.LoginRide.InRange(0,10) && !MountRuntime.LoginRide.InRange(float.NaN,0), "login ride proximity");
		Check(GroundMount.Recoverable(0,10,true) && GroundMount.Recoverable(12,11.9f,true) &&
            !GroundMount.Recoverable(12,12,true) && !GroundMount.Recoverable(12,10,false),"only an unchanged ride may wait for an ownership handoff");
        Check(TackArt.Supports(MountEquipment.Carrier) && !TackArt.Supports(MountEquipment.Riding),"carrier uses tack art");
        using (var icon=typeof(TackArt).Assembly.GetManifestResourceStream("KratyrTaming.KT_BackCarrier_Icon.png"))
            Check(icon?.Length>0,"carrier icon shipped");
        Check(MountFit.CarryFactor(.54f,.55f)==0 && MountFit.CarryFactor(.55f,.55f)==.35f,"minimum ride height");
        Check(MountFit.CarryFactor(.7f,.55f)>.35f && MountFit.CarryFactor(.7f,.55f)<1,"small mount slowdown");
        Check(MountFit.CarryFactor(1,.55f)==1 && MountFit.CarryFactor(24,.55f)==1,"no upper height cutoff");
        foreach (string kind in new[]{"Troll","Greydwarf_Elite","Skeleton","Draugr","StoneGolem","ModdedGround"})
        {
            var jump=RideMobility.GroundJump(kind,MountProfiles.For(kind));
            Check(jump.JumpHeight>0 && jump.JumpSpeed>0 && jump.JumpReach>0 && (kind!="Troll" || jump.JumpHeight==.2f),"ground hop "+kind);
        }
        Check(RideMobility.GroundJump("Bjorn",MountProfiles.For("Bjorn")).JumpHeight==.65f,"existing mount jump preserved");
        foreach (var pair in new (string Kind,float Hop)[]{
            ("Goblin",.83f),("GoblinArcher_Variant_Assassin",.83f),("Greydwarf",.65f),("GoblinMage_TW",.6f),
            ("Skeleton",.56f),("Skeleton_Poison_Variant_Hunter",.56f),("ECP_SkeletonAxeman",.56f),
            ("Draugr_Ranged",.55f),("Draugr_Elite_Variant_Bruiser",.4f),("Greydwarf_Elite",.44f),
            ("GoblinBrute",.4f),("Greyling",.4f),("GreydwarfMage_TW",.4f),("Surtling",.6f),
            ("Abomination",.25f),("Seeker",.6f),("SeekerBrute",.3f),("TrollFrost",.2f),
            ("StoneGolem",.2f),("ObsidianGolem_TW",.2f),("Neck",.42f)})
        {
            float hop=RidingV3.Find(pair.Kind)?.Height(0) ?? RideMobility.GroundJump(pair.Kind,default).JumpHeight;
            Check(Math.Abs(hop-pair.Hop)<.00001f,"base hop "+pair.Kind);
        }
        Check(Standalone.Posture("Hatchling")=="Horizontal" && Standalone.SavedFit("Hatchling").Bone.EndsWith("/Spine2/Neck1",StringComparison.Ordinal) &&
            RideFlight.Supported("Hatchling") && RideFlight.Supported("Seeker") && !RideFlight.Supported("SeekerBrute"),
            "Drake authored fit and flight eligibility");
        Check(RideMobility.GroundJump("Hatchling",default).JumpHeight==.45f,"Drake ground hop");
        Check(RideMobility.GroundJump("Hatchling",default).SwimSpeed==1.1f &&
            RideMobility.GroundJump("Seeker",default).SwimSpeed==1.25f,"both flyers have swim profiles");
        Check(RideFlight.Cruise("Seeker",10,0)==9 && RideFlight.Handling("Seeker")==.93f &&
            RideFlight.Cruise("Hatchling",10,0)==10 && RideFlight.Handling("Hatchling")==1,"only Seeker flight softened");
        {
            string flightSeed="aabbccdd111122223333445566778899";
            var originalFlight=RidingPolicy.Roll(flightSeed);
            var upgradedFlight=RidingPolicy.RollV2(flightSeed,originalFlight);
            Check(originalFlight[8]==upgradedFlight[8] && originalFlight[8]!=0,"flight roll survives seed upgrades");
            var flightRules=new RidingPolicy();
            RidingResult AirStats(string id)=>new RidingResult(RideStats.Resolve(new MountDocument(),id,"Horizontal"),
                RideMobility.GroundJump(id,default),flightRules,originalFlight,new float[19],null,false,id,RiderProfile.Neutral);
            Check(AirStats("Seeker").FlightRoll==originalFlight[8]*.06f && AirStats("Hatchling").FlightRoll==originalFlight[8]*.06f &&
                AirStats("Wolf").FlightRoll==0,"flight roll applies to mounted flyers only");
            Check(flightRules.FlightStaminaDrain && AirStats("Hatchling").FlightCost>0 &&
                Price("Hatchling","cold","attack_spit",true).Quote(AirStats("Hatchling"),100,.1f)<1 && Price("Seeker","slam","attack_flyingslam",true).Quote(AirStats("Seeker"),100,1)==40,"base stamina attack cost and floor");
            var wingEffects=new[]{.04f,0f,0f,.06f,0f,0f,0f,-.08f,0f};
            RidingResult WithWings(string species,float[] mods)=>new RidingResult(RideStats.Resolve(new MountDocument(),species,"Horizontal"),
                RideMobility.GroundJump(species,default),flightRules,new float[11],new float[19],null,false,species,RiderProfile.Neutral,wings:mods);
            var sky=WithWings("Seeker",wingEffects);
            var neutralAir=WithWings("Seeker",null).Air;
            Check(CloseTo(Price("Seeker","slam","attack_flyingslam",true).Quote(sky,100,1),36.8f) &&
                CloseTo(Price("Seeker","seeker_groundslam").Quote(sky,100,1),35) &&
                CloseTo(Price("Hatchling","cold","attack_spit",true).Quote(WithWings("Hatchling",wingEffects),100,1),6.9f),"Skyhunter attack scope");
            Check(CloseTo(sky.Air.Turn,1.06f) && CloseTo(sky.Air.Rate(AirMode.Cruise,100,100,1),7.28f) &&
                CloseTo(sky.Air.Rate(AirMode.Hover,100,100,1),5) && CloseTo(sky.Air.Rate(AirMode.Glide,100,100,1),4) &&
                CloseTo(sky.Air.Rate(AirMode.Descend,100,100,1,true),5),"Skyhunter powered movement only");
            var wind=WithWings("Seeker",new[]{0f,.08f,-.04f,0f,0f,0f,0f,0f,0f}).Air;
            Check(CloseTo(wind.Power,neutralAir.Power*1.08f) && CloseTo(wind.Brake,.96f),"Windrider power and braking");
            var windDrake=WithWings("Hatchling",new[]{0f,0f,-.04f,0f,0f,0f,0f,0f,-.08f}).Air;
            foreach(bool reserve in new[]{false,true})
                Check(CloseTo(windDrake.Rate(AirMode.Glide,125,150,.85f,reserve),windDrake.Rate(AirMode.Cruise,125,150,.85f)),"manual and reserve glide pay full discounted Drake cruise cost");
            Check(CloseTo(windDrake.Rate(AirMode.Boost,100,100,1),1.84f) && CloseTo(windDrake.Rate(AirMode.Cruise,100,100,1),.92f) &&
                CloseTo(windDrake.Rate(AirMode.Climb,100,100,1),1.35f) && CloseTo(windDrake.Rate(AirMode.Hover,100,100,1),.1f),"Drake cruise and boost only");
            flightRules.FlightStaminaDrain=false;
            Check(AirStats("Seeker").FlightCost==0 && AirStats("Hatchling").FlightCost==0,"passive drain opt out");
            flightRules.Innate=false;
            Check(AirStats("Hatchling").FlightRoll==0,"flight respects disabled aptitudes");
        }
        if(Environment.GetEnvironmentVariable("KT_FLIGHT_QA")=="1") FlightDistribution();
        Check(Math.Abs(RidingResult.DrakeCost(0,1,1)-.06f)<.0001f && RidingResult.DrakeCost(-1,0,0)<=.10001f,"Drake attack band");
        foreach(var row in new float[][] {
            new float[]{0,0,0,0,0,0,0,1000,100,5,2},
            new float[]{25,40,40,30,1,0,0,1223.51951f,149.7f,6.986f,2.21f},
            new float[]{65,80,80,70,2,10,10,1566.48935f,245.38889f,10.75855f,2.45f},
            new float[]{100,100,100,100,2,14,15,1737.07854f,301.74419f,12.93175f,2.6f},
            new float[]{100,100,100,100,2,0,0,1610.90037f,259.5f,11.245f,2.6f}})
        foreach(float b in new[]{50f,100f,200f})
        {
            var pilot=new RiderProfile(1,row[0]/100,1,1,1,1,"test");
            var rawAir=new float[9]; rawAir[5]=row[5]/100; rawAir[7]=row[6]/100;
            FlightStats Stats(string id)=>new FlightStats(id,new RidingPolicy(),rawAir,0,0,5,pilot,row[1]/100,0,row[3]/100,row[2]/100,0,(RidingGear.Grade)(int)row[4],null,0);
            var drake=Stats("Hatchling"); var bug=Stats("Seeker");
            var ghost=Stats("KC_Construct_Wraith"); var hauler=Stats("KC_Construct_Gjall");
            foreach(var movement in new[]{AirMode.Hover,AirMode.Cruise,AirMode.Boost,AirMode.Climb,AirMode.Descend})
            {
                float cost=ghost.Rate(movement,b,b,1);
                float oldCost=.5f*(drake.Rate(movement,b,b,1)+bug.Rate(movement,b,b,1));
                Check(Math.Abs(cost*(movement==AirMode.Hover?4:2)-oldCost)<.0001f &&
                    Stats("Wraith").Rate(movement,b,b,1)==cost,"Wraith and golem double flight and quadruple hover duration");
                Check(hauler.Rate(movement,b,b,1)==0 && hauler.Speed==hauler.Boost,"Gjall has sustained slow flight");
            }
            float max=b*(1+row[2]/200);
            float TimeFor(AirMode mode)=>max/drake.Rate(mode,b,max,1);
            double remainder=0;
            float remaining=max,perTick=drake.Rate(AirMode.Hover,b,max,1)*.02f;
            for(int tick=0;tick<90000;tick++) remaining=RideFlight.Subtract(remaining,perTick,ref remainder);
            Check(remaining==0 && Math.Abs(TimeFor(AirMode.Boost)*drake.Boost/TimeFor(AirMode.Cruise)/drake.Speed-.65)<.0001,"30 min fractional debit and boost range");
            Check(Math.Abs(TimeFor(AirMode.Hover)-row[7])<.01 && Math.Abs(TimeFor(AirMode.Cruise)-row[8])<.01 &&
                Math.Abs(2*TimeFor(AirMode.Boost)-row[8])<.01 && Math.Abs(bug.Power-row[9])<.001 && Math.Abs(bug.Glide-row[10])<.001,"flight reference builds");
        }
        Check(FlightStats.Additional(.01f)>.5f && FlightStats.Additional(1.1f)==1.1f,"discount knee");
        foreach (var id in new[]{"Seeker","Hatchling"})
            Check(RideFlight.Recovery(id,true,false,false)==0 && RideFlight.Recovery(id,false,false,false)==0 &&
                RideFlight.Recovery(id,true,true,false)==0 && RideFlight.Recovery(id,false,true,false)==1 &&
                RideFlight.Recovery(id,false,false,true)==1,"no airborne recovery after switching out of flight "+id);
        Check(RideFlight.Recovery("Wolf",false,false,false)==1,"preserve ground mounts");
        Check(RideFlight.CanBoost(RideFlight.Stage.Powered,true,1) &&
            !RideFlight.CanBoost(RideFlight.Stage.Powered,false,1) &&
            !RideFlight.CanBoost(RideFlight.Stage.Powered,true,0) &&
            !RideFlight.CanBoost(RideFlight.Stage.Glide,true,1),"flight sprint needs movement, power and stamina");
        Check(!RideFlight.DoubleTap(0) && RideFlight.DoubleTap(.3f) && !RideFlight.DoubleTap(.36f),"quick second jump only");
        double flightTotal=0, flightVariance=0;
        for (int i=0;i<4096;i++)
        {
            float duration=RideFlight.Duration(i.ToString("x32"));
            Check(duration>=3 && duration<=7 && RideFlight.Phase(duration-.01f,duration)==RideFlight.Stage.Powered &&
                RideFlight.Phase(duration,duration)==RideFlight.Stage.Glide && RideFlight.Phase(duration+2,duration)==RideFlight.Stage.Fall,"Seeker bounded flight and fixed glide");
            flightTotal+=duration;
            flightVariance+=(duration-5)*(duration-5);
        }
        Check(Math.Abs(flightTotal/4096-5)<.05 && flightVariance/4096>.5 && flightVariance/4096<.7 &&
            RideFlight.Duration("neutral")==5 && RideFlight.Duration("a".PadLeft(32,'0'))==RideFlight.Duration("a".PadLeft(32,'0')),"stable Seeker flight distribution");
        Check(Math.Abs(Math.Pow(1-RideFlight.Acceleration(1,.02f),25)-.1)<.002,"Seeker half second speed ramp");
        Check(RideFlight.Phase(4.99f,5)==RideFlight.Stage.Powered && RideFlight.Phase(5,5)==RideFlight.Stage.Glide &&
            RideFlight.Phase(7,5)==RideFlight.Stage.Fall && RideFlight.Vertical(RideFlight.Stage.Glide,1)<0 &&
            RideFlight.Vertical(RideFlight.Stage.Glide,-1)==-1,"limited flight and forced descent");
        var recoverBag = MountCargo.RequestPacket(mountId);
		Check(recoverBag.Size()==12 && recoverBag.ReadZDOID()==mountId && recoverBag.GetPos()==recoverBag.Size(),
			"direct host recovery reads the physical bag identity");
		var capacity = MountDocument.Parse(MountDocument.Defaults()).Species["Wolf"];
		Check(MountCargo.Columns * capacity.CargoRows == 8,"existing profiles default to eight cargo slots");
		for(int i=1;i<=5;i++)
		{
			capacity.CargoRows=i;
			Check(MountDocument.Decode(MountDocument.Encode(capacity)).CargoRows==i && MountCargo.SavedRows(i)==i,"saved bag dimensions "+i);
		}
		Check(RidingItems.Rows(RidingItems.MistBag)*MountCargo.Columns==20 && RidingItems.Rows(RidingItems.WayBag)*MountCargo.Columns==12 &&
			RidingItems.Rows(RidingItems.BasicBag)*MountCargo.Columns==8,"tier capacity");
		capacity.CargoRows = 6;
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
		for(int rows=1;rows<=5;rows++)
		{
			var savedSlots=new ZPackage(); savedSlots.Write(110); savedSlots.Write((ushort)(rows*4));
			for(int i=0;i<rows*4;i++)
			{
				savedSlots.Write(4125); savedSlots.Write((byte)(i%4)); savedSlots.Write((byte)(i/4)); savedSlots.Write((byte)0);
				savedSlots.Write((byte)(4|8|64)); savedSlots.Write((ushort)3); savedSlots.Write((ushort)(i+1));
				savedSlots.Write("WolfFang".GetStableHashCode()); savedSlots.Write((byte)0);
			}
			Check(MigrationPreview.InventoryItems(savedSlots.GetArray(),out var contents) && contents.Count==rows*4 &&
				contents.Last().item.m_stack==rows*4 && contents.Last().item.m_gridPos.x==3 &&
				contents.Last().item.m_gridPos.y==MountCargo.SavedRows(rows)-1,"native cargo coordinates "+rows);
		}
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
