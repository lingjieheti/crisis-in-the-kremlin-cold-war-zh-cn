using System;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using Backend.Gamedesign;
using Backend.Gamedesign.ModifsSystem.Modificators.GameModificators;
using Backend.Gamedesign.Utils;
using Backend.Managers;
using Backend.Mod;
using HarmonyLib;

[ModEntryPoint]
public static class ChinaStabilityZero
{
    const string Id = "local-china-stability-zero";
    static bool loaded;

    [ModEntryPoint]
    public static void Initialize()
    {
        if (loaded) return;
        var folder = Path.GetDirectoryName(typeof(ChinaStabilityZero).Assembly.Location);
        Assembly.LoadFrom(Path.Combine(folder, "0Harmony.dll"));
        Install();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Install()
    {
        var patch = new Harmony(Id);
        try
        {
            var entry = typeof(ChinaStabilityZero);
            patch.Patch(AccessTools.DeclaredMethod(typeof(CountryUtils), "GetChinaStabilityFactors", new[] { typeof(GameState) }),
                postfix: new HarmonyMethod(entry, "ZeroFactors"));
            patch.Patch(AccessTools.DeclaredMethod(typeof(Modificator106), "BuildStabilityFactorsText", new[] { typeof(GameState) }),
                postfix: new HarmonyMethod(entry, "Explain"));
            patch.Patch(AccessTools.DeclaredMethod(typeof(SaveLoadManager.SaveMeta), "FromGameState", new[] { typeof(GameState), typeof(string) }),
                postfix: new HarmonyMethod(entry, "KeepOptional"));
            loaded = true;
        }
        catch
        {
            patch.UnpatchAll(Id);
            throw;
        }
    }

    // The campaign GUID is shared with earlier autosaves. Only descendants carry this marker.
    static bool Applies(GameState state)
    {
        Guid origin;
        return state != null && state.modData != null && state.modData.ContainsKey(Id)
            && Guid.TryParseExact(ModStorage.Get(state, Id, "origin", ""), "D", out origin)
            && origin != Guid.Empty;
    }

    static void ZeroFactors(GameState __0, bool[] __result)
    {
        if (Applies(__0)) Array.Clear(__result, 0, __result.Length);
    }

    static void Explain(GameState __0, ref string __result)
    {
        if (Applies(__0))
            __result = "本存档的中国稳定度固定为 0，苏联改革和对华关系不再加分。\n稳定度低于 40 时，抗议将使领导层下台。";
    }

    // No new game content needs to be deserialized. Removing this mod restores vanilla scoring.
    static void KeepOptional(SaveLoadManager.SaveMeta __result)
    {
        if (__result != null && __result.modsRequired != null)
            __result.modsRequired.RemoveAll(item => item.id == Id);
    }
}
