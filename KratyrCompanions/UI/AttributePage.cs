using System;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static partial class CompanionMenu
	{
		private sealed class AttributeRow
		{
			internal string Name, Effect, Natural, Allocated, Total, Next, Percent, Hint;
			internal bool Active;
		}

		private static readonly Texture2D[] attributeArt = new Texture2D[CreatureTrainingRecord.AttributeCount];
		private static readonly bool[] artChecked = new bool[CreatureTrainingRecord.AttributeCount];
		// UI order is independent of the persisted IDs.
		private static readonly (CreatureAttribute Id, string Color, string Practice)[] catalog =
		{
			(CreatureAttribute.Vitality, "F1C6C2", "Maximum health. Train through combat and surviving hostile hits."),
			(CreatureAttribute.Strength, "F2DABC", "Melee damage. Train through close combat."),
			(CreatureAttribute.Agility, "BDE4E0", "Combat, travel and successful mounted jumps. Agility reduces jump stamina cost."),
			(CreatureAttribute.Fortitude, "D8DFEA", "Reduces physical damage and mounted drowning damage. Survive hostile physical hits."),
			(CreatureAttribute.Resilience, "E2D2F0", "Elemental damage reduction. Survive hostile elemental hits."),
			(CreatureAttribute.Endurance, "E2E6C3", "Improves swim acceleration, reduces mounted swim stamina cost and protects golem joints. Train through travel and controlled mounted swimming."),
			(CreatureAttribute.Discipline, "F0E6D0", "Command range. Task power boosts Work Detail damage and Pack Hunt follow-up damage where supported. Train through travel, meals, orders and calming."),
			(CreatureAttribute.Recovery, "C8E7D0", "Improves healing received, including Rest, Soul Link or golem fuel healing when available. Train by healing injuries and reviving."),
			(CreatureAttribute.Potency, "EBCDE5", "Rest healing. Recover from hostile injury with Rest."),
			(CreatureAttribute.Precision, "F0D4B6", "Ordinary projectile attacks in combat."),
			(CreatureAttribute.Focus, "CFD3EF", "Shortens creature ability cooldowns. Train by using abilities with cooldowns."),
			(CreatureAttribute.Ingenuity, "E4DBCD", "Faster Work Detail, assisted harvesting and golem tool strikes. Yield and player cooldowns stay unchanged. Train from verified tree damage."),
			(CreatureAttribute.Riding, "EDC88F", "Lowers swim stamina cost. Train by steering on land or swimming. Natural gains refund overlapping TP at the cap."),
		};

		private static Texture2D AttributeIcon(int index)
		{
			if (!artChecked[index])
			{
				artChecked[index] = true;
				try { attributeArt[index] = index==(int)CreatureAttribute.Riding ? SaddleArt() : LoadChronicleIcon("Attribute_" + AttributeNames[index]); }
				catch (Exception) { Plugin.Log.LogWarning("Attribute icon unavailable for " + AttributeNames[index]); }
			}
			return attributeArt[index];
		}

		private static string AttributeText(string key, string fallback)
		{
			string token = "$kc_attribute_" + key;
			string value = Localization.instance?.Localize(token);
			return string.IsNullOrEmpty(value) || value == token || value[0] == '[' ? fallback : value;
		}

		private static AttributeRow AttributeSnapshot((CreatureAttribute Id, string Color, string Practice) definition, ZDO data, CreatureTrainingRecord.Attribute ranks, int draft, bool active)
		{
			var settings = CreatureTraining.Settings;
			var id = definition.Id;
			int i = (int)id;
			string name = AttributeText(AttributeNames[i], AttributeNames[i]);
			string practice = AttributeText(AttributeNames[i] + "_practice", definition.Practice);
			bool riding=id==CreatureAttribute.Riding;
			float level = riding ? CreatureTraining.RidingLevel(ranks,draft) : CreatureTrainingRecord.Effective(ranks, settings.Overflow, settings.OverflowFactor, draft);
			bool capped = false;
			string reason = active ? CreatureTraining.Unavailable(data,id,ranks,draft,out capped) : "Training unavailable.";
			bool applicable = active && (riding ? CreatureTraining.RidingCandidate(data) && CreatureTraining.RidingSetting(6)!=0 : reason == null || capped);
			string effect = DescribeAttribute(id, data, ranks, draft);
			string shortEffect = effect.Split(new[] { "  ·  " }, StringSplitOptions.None)[0];
			if (id == CreatureAttribute.Discipline && !Construct.IsPrefab(data))
				shortEffect = $"Range {settings.Bonus(TrainingEffect.Range,ranks,draft):0.##%} · Task {settings.Bonus(TrainingEffect.TaskPower,ranks,draft):0.##%}";
			if (id == CreatureAttribute.Endurance && Construct.IsPrefab(data))
				shortEffect = $"Wear {(-settings.Bonus(TrainingEffect.Stamina,ranks,draft)):0.##%} · Swim accel. {settings.Bonus(TrainingEffect.SwimAcceleration,ranks,draft):0.##%}";
			if (id == CreatureAttribute.Agility && BondSpeedPatches.AttackAvailable && (Construct.IsPrefab(data) || BondSpeedPatches.MovementAvailable))
				shortEffect = $"Move {settings.Bonus(TrainingEffect.Movement,ranks,draft):0.##%} · Attack {settings.Bonus(TrainingEffect.AttackSpeed,ranks,draft):0.##%}";
			shortEffect = shortEffect.Replace("Joint wear reduction","Wear reduction").Replace("Swim acceleration","Swim accel.").Replace("Command range","Range");
			// At zero, retain the same effect label as a usable row. Saved ranks can be dormant.
			if (!applicable && level > 0f) shortEffect += " · inactive";
			string cap = id switch
			{
				CreatureAttribute.Fortitude or CreatureAttribute.Resilience => settings.Cap(TrainingEffect.Resilience).ToString("0.##%"),
				CreatureAttribute.Strength or CreatureAttribute.Precision => settings.Cap(TrainingEffect.Damage).ToString("0.##%"),
				CreatureAttribute.Potency or CreatureAttribute.Ingenuity => "25%",
				CreatureAttribute.Focus when data != null && SummonLifetime.View(data.m_uid).Managed => "15% cooldown · lifetime uncapped",
				CreatureAttribute.Focus => "15%",
				CreatureAttribute.Riding => CreatureTraining.RidingCap.ToString(),
				CreatureAttribute.Vitality => settings.Cap(TrainingEffect.Health).ToString("0.##%"),
				CreatureAttribute.Recovery => settings.Cap(TrainingEffect.Healing).ToString("0.##%"),
				CreatureAttribute.Agility => $"{settings.Cap(TrainingEffect.Movement):0.##%} move, {settings.Cap(TrainingEffect.AttackSpeed):0.##%} attack",
				CreatureAttribute.Endurance when Construct.IsPrefab(data) => $"{Math.Min(.95f,settings.Cap(TrainingEffect.Stamina)):0.##%} wear reduction",
				CreatureAttribute.Endurance => $"{settings.Cap(TrainingEffect.SwimAcceleration):0.##%} swim acceleration",
				_ => $"{settings.Cap(TrainingEffect.Range):0.##%} range"
			};
			if (id == CreatureAttribute.Focus && data != null && SummonLifetime.View(data.m_uid).Managed)
				practice = "Lifetime +0.2% per effective rank. Train by using and refilling time or starting ability cooldowns.";
			if (riding && CreatureTraining.RidingSetting(5)>0)
				practice += $" 1 Riding XP per {CreatureTraining.RidingSetting(5)} m.";
			int limit=riding ? CreatureTraining.RidingCap : settings.NaturalCap;
			float required = riding ? CreatureTraining.RidingCost(ranks.Natural) : settings.AttributeCurve.Required(ranks.Natural);
			string status = !settings.Natural || riding && CreatureTraining.RidingSetting(2)==0 ? "Off" : ranks.Natural >= limit ? "Max" : null;
			return new AttributeRow
			{
				Name = $"<color=#{definition.Color}>{name}</color>",
				Effect = shortEffect, Active = reason == null,
				Natural = $"{ranks.Natural}/{limit}",
				Allocated = (ranks.Allocated + draft).ToString(),
				Total = level.ToString("0.##"),
				Next = status ?? $"{ranks.XP:0.##}/{required:0.##}",
				Percent = status ?? $"{Math.Floor(1000d * Mathf.Clamp01(ranks.XP / required)) / 10d:0.#}%",
				Hint = $"{name} · {effect}\n{practice} · 1 TP per rank\n{ranks.Natural + ranks.Allocated + draft} ranks · {level:0.##} effective · Cap {cap}" + (reason == null ? "" : "\n" + reason)
			};
		}

		private static void DrawTrainingBar(Inspection detail)
		{
			if (detail.Training == null) return;
			var theme = creaturePageStyles[(int)detail.Kind];
			bool wallet = detail.EssenceBalance >= 0;
			string amount = detail.EssenceBalance.ToString("N0");
			float balanceWidth = Mathf.Max(62,attributeInk.CalcSize(new GUIContent(amount)).x+30);
			float actions = wallet ? balanceWidth + 284 : 174;
			bool narrow = (targeted ? window.width - 2*MenuPadding : MenuMetrics.BookWidth) < actions + labelStyle.CalcSize(new GUIContent(detail.Training)).x + 55;
			var bar = GUILayoutUtility.GetRect(0, narrow ? 60 : 32, SliderWidth);
			float y = bar.yMax - 29;
			BookText(new Rect(bar.x,bar.y,narrow ? bar.width : bar.width-actions,30),detail.Training,attributeEffectStyle);
			if (wallet)
			{
				int resource = detail.Construct ? 1 : 0;
				var balance = new Rect(bar.xMax-actions,y,balanceWidth,26);
				GUI.DrawTexture(new Rect(balance.x,y+3,20,20),CurrencyIcon(resource));
				string color = detail.Construct ? "C3ECFF" : "FFD1EB";
				BookText(new Rect(balance.x+21,y,balanceWidth-21,26),$"<color=#{color}>{amount}</color>",attributeInk);
				var train = new Rect(balance.xMax,y,104,26);
				bool ready = specialDraft != ConfirmReset && detail.InRange && detail.EssenceToSpend > 0 && !detail.EssencePending && trainingDraftTotal == 0
					&& trainingRequest == 0 && SoulEssence.CanTrain(GameAccess.Data(selected),detail.Actor);
				if (FixedButton(train,detail.EssencePending ? "Pending" : "Train with     ",ready,theme.Button))
					queuedAction = () => { editingEssence = !editingEssence; essenceAmount = "1"; };
				if (!detail.EssencePending) GUI.DrawTexture(new Rect(train.xMax-24,y+3,20,20),CurrencyIcon(resource));
				PlayerHint(new Rect(balance.x,y,balance.width+104,26),$"{currencyNames[resource]} · {detail.EssenceBalance:N0} available · 1 gives 1 training XP." +
					(ready ? "" : " Move closer, check your balance and finish pending changes."));
			}
			var star = new Rect(bar.xMax-174,y,174,26);
			const int option = CreatureTraining.UpgradeStar;
			bool valid = specialDraft != ConfirmReset && detail.StarPrice > 0 && CanSpendTraining(detail,detail.StarPrice);
			if (specialDraft == option)
			{
				if (FixedButton(new Rect(star.x,y,102,26),$"Spend {detail.StarPrice} TP",valid,theme.Selected)) queuedAction = () => SubmitTraining(option);
				if (FixedButton(new Rect(star.x+105,y,69,26),"Cancel",trainingRequest == 0,theme.Button)) queuedAction = () => specialDraft = CreatureTraining.AllocatePoints;
			}
			else if (FixedButton(star,detail.StarPrice > 0 ? $"Raise to {detail.CurrentLevel}★ · {detail.StarPrice} TP" : "Stars unavailable",valid,theme.Button))
				queuedAction = () => specialDraft = option;
			PlayerHint(star,detail.StarPrice <= 0 ? "At the star limit or ineligible for upgrades." :
				$"The owner must be nearby with {detail.StarPrice} TP and no pending changes.");
		}

		// Cache the projection while Unity repeats layout and repaint with the same input.
		private static (int Level, float XP, int Amount, float Base, float Scale, float Power) previewKey;
		private static string previewResult;

		private static void DrawTrainingPreview(Inspection detail, int limit)
		{
			var data = GameAccess.Data(selected);
			var record = data == null ? null : CreatureTraining.Read(data);
			bool valid = AbilityProgression.TryReadWhole(essenceAmount, out int give) && give > 0 && give <= limit && record != null;
			string result = limit > 0 ? $"Enter 1–{limit:N0} XP" : "No XP available";
			if (valid)
			{
				var curve = CreatureTraining.Settings.LevelCurve;
				var key = (record.Level,record.XP,give,curve.Base,curve.Scale,curve.Power);
				if (previewResult == null || previewKey != key)
				{
					var after = record.PreviewEssence(give,curve);
					previewResult = after.Level == CreatureTrainingRecord.SafetyLimit ? $"Lv. {after.Level} · Max" :
						$"After: Lv. {after.Level} · {after.XP:0.##}/{curve.Required(after.Level):0.##} XP";
					previewKey = key;
				}
				result = previewResult;
			}
			var line = GUILayoutUtility.GetRect(0,32,SliderWidth);
			float left = line.center.x - 121;
			var giveButton = new Rect(left,line.y+3,165,26);
			var cancel = new Rect(giveButton.xMax+5,giveButton.y,72,26);
			BookText(new Rect(line.x,line.y,left-line.x-5,line.height),result,attributeLabel,result);
			bool ready = valid && !detail.EssencePending && detail.InRange && trainingDraftTotal == 0
				&& trainingRequest == 0 && SoulEssence.CanTrain(data,detail.Actor);
			if (FixedButton(giveButton,"Give Training XP",ready,buttonStyle))
			{
				var id = data.m_uid;
				queuedAction = () => { editingEssence = false; SoulEssence.Use(id,give); nextDetailRefresh = 0; };
			}
			if (FixedButton(cancel,"Cancel",true,buttonStyle)) queuedAction = () => editingEssence = false;
		}

		private const int ConfirmReset = -5;
		private static int resetRevision;
		private static GUIStyle attributeInk, attributeLabel, attributeNumber;
		private static bool showAttributePercent;

		// Always reserve one footer below the scrolling table, even while confirming a purchase.
		private static void DrawAttributeFooter(Inspection detail)
		{
			const int cost = CreatureTrainingRecord.ResetCost;
			var theme = creaturePageStyles[(int)detail.Kind];
			var bar = GUILayoutUtility.GetRect(0,36,SliderWidth);
			float y = bar.y + 5;
			var cancel = new Rect(bar.xMax-76,y,76,26);
			var confirm = new Rect(cancel.x-152,y,148,26);
			var summary = new Rect(bar.x,y,confirm.x-bar.x-5,26);
			if (detail.PreviewPoints > 0)
			{
				BookText(summary,$"{detail.PreviewPoints} TP pending · {detail.Points-detail.PreviewPoints} TP remaining",attributeEffectStyle);
				if (FixedButton(confirm,$"Spend {detail.PreviewPoints} TP",trainingRequest == 0 && detail.InRange && !detail.EssencePending,theme.Selected))
					queuedAction = ConfirmTrainingDraft;
				if (FixedButton(cancel,"Cancel",trainingRequest == 0,theme.Button))
					queuedAction = () => { ClearTrainingDraft(); nextDetailRefresh = 0; };
				return;
			}

			int currency = detail.Construct ? 1 : 0;
			string price = $"{cost} {currencyNames[currency]}";
			string blocked = !detail.Allocate ? "Only the registered owner can reset an eligible companion."
				: !detail.InRange ? "Move closer to reset allocations."
				: detail.Refund == 0 ? "No attribute TP to return."
				: detail.Refund > CreatureTrainingRecord.SafetyLimit - detail.Points ? "Not enough room to return all TP."
				: detail.EssenceBalance < 0 ? "Training wallet unavailable."
				: detail.EssenceBalance < cost ? $"Requires {price}."
				: detail.EssencePending || trainingRequest != 0 || trainingDraftTotal != 0 || editingEssence
					|| specialDraft == CreatureTraining.UpgradeStar ? "Finish the current transaction first." : null;
			if (specialDraft == ConfirmReset)
			{
				if (resetRevision != detail.TrainingRevision) blocked = "Training changed. Cancel and review the new values.";
				BookText(summary,blocked ?? $"Spend {price} to return {detail.Refund} TP?",attributeEffectStyle);
				if (FixedButton(confirm,"Confirm reset",blocked == null,theme.Selected))
				{
					var id = GameAccess.Data(selected)?.m_uid ?? ZDOID.None;
					int revision = resetRevision;
					queuedAction = () => { ClearTrainingDraft(); SoulEssence.RequestReset(id,revision); nextDetailRefresh = 0; };
				}
				if (FixedButton(cancel,"Cancel",true,theme.Button)) queuedAction = ClearTrainingDraft;
				return;
			}
			var reset = new Rect(confirm.x,y,bar.xMax-confirm.x,26);
			if (FixedButton(reset,$"Reset allocations · {cost}      ",blocked == null,theme.Button))
				queuedAction = () => { specialDraft = ConfirmReset; resetRevision = detail.TrainingRevision; };
			GUI.DrawTexture(new Rect(reset.xMax-31,y+3,20,20),CurrencyIcon(currency));
			PlayerHint(reset,blocked ?? $"Return {detail.Refund} allocated TP for {price}. Natural ranks, XP and stars stay unchanged.");
			if (detail.Refund > 0) BookText(summary,$"{detail.Refund} TP allocated",attributeEffectStyle);
		}

		private static void DrawAttributes(Inspection detail)
		{
			var theme = creaturePageStyles[(int)detail.Kind];
			for (int line = -1; line < catalog.Length; line++)
			{
				bool heading = line < 0;
				int i = heading ? -1 : (int)catalog[line].Id;
				var row = heading ? null : detail.Rows[i];
				if (!heading && row == null) continue;
				Rect area = GUILayoutUtility.GetRect(630,heading ? 29 : 36,SliderWidth);
				float x = area.x;
				Rect Cell(float width)
				{
					var rect = new Rect(x,area.y,width,area.height);
					x += width;
					return rect;
				}
				if (heading || line % 2 == 0)
				{
					Color tint = theme.Base;
					tint.a = heading ? .55f : .23f;
					CompanionPalette.Fill(area,tint);
				}
				var name = Cell(130);
				var effect = Cell(area.width-130-76-110-54-142);
				var natural = Cell(76);
				var allocation = Cell(110);
				var total = Cell(54);
				var next = Cell(142);
				if (heading)
				{
					BookText(name,"Attribute",attributeLabel);
					BookText(effect,"Effect",attributeLabel);
					BookText(natural,"Natural",attributeNumber);
					BookText(allocation,"Allocated",attributeNumber);
					BookText(total,"Total",attributeNumber);
					if (GUI.Button(next,showAttributePercent ? "Next XP %" : "Next XP",attributeNumber))
						showAttributePercent = !showAttributePercent;
					PlayerHint(next,showAttributePercent ? "Click to show current and required XP." : "Click to show progress as a percentage.");
					if (next.Contains(Event.current.mousePosition))
						CompanionPalette.Fill(new Rect(next.xMax-86,next.yMax-2,82,1),theme.Accent);
					continue;
				}
				var icon = AttributeIcon(i);
				var slot = new Rect(name.x+2,name.y+4,28,28);
				if (icon) GUI.DrawTexture(slot,icon);
				else BookText(slot,"•",attributeLabel);
				name.xMin += 32;
				BookText(name,row.Name,attributeInk);
				BookText(effect,row.Effect,attributeLabel);
				BookText(natural,row.Natural,attributeNumber);
				BookText(total,row.Total,attributeNumber);
				BookText(next,showAttributePercent ? row.Percent : row.Next,attributeNumber);
				PlayerHint(area,row.Hint);
				PlayerHint(next,showAttributePercent ? row.Next : row.Percent);
				var plus = new Rect(allocation.xMax-26,area.center.y-theme.Choice.fixedHeight/2,26,theme.Choice.fixedHeight);
				var minus = new Rect(plus.x-28,plus.y,26,plus.height);
				allocation.xMax = minus.x;
				BookText(allocation,row.Allocated,attributeNumber);
				bool add = !detail.EssencePending && row.Active && detail.Allocate && detail.InRange && trainingRequest == 0
					&& specialDraft == CreatureTraining.AllocatePoints && trainingDraftTotal < detail.Points
					&& detail.Allocated[i] + trainingDraft[i] < CreatureTrainingRecord.SafetyLimit;
				if (FixedButton(minus,"−",trainingRequest == 0 && trainingDraft[i] > 0,theme.Choice))
					queuedAction = () => AdjustTrainingDraft(i,-1);
				if (FixedButton(plus,"+",add,theme.Choice)) queuedAction = () => AdjustTrainingDraft(i,1);
				if (!add) PlayerHint(plus,!row.Active ? row.Hint : !detail.Allocate ? "Requires an eligible companion and its owner." :
					!detail.InRange ? "Move closer to allocate TP." : trainingDraftTotal >= detail.Points ? "Requires 1 available TP." : "At limit or another request is pending.");
			}
		}
	}
}
