using System;
using System.Collections.Generic;
using UnityEngine;

namespace Kratyr.Taming
{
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
		private static string Label(ZDO data,string slot)
		{
			if (data.GetString(slot).Length==0) return "Empty";
			var item=ReadItem(data,slot);
			if (item==null) return "Needs recovery";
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
			if (m==null && !grow && MountIdentity.Managed(d)) m=MountRuntime.Bind(c);
			var tame=c.GetComponent<Tameable>();
			var saddle=m?.Controller ?? tame?.m_saddle;
			bool native=m==null && saddle;
			bool known=MountRuntime.Policy.Species.TryGetValue(species,out var basic);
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
				!fitted ? "No saddle" : m.Fit==null ? "Check saddle fit" : "Gear fitted";
			if (entry.Equipment!=rev || gear!=entry.Gear || bags!=entry.Bags)
			{
				entry.Equipment=rev; entry.Gear=gear; entry.Bags=bags;
				entry.GearTitle=gear.Length==0?"Empty":Label(d,GroundMount.Gear);
				entry.BagTitle=bags.Length==0?"Empty":Label(d,GroundMount.Bags);
				entry.Rows=null;
			}
			bool open=!preview && !historical && m!=null && bags.Length>0 && m.Allowed(p) && (!occupied || actual);
			string cargo=bags.Length==0 ? "Empty" : historical ? entry.BagTitle :
				MountCargoApi.TryGetSummary(c,p,out int used,out int slots) ? $"{used}/{slots} slots" :
				open ? "Open to check contents" : "Capacity unavailable";
			string title=native ? (fitted?"Native saddle":"No native saddle") : entry.GearTitle;
			if (candidate=="overview")
				return new List<string[]> {new[]{status,posture,gear,title,bags,cargo,editable?"1":"0",rev.ToString(),"","",open?"1":"0",species}};
			string context=preview ? "Species only" : actual ? "Actual rider" : historical ? "Potential profile" :
				p ? "Preview with "+p.GetPlayerName() : "No rider";

			string equipped=MountEquipment.Fits(candidate,posture) && candidate!=MountEquipment.Bags ? candidate : gear;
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
			var key=(d.GetString(Key),status,cargo,context,rev,actor,rider.Revision,Revision?.Invoke(d)??0,jump.Bond,maximum,stamina,
				tame && tame.IsHungry(),editable,open,actual);
			if (!actual && candidate==null && entry.Rows!=null && entry.Policy==MountRuntime.Policy && entry.Snapshot==key &&
				entry.Mobility==mobility && entry.Profile.JumpHeight==movement.JumpHeight && entry.Profile.SwimSpeed==movement.SwimSpeed &&
				entry.Profile.JumpSpeed==movement.JumpSpeed && entry.Profile.JumpReach==movement.JumpReach &&
				entry.Cost==cost && entry.Speed==speed && entry.Recovery==recovery) return entry.Rows;
			var info=new List<string>();
			var result=Resolve(species,posture,preview?null:d,equipped,rider,info);
			var curve=result.Curve;
			context+="    /    Player Riding "+rider.Label+(curve.Active ? "    /    "+curve.Family : "    /    Legacy speeds");
			var rows=result.Rows;

			rows.Insert(0,new[]{status,posture,gear,title,bags,cargo,editable?"1":"0",rev.ToString(),context,
				preview?"Adult species values":!Rules.Innate?"Aptitudes disabled":d.GetString(Key)==""?"Aptitude pending":d.GetString(Key)=="neutral"?"Neutral":result.Advantages,
				open?"1":"0",species});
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
					if (row[0]=="Jump height")
					{
						row[3]=$"{motion.Height(jump.Bonus,jump.Bond,jump.Cap):0.00} m";
						row[4]=$"Vertical rise from takeoff on clear ground, independent of size. Jump bonuses {jump.Bonus:P2}, Bond {jump.Bond:0.#} (+{jump.Bond*jump.Cap/100:P2})";
					}
					if (row[0]=="Swim speed")
					{
						row[3]=$"{swimming.Speed:0.00} m/s";
						row[4]=$"Profiled swimming, KC modifiers {swimming.Speed/motion.SwimSpeed-1:P2}. Controlled swimming trains Endurance.";
					}
				}
				if (motion.JumpHeight<=0) Add("Jump","Disabled","No profiled jump.");
				else
				{
					float percent = result.JumpFraction*cost;
					string amount = maximum>0 ? $" ({maximum*percent:0.##})" : "";
					string roll = result.JumpEfficiency.ToString("+0.##%;-0.##%;0%");
					int jumpRow=rows.FindIndex(row=>row[0]=="Jump height");
					rows.Insert(jumpRow+1,new[]{"Jump stamina","5%",roll,$"{percent:0.##%}"+amount,
						$"Cost per jump as a share of maximum stamina. Positive innate efficiency saves stamina. " +
						$"Agility {result.JumpAgility:0.#} sets the base to {MountProfile.JumpFraction(result.JumpAgility):0.##%}. " +
						$"With efficiency and Tireless {result.JumpFraction:0.##%}, then rider discounts. Successful jumps train Agility."});
				}
				if (motion.SwimSpeed<=0) Add("Swim","Native","Uses native swimming if available.");
				else Add("Swim acceleration",$"{1+swimming.Acceleration:0.00} x",$"Water {result.WaterAcceleration-1:P2}, then Endurance and traits.");
			}
			rows.Add(new[]{"Stamina and load"});
			rows.Add(result.Protection.Row());
			if (saddle && !preview && fitted)
			{
				float max=maximum;
				var rates=RideTraining.Rates(saddle);
				float skill=actual ? Mathf.Lerp(1,.5f,saddle.GetRiderSkill()) : 1;
				float Rate(float v) => RideMobility.Cost(saddle,v)*skill;
				float Recover(float v) => (Recovery?.Invoke(saddle,v) ?? v)*result.Regen;
				Add("Stamina",$"{saddle.GetStamina():0.#} / {max:0.#}",tame && tame.IsHungry()?"Hungry":"Fed");
				if (result.Motion.JumpHeight>0 && !RideMobility.External && max>0)
					Add("Jump cost",$"{max*result.JumpFraction*cost:0.##} ({result.JumpFraction*cost:0.##%})",
						"See Jump & swim for innate efficiency, Agility and rider discounts.");
				rows.Add(new[]{"Sprint cost",rates.Run.ToString("0.##"),(-result.EnduranceRoll).ToString("+0.##%;-0.##%;0%"),
					$"{Rate(rates.Run*result.Run):0.00}/s",$"Lower is better. Endurance roll, Riding and Tireless x{result.Run:0.###}, rider x{skill:0.##}, KC handling x{cost:0.##}."});
				Add("Swim cost",$"{Rate(rates.Swim*result.Swim):0.00}/s",$"Base {rates.Swim:0.##}/s, Endurance {result.Swim-1:P2}, rider and handling.");
				Add("Recovery",$"{Recover(rates.Fed):0.00}/s",$"Hungry {Recover(rates.Hungry):0.00}/s, delay {RegenDelay:0.##}s, Recovery {result.Regen-1:P2}.");
			}
			else Add("Stamina","Unavailable","Fit a saddle to inspect stamina and costs.");
			if (bags.Length>0 && !historical) Add("Cargo",cargo,"Physical saddlebags");
			if (actual) Add(RideHandling.Automatic?"Auto":"Manual",$"{speed:0.00} m/s",$"Scale {c.transform.lossyScale.y:0.00}. Current speed includes terrain and temporary conditions.");
			rows.Add(new[]{"Bonuses"});
			Add("Player Riding",rider.Label,$"Mastery {rider.Mastery:P1}, revision {rider.Revision}. Jog x{rider.Jog:0.####}, sprint x{rider.Run:0.####}, accel x{rider.Accel:0.####}, response x{rider.Response:0.####}");
			if (curve.Active)
			{
				if (Rules.References.TryGetValue(species,out var reference) || Rules.References.TryGetValue(Standalone.Family(species) ?? species,out reference))
					if (reference.Jog!=null) Add("Unmounted",$"{reference.Jog:0.##} / {reference.Run:0.##} m/s","Calibrated host jog and run.");
				Add("Ground curve",curve.Family+" / "+curve.Reference,$"Player 45%, creature 55%. Progress {curve.Progress:P1}");
				Add("Jog endpoints",$"{curve.JogStart:0.##} - {curve.JogEnd:0.##} m/s",$"Adjusted {curve.Jog:0.###}, cap {curve.JogCap:0.###} before rider scale.");
				Add("Sprint endpoints",$"{curve.RunStart:0.##} - {curve.RunEnd:0.##} m/s",$"Adjusted {curve.Run:0.###}, cap {curve.RunCap:0.###} before rider scale.");
			}
			if (Rules.Gear(equipped) is GearBonus g) Add("Gear",equipped.Replace("Kratyr_",""),$"Response {g.Response:P2}, braking {g.Brake:P2}");
			foreach (var line in info) Add(line.Split(' ')[0],line.Substring(line.IndexOf(' ')+1),line);
			if (!actual && candidate==null)
			{
				entry.Policy=MountRuntime.Policy; entry.Snapshot=key; entry.Rows=rows;
				entry.Mobility=mobility; entry.Profile=movement; entry.Cost=cost; entry.Speed=speed; entry.Recovery=recovery;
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
			terminal.AddString($"KT profile {MountRuntime.Policy.SchemaVersion}, authority {d.IsOwner()}, gear revision {rows[0][7]}, aptitude v1, samples {RideTraining.Samples}, last {RideTraining.LastAccepted} cm, pending {RideTraining.Pending} cm, {RideTraining.Diagnostic}");
			for (int i=1;i<rows.Count;i++) terminal.AddString(string.Join(" | ",rows[i]));
		}
	}
}
