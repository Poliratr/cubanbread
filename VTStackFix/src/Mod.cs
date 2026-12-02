using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Colossal.IO.AssetDatabase;
using Colossal.IO.AssetDatabase.VirtualTexturing;
using Colossal.Logging;
using Game;
using Game.Modding;
using HarmonyLib;

namespace VTStackFix
{
    // VT Stack Fix. Game bug: VTSurfaceDataHandler.AddToSystem reads
    //   m_FooterData.compressedTileOffsetPerStack[vtAtlassingInfo.stackGlobalIndex]
    // but that list holds one entry per stack OF THE SURFACE FILE (same order as GetStackData(i)),
    // so the right index is stackConfigIndex. Once the game opens an extra (overflow) stack the
    // global number runs past the list end -> ArgumentOutOfRangeException -> the surface never loads.
    // This mod swaps that ONE index load for stackConfigIndex. Nothing else is changed.
    public class Mod : IMod
    {
        private const string HarmonyId = "cubanbread.vtstackfix";

        public void OnLoad(UpdateSystem updateSystem)
        {
            try
            {
                Install();
            }
            catch (Exception e)
            {
                Log.Error("OnLoad failed, fix NOT active: " + e);
            }
        }

        public void OnDispose()
        {
            try
            {
                Uninstall();
            }
            catch (Exception e)
            {
                Log.Error("uninstall failed: " + e);
            }
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Install()
        {
            MethodInfo target = AccessTools.Method(typeof(VTSurfaceDataHandler), "AddToSystem");
            if (target == null)
            {
                Log.Error("VTSurfaceDataHandler.AddToSystem not found - game changed, fix NOT active.");
                return;
            }
            var harmony = new Harmony(HarmonyId);
            harmony.Patch(target, transpiler: new HarmonyMethod(typeof(Mod), nameof(Transpiler)));
            Log.Info(Fixer.Replaced == 1
                ? "fix ACTIVE: footer index stackGlobalIndex -> stackConfigIndex in VTSurfaceDataHandler.AddToSystem."
                : "fix NOT active: expected 1 footer index site, found " + Fixer.Replaced + " (game changed); method left as it was.");
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void Uninstall()
        {
            new Harmony(HarmonyId).UnpatchAll(HarmonyId);
        }

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            return Fixer.Rewrite(new List<CodeInstruction>(instructions), original);
        }
    }

    internal static class Fixer
    {
        public static int Replaced;

        public static List<CodeInstruction> Rewrite(List<CodeInstruction> code, MethodBase original)
        {
            Replaced = 0;
            FieldInfo footerList = AccessTools.Field(AccessTools.Inner(typeof(VTSurfaceDataHandler), "FooterData"), "compressedTileOffsetPerStack");
            FieldInfo globalIndex = AccessTools.Field(typeof(VTAtlassingInfo), "stackGlobalIndex");
            int configArg = ArgIndex(original, "stackConfigIndex");
            if (footerList == null || globalIndex == null || configArg < 0)
            {
                Log.Error("fix NOT active: footer field " + (footerList != null) + ", stackGlobalIndex field " + (globalIndex != null) + ", stackConfigIndex arg " + configArg);
                return code;
            }
            var hits = new List<int>();
            for (int i = 0; i < code.Count; i++)
            {
                if (!code[i].LoadsField(footerList))
                {
                    continue;
                }
                // the index load is the first ldfld stackGlobalIndex after the list load, before its get_Item call
                for (int j = i + 1; j < code.Count && j <= i + 6; j++)
                {
                    if (code[j].LoadsField(globalIndex))
                    {
                        hits.Add(j);
                        break;
                    }
                    if (code[j].opcode == OpCodes.Callvirt || code[j].opcode == OpCodes.Call)
                    {
                        break;
                    }
                }
            }
            if (hits.Count != 1)
            {
                Replaced = hits.Count;
                return code;
            }
            int k = hits[0];
            // ldarg vtAtlassingInfo stays on the stack -> pop it, then load stackConfigIndex instead.
            var pop = new CodeInstruction(OpCodes.Pop);
            pop.labels.AddRange(code[k].labels);
            pop.blocks.AddRange(code[k].blocks);
            code[k] = pop;
            code.Insert(k + 1, new CodeInstruction(OpCodes.Ldarg_S, (byte)configArg));
            Replaced = 1;
            return code;
        }

        // IL argument number (instance method: 'this' = 0).
        private static int ArgIndex(MethodBase m, string name)
        {
            ParameterInfo[] ps = m.GetParameters();
            for (int i = 0; i < ps.Length; i++)
            {
                if (ps[i].Name == name)
                {
                    return i + (m.IsStatic ? 0 : 1);
                }
            }
            return -1;
        }
    }

    internal static class Log
    {
        private const string Prefix = "[VTStackFix] ";
        private static ILog s_Own;

        private static ILog Own => s_Own ?? (s_Own = LogManager.GetLogger("VTStackFix"));

        public static void Info(string message)
        {
            try { Own.Info(Prefix + message); LogManager.Default.Info(Prefix + message); } catch (Exception) { }
        }

        public static void Error(string message)
        {
            try { Own.Error(Prefix + message); LogManager.Default.Error(Prefix + message); } catch (Exception) { }
        }
    }
}
