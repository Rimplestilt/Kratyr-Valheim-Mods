using System;

namespace Kratyr.Companions
{
	internal static class CompanionBond
	{
		internal const int Capacity = 8;
		internal static Action<ZDO, long> ReachedMaximum;
		private static readonly int[] Players = Keys("Player"), Values = Keys("Value"), Updated = Keys("Updated");
		private static readonly int CombatKey = "KratyrCompanions.BondCombat".GetStableHashCode();

		private static int[] Keys(string field)
		{
			var keys = new int[Capacity];
			for (int i = 0; i < keys.Length; i++) keys[i] = ("KratyrCompanions.Bond." + field + "." + i).GetStableHashCode();
			return keys;
		}

		internal static bool IsPartner(CompanionState state, long player)
			=> player != 0 && state.Owner != 0 && (player == state.Owner || player == state.Borrower);

		internal static float Value(ZDO data, long player)
		{
			if (player == 0) return 0f;
			for (int i = 0; i < Capacity; i++)
				if (data.GetLong(Players[i], 0L) == player)
					return Effective(data, i, Loyalty.Now) * Loyalty.RememberedBond(data);
			return 0f;
		}

		private static float Effective(ZDO data, int slot, long now)
		{
			float saved = data.GetFloat(Values[slot], 0f);
			long last = data.GetLong(Updated[slot], now);
			var clock = EnvMan.instance;
			if (!clock || clock.m_dayLengthSec <= 0 || !TamedStatRules.Finite(saved))
				return TamedStatRules.Finite(saved) ? Math.Max(0f, Math.Min(100f, saved)) : 0f;
			var (grace, loss) = TamedProgression.BondDecay;
			return TamedStatRules.BondAfterAbsence(saved, (double)(now - last) / clock.m_dayLengthSec, grace, loss);
		}

		internal static bool SetOwnerBond(ZDO data,int amount)
        {
            long owner=data.GetLong(CompanionState.OwnerKey,0L);
            if(owner==0 || amount<0 || amount>100)return false;
            int empty=-1;
            for(int i=0;i<Capacity;i++){
                long partner=data.GetLong(Players[i],0L);
                if(partner==0)empty=i;
                if(partner!=owner)continue;
                empty=i;
                break;
            }
            if(empty<0)return false;
            data.Set(Players[empty],owner);data.Set(Values[empty],(float)amount);data.Set(Updated[empty],Loyalty.Now);
            return true;
        }

        internal static bool Gain(ZDO data, CompanionState state, long player, float amount, long now)
		{
			if (!IsPartner(state, player) || !(amount > 0f)) return false;
			int slot = -1;
			long oldest = long.MaxValue;
			for (int i = 0; i < Capacity; i++)
			{
				long remembered = data.GetLong(Players[i], 0L);
				if (remembered == player)
				{
					float saved = data.GetFloat(Values[i], 0f);
					float previous = Effective(data, i, now);
					float value = Math.Min(100f, previous + amount);
					if (saved != value) data.Set(Values[i], value);
					if (saved != value || now - data.GetLong(Updated[i], 0L) >= 60L) data.Set(Updated[i], now);
					if (previous < 100f && value >= 100f) ReachedMaximum?.Invoke(data, player);
					return true;
				}
				if (remembered == 0)
				{
					slot = i;
					oldest = long.MinValue;
				}
				else if (!IsPartner(state, remembered))
				{
					long last = data.GetLong(Updated[i], 0L);
					if (last < oldest) { slot = i; oldest = last; }
				}
			}
			if (slot < 0) return false;
			data.Set(Values[slot], Math.Min(100f, amount));
			data.Set(Updated[slot], now);
			data.Set(Players[slot], player);
			if (amount >= 100f) ReachedMaximum?.Invoke(data, player);
			return true;
		}

		internal static void Hurt(ZDO data, long player, float lostFraction, long now)
		{
			if (player == 0L) return;
			for (int i = 0; i < Capacity; i++)
			{
				if (data.GetLong(Players[i], 0L) != player) continue;
				float current = Effective(data, i, now);
				if (current <= 0f) return;
				// Keep the last positive contact time. Hitting a creature cannot reset its neglect timer.
				float saved = data.GetFloat(Values[i], 0f);
				data.Set(Values[i], Math.Max(0f, saved - (3f + 20f * Math.Min(1f, lostFraction))));
				return;
			}
		}

		internal static void Combat(ZDO data, CompanionState state, long player, long now, float gainMultiplier = 1f)
		{
			long last = data.GetLong(CombatKey, 0L);
			if (now > 0L && (last <= 0L || now - last >= 30L) && Gain(data, state, player, 0.25f * gainMultiplier, now))
				data.Set(CombatKey, now);
		}

		internal static void Copy(ZDO from, ZDO to)
		{
			for (int i = 0; i < Capacity; i++)
			{
				long player = from.GetLong(Players[i], 0L);
				if (player == 0L) continue;
				to.Set(Values[i], from.GetFloat(Values[i], 0f));
				to.Set(Updated[i], from.GetLong(Updated[i], 0L));
				to.Set(Players[i], player);
			}
			to.Set(CombatKey, from.GetLong(CombatKey, 0L));
		}

		internal static void RepairClock(ZDO data, long now)
		{
			for (int i = 0; i < Capacity; i++)
				if (data.GetLong(Players[i], 0L) != 0L && data.GetLong(Updated[i], 0L) > now) data.Set(Updated[i], now);
			if (data.GetLong(CombatKey, 0L) > now) data.Set(CombatKey, now);
		}

		internal static void Retain(ZDO data, float fraction)
		{
			if (fraction <= 0f) { Clear(data); return; }
			long now = Loyalty.Now;
			for (int i = 0; i < Capacity; i++)
			{
				if (data.GetLong(Players[i], 0L) == 0L) continue;
				data.Set(Values[i], Effective(data, i, now) * fraction);
				data.Set(Updated[i], now);
			}
		}

		internal static void Clear(ZDO data)
		{
			for (int i = 0; i < Capacity; i++)
				if (data.GetLong(Players[i], 0L) != 0) data.Set(Players[i], 0L);
			data.Set(CombatKey, 0L);
		}
	}
}
