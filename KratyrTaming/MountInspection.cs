using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Taming
{
	internal static class DrowningDisplay
	{
		internal static string Tick(float damage, float maxHealth) => maxHealth > 0
			? FormattableString.Invariant($"{damage:0.##} HP ({damage * 100f / maxHealth:0.##}%)")
			: "-";
	}

	internal static partial class RideBridge
	{
		private static readonly float RegenDelay=typeof(Sadle).GetField("m_staminaRegenDelay",
			System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static) is { IsLiteral:true } field ? Convert.ToSingle(field.GetRawConstantValue()) : 1f;
		internal static ItemDrop.ItemData ReadItem(ZDO data,string slot)
		{
			var prefab=MountEquipment.Item(data.GetString(slot));
			if (!prefab) return null;
			try
			{
				var item=prefab.m_itemData.Clone();
				item.m_dropPrefab=prefab.gameObject;
				GroundMount.DecodeEquipment(data.GetString(slot+".item"),item);
				return item;
			}
			catch { return null; }
		}
		internal static void BeforeDrop(Character c)
		{
			if (effects==null || !c || !c.IsDead()) return;
			try
			{
				if (RideHandling.Current?.Body==c) RideTraining.Flush();
				var d=c.GetComponent<ZNetView>()?.GetZDO();
				if (d!=null) Entry(d).LastRide=Snapshot(c,"history");
			}
			catch (Exception) { Plugin.Log.LogWarning("Final mount inspection unavailable."); }
		}
		private static string Label(ZDO data,string slot,out string variant)
		{
			variant="";
			if (data.GetString(slot).Length==0) return "Empty";
			var item=ReadItem(data,slot);
			if (item==null) return "Needs recovery";
			if (TackArt.Dyeable(data.GetString(slot)) && TackArt.ValidVariant(item.m_variant)) variant=item.m_variant.ToString();
			string name=Localization.instance?.Localize(item.m_shared.m_name) ?? data.GetString(slot);
			return name+"  Q"+item.m_quality+(item.m_shared.m_useDurability ? $"  {item.GetDurabilityPercentage():0%}" : "");
		}

		// Row zero is the v1 header. Other rows are either section headings or
		// stat, baseline, innate, final and explanation. No inventory references cross it.
		internal static List<string[]> Snapshot(Character c,string candidate)
		{
			if (!c || !Plugin.Ready || MountRuntime.Policy==null || !ZNetScene.instance) return null;
			var d=c.GetComponent<ZNetView>()?.GetZDO();
			if (d==null) return null;
			var m=MountRuntime.Known(c);
			var p=Player.m_localPlayer;
			var grow=c.GetComponent<Growup>();
			var prefab=grow ? grow.m_grownPrefab : ZNetScene.instance.GetPrefab(d.GetPrefab());
			if (!prefab) return null;
			string species=grow ? prefab.name : MountIdentity.Species(prefab.name,d);
			if (species.Length==0) return null;
			if (m==null && !grow && species=="Lox" && MountSettings.CustomLox && c.IsTamed()) m=MountRuntime.Bind(c);
			var tame=c.GetComponent<Tameable>();
			var saddle=m?.Controller ?? tame?.m_saddle;
			bool native=m?.Native==true || m==null && saddle;
			bool known=MountRuntime.Policy.Species.TryGetValue(MountIdentity.FitKey(prefab.name,species,MountRuntime.Policy),out var basic);
			if (!known && !native && m==null) return null;
			bool preview=grow || !c.IsTamed() && !MountIdentity.Managed(d);
			bool historical=candidate=="history";
			var entry=Entry(d);
			if (historical && c.IsDead() && entry.LastRide!=null) return entry.LastRide;
			bool actual=RideHandling.Current?.Body==c && RideHandling.OwnsRide();
			bool occupied=d.GetLong(ZDOVars.s_user)!=0;
			bool enabled=native || known && MountRuntime.Policy.Enabled;
			string posture=basic?.Posture ?? "Horizontal";
			long rev=d.GetLong(GroundMount.EquipmentRevision);
			bool editable=!historical && !preview && MountRuntime.ReadyForBook(m,p,rev);
			string gear=preview ? "" : d.GetString(GroundMount.Gear);
			string bags=preview ? "" : d.GetString(GroundMount.Bags);
			bool fitted=gear.Length>0 || native && d.GetBool(ZDOVars.s_haveSaddleHash);
			string status=preview ? (grow ? "Adult potential" : "Species only") : !enabled ? "Disabled by host" :
				native ? "Native saddle controls" : m==null ? "Provider unavailable" : occupied ? "Occupied" :
				m.TooSmall ? "Too small to ride" : historical ? "Recorded profile" :
				!m.Near(p) ? "Move closer to change gear" : !editable ? "Read only" :
				!fitted ? "No saddle" : basic!=null && !MountEquipment.Fits(gear,basic.Posture) ?
					(basic.Posture=="Vertical" ? "Swap to a back carrier" : "Swap to a saddle") :
				m.Fit==null ? "Check saddle fit" : "Gear fitted";
			if (entry.Equipment!=rev || gear!=entry.Gear || bags!=entry.Bags)
			{
				entry.Equipment=rev; entry.Gear=gear; entry.Bags=bags;
				entry.GearTitle=Label(d,GroundMount.Gear,out entry.SeatVariant);
				entry.BagTitle=bags.Length==0?"Empty":Label(d,GroundMount.Bags,out _);
				entry.Rows=null;
			}
			bool open=!preview && !historical && m!=null && m.CargoAllowed(p);
			string cargo=bags.Length==0 ? (basic?.CargoRows>0 ? "Empty / 8, 12 or 20 slots by tier" : "Empty") :
				historical || RidingGear.IsGuard(bags) ? entry.BagTitle :
				MountCargoApi.TryGetSummary(c,p,out int used,out int slots) ? $"{used}/{slots} slots" :
				open ? "Open to check contents" : "Capacity unavailable";
			string title=native ? (fitted?"Native saddle":"No native saddle") : entry.GearTitle;
			if (candidate=="overview")
				return new List<string[]> {new[]{status,posture,gear,title,bags,cargo,editable?"1":"0",rev.ToString(),"","",open?"1":"0",species}};
			string context=preview ? "Species only" : actual ? "Actual rider" : historical ? "Potential profile" :
				p ? "Preview with "+p.GetPlayerName() : "No rider";

			string equipped=MountEquipment.Fits(candidate,posture) && !RidingGear.Accessory(candidate) ? candidate : gear;
			string accessory=RidingGear.Accessory(candidate) ? candidate : bags;
			var rider=preview || historical && !actual ? RiderProfile.Neutral : RiderProfile.Read(p);
			long actor=(actual || !historical) && p ? p.GetPlayerID() : 0;
			var jump=preview ? default : RideMobility.JumpInfo(d,actor);
			var movement=RideMobility.Species(species);
			var swim=preview ? default : RideMobility.SwimmingInfo(movement,c.m_swimSpeed,d,1);
			var mobility=(jump.Bonus,jump.Cap,swim.Speed,swim.Acceleration);
			float maximum=saddle && fitted && !preview?saddle.GetMaxStamina():0;
			float stamina=saddle && fitted && !preview?(float)Math.Round(saddle.GetStamina(),1):0;
			float cost=saddle && fitted && !preview?RideMobility.Cost(saddle,1):1;
			float recovery=saddle && fitted && !preview?Recovery?.Invoke(saddle,1) ?? 1:0;
			var velocity=actual?c.GetVelocity():Vector3.zero;
			velocity.y=0;
			float speed=velocity.magnitude;
			float load=preview ? 1 : m?.Fit?.Capacity(c) ?? (Rules.Reviewed(species)?.Family=="Neck" ?
				RidingV3.NeckLoad(c.transform.lossyScale.y/prefab.transform.lossyScale.y) : 1);
			float maxHealth=c.GetMaxHealth();
			var key=(d.GetString(Key),status,cargo,context,rev,actor,rider.Revision,Revision?.Invoke(d)??0,jump.Bond,maximum,stamina,
				tame && tame.IsHungry(),editable,open,actual);
			if (!actual && candidate==null && entry.Rows!=null && entry.Policy==MountRuntime.Policy && entry.Snapshot==key &&
				Time.unscaledTime<entry.NextImpactPreview && entry.WeightRevision==d.GetInt(CargoMass.Revision) && entry.Load==load && entry.Health==maxHealth && entry.Mobility==mobility && entry.Profile.JumpHeight==movement.JumpHeight && entry.Profile.SwimSpeed==movement.SwimSpeed &&
				entry.Profile.JumpSpeed==movement.JumpSpeed && entry.Profile.JumpReach==movement.JumpReach &&
				entry.Cost==cost && entry.Speed==speed && entry.Recovery==recovery) return entry.Rows;
			var info=new List<string>();
			var result=Resolve(species,posture,preview?null:d,equipped,rider,info,accessory);
			var curve=result.Curve;
			var v=result.V3;
			bool neck=v?.Family=="Neck";
			if (neck && preview) load=RidingV3.NeckLoad(1);
			entry.WeightRevision=d.GetInt(CargoMass.Revision);
			string form=prefab.name.StartsWith("KC_Construct_",StringComparison.Ordinal)?prefab.name:species;
			var mass=Impact(form,preview?null:d,equipped,accessory,load,prefab.GetComponent<Character>()?.m_flying==true || c.GetBaseAI() && c.GetBaseAI().m_randomFly);
			if (RidingItems.Bags(candidate))
			{
				mass.Pending=false;
				mass.Load(load,0,ImpactRules.Rating(candidate),Rules.CarryStrength);
			}
			float size=mass.Size;
			float raw=load;
			load=mass.Speed;
			if (load!=1 && result.Rows.Count>=2 && result.Rows[0][0]=="Jog" && result.Rows[1][0]=="Sprint")
			{
				result.Rows[0][3]=$"{result.Ground.Jog*load:0.00} m/s";
				result.Rows[1][3]=$"{result.Ground.Sprint*load:0.00} m/s";
				foreach (int i in new[]{0,1}) result.Rows[i][4]+=$" Size x{size:0.##}, cargo x{mass.Bag:0.###}.";
			}
			context+="    /    Player Riding "+rider.Label+(curve.Active ? "    /    "+curve.Family : "    /    Legacy speeds");
			var rows=result.Rows;

			rows.Insert(0,new[]{status,posture,gear,title,bags,cargo,editable?"1":"0",rev.ToString(),context,
				preview?"Adult species values":!Rules.Innate?"Aptitudes disabled":d.GetString(Key)==""?"Aptitude pending":d.GetString(Key)=="neutral"?"Neutral":result.Advantages,
				open?"1":"0",species,native && fitted && !historical && MountRuntime.CanRemoveNative(c,p) ? "1" : "0",
				entry.SeatVariant,string.IsNullOrEmpty(entry.SeatVariant)?"":TackArt.Options});
			rows.Insert(1,new[]{"Ground"});
			void Add(string name,string value,string source) => rows.Add(new[]{name,"-","-",value,source});
			if (RideMobility.External)
			{
				rows.RemoveRange(12,rows.Count-12);
				Add("Movement","External","Jump and swim controlled by another provider.");
			}
			else
			{
				var motion=result.Motion;

				var swimming=preview ? (Speed:motion.SwimSpeed,Acceleration:result.WaterAcceleration-1) :
					RideMobility.SwimmingInfo(motion,c.m_swimSpeed,d,result.WaterAcceleration);
				foreach (var row in rows)
				{
					if (row.Length!=5) continue;
					if (row[0]=="Approach speed" || row[0]=="Level reach")
					{
						float approach=actual?speed:result.Ground.Sprint.Value*load;
						float rise=motion.Height(jump.Bonus,jump.Bond,jump.Cap)*mass.Jump(neck);
						row[1]=row[2]="-";
						row[3]=row[0]=="Approach speed"?$"{approach:0.00} m/s":$"{ImpactRules.LevelReach(approach,rise,Physics.gravity.y,Time.fixedDeltaTime):0.00} m";
						row[4]=Rules.PreserveMomentum?"Estimated level jump at "+(actual?"current speed":"loaded sprint")+". Slopes, drag and obstacles change the distance.":"Legacy air limits enabled. Estimate before limits.";
					}
					if (row[0]=="Jump height")
					{
						row[3]=$"{motion.Height(jump.Bonus,jump.Bond,jump.Cap)*mass.Jump(neck):0.00} m";
						row[4]+=$" Vertical rise on clear ground. Size and cargo x{mass.Jump(neck):0.##}. Jump bonuses {jump.Bonus:P2}, Bond {jump.Bond:0.#} (+{jump.Bond*jump.Cap/100:P2})";
					}
					if (row[0]=="Swim speed")
					{
						row[3]=$"{swimming.Speed*mass.Swim(neck):0.00} m/s";
						row[4]+=$" Profiled swimming, KC modifiers {swimming.Speed/motion.SwimSpeed-1:P2}. Controlled swimming trains Endurance.";
					}
				}
				if (motion.JumpHeight<=0) Add("Jump","Disabled","No profiled jump.");
				else
				{
					float percent = result.JumpSpend(cost);
					string amount = maximum>0 ? $" ({maximum*percent:0.##})" : "";
					string roll = result.JumpEfficiency.ToString("+0.##%;-0.##%;0%");
					int jumpRow=rows.FindIndex(row=>row[0]=="Jump height");
					rows.Insert(jumpRow+1,new[]{"Jump stamina",result.JumpBase.ToString("0.##%"),roll,$"{percent:0.##%}"+amount,
						$"Cost per jump as a share of maximum stamina. Positive innate efficiency saves stamina. " +
						(v==null ? $"Agility {result.JumpAgility:0.#} sets the base to {MountProfile.JumpFraction(result.JumpAgility):0.##%}. " :
							$"Training saves {1-result.JumpTraining:P1} before the 1.5% minimum. Final savings vs base {result.JumpBase-percent:0.##%} of max stamina. ") +
						$"With efficiency and Tireless {result.JumpFraction:0.##%}, then rider discounts. Successful jumps train Agility."});
				}
				if (motion.SwimSpeed<=0) Add("Swim","Native","Uses native swimming if available.");
				else Add("Swim acceleration",$"{1+swimming.Acceleration:0.00} x",$"Water {result.WaterAcceleration-1:P2}, then Endurance and traits.");
			}
			bool measured=saddle && !preview && fitted;
			var rates=measured ? RideTraining.Basis(saddle,result) : default;
			float baseSwim=rates.Swim;
			float skill=actual ? saddle.GetRiderSkill() : p && !historical && !preview ? p.GetSkillFactor(Skills.SkillType.Ride) : 0;
			float riderCost=RiderProfile.TravelFactor(skill);
			float swimCost=baseSwim*result.Swim*riderCost*cost;
			string swimText=measured ? $"{swimCost:0.00}/s" : $"{result.Swim:P0} of base";
			string swimTip=$"Stamina per second while swimming. Endurance {result.SwimEndurance:0.#} and creature Riding {result.SwimRiding:0.#} save {1-RidingResult.SwimFactor(result.SwimEndurance,result.SwimRiding):P1} together (50% cap). Total with traits, rolls and gear x{result.Swim:0.###}. "+
				(measured ? $"Rider x{riderCost:0.##}, handling x{cost:0.##}." : "Fit a saddle to see stamina per second.");
			if(!RideMobility.External) swimTip+=" Hold Sprint (default Shift) while steering to swim 30% faster using 50% more stamina per second.";
			if(species=="Hatchling") swimTip+=" Resting on the surface costs no swim stamina. At zero, drowning still applies.";
            if (form=="KC_Construct_Seal")
			{
				swimText="Free swim";
				swimTip="Normal swimming restores stamina. Only boosting costs stamina.";
			}
            rows.Add(new[]{"Swim stamina",measured ? $"{baseSwim:0.##}/s" : "100%","-",swimText,swimTip});
			if (v!=null && !RideMobility.External)
			{
				float seconds=measured && swimCost>0 ? maximum/swimCost : v.SwimSeconds/result.Swim;
				float swimSpeed=(preview ? result.Motion.SwimSpeed : RideMobility.SwimmingInfo(result.Motion,c.m_swimSpeed,d,result.WaterAcceleration).Speed)*mass.Swim(neck);
				rows.Add(new[]{"Swim range",$"{v.SwimSeconds:0.#} s","-", $"{seconds:0.#} s / {seconds*swimSpeed*.75f:0.#} m safe",
					$"Estimated full bar {seconds*swimSpeed:0.#} m in still water. Safe distance reserves 25% stamina. Fast swim safe distance {seconds*swimSpeed*.75f*RideMobility.SwimSprintSpeed/RideMobility.SwimSprintDrain:0.#} m."+(measured ? "" : " Assumes base stamina and no rider discounts.")});
			}
			float drownBase=RideMobility.DrowningReady && v!=null ? maxHealth*v.Drown : Mathf.Ceil(maxHealth/20f);
			rows.Add(new[]{"Drowning",DrowningDisplay.Tick(drownBase,maxHealth),"-",DrowningDisplay.Tick(RideMobility.DrowningReady ? result.Tick(maxHealth) : drownBase,maxHealth),
				!RideMobility.DrowningReady ? "Native damage. The mounted drowning patch is unavailable." : $"HP and % of max HP lost per tick at zero stamina in deep water, before other damage modifiers. Fortitude saves {1-result.Drown:P1} (up to 60% less drowning damage for the mount)."});
			float loss=ImpactRules.Loss(12,mass.Effective,Rules.FallReferenceHP);
			string fall=mass.Construct?"Component wear only":mass.Temporary?"Temporary summon":!enabled || !Rules.FallDamage?"Disabled":
				mass.Effective==0?"Immune":$"{mass.Effective:0.###}x";
			rows.Add(new[]{"Fall damage \u2193",$"{mass.Range[0]:0.##}-{mass.Range[1]:0.##}x",$"{mass.Fall:0.###}x",fall,
				mass.Construct?"Chassis wear only. No additional HP hit.":mass.Temporary?"Summons are excluded.":!enabled || !Rules.FallDamage?"Disabled by host.":
				mass.Effective==0?(mass.Flight?"Flight-capable form.":"Immune by species profile."):
				$"Lower is better. A 12 m fall costs {loss:P1} or {maxHealth*loss:0.##} HP at {maxHealth:0.#} max HP. "+
				$"Attributes {1-mass.Attributes:P1}, traits x{mass.Traits:0.##}, Ranger {mass.Class:P1}, saddle {mass.Seat:P0}, guard {mass.Guard:P0} reduction."+
				(Rules.MountedFallsOnly?" Mounted falls only.":"")});
			rows.Add(new[]{"Stamina and load"});
			string state=!enabled || !Rules.CarryStrength?"Disabled":mass.Rating==0?"No bag":mass.Pending?"Pending":mass.Weight>mass.Rating?"Above rating":mass.Weight==0?"Empty":"Loaded";
			string weight=mass.Rating>0 && !mass.Pending?$"{mass.Weight:0.#}/{mass.Rating}":"-";
			float normal=ImpactRules.Drag(mass.Weight,float.MaxValue,mass.Strength);
			string loadTip=$"Higher is better. {state}. {weight} weight, {RidingItems.Rows(accessory)*4} slots. "+
				$"Size {raw:P0} -> {size:P0}. Traits x{mass.CarryTraits:0.##}. Mass {1-normal:P1}, extra overload {Math.Max(0,normal-mass.Bag):P1}. Overload stress x{1+mass.OverloadDelta:0.##}. "+
				$"Sprint {result.Ground.Sprint*size:0.00} empty -> {result.Ground.Sprint*load:0.00} m/s loaded. Swim x{mass.Swim(neck):0.##}. Empty and close bags before swapping.";
			rows.Add(new[]{"Carry strength \u2191",$"{mass.Range[2]}-{mass.Range[3]}",$"{mass.Carry:0.#}",$"{mass.Strength:0.#}",loadTip});
			rows.Add(new[]{"Cargo weight",weight,"-",state,loadTip});
			rows.Add(result.Protection.Row());
			if (MountAccess.Staff!=null)
			{
				var selected=MountedControls.Selected(m,actual && c.IsFlying());
				if (!actual && !preview && c is Humanoid remembered)
					selected=MovePrice.Remembered(remembered,d,species,prefab.name,species=="Hatchling");
				if (selected==null && !preview && c is Humanoid creature && creature.GetCurrentWeapon() is {} weapon &&
					weapon.m_shared?.m_attack is Attack attack && !string.IsNullOrEmpty(attack.m_attackAnimation))
					selected=new MovePrice(species,prefab.name,weapon.m_dropPrefab?.name??weapon.m_shared.m_name,false,attack.m_attackAnimation,
						species=="Hatchling" || attack.m_attackAnimation=="attack_flyingslam",Rules);
				if (selected!=null)
				{
					float basis=measured?RideTraining.BaseStamina(saddle):100;
					float quote=selected.Quote(result,basis,cost);
					string innate=selected.Volley ? result.AttackRoll.ToString("+0.##%;-0.##%;0%") : "-";
					rows.Add(new[]{"Attack cost",selected.Base.ToString("0.##%"),innate,$"{quote/basis:0.##%}"+(measured?$" ({quote:0.##} SP)":""),
						selected.Animation+" per start, based on original stamina. Includes discounts from Focus, Discipline and rider."});
					rows.Add(new[]{"Attack power","100%","-",measured?$"{selected.Power(saddle.GetStamina(),quote):0.##%}":"100%",
						selected.Utility?"Requires full payment.":"Half payment deals half damage. Zero stamina blocks attacks."});
				}
				else rows.Add(new[]{"Attack cost","Varies","-","Per move","Equip your staff in Manual mode to see the selected move."});
			}
			if (saddle && !preview && fitted)
			{
				float max=maximum;
				float Rate(float v) => RideMobility.Cost(saddle,v)*riderCost;
				float airborne=actual ? RideFlight.Recovery(species,c) : 1f;
				float gait=actual ? RideHandling.RecoveryFactor(saddle) : 1f;
				float Recover(float v) => (Recovery?.Invoke(saddle,v) ?? v)*result.Regen*airborne*gait;
				Add("Stamina",$"{saddle.GetStamina():0.#} / {max:0.#}",(tame && tame.IsHungry()?"Hungry":"Fed")+
					$". Base {RideTraining.BaseStamina(saddle):0.#} before capacity bonuses. Manual attacks always use this base.");
				if (result.Motion.JumpHeight>0 && !RideMobility.External && max>0)
					Add("Jump cost",$"{max*result.JumpSpend(cost):0.##} ({result.JumpSpend(cost):0.##%})",
						"See Jump & swim for innate efficiency, Agility and rider discounts.");
				rows.Add(new[]{"Sprint cost",rates.Run.ToString("0.##"),(-result.EnduranceRoll).ToString("+0.##%;-0.##%;0%"),
					$"{Rate(rates.Run*result.Run):0.00}/s",$"Lower is better. Efficiency, Riding, Endurance, Strength and traits x{result.Run:0.###}, rider x{riderCost:0.##}, KC handling x{cost:0.##}."});
				Add("Swim cost",swimText,swimTip);
				Add("Recovery",$"{Recover(rates.Fed)*result.Fed:0.00}/s",$"Hungry {Recover(rates.Hungry):0.00}/s, fed delay {RegenDelay*result.Delay:0.##}s, hungry delay {RegenDelay:0.##}s, Recovery {result.Regen-1:P2}. Walking under rider control: 80%. Standing or creature-controlled Auto: 100%."+
					(RideFlight.Supported(species) ? " No recovery in flight or gliding." : ""));
			}
			else Add("Stamina","Unavailable","Fit a saddle to inspect stamina and costs.");
			if (RidingItems.Bags(accessory))
				Add("Bag rating",$"{RidingItems.Rows(accessory)*4} slots / {mass.Rating:0}",loadTip);
			if (RidingGear.IsGuard(accessory))
			{
				var guard=RidingGear.Get(accessory);
				Add("Rider guard",guard.Title,guard.Description);
				Add("Guard benefit",$"+{result.Protection.GuardBonus*100:0.##} pts / {(1-result.Protection.Value)*100:0.##} per 100 hit","After armor and blocking. Replaces cargo.");
			}
			else if (RidingItems.Bags(accessory) && !historical) Add("Cargo",RidingItems.Bags(candidate) ? $"{RidingItems.Rows(candidate)*MountCargo.Columns} slots when new" : cargo,"Empty and close bags before fitting a guard.");
			if (actual) Add(RideHandling.Automatic?"Auto":"Manual",$"{speed:0.00} m/s",$"Scale {c.transform.lossyScale.y:0.00}. Current speed includes terrain and temporary conditions.");
			rows.Add(new[]{"Bonuses"});
			Add("Player Riding",rider.Label,$"Mastery {rider.Mastery:P1}, revision {rider.Revision}. Jog x{rider.Jog:0.####}, sprint x{rider.Run:0.####}, accel x{rider.Accel:0.####}, response x{rider.Response:0.####}");
			if (result.RawDetails!=null) Add("Aptitudes","Generation 2",result.RawDetails);
			if (curve.Active)
			{
				if (Rules.References.TryGetValue(species,out var reference) || Rules.References.TryGetValue(Standalone.StatFamily(species),out reference))
					if (reference.Jog!=null) Add("Unmounted",$"{reference.Jog:0.##} / {reference.Run:0.##} m/s","Calibrated host jog and run.");
				Add("Ground curve",curve.Family+" / "+curve.Reference,$"Player 45%, creature 55%. Progress {curve.Progress:P1}");
				Add("Jog endpoints",$"{curve.JogStart:0.##} - {curve.JogEnd:0.##} m/s",$"Adjusted {curve.Jog:0.###} before equipment. "+(v==null?$"Cap {curve.JogCap:0.###}.":"Soft curve above 150%."));
				Add("Sprint endpoints",$"{curve.RunStart:0.##} - {curve.RunEnd:0.##} m/s",$"Adjusted {curve.Run:0.###} before equipment. "+(v==null?$"Cap {curve.RunCap:0.###}.":"Soft curve above 150%."));
			}
			if (Rules.BalanceVersion==3 && Rules.Effects && RidingGear.Get(equipped) is RidingGear upgraded) Add("Seat",upgraded.Title,upgraded.Description);
			else if (Rules.BalanceVersion==3 && equipped.Length>0) Add("Seat",equipped.Replace("Kratyr_",""),"No seat handling effects.");
			else if (Rules.Gear(equipped) is GearBonus g) Add("Gear",equipped.Replace("Kratyr_",""),$"Response {g.Response:P2}, braking {g.Brake:P2}");
			foreach (var line in info) Add(line.Split(' ')[0],line.Substring(line.IndexOf(' ')+1),line);
            if(result.Air is FlightStats air)
            {
                rows.Add(new[]{"Flight"});
                float nativeAir=RideFlight.Cruise(species,c.m_flySlowSpeed,0);
                float cruise=nativeAir*air.Speed*mass.Speed;
                void Stat(string label,float start,int axis,string final,string tip,float share=1)
                {
                    string raw=air.Raw==null?"Legacy aptitude":$"Raw {air.Raw[axis]:+0.##%;-0.##%;0%}";
                    rows.Add(new[]{label,start.ToString("0.###"),(air.Applied[axis]*share).ToString("+0.##%;-0.##%;0%"),final,tip+" "+raw});
                }
                if(actual) Add("Status",RideFlight.Status(m),RideFlight.Gjall(species) ? "Cruise and hover indefinitely at cargo speed." : "At 20% plan to land. At 5% steer down without attacks, climbing or boost. Keep 15% after launch.");
                string gearTip=$"Load x{mass.Speed:0.##}. Agility and both Riding ranks improve speed.";
                Stat("Cruise",nativeAir,0,$"{cruise:0.##} m/s",gearTip);
                if (!RideFlight.Gjall(species)) Stat("Boost",nativeAir*1.3f,0,$"{nativeAir*air.Boost*mass.Speed:0.##} m/s","Hold Shift while moving. "+gearTip);
                Stat("Acceleration",1,1,$"x{air.Acceleration:0.###}","Strength and both Riding ranks.");
                Stat("Turn",c.m_flyTurnSpeed*RideFlight.Handling(species),2,$"{c.m_flyTurnSpeed*RideFlight.Handling(species)*air.Turn:0.#} deg/s","Agility and player Riding.");
                Stat("Response",1,3,$"x{air.Response:0.###}","Discipline and both Riding ranks.");
                Stat("Braking",1,3,$"x{air.Brake:0.###}","Discipline and Agility.",.5f);
                Stat("Climb",1,4,$"x{air.Climb:0.###}","Strength and creature Riding.");
                Stat("Descent",1,3,$"x{air.Down:0.###}","Agility and Discipline.",.5f);
                string training=$"Training x{air.Training:0.###} includes seat +{air.Seat:P0}, both Riding ranks and Strength. Other costs x{FlightStats.Additional(air.Extra*cost):0.###}.";
                if(air.Seeker)
                {
                    Stat("Power",5,7,$"{air.Power:0.##} s",training+" Endurance further extends power.");
                    Stat("Glide",2,8,$"{air.Glide:0.##} s","Steer down without boosting or climbing. Land before time runs out.");
                }
                Add("Training",$"x{air.Training:0.###}",training);
                if(measured && maximum>0)
                {
                    float pool=RideTraining.BaseStamina(saddle);
                    Add("Stamina",$"{stamina:0.#} / {maximum:0.#}",$"Base {pool:0.#}. Recover on land. "+(air.Seeker?"Gliding still costs stamina.":"Resting on water costs no swim stamina."));
                    var airMove=MountedControls.Selected(m,true);
                    if (airMove==null && !actual && c is Humanoid flyer)
                        airMove=MovePrice.Remembered(flyer,d,species,prefab.name,true);
                    if (airMove!=null)
                        Add("Attack",$"{airMove.Quote(result,pool,cost):0.##} SP",airMove.Animation+". Partial payment reduces power.");
                    if (RideFlight.Gjall(species)) Add("Cruise range","Unlimited","Hover, climb and travel without flight drain. Attacks still cost stamina.");
                    else if(Rules.FlightStaminaDrain)
                    {
                        void Rate(AirMode mode,float price)
                        {
                            float value=air.Rate(mode,pool,maximum,cost);
                            Stat(mode+" cost",price*pool*.01f,5,$"{value:0.###} SP/s",training,-1);
                        }
                        Rate(AirMode.Hover,air.Seeker?5:.1f);
                        Rate(AirMode.Cruise,air.Seeker?7:1);
                        Rate(AirMode.Boost,air.Seeker?12:2);
                        Rate(AirMode.Climb,air.Seeker?8:1.35f);
                        Rate(AirMode.Descend,air.Seeker?5:.75f);
                        Rate(AirMode.Glide,air.Seeker?4:1);
                        float rate=air.Rate(AirMode.Cruise,pool,maximum,cost);
                        float seconds=Math.Max(0,stamina-.05f*maximum)/rate;
                        if(air.Seeker) seconds=Math.Min(seconds,actual && c.IsFlying()?RideFlight.Remaining:air.Power);
                        Add("Cruise range",$"{cruise*seconds:0.#} m",$"{seconds:0.#} s to return or glide. Excludes takeoff and attacks.");
                        float debit=actual && RideFlight.Debit>0?RideFlight.Debit:rate;
                        Add("Return / empty",$"{Math.Max(0,stamina-.05f*maximum)/debit:0.#} / {stamina/debit:0.#} s","Stamina projection at current rate or cruise. Seeker timer may expire first.");
                    }
                    else Add("Flight drain","Disabled","Host override bypasses stamina return.");
                }
                else Add("Stamina","Fit gear","Fit a compatible seat to measure actual stamina costs.");
            }
			if (!actual && candidate==null)
			{
				entry.Policy=MountRuntime.Policy; entry.Snapshot=key; entry.Rows=rows;
				entry.NextImpactPreview=Time.unscaledTime+3; entry.Load=raw; entry.Health=maxHealth; entry.Mobility=mobility; entry.Profile=movement; entry.Cost=cost; entry.Speed=speed; entry.Recovery=recovery;
			}
			return rows;
		}
		internal static void Dump(Character c,Terminal terminal)
		{
			var rows=Snapshot(c,null);
			if (rows==null) { terminal.AddString("No mount profile."); return; }
			var d=c.GetComponent<ZNetView>().GetZDO();
			var velocity=c.GetVelocity(); velocity.y=0;
			terminal.AddString($"{rows[0][11]} / {rows[0][8]}, gait {(c.IsRunning()?"run":"jog")}, auto sprint {RideMobility.AutoSprint}, raw fields {c.m_speed:0.###}/{c.m_runSpeed:0.###}, horizontal {velocity.magnitude:0.###} m/s");
			terminal.AddString($"KT profile {MountRuntime.Policy.SchemaVersion}, authority {d.IsOwner()}, gear revision {rows[0][7]}, aptitude v{(d.GetBool(Generation)?2:1)}, samples {RideTraining.Samples}, last {RideTraining.LastAccepted} cm, pending {RideTraining.Pending} cm, {RideTraining.Diagnostic}");
			for (int i=1;i<rows.Count;i++) terminal.AddString(string.Join(" | ",rows[i]));
		}
	}
}
