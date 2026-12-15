using System;
using System.Linq.Expressions;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class CreaturePageSex
	{
		private static Func<Component, object> read;
		private static Func<Component, int> mode;
		internal static void Probe()
		{
			if (!Chainloader.PluginInfos.TryGetValue(ProviderCompatibility.Zephyrfit, out var provider) || provider.Instance == null) return;
			try
			{
				var type = provider.Instance.GetType().Assembly.GetType("Zephyrfit.Taming.AnimalSexState", true);
				var getter = AccessTools.DeclaredMethod(type, "Read", new[] { typeof(Component) });
				var modeGetter = AccessTools.DeclaredMethod(type, "Mode", new[] { typeof(Component) });
				if (getter?.IsStatic != true || !getter.ReturnType.IsEnum || modeGetter?.IsStatic != true || !modeGetter.ReturnType.IsEnum) return;
				var component = Expression.Parameter(typeof(Component));
				read = Expression.Lambda<Func<Component, object>>(Expression.Convert(Expression.Call(getter, component), typeof(object)), component).Compile();
				mode = Expression.Lambda<Func<Component, int>>(Expression.Convert(Expression.Call(modeGetter, component), typeof(int)), component).Compile();
			}
			catch (Exception ex) { Plugin.Log.LogInfo("Creature Page sex display unavailable. " + ex.Message); }
		}
		internal static string Read(Character creature)
		{
			if (KratyrTamingIntegration.SexReader != null) return KratyrTamingIntegration.SexReader(creature);
			if (mode == null || mode(creature) == 0) return null;
			var value = read(creature).ToString();
			return value == "Male" || value == "Female" || value == "Hermaphrodite" ? value : null;
		}
	}
}
