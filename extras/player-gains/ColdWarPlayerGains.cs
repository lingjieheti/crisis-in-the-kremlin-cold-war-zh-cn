using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using Backend.Gamedesign;
using Backend.Gamedesign.Utils;
using Backend.Managers;
using Backend.Mod;
using Frontend.CharacterCreation;
using Frontend.NewGame;
using HarmonyLib;

[ModEntryPoint]
public static class ColdWarPlayerGainsEntry
{
    private const string SupportedProgram = "72272A0CCCD9A9814D69A8CA32744C0B9F80AB366831C5DB45E16CC2730B3305";

    [ModEntryPoint]
    public static void Initialize()
    {
        using (var hash = SHA256.Create())
        using (var original = File.OpenRead(typeof(GameState).Assembly.Location))
        {
            var digest = BitConverter.ToString(hash.ComputeHash(original)).Replace("-", "");
            if (digest != SupportedProgram)
            {
                UnityEngine.Debug.LogWarning("Cold War player gain multiplier: unsupported game build.");
                return;
            }
        }
        var directory = Path.GetDirectoryName(typeof(ColdWarPlayerGainsEntry).Assembly.Location);
        Assembly.LoadFrom(Path.Combine(directory, "0Harmony.dll"));
        ColdWarPlayerGains.Install();
    }
}

internal static class ColdWarPlayerGains
{
    private const string ModId = "coldwar-player-gains";
    private const string MultiplierKey = "multiplier";
    private const float PoliticalPowerLimit = 10000f;
    private static bool installed;
    private static GameState openingCharacterState;
    internal static int PendingMultiplier = 1;

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void Install()
    {
        if (installed) return;
        var patch = new Harmony("coldwar-player-gains");
        try
        {
            patch.Patch(Native(typeof(NewGameController), "Awake"), postfix: Hook("AttachStartMenu"));
            patch.Patch(Native(typeof(NewGameController), "NextScene"), transpiler: Hook("SaveNewGameChoice"));
            patch.Patch(Native(typeof(NewGameController), "AddPolitician"), transpiler: Hook("SaveNewGameChoice"));
            patch.Patch(Native(typeof(CharacterCreationController), "Start"), prefix: Hook("ApplyOpeningCharacterPoints"));
            patch.Patch(Native(typeof(CharacterCreationController), "FinalizeAndProceed"), postfix: Hook("ClearOpeningCharacters"));
            patch.Patch(Native(typeof(EconomyUtils), "TickEconomy"), postfix: Hook("FinishEconomy"));
            patch.Patch(Native(typeof(VariablesInfluenceUtils), "SetPolitPower"),
                prefix: Hook("CapturePoliticalPower"), postfix: Hook("FinishPoliticalPower"));
            patch.Patch(Native(typeof(ResearchUtils), "ComputeSciencePointsOfThisTurn"),
                transpiler: Hook("PatchScienceProduction"));
            installed = true;
        }
        catch
        {
            patch.UnpatchAll(patch.Id);
            throw;
        }
    }

    private static MethodInfo Native(Type type, string method)
    {
        var original = AccessTools.DeclaredMethod(type, method);
        if (original == null) throw new MissingMethodException(type.FullName, method);
        return original;
    }

    private static HarmonyMethod Hook(string name)
    {
        return new HarmonyMethod(Native(typeof(ColdWarPlayerGains), name));
    }

    private static void AttachStartMenu(NewGameController __instance)
    {
        ClearOpeningCharacters();
        PendingMultiplier = 1;
        ColdWarPlayerGainMenu.Attach(__instance);
    }

    private static IEnumerable<CodeInstruction> SaveNewGameChoice(IEnumerable<CodeInstruction> input)
    {
        var instructions = new List<CodeInstruction>(input);
        var setMultiplier = Native(typeof(ColdWarPlayerGains), "RecordMultiplier");
        int site = instructions.FindIndex(IsCreateStateCall);
        if (site < 0 || instructions.FindLastIndex(IsCreateStateCall) != site)
            throw new InvalidOperationException("Unexpected new game setup");
        var characterField = AccessTools.DeclaredField(typeof(CharacterCreationController), "characterBeingCreated");
        int characterSite = instructions.FindIndex(i => i.opcode == OpCodes.Stsfld && Equals(i.operand, characterField));
        if (characterSite <= site ||
            instructions.FindLastIndex(i => i.opcode == OpCodes.Stsfld && Equals(i.operand, characterField)) != characterSite)
            throw new InvalidOperationException("Unexpected opening character setup");
        instructions.Insert(characterSite + 1,
            new CodeInstruction(OpCodes.Call, Native(typeof(ColdWarPlayerGains), "BeginOpeningCharacters")));
        instructions.Insert(site + 1, new CodeInstruction(OpCodes.Call, setMultiplier));
        return instructions;
    }

    private static bool IsCreateStateCall(CodeInstruction instruction)
    {
        var method = instruction.operand as MethodInfo;
        return instruction.opcode == OpCodes.Call && method != null && method.DeclaringType == typeof(GameStartUtils) &&
            method.Name == "LoadGameStateAndGameRulesFromStartSettings";
    }

    private static void RecordMultiplier()
    {
        var state = GameStateManager.inst.GameState;
        if (PendingMultiplier > 1 && PendingMultiplier <= 10)
            ModStorage.SetInt(state, ModId, MultiplierKey, PendingMultiplier);
        else
            ModStorage.Remove(state, ModId, MultiplierKey);
    }

    private static void BeginOpeningCharacters()
    {
        openingCharacterState = GameStateManager.inst.GameState;
    }

    private static void ApplyOpeningCharacterPoints(ref int ___pointsAllowed)
    {
        if (openingCharacterState == null || !ReferenceEquals(openingCharacterState, GameStateManager.inst.GameState))
            return;
        int multiplier = Multiplier(openingCharacterState);
        if (multiplier > 1 && ___pointsAllowed > 0)
            ___pointsAllowed = (int)Math.Min(int.MaxValue, (long)___pointsAllowed * multiplier);
    }

    private static void ClearOpeningCharacters()
    {
        openingCharacterState = null;
    }

    internal static int Multiplier(GameState state)
    {
        if (state == null || state.modData == null) return 1;
        int multiplier = ModStorage.GetInt(state, ModId, MultiplierKey, 1);
        return multiplier >= 2 && multiplier <= 10 ? multiplier : 1;
    }

    private static bool HasNativeCheat(GameState state, Cheats cheat)
    {
        return state != null && state.activatedCheats != null && state.activatedCheats.Contains(cheat);
    }

    private static void FinishEconomy(GameState __0)
    {
        int multiplier = Multiplier(__0);
        if (multiplier == 1 || HasNativeCheat(__0, Cheats.DoubleIncome)) return;
        var ledger = __0.lastTreasuryMonth;
        if (ledger == null) return;
        long gain = (long)ledger.income - ledger.expenses - ledger.shadowLeak - ledger.bubbleLoss;
        if (gain <= 0) return;
        long total = (long)__0.Reserve + gain * (multiplier - 1);
        // The forecast applies the same tick to a clone and records this separate gain.
        __0.Reserve = (int)Math.Min(total, int.MaxValue);
    }

    private static void CapturePoliticalPower(GameState __0, out float __state)
    {
        __state = __0.PoliticalPowerNotClamped;
    }

    private static void FinishPoliticalPower(GameState __0, float __state)
    {
        int multiplier = Multiplier(__0);
        if (multiplier == 1 || HasNativeCheat(__0, Cheats.DoublePoliticalPower)) return;
        float balance = __0.PoliticalPowerNotClamped;
        float gain = balance - __state;
        if (gain > 0f && balance < PoliticalPowerLimit)
            __0.PoliticalPowerNotClamped = Math.Min(PoliticalPowerLimit, balance + gain * (multiplier - 1));
    }

    private static IEnumerable<CodeInstruction> PatchScienceProduction(IEnumerable<CodeInstruction> input)
    {
        var instructions = new List<CodeInstruction>(input);
        int mark = instructions.FindIndex(i => i.opcode == OpCodes.Ldstr && (string)i.operand == "source_cheat");
        int check = mark - 25;
        if (check < 1 || !(instructions[check].operand is Label) ||
            (instructions[check].opcode != OpCodes.Brfalse && instructions[check].opcode != OpCodes.Brfalse_S) ||
            !instructions[mark].labels.Contains((Label)instructions[check].operand))
            throw new InvalidOperationException("Unexpected research bonus branch");

        var scale = Native(typeof(ColdWarPlayerGains), "ScaleScience");
        for (int at = check + 4; at < mark; at += 6)
        {
            if (instructions[at].opcode != OpCodes.Ldc_R4 || (float)instructions[at].operand != 2f ||
                instructions[at + 1].opcode != OpCodes.Mul || instructions[at + 2].opcode != OpCodes.Stfld)
                throw new InvalidOperationException("Unexpected research bonus calculation");
            instructions[at].opcode = OpCodes.Ldarg_0;
            instructions[at].operand = null;
            instructions[at + 1].opcode = OpCodes.Call;
            instructions[at + 1].operand = scale;
        }
        instructions.InsertRange(check, new[] { new CodeInstruction(OpCodes.Ldarg_0),
            new CodeInstruction(OpCodes.Call, Native(typeof(ColdWarPlayerGains), "HasScienceBonus")) });
        return instructions;
    }

    private static bool HasScienceBonus(bool original, GameState state)
    {
        return original || Multiplier(state) > 1;
    }

    private static float ScaleScience(float amount, GameState state)
    {
        if (HasNativeCheat(state, Cheats.DoubleSciencePoints)) return amount * 2f;
        return amount > 0f ? amount * Multiplier(state) : amount;
    }
}
