using UnityEngine;

namespace Kratyr.Companions
{
	internal sealed partial class Construct
	{
		private const string PurifyRpc = "KC_PurifyNearby";
		private float nextCleanseCheck, nextCleanseRoll;
		private bool cleansePending;

		internal static bool IsCleanseable(StatusEffect effect)
		{
			if (!effect) return false;
			if (effect is SE_Poison or SE_Burning or SE_Frost or SE_Smoke or SE_Puke or SE_Wet) return true;
			int hash = effect.NameHash();
			return hash == SEMan.s_statusEffectTared || hash == SEMan.s_statusEffectLightning ||
				hash == SEMan.s_statusEffectSpirit || hash == SEMan.s_statusEffectCold || hash == SEMan.s_statusEffectFreezing;
		}

		private static void Cleanse(Character target)
		{
			var manager = target.GetSEMan();
			var effects = manager.GetStatusEffects();
			for (int i = effects.Count - 1; i >= 0; i--)
				if (IsCleanseable(effects[i])) manager.RemoveStatusEffect(effects[i], true);
		}

		internal void OnAfflicted()
		{
			if (!Valid(Data) || !Data.IsOwner() || Body.IsDead()) return;
			int slot = ActiveSlot(ModuleKind.Purification);
			if (slot < 0) return;
			// Wait for the damage caller to finish initializing the new effect before removing it.
			if (Random.value < Value(ModuleKind.Purification,slot) / 100f) cleansePending = true;
			if (nextCleanseRoll == 0f) nextCleanseRoll = Time.time + 5f;
		}

		internal void TickPurification()
		{
			float now = Time.time;
			if (!cleansePending && now < nextCleanseCheck) return;
			nextCleanseCheck = now + .25f;
			bool cast = cleansePending;
			cleansePending = false;
			if (!Valid(Data) || !Data.IsOwner() || Body.IsDead()) { nextCleanseRoll = 0f; return; }
			int slot = ActiveSlot(ModuleKind.Purification);
			if (slot < 0 || !Body.GetSEMan().GetStatusEffects().Exists(IsCleanseable)) { nextCleanseRoll = 0f; return; }
			if (!cast)
			{
				if (nextCleanseRoll == 0f) nextCleanseRoll = now + 5f;
				if (now < nextCleanseRoll) return;
				nextCleanseRoll = now + 5f;
				if (Random.value >= Value(ModuleKind.Purification,slot) / 100f) return;
			}
			nextCleanseRoll = 0f;
			Cleanse(Body);
			int radius = ModuleRules.PurificationRadius(Mathf.Clamp(Data.GetInt(ConstructModules.ItemTier + slot,1),1,5));
			foreach (var player in Player.GetAllPlayers())
			{
				if (!player || player.IsDead() || (player.transform.position-transform.position).sqrMagnitude > radius*radius) continue;
				if (player == Player.m_localPlayer) Cleanse(player);
				else if (GameAccess.Data(player) is ZDO peer && peer.GetOwner() != 0L)
					view.InvokeRPC(peer.GetOwner(),PurifyRpc);
			}
		}

		private void ReceivePurification(long sender)
		{
			var player = Player.m_localPlayer;
			if (!player || player.IsDead() || !Valid(Data) || Data.GetOwner()!=sender) return;
			int slot = ActiveSlot(ModuleKind.Purification);
			if (slot < 0) return;
			int radius = ModuleRules.PurificationRadius(Mathf.Clamp(Data.GetInt(ConstructModules.ItemTier + slot,1),1,5));
			if ((player.transform.position-transform.position).sqrMagnitude <= radius*radius) Cleanse(player);
		}
	}
}
