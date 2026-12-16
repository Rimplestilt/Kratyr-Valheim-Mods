using System;
using UnityEngine;

namespace Kratyr.Companions
{
	internal static class EmbeddedPng
	{
		// Resolve Unity's image module at runtime for the net48 plugin.
		private static readonly System.Reflection.MethodInfo decoder =
			Type.GetType("UnityEngine.ImageConversion, UnityEngine.ImageConversionModule")?.GetMethod("LoadImage",
				new[] { typeof(Texture2D), typeof(byte[]), typeof(bool) });
		internal static bool Load(Texture2D texture, byte[] bytes) =>
			decoder?.Invoke(null,new object[] { texture, bytes, true }) is true;
	}
}
