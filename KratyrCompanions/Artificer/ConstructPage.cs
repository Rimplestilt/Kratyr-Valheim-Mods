using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class ConstructPage
	{
		private const float Gap = 4f;
		private static bool inventoryOpen;
		internal static bool InventoryVisible => inventoryOpen;
		private static readonly ItemDrop.ItemData[] replacements = new ItemDrop.ItemData[3];
		private static readonly Rect[] targets = new Rect[3], moduleTargets = new Rect[ConstructPockets.ModuleSlots];
		private static ItemDrop.ItemData held;
		private static Rect viewport;
		private static int dragFrame;
		private static GUIStyle slotStyle, countStyle;

		internal static void ResetModifications()
		{
			inventoryOpen = false;
			filter = 0;
			revision = -1;
			storageScroll = Vector2.zero;
			cells = null;
			Array.Clear(moduleChoices,0,moduleChoices.Length);
			held = null;
			viewport = default;
			Array.Clear(targets, 0, targets.Length);
			Array.Clear(moduleTargets, 0, moduleTargets.Length);
			Array.Clear(replacements, 0, replacements.Length);
		}

		private static Vector2 storageScroll;
		private static float statsWidth;
		private static int filter, revision = -1;
		private static ItemDrop.ItemData[] cells;
		private static readonly string[] Filters = { "All", "Form", "Joints", "Core", "Modules" };
		private static readonly ItemDrop.ItemData[] moduleChoices = new ItemDrop.ItemData[ConstructPockets.ModuleSlots];

		internal static void DrawInventory(ref Rect parent, Construct creature, GUIStyle heading, GUIStyle close, GUIStyle button, GUIStyle count,
			Action<Action> queue)
		{
			statsWidth = parent.width - 134f;
			if (!inventoryOpen || !creature) return;
			var player = Player.m_localPlayer;
			var pack = player.GetInventory();
			int columns = pack.GetWidth(), rows = pack.GetHeight();
			if (columns < 1 || rows < 1) return;
			bool storage = PersonalGolemStorage.Open(player) && PersonalGolemStorage.Visible > 0;
			var safe = WardenCargoUi.GuiSafeArea();
			parent.width = WardenCargoUi.FitParentWidth(safe,parent.width,columns);
			statsWidth = parent.width - 134f;
			var area = safe;
			area.height = Mathf.Max(1f,Mathf.Min(parent.height,safe.yMax-parent.y) - (storage ? 134f : 0));
			float side = WardenCargoUi.FitCells(area,parent.width,columns,rows);
			var panel = WardenCargoUi.InventoryBounds(parent,safe,columns,rows,side);
			parent.x = Mathf.Min(safe.xMax-parent.width,Mathf.Max(parent.x,safe.xMin+panel.width+WardenCargoUi.PanelGap));
			panel.x = parent.x - WardenCargoUi.PanelGap - panel.width;
			panel.y = Mathf.Max(safe.yMin,parent.y);
			var theme = CompanionPalette.Menu;
			slotStyle ??= WardenCargoUi.InventorySlotStyle(button);
			countStyle ??= WardenCargoUi.InventoryCountStyle(count);
			var input = Event.current;
			bool repaint = input.type == EventType.Repaint;
			bool start = input.type == EventType.MouseDown && input.button == 0;
			int depth = GUI.depth;
			GUI.depth = depth - 1;
			try
			{
				CompanionPalette.Fill(panel, theme.Dark);
				CompanionPalette.Outline(panel, theme.Light);
				GUI.Label(new Rect(panel.x+10,panel.y,panel.width-46,32),"Player inventory",heading);
				if (GUI.Button(new Rect(panel.xMax-33,panel.y+Gap,24,24),"\u00d7",close))
					queue(() => { inventoryOpen = false; held = null; });
				for (int row = 0; row < rows; row++)
					for (int column = 0; column < columns; column++)
						Cell(new Rect(panel.x+WardenCargoUi.PanelPadding+column*(side+Gap),
							panel.y+WardenCargoUi.PanelHeader+row*(side+Gap),side,side),pack.GetItemAt(column,row),true);

				if (storage)
				{
					float top = panel.yMax+Gap;
					int visible = PersonalGolemStorage.Visible;
					if (revision != PersonalGolemStorage.Revision || cells?.Length != visible)
					{
						cells = PersonalGolemStorage.View(filter);
						revision = PersonalGolemStorage.Revision;
					}
					int across = Mathf.Clamp((int)((panel.width-18)/32),4,10);
					int lines = (visible+across-1)/across;
					float height = Mathf.Max(1,Mathf.Min(parent.yMax,safe.yMax)-top-70);
					float pitch = (panel.width-16)/across;
					if (lines*pitch > height) pitch -= 22f/across;
					height = Mathf.Min(height,lines*pitch);
					var frame = new Rect(panel.x,top,panel.width,height+70);
					CompanionPalette.Fill(frame,theme.Dark);
					CompanionPalette.Outline(frame,theme.Light);
					GUI.Label(new Rect(panel.x+8,top,panel.width-16,30),
						$"Component storage   {PersonalGolemStorage.Bag.NrOfItems()}/{PersonalGolemStorage.Capacity}",heading);
					float w = (panel.width-14)/Filters.Length;
					for (int f=0; f<Filters.Length; f++)
					{
						var tab = new Rect(panel.x+7+f*w,top+30,w-2,26);
						if (GUI.Button(tab,Filters[f],button))
						{
							int selected = f;
							queue(() => { filter=selected; revision=-1; storageScroll=Vector2.zero; });
						}
						if (filter==f) CompanionPalette.Outline(tab,theme.Light,2);
					}
					var bounds = new Rect(panel.x+8,top+62,panel.width-16,height);
					bool over = bounds.Contains(input.mousePosition);
					storageScroll = GUI.BeginScrollView(bounds,storageScroll,new Rect(0,0,across*pitch-1,lines*pitch));
					try
					{
						int first = Mathf.Max(0,Mathf.FloorToInt(storageScroll.y/pitch))*across;
						int last = Mathf.Min(visible,Mathf.CeilToInt((storageScroll.y+height)/pitch)*across);
						for (int i=first; i<last; i++)
							Cell(new Rect(i%across*pitch,i/across*pitch,pitch-2,pitch-2),cells[i],over);
					}
					finally { GUI.EndScrollView(); }
				}
				if (held == null) return;
				bool released = input.rawType == EventType.MouseUp && input.button == 0
					|| repaint && dragFrame != Time.frameCount && !UnityInput.Current.GetMouseButton(0);
				if (!released) return;
				var point = GUIUtility.GUIToScreenPoint(input.mousePosition);
				int x=Mathf.FloorToInt((input.mousePosition.x-panel.x-WardenCargoUi.PanelPadding)/(side+Gap));
                int y=Mathf.FloorToInt((input.mousePosition.y-panel.y-WardenCargoUi.PanelHeader)/(side+Gap));
                if ((uint)x<columns && (uint)y<rows && pack.GetAllItems().Contains(held))
                {
                    WardenCargo.MovePlayerItem(held,held.m_gridPos.y*columns+held.m_gridPos.x,y*columns+x);
                    if (input.type==EventType.MouseUp) input.Use();
                }
                else if (viewport.Contains(point))
				{
					if (ConstructModules.ItemKind(held) != ModuleKind.Empty)
					{
						for (int i=0;i<ConstructPockets.Available(creature.Data);i++)
							if (moduleTargets[i].Contains(point)) { Choose(held,i); break; }
					}
					else if (ConstructAssembly.PartType(held) is ConstructPart part && targets[(int)part].Contains(point))
						Choose(held,-1);
					if (input.type == EventType.MouseUp) input.Use();
				}
				held = null;
			}
			finally { GUI.depth = depth; }

			void Cell(Rect rect, ItemDrop.ItemData item, bool over)
			{
				if (repaint) WardenCargoUi.DrawInventoryItem(rect,item == held ? null : item,CompanionMenu.PackSlot,countStyle);
				bool clicked = start && over && rect.Contains(input.mousePosition);
				if (item == null || !repaint && !clicked) return;
				var kind = ConstructModules.ItemKind(item);
				var part = ConstructAssembly.PartType(item);
				if (clicked && !input.control && pack.GetAllItems().Contains(item) && !ConstructRepairSupplies.Pending)
                {
                    held=item; dragFrame=Time.frameCount; input.Use(); return;
                }
                if (kind == ModuleKind.Empty && !part.HasValue) return;
				if (repaint && held == null && over && rect.Contains(input.mousePosition)) CompanionMenu.BookItemHint(item);
				if (ConstructRepairSupplies.Pending) return;
				if (part.HasValue && !creature.Replacement(ConstructRepairSupplies.Source(player,item),part.Value,item,out _)) return;
				if (repaint) CompanionPalette.Outline(rect,ConstructWorkbench.Eligible,1);
				if (!clicked) return;
				if (input.control) Choose(item,-1);
				else { held = item; dragFrame = Time.frameCount; }
				input.Use();
			}

			void Choose(ItemDrop.ItemData item,int slot)
			{
				var kind = ConstructModules.ItemKind(item);
				if (kind == ModuleKind.Empty)
				{
					if (ConstructAssembly.PartType(item) is ConstructPart part && creature.Replacement(ConstructRepairSupplies.Source(player,item),part,item,out _))
						queue(() => replacements[(int)part] = item);
					return;
				}
				if (slot < 0 && ModuleDefinition.All.TryGetValue(kind,out var def) && def.Unique)
					for (int i=0;i<ConstructPockets.Available(creature.Data);i++)
						if (ConstructModules.Kind(creature.Data,i)==kind) { slot=i; break; }
				if (slot < 0)
					for (int i=0;i<ConstructPockets.Available(creature.Data);i++)
						if (moduleChoices[i] == null && ConstructModules.Kind(creature.Data,i)==ModuleKind.Empty) { slot=i; break; }
				if (slot < 0)
					for (int i=0;i<ConstructPockets.Available(creature.Data);i++)
						if (ConstructModules.Kind(creature.Data,i)==kind) { slot=i; break; }
				if (!ConstructModules.Fits(creature.Data,kind,slot)) { Plugin.Notify("Drop onto a compatible module slot."); return; }
				queue(() => {
					int previous = Array.IndexOf(moduleChoices,item);
					if (previous >= 0) moduleChoices[previous] = null;
					moduleChoices[slot] = item;
				});
			}
		}

		internal static void DrawDraggedPart()
		{
			if (Event.current.type != EventType.Repaint || held == null) return;
			var pointer = Event.current.mousePosition;
			int depth = GUI.depth;
			GUI.depth = depth - 2;
			try
			{
				WardenCargoUi.DrawInventoryItem(new Rect(pointer.x + 8f, pointer.y + 8f, 44f, 44f), held, CompanionMenu.PackSlot, countStyle);
			}
			finally { GUI.depth = depth; }
		}

		internal static void SetModificationsViewport(Rect rect)
		{
			if (Event.current.type == EventType.Repaint) viewport = WardenCargoUi.ToScreen(rect);
		}

		internal static void ReadStats(Construct g, CreatureBookStats book)
		{
			var data = g.Data;
			var materials = g.Materials;
			var creation = ConstructMaterials.CreatorBonuses(g.CreatorLevel);
			var combat = book.Final;
			var full = book.Full;
			bool form = g.Working(ConstructPart.Chassis), joints = g.Working(ConstructPart.Joints);
			combat.Factor("Max HP",g.Body.GetMaxHealth()/g.Shape.Health);
			combat.Factor("Golem attack",g.DamageFactor);
			combat.Factor("Attack speed",g.AttackSpeedFactor);
			combat.Factor("Movement",g.MovementFactor);
			combat.Factor("Mass",materials.ActiveWeightFactor(form),neutral:true);
			combat.Add("Armor",g.Armor.ToString("0.###"));
			combat.Rate("Armor bonus",g.BaseArmor>0 ? g.Armor/g.BaseArmor-1 : 0);
			combat.Add("Form attack reference",g.Shape.Damage.ToString("0.##"));
			combat.Rate("Critical chance",g.CriticalChance);
			combat.Factor("Critical damage",g.CriticalFactor);
			float direct = Mathf.Min(.95f,g.DamageReduction+g.CoreEffect(CoreStat.Direct));
			combat.Rate("Direct hit reduction",direct);
			combat.Factor("Incoming direct hit",g.ModeIncoming*ConstructConditionRules.IncomingDamage(g.Condition(ConstructPart.Chassis),direct),true);
			combat.Add("Module slots",ConstructPockets.Available(data).ToString());
			combat.Add("Storage slots",ConstructPockets.Capacity(data).ToString());
			full.Rate("Damage reduction",g.DamageReduction);
			full.Rate("Outgoing stagger",g.OutgoingStagger);
			full.Rate("Stagger resistance",g.StaggerResistance);
			full.Rate("Knockback resistance",g.KnockbackResistance);
			full.Rate("Dodge",g.DodgeChance);
			full.Rate("Life steal",Mathf.Min(.5f,g.Bonus("vampiric")+g.CoreEffect(CoreStat.Steal)));
			full.Rate("Resting HP/min",ConstructModules.Stat(data,ModuleKind.Recovery)+g.CoreEffect(CoreStat.Regen));
			full.Factor("Ability power",1+g.CoreEffect(CoreStat.Power));
			full.Factor("Ability range",1+g.CoreEffect(CoreStat.Range));
			full.Factor("Ability duration",1+g.CoreEffect(CoreStat.Duration));
			full.Factor("Discharge cooldown",g.AbilityCooldown,true);
			book.Health.Factor("Components",materials.ActiveHealthFactor(form,joints));
			book.Health.Rate("Creator",creation.Health);
			book.Health.Rate("Mechanist",.05f*g.Mechanist);
			book.Health.Rate("Training",g.TrainingBonus.Health);
			book.Health.Rate("Form size Augment",g.FormHealthBonus);
			book.Health.Rate("Reinforced",g.Bonus("reinforced"));
			book.Health.Rate("Modules",ConstructModules.Stat(data,ModuleKind.Vitality)-.05f*ConstructModules.Count(data,ModuleKind.Attack));
			book.Damage.Factor("Components",materials.ActiveDamageFactor(form));
			book.Damage.Rate("Creator",creation.Damage);
			book.Damage.Rate("Training",g.TrainingBonus.Damage);
			book.Damage.Rate("Empowered",g.Bonus("empowered"));
			book.Damage.Rate("Operating mode",g.ModeDamage-1f);
			book.Damage.Rate("Modules",.10f*ConstructModules.Count(data,ModuleKind.Attack)-.05f*ConstructModules.Count(data,ModuleKind.Speed));
			book.Damage.Rate("Physical bonus",g.ExtraPhysical);
			book.Damage.Factor("General attack",g.DamageFactor);
			book.Training.Bonus("Training",g.TrainingBonus);
			book.Bonuses.Add("Operating mode",CompanionAbilities.Name(g.ActiveMode));
			book.Bonuses.Rate("Mechanist HP",.05f*g.Mechanist);
			book.Bonuses.Rate("Mechanist movement",.05f*g.Mechanist);
			book.Bonuses.Rate("Mechanist attack speed",.05f*g.Mechanist);
			full.Factor("Core ability wear",g.WearFactor(ConstructPart.Core,true),true);
			full.Rate("Swim speed bonus",g.JointEffect(JointStat.Swim)+g.Bonus("tidewalker"));
			var mode = new BookSection("Creator and Operating Mode");
			mode.Add("Artificer",g.CreatorLevel.ToString("0.#"));
			mode.Add("Mode",CompanionAbilities.Name(g.ActiveMode));
			mode.Rate("Creator HP",creation.Health);
			mode.Rate("Creator attack",creation.Damage);
			mode.Factor("Incoming damage",g.ModeIncoming,true);
			mode.Factor("Movement",g.ModeMovement);
			mode.Factor("Attack",g.ModeDamage);
			mode.Factor("Attack speed",g.ModeAttackSpeed);
			var augments = new BookSection("Augments");
			foreach (var part in new[] { ConstructPart.Chassis, ConstructPart.Joints, ConstructPart.Core })
			{
				string label = ConstructAssembly.Label(part);
				var section = new BookSection(label);
				book.Parts.Children.Add(section);
				if (g.PartMissing(part)) { section.Notes.Add("Missing"); continue; }
				section.Notes.Add(DescribeFitted(materials,part));
				section.Add("Durability",ConstructAssembly.DurabilityText(g.Condition(part)));
				section.Add("Integrity",data.GetInt(AugmentIntegrity.PartKey(part),100)+"%");
				full.Add(label+" condition",ConstructAssembly.DurabilityText(g.Condition(part)));
				full.Factor(label+" wear factor",g.WearFactor(part),true);
				full.Factor(label+" durability",part==ConstructPart.Core ? materials.CoreDurability : part==ConstructPart.Chassis ? materials.FormDurability : 1+materials.Joint(JointStat.Durability));
				if (!g.Working(part)) section.Notes.Add("Broken · listed bonuses inactive");
				foreach (var stat in materials.PartStats(part))
				{
					if (stat.Percent) section.Rate(stat.Label,part==ConstructPart.Chassis && stat.Label=="Damage reduction" ? g.PlatingDefense : stat.Value,stat.LowerIsBetter);
					else section.Factor(stat.Label,stat.Value,stat.LowerIsBetter,stat.Label=="Mass");
				}
				if (GolemAugments.Decode(data.GetString(GolemAugments.KeyFor(part)),out var rolls))
					foreach (var roll in rolls) augments.Notes.Add(label+(g.Working(part) ? " · " : " · Inactive · ")+roll.Text);
			}
			var modules = new BookSection("Modules");
			for (int i=0;i<ConstructPockets.ModuleSlots;i++)
			{
				var kind = ConstructModules.Kind(data,i);
				if (kind==ModuleKind.Empty) continue;
				float condition = ConstructModules.Condition(data,i);
				string state = condition<=0 ? "Broken" : data.GetBool(ConstructModules.OffKey+i) ? "Off" : "On";
				modules.Notes.Add($"{i+1} · {ConstructModules.Label(data,i)} · {state} · {condition:0.##}% durability · {data.GetInt(AugmentIntegrity.ModuleKey(i),100)}% integrity");
				if (!ModuleDefinition.All.ContainsKey(kind)) modules.Notes.Add(ConstructModules.Effect(kind));
			}
			if (!modules.Any) modules.Notes.Add("No Modules installed");
			if (!augments.Any) augments.Notes.Add("No Augments fitted");
			book.Parts.Include(modules);
			book.Parts.Include(augments);
			book.Parts.Include(mode);
		}

		internal static void DrawRepair(Construct creature, GUIStyle label, GUIStyle heading, GUIStyle button, Action<Action> queue)
		{
			var player = Player.m_localPlayer;
			bool service = creature.CanService(player) && !player.NoCostCheat();
			if (ConstructRepairSupplies.Progress(creature) is string progress) GUILayout.Label(progress, heading);
			var materials = creature.Materials;
			foreach (var part in ConstructAssembly.Parts)
			{
				float condition = creature.Condition(part);
				bool missing = creature.PartMissing(part);
				var row = GUILayoutUtility.GetRect(0f, button.fixedHeight, GUILayout.ExpandWidth(true));
				float actionWidth = Mathf.Min(172f, row.width * 0.28f);
				GUI.Label(new Rect(row.x, row.y, row.width - 2f * (actionWidth + Gap), row.height),
					$"{ConstructAssembly.Label(part)} · {(missing ? "Missing" : ConstructAssembly.DurabilityText(condition))}", heading);
				bool repairable = service && !missing && condition < 100f && !ConstructRepairSupplies.Pending;
				if (FixedButton(new Rect(row.xMax - 2f * actionWidth - Gap, row.y, actionWidth, row.height), "Repair", repairable, button))
					queue(() => ConstructRepairSupplies.Request(player, creature, part, nearby: false));
				if (FixedButton(new Rect(row.xMax - actionWidth, row.y, actionWidth, row.height), "Repair from nearby", repairable, button))
					queue(() => ConstructRepairSupplies.Request(player, creature, part));
				GUILayout.Label(creature.PartMissing(part) ? "Install a replacement on Modifications."
					: DescribeCosts(ConstructAssembly.RepairCosts(materials, part, condition, player.GetPlayerID())), label);
				if (!missing) GUILayout.Label(ConstructMaterials.WearText(materials.ComponentWear(part)), label);
				if (!missing) GUILayout.Label($"Integrity {creature.Data.GetInt(AugmentIntegrity.PartKey(part), 100)}%"+GolemAugments.Details(creature.Data.GetString(GolemAugments.KeyFor(part))), label);
				if (condition <= 0f && !missing && Button("Remove broken part", service && !ConstructRepairSupplies.Pending, button))
					queue(() => Plugin.Notify(creature.RemoveBrokenPart(player, part)));
				GUILayout.Space(4f);
			}
			for (int i = 0; i < ConstructPockets.Available(creature.Data); i++)
			{
				int slot = i;
				if (ConstructModules.Kind(creature.Data, slot) == ModuleKind.Empty) continue;
				float condition = ConstructModules.Condition(creature.Data, slot);
				GUILayout.Label($"Slot {slot + 1} · {ConstructModules.Label(creature.Data, slot)} · {ConstructAssembly.DurabilityText(condition)}", heading);
				GUILayout.Label($"{ConstructMaterials.WearText(1f)} · Integrity {creature.Data.GetInt(AugmentIntegrity.ModuleKey(slot), 100)}%", label);
				if (condition >= 100f) continue;
				GUILayout.Label(DescribeCosts(ConstructModules.RepairCosts(creature.Data, slot, player.GetPlayerID())), label);
				bool ready = service && !ConstructRepairSupplies.Pending;
				using (new GUILayout.HorizontalScope())
				{
					if (Button("Repair from inventory", ready, button)) queue(() => ConstructRepairSupplies.Request(player, creature, default, false, slot));
					if (Button("Repair from nearby", ready, button)) queue(() => ConstructRepairSupplies.Request(player, creature, default, true, slot));
				}
			}
			GUILayout.Label($"HP {creature.Body.GetHealth():0.#} of {creature.Body.GetMaxHealth():0.#}", heading);
			string status = creature.RepairStatus();
			if (status.Length > 0) GUILayout.Label(Localization.instance.Localize(status), label);
			using (new GUILayout.HorizontalScope())
			{
				if (Button("Feed 1 resin", Construct.RepairBlock(player, creature, "Resin") == null, button))
					queue(() => creature.Feed(player, "Resin"));
				if (Button("Feed 1 coal", Construct.RepairBlock(player, creature, "Coal") == null, button))
					queue(() => creature.Feed(player, "Coal"));
			}
			DrawServiceControl(creature, player, button, queue);
		}

		internal static void DrawModifications(Construct creature, GUIStyle label, GUIStyle heading, GUIStyle button, Action<Action> queue)
		{
			var player = Player.m_localPlayer;
			var data = creature.Data;
			bool service = creature.CanService(player) && !player.NoCostCheat() && !ConstructRepairSupplies.Pending;
			var materials = creature.Materials;
			var theme = CompanionPalette.For(CompanionKind.Construct);
			slotStyle ??= WardenCargoUi.InventorySlotStyle(button);
			countStyle ??= WardenCargoUi.InventoryCountStyle(label);
			using (new GUILayout.HorizontalScope())
			{
				if (Button(inventoryOpen ? "Hide player inventory" : "Show player inventory",true,button))
					queue(() => { inventoryOpen = !inventoryOpen; held = null; });
				DrawServiceControl(creature,player,button,queue);
			}
			if (ConstructRepairSupplies.Progress(creature) is string progress)
			{
				using (new GUILayout.HorizontalScope())
				{
					GUILayout.Label(progress,heading);
					if (ConstructRepairSupplies.Changing(creature) && Button("Cancel swap",true,button))
						queue(() => ConstructRepairSupplies.CancelChange(creature));
				}
			}
			else if (inventoryOpen) GUILayout.Label("Drag onto a row or Ctrl-click to preview. Damage to you or the golem interrupts a swap.",label);

			foreach (var part in ConstructAssembly.Parts)
			{
				int index = (int)part;
				var item = replacements[index];
				var source = ConstructRepairSupplies.Source(player,item);
				bool available = creature.Replacement(source,part,item,out var plan);
				if (!available) replacements[index] = null;
				bool missing = creature.PartMissing(part);
				float current = creature.Condition(part);
				CompanionMenu.DrawDivider();
				DrawPart(materials,missing ? null : Icon(ConstructAssembly.Prefab(part)),current,missing,false);
				if (available)
				{
					DrawPart(plan,item,ConstructAssembly.PartCondition(item),false,true);
					Controls(index,-1,item,missing);
				}

				void DrawPart(ConstructMaterials spec, ItemDrop.ItemData icon, float condition, bool empty, bool preview)
				{
					var stats = spec.PartStats(part).ToArray();
					var original = preview && !missing ? materials.PartStats(part).ToArray() : null;
					using (new GUILayout.HorizontalScope())
					{
						var rect = GUILayoutUtility.GetRect(46,46,GUILayout.Width(46),GUILayout.Height(46));
						DrawSlot(rect,icon,held != null && ConstructAssembly.PartType(held) == part);
						using (new GUILayout.VerticalScope())
						{
							var title = (preview ? "Replacement \u00b7 " : "") + ConstructAssembly.Label(part);
							GUILayout.Label(title + (empty ? " \u00b7 Missing" : " \u00b7 " + ConstructAssembly.DurabilityText(condition)),heading);
							if (!empty)
							{
								GUILayout.Label(DescribeFitted(spec,part),label);
								int column = 0;
								int across = statsWidth >= 530 ? 3 : 2;
								for (int i=0;i<stats.Length;i++)
								{
									var stat = stats[i];
									float baseline = original == null ? stat.Value : original[i].Value;
									if (DamageSections.Typed(stat.Label) && stat.Value != 0) continue;
									if (stat.Percent && stat.Value == 0 && baseline == 0) continue;
									if (column == 0) GUILayout.BeginHorizontal();
									float neutral = stat.Percent ? 0f : 1f;
									string text = GolemStatText.Comparison(stat.Label,stat.Value,baseline,!stat.Percent,stat.LowerIsBetter);
									if (Mathf.Abs(stat.Value-neutral)<.000001f) text = "<color=#B4BFCB>"+text+"</color>";
									GUILayout.Label(text,label,GUILayout.Width(statsWidth / across));
									if (++column == across) { GUILayout.EndHorizontal(); column=0; }
								}
								if (column != 0)
								{
									GUILayout.FlexibleSpace();
									GUILayout.EndHorizontal();
								}
								var damage = DamageSections.Format(stats.ToDictionary(e=>e.Label,e=>e.Value),
									(key,value) => GolemStatText.Comparison(key,value,original == null ? value : original.First(e=>e.Label==key).Value,false));
								if (damage.Length>0) GUILayout.Label(damage.TrimStart(),label);
								string code = preview ? GolemAugments.Read(item) : data.GetString(GolemAugments.KeyFor(part));
								if (code.Length > 0) GUILayout.Label("Augments"+GolemAugments.Details(code),label);
							}
						}
					}
					if (Event.current.type == EventType.Repaint && !preview)
						targets[index] = WardenCargoUi.ToScreen(GUILayoutUtility.GetLastRect());
				}
			}

			CompanionMenu.DrawDivider();
			int capacity = ConstructPockets.Available(data);
			GUILayout.Label($"Modules \u00b7 {capacity} " + (capacity==1 ? "slot" : "slots"),heading);
			for (int i=0; i<capacity; ++i)
			{
				int slot = i;
				var kind = ConstructModules.Kind(data,slot);
				var candidate = moduleChoices[slot];
				if (ConstructRepairSupplies.Source(player,candidate)==null) candidate=moduleChoices[slot]=null;
				using (new GUILayout.HorizontalScope())
				{
					var rect = GUILayoutUtility.GetRect(46,46,GUILayout.Width(46),GUILayout.Height(46));
					bool empty = kind == ModuleKind.Empty;
					DrawSlot(rect,empty ? null : Icon(ConstructModules.Prefab(kind)),held!=null && ConstructModules.Fits(data,ConstructModules.ItemKind(held),slot));
					if (!empty && ConstructModules.IsGilded(data,slot)) CompanionPalette.Outline(rect,new Color32(255,215,0,255),3);
					using (new GUILayout.VerticalScope())
					{
						GUILayout.Label($"Slot {slot+1} \u00b7 " + (empty ? "Empty" : ConstructModules.Name(kind)+" \u00b7 "+ConstructAssembly.DurabilityText(ConstructModules.Condition(data,slot))),heading);
						if (empty) GUILayout.Label("Drop a module here",label);
						else
						{
							int tier = kind == ModuleKind.Storage ? ConstructPockets.SlotTier(data,slot) : data.GetInt(ConstructModules.ItemTier+slot,1);
							GUILayout.Label(Effect(kind,tier,ConstructModules.IsGilded(data,slot)),label);
							if (kind == ModuleKind.Safeguard) GUILayout.Label($"Charges remaining {tier-2-data.GetInt(ConstructModules.UsedKey+slot)}",label);
						}
					}
				}
				if (Event.current.type==EventType.Repaint) moduleTargets[slot] = WardenCargoUi.ToScreen(GUILayoutUtility.GetLastRect());
				if (candidate != null)
				{
					var next = ConstructModules.ItemKind(candidate);
					using (new GUILayout.HorizontalScope())
					{
						DrawSlot(GUILayoutUtility.GetRect(46,46,GUILayout.Width(46),GUILayout.Height(46)),candidate,false);
						GUILayout.Label("Replacement \u00b7 "+ConstructModules.Name(next)+" \u00b7 "+ConstructAssembly.DurabilityText(ConstructAssembly.PartCondition(candidate))
							+"\n"+Effect(next,ConstructModules.Tier(candidate),ConstructModules.IsGilded(candidate)),label);
					}
					Controls(-1,slot,candidate,kind==ModuleKind.Empty);
				}
				else if (kind != ModuleKind.Empty)
				{
					using (new GUILayout.HorizontalScope())
					{
						if (ModuleDefinition.All.TryGetValue(kind,out var def) && def.Toggle &&
							Button(data.GetBool(ConstructModules.OffKey+slot) ? "Enable" : "Disable",service,button))
							queue(() => ConstructModules.Toggle(player,creature,slot));
						if (kind is ModuleKind.Excavation or ModuleKind.Logging)
						{
							if (Button("Work marked resource",service,button)) queue(() => Plugin.Notify(creature.SetModuleTask(player,false)));
							if (Button("Cancel task",service,button)) queue(() => Plugin.Notify(creature.SetModuleTask(player,true)));
						}
						if (Button("Remove \u00b7 5s",service,button)) queue(() => ConstructRepairSupplies.StartChange(player,creature,default,slot,null));
					}
				}
			}

			void Controls(int index,int slot,ItemDrop.ItemData incoming,bool empty)
			{
				using (new GUILayout.HorizontalScope())
				{
					if (Button("Clear",!ConstructRepairSupplies.Pending,button))
						queue(() => { if (slot < 0) replacements[index]=null; else moduleChoices[slot]=null; });
					if (Button(empty ? "Install \u00b7 5s" : "Swap \u00b7 5s",service,button))
						queue(() => ConstructRepairSupplies.StartChange(player,creature,slot < 0 ? (ConstructPart)index : default,slot,incoming));
				}
			}
			void DrawSlot(Rect rect, ItemDrop.ItemData item, bool highlight)
			{
				WardenCargoUi.DrawInventoryItem(rect,item,slotStyle,countStyle);
				CompanionPalette.Outline(rect,highlight ? ConstructWorkbench.Eligible : theme.Medium,2);
			}
			ItemDrop.ItemData Icon(string id) => ObjectDB.instance.GetItemPrefab(id)?.GetComponent<ItemDrop>()?.m_itemData;
			string Effect(ModuleKind type, int tier, bool gilded) => ModuleDefinition.All.TryGetValue(type,out var def)
				? $"Tier {tier} \u00b7 " + GolemStatText.Color(def.Effect(tier,gilded),1f) : ConstructModules.Effect(type);
		}

		private static string DescribeFitted(ConstructMaterials materials, ConstructPart part)
		{
			string fitted = materials.Part(part);
			if (part == ConstructPart.Core && materials.CoreRecipeVersion == AnimationCoreMaterials.RecipeVersion)
				return CoreFabrication.Expanded(fitted) ? CoreFabrication.Summary(fitted) : AnimationCoreMaterials.LegacySummary(fitted);
			if (part == ConstructPart.Joints && materials.ResinJoints)
				return $"{ConstructWorkbench.MaterialSummary(fitted)} · {JointMaterials.Summary(materials.JointBindings, materials.Reinforcement)}";
			if (part == ConstructPart.Chassis && materials.Plating.Length > 0)
				return $"{ConstructWorkbench.MaterialSummary(fitted)} · {ConstructWorkbench.MaterialSummary(materials.Plating)} plating";
			return ConstructWorkbench.MaterialSummary(fitted);
		}


		private static string DescribeCosts(Dictionary<string, int> costs)
		{
			if (costs.Count == 0) return "Full condition";
			var lines = new List<string>();
			foreach (var cost in costs)
			{
				var prefab = ObjectDB.instance ? ObjectDB.instance.GetItemPrefab(cost.Key) : null;
				var item = prefab ? prefab.GetComponent<ItemDrop>() : null;
				string name = item ? Localization.instance.Localize(item.m_itemData.m_shared.m_name) : cost.Key;
				lines.Add($"{cost.Value} {name}");
			}
			return string.Join(" · ", lines);
		}

		private static void DrawServiceControl(Construct creature, Player player, GUIStyle button, Action<Action> queue)
		{
			if (creature.CanOrder(player) && !creature.CanService(player) && Button("Take service control", true, button))
				queue(() => CompanionNetwork.RequestConstructCommand(creature.Data, Command.ConstructService));
		}

		private static bool Button(string text, bool enabled, GUIStyle style)
		{
			bool previous = GUI.enabled;
			GUI.enabled = previous && enabled;
			try { return GUILayout.Button(text, style); }
			finally { GUI.enabled = previous; }
		}

		private static bool FixedButton(Rect rect, string text, bool enabled, GUIStyle style)
		{
			bool previous = GUI.enabled;
			GUI.enabled = previous && enabled;
			try { return GUI.Button(rect, text, style); }
			finally { GUI.enabled = previous; }
		}
	}
}
