using System;
using System.Collections.Generic;
using UnityEngine;
using Item = ItemDrop.ItemData;

namespace Kratyr.Companions
{
	internal static class FormPaint
	{
		private const string Key = "KC.Form.Paint";
		internal static int Read(Item item) => item != null && item.m_customData.TryGetValue(Key,out string value)
			&& int.TryParse(value,out int paint) && BenchRecipe.Dye(paint) != null ? paint : 0;

		internal static void Set(Item item, int paint)
		{
			if (paint == 0) item.m_customData.Remove(Key);
			else item.m_customData[Key] = paint.ToString();
		}

		internal static string Name(int paint) => paint switch { 1 => "Red", 2 => "Blue", 3 => "Yellow", _ => BenchRecipe.FinishIndex(paint) >= 0 ? ConstructMaterial.All[paint-4].Name : "Natural" };
	}

	internal static partial class ConstructWorkbench
	{
		private static int selectedPaint;
		private static bool paintOpen;

		private static void PaintRow(int selected, Action<int> choose)
		{
			if (Button((paintOpen ? "- " : "+ ") + "Finish · " + FormPaint.Name(selected) + " · Cosmetic",true))
				pending = () => paintOpen = !paintOpen;
			if (!paintOpen) return;
			GUILayout.Label("Dye keeps the original sheen. A material finish uses one piece and changes both color and sheen.", label);
			using (new GUILayout.HorizontalScope())
			{
				for (int i=0; i<=3; ++i)
				{
					int option=i;
					string caption = FormPaint.Name(i);
					if (i != 0) caption += " · 1 " + (i == 2 ? "Blueberry" : BenchRecipe.Dye(i));
					if (Button((selected == i ? "> " : "") + caption,selected != i))
						pending = () => choose(option);
				}
			}
			int index=0;
			while (index < ConstructMaterial.All.Length)
			{
				using (new GUILayout.HorizontalScope())
				{
					for (int col=0;col<5 && index < ConstructMaterial.All.Length; index++)
					{
						int option = index+4;
						if (BenchRecipe.FinishIndex(option) < 0) continue;
						if (Button((selected == option ? "> " : "") + FormPaint.Name(option), selected != option))
							pending = () => choose(option);
						col++;
					}
				}
			}
		}

		private static void ModifyVariant(Inventory pack, Item item, KitDraft kit, Item form)
		{
			var current = ConstructAssembly.FrameShape(form);
			if (current == null || current.VariantGroup == 0) return;
			GUILayout.Label("Change Form variant · Free", heading);
			foreach (var target in ConstructChassis.All)
			{
				if (target.LegacyRandom || !current.CanSwitchTo(target)) continue;
				if (!Button($"Switch to {target.RecipeName} · {target.BaseStats}", !ConstructStorage.Opening && ConstructContent.Registered(target))) continue;
				var selection = new KitSelection(SourceOf(pack,item),item);
				pending = () => status = selection.Shared ? ConstructStorage.QueueWrite(Commit) : Commit(null);

				string Commit(Inventory storage)
				{
					var player = Player.m_localPlayer;
					if (page != Page.Repair || item != serviceItem || draft != kit || kit?.Edited == true
						|| Block(player,bench) != null || player.GetInventory() != pack || !ConstructContent.Registered(target))
						return "Select the component again.";
					var live = selection.Resolve(pack,storage,out var source);
					if (live == null || live.m_stack != 1) return "Selection changed. Select the component again.";
					if (kit == null)
					{
						if (ConstructAssembly.FrameShape(live) != current) return "Select the Form again.";
						live.m_customData[ConstructAssembly.ChassisTypeKey] = target.Id.ToString();
					}
					else
					{
						if (kit.Kit.Resolve(pack,storage,out _) != live || !ConstructAssembly.TryKit(live,out var materials)
							|| materials.Chassis != current) return "Select the kit again.";
						var copy = form.Clone();
						copy.m_customData = new Dictionary<string,string>(form.m_customData);
						copy.m_customData[ConstructAssembly.ChassisTypeKey] = target.Id.ToString();
						var snapshot = GolemComponentSnapshot.Capture(copy);
						live.m_customData[ConstructMaterials.SavedKey] = materials.WithVariant(target).Code;
						live.m_customData[GolemComponentSnapshot.Key(ConstructPart.Chassis)] = snapshot;
					}
					ConstructStorage.Changed(source,true,false);
					SelectService(null);
					return target.RecipeName + " Form selected.";
				}
			}
		}

		private static void ModifyPaint(Inventory pack, Item item, KitDraft kit)
		{
			var form = kit == null ? item : kit.Parts[(int)ConstructPart.Chassis];
			if (form == null) return;
			if (kit?.Edited == true) { GUILayout.Label("Confirm component changes before changing the Form.",label); return; }
			ModifyVariant(pack,item,kit,form);
			int original = FormPaint.Read(form);
			PaintRow(selectedPaint, value => selectedPaint = value);
			if (selectedPaint == original) return;
			int paint = selectedPaint;
			var costs = new Dictionary<string,int>();
			if (paint != 0) costs.Add(BenchRecipe.Dye(paint),1);
			if (!Button(paint == 0 ? "Restore natural finish · Free" : "Apply " + FormPaint.Name(paint) + " paint",
				!ConstructStorage.Opening && CanCraft(pack,costs))) return;
			var selection = new KitSelection(SourceOf(pack,item),item);
			QueueCraft(costs,() =>
			{
				status = selection.Shared ? ConstructStorage.QueueWrite(Commit) : Commit(null);
			});

			string Commit(Inventory storage)
			{
				var player = Player.m_localPlayer;
				if (page != Page.Repair || item != serviceItem || draft != kit || kit?.Edited == true
					|| Block(player,bench) != null || player.GetInventory() != pack) return "Select the component again.";
				var live = selection.Resolve(pack,storage,out var source);
				if (live == null) return "Selection changed. Select the component again.";
				string snapshot = null;
				if (kit != null)
				{
					if (kit.Kit.Resolve(pack,storage,out _) != live) return "Select the kit again.";
					var copy = form.Clone();
					copy.m_customData = new Dictionary<string,string>(form.m_customData);
					FormPaint.Set(copy,paint);
					snapshot = GolemComponentSnapshot.Capture(copy);
				}
				if (!ConstructAssembly.PayKitRepairs(player,costs)) return "Missing dye ingredient.";
				if (kit == null) FormPaint.Set(live,paint);
				else live.m_customData[GolemComponentSnapshot.Key(ConstructPart.Chassis)] = snapshot;
				ConstructStorage.Changed(source,true,false);
				SelectService(null);
				return paint == 0 ? "Natural finish restored." : FormPaint.Name(paint) + " paint applied.";
			}
		}
	}
}
