using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BepInEx.Bootstrap;
using HarmonyLib;

namespace Kratyr.Taming
{
    internal static class MagicRiding
    {
        internal const string Id = "blacks7ar.MagicPlugin";

        internal static void Install(Harmony harmony)
        {
            if (!Chainloader.PluginInfos.TryGetValue(Id, out var plugin)) return;
            try
            {
                // Only detach MagicPlugin's riding callbacks. Keep other patches
                // on these shared methods, including ones from the same owner.
                int removed = 0;
                void Remove(Type type, string method, string callback)
                {
                    var original = AccessTools.DeclaredMethod(type, method);
                    var info = Harmony.GetPatchInfo(original);
                    if (info == null) return;
                    string patchClass = type == typeof(Player) ? "PlayerPatch" : "SaddlePatch";
                    foreach (var patch in info.Prefixes.Concat(info.Postfixes))
                    {
                        if (patch.owner != Id || patch.PatchMethod.Name != callback ||
                            patch.PatchMethod.DeclaringType.FullName != "MagicPlugin.Patches." + patchClass) continue;
                        harmony.Unpatch(original, patch.PatchMethod);
                        removed++;
                    }
                }
                Remove(typeof(Player), nameof(Player.SetControls), "SetControls_Prefix");
                Remove(typeof(Sadle), nameof(Sadle.ApplyControlls), "ApplyControls_Prefix");
                Remove(typeof(Sadle), "ResetControlls", "ResetControls_Postfix");
                Remove(typeof(Sadle), nameof(Sadle.GetHoverText), "GetHoverText_Postfix");
                if (removed != 4) Plugin.Log.LogWarning($"MagicPlugin riding callbacks found: {removed}/4. Check compatibility.");
                var update = AccessTools.DeclaredMethod(plugin.Instance.GetType(), "Update");
                harmony.Patch(update, transpiler: new HarmonyMethod(typeof(MagicRiding), nameof(WithoutRiding)));
                Plugin.Log.LogInfo($"MagicPlugin {plugin.Metadata.Version}: removed {removed} mount callbacks and disabled mounted input in Update.");
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning("Could not fully disable MagicPlugin riding: " + e.Message);
            }
        }

        // Update also processes unsummoning. Route only its saddle test through
        // the existing no-mount branch, keeping the stack and jump labels intact.
        internal static IEnumerable<CodeInstruction> WithoutRiding(IEnumerable<CodeInstruction> instructions)
        {
            var code = instructions.ToList();
            int match = -1;
            for (int i = 1; i < code.Count; i++)
            {
                if (code[i].opcode != OpCodes.Isinst || !Equals(code[i].operand, typeof(Sadle)) ||
                    !(code[i-1].operand is MethodInfo get) || get.DeclaringType != typeof(Player) ||
                    get.Name != nameof(Player.GetDoodadController)) continue;
                if (match >= 0) throw new InvalidOperationException("Ambiguous MagicPlugin saddle check.");
                match = i;
            }
            if (match < 0) throw new InvalidOperationException("Missing MagicPlugin saddle check.");
            code[match].opcode = OpCodes.Call;
            code[match].operand = typeof(MagicRiding).GetMethod(nameof(NoSaddle), BindingFlags.NonPublic | BindingFlags.Static);
            return code;
        }

        private static Sadle NoSaddle(object controller) => null;
    }
}
