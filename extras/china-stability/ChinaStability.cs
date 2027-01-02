using System;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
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
    const string GameSha = "4c4733e37a3a54557171c863190c1fe358f326aacb7b5a0a321567c48f7cddb4";
    static bool loaded;
    static bool allGames;

    [ModEntryPoint]
    public static void Initialize()
    {
        if (loaded) return;
        using (var sha = SHA256.Create())
        using (var game = File.OpenRead(typeof(GameState).Assembly.Location))
        {
            var digest = BitConverter.ToString(sha.ComputeHash(game)).Replace("-", "");
            if (!GameSha.Equals(digest, StringComparison.OrdinalIgnoreCase))
            {
                UnityEngine.Debug.LogWarning(Id + ": unsupported game build, skipping patches. SHA-256 " + digest);
                return;
            }
        }
        var folder = Path.GetDirectoryName(typeof(ChinaStabilityZero).Assembly.Location);
        allGames = ReadScope(Path.Combine(folder, "scope.txt"));
        Assembly.LoadFrom(Path.Combine(folder, "0Harmony.dll"));
        Install();
        UnityEngine.Debug.Log(Id + ": scope=" + (allGames ? "all" : "marked"));
    }

    // Only an explicit "all" broadens the scope of a 1.0 installation.
    static bool ReadScope(string path)
    {
        try
        {
            var scope = File.ReadAllText(path).Trim();
            if (scope.Equals("all", StringComparison.OrdinalIgnoreCase)) return true;
            if (scope.Equals("marked", StringComparison.OrdinalIgnoreCase)) return false;
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        UnityEngine.Debug.LogWarning(Id + ": invalid or unavailable scope.txt, using marked saves only.");
        return false;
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
        if (state == null) return false;
        if (allGames) return true;
        Guid origin;
        System.Collections.Generic.Dictionary<string, string> data;
        string value;
        return state.modData != null && state.modData.TryGetValue(Id, out data) && data != null
            && data.TryGetValue("origin", out value) && Guid.TryParseExact(value, "D", out origin)
            && origin != Guid.Empty;
    }

    static void ZeroFactors(GameState __0, bool[] __result)
    {
        if (Applies(__0)) Array.Clear(__result, 0, __result.Length);
    }

    static void Explain(GameState __0, ref string __result)
    {
        if (Applies(__0))
            __result = (allGames ? "所有战役" : "本存档") +
                "的中国稳定度固定为 0，苏联改革和对华关系不再加分。\n稳定度低于 40 时，抗议将使领导层下台。";
    }

    // No new game content needs to be deserialized. Removing this mod restores vanilla scoring.
    static void KeepOptional(SaveLoadManager.SaveMeta __result)
    {
        if (__result != null && __result.modsRequired != null)
            __result.modsRequired.RemoveAll(item => item.id == Id);
    }
}
