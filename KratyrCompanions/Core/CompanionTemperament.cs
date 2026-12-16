namespace Kratyr.Companions
{
	internal static class CompanionTemperament
	{
		internal static bool CanEat(MonsterAI ai) => ai && ai.m_consumeItems != null && ai.m_consumeItems.Exists(item => item && item.m_itemData?.m_shared != null);

		// Called by the existing loaded-creature owner pass only when host settings enable the foundation.
		// A present field (including an unsupported future record) always wins over generation.
		internal static bool Initialize(ZDO data, Character character, Tameable tame, string prefab, bool inheritsTame, TemperamentProfiles profiles)
		{
			if (!data.IsOwner() || Construct.IsPrefab(data) || !GameAccess.Tamed(data) || data.m_uid == ZDOID.None || !character || character.IsDead()
				|| CompanionFading.Blocking(data)) return false;
			var existing = TemperamentStorage.Read(data);
			if (existing != null)
			{
				var status = TemperamentRecord.Decode(existing, out _);
				if (status != TemperamentDataStatus.Valid) Plugin.Log.LogWarning($"Preserving {status} temperament data on {data.m_uid}.");
				return true;
			}
			if (inheritsTame || character.GetComponent<Growup>()) return true;
			if (!tame) tame = character.GetComponent<Tameable>();
			if (Plugin.Settings.ExcludedPrefabs.Contains(TamedProgression.PrefabName(character.gameObject))
				|| !GameAccess.Eligible(tame)) return false;
			bool summon = GameAccess.IsSummon(tame, data) || GameAccess.SummonerId(data) != 0;
			if (summon && (!CompanionNetwork.TracksSummons || data.GetLong(CompanionState.SummonKey) != 1
				|| data.GetLong(CompanionState.AwaitingSlotKey) != 0 || GameAccess.SummonerId(data) == 0)) return false;
			var ai = character.GetBaseAI() as MonsterAI;
			if (!ai) return false;
			var capabilities = summon ? TemperamentCapabilities.Summoned : TemperamentCapabilities.None;
			if (CanEat(ai)) capabilities |= TemperamentCapabilities.Eats;
			if (ProviderCompatibility.UsesPassiveAnimalAi(ai)) capabilities |= TemperamentCapabilities.PassiveAI;
			var id = data.m_uid;
			var record = TemperamentProfiles.Generate(id.UserID, id.ID, profiles.Resolve(prefab, false, summon), capabilities);
			return TemperamentStorage.StoreIfMissing(data, record.Encode());
		}

		// Called at the verified native/Zephyrfit replacement spawn, before the adult's native tame hooks.
		internal static void CopyGrowth(Growup juvenile, Character adult)
		{
			if (!juvenile.m_inheritTame || !adult) return;
			var source = GameAccess.Data(juvenile);
			var target = GameAccess.Data(adult);
			if (source == null || !GameAccess.Tamed(source) || target == null || Construct.IsPrefab(target)) return;
			if (TamedProgression.ShadowEnabled) TamedProgression.FlushShadow(juvenile.GetComponent<Character>());
			Chronicle.Grow(source, target);
			TemperamentStorage.Inherit(source,target);
		}
	}
}
