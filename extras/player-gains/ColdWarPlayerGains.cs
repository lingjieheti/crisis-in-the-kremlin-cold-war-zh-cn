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
    private static readonly string[] SupportedAssemblies = {
        "33EFDCF647C4FAB3A180722A5FB8F41576FBB92E4B901B18C7DE54BBE514C3F3", // 27481091
        "6F4528DE2063C45F5D7DEF2ECC6BB15BC9775A417440E5757BD6E0E04654608B", // 27499628
        "4C4733E37A3A54557171C863190C1FE358F326AACB7B5A0A321567C48F7CDDB4", // 27532544
    };

    [ModEntryPoint]
    public static void Initialize()
    {
        using (var hash = SHA256.Create())
        using (var original = File.OpenRead(typeof(GameState).Assembly.Location))
        {
            var digest = BitConverter.ToString(hash.ComputeHash(original)).Replace("-", "");
            if (Array.IndexOf(SupportedAssemblies, digest) < 0)
            {
                UnityEngine.Debug.LogWarning("Cold War player gain multiplier: unsupported game build. Assembly-CSharp SHA-256: " + digest);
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
            patch.Patch(Native(typeof(EconomyUtils), "TickEconomy"), transpiler: Hook("PatchMonthlyIncome"));
            ColdWarInflation.Install(patch);
            ColdWarBudgetIncome.Install(patch);
            ColdWarLawBribes.Install(patch);
            ColdWarFactionConspiracies.Install(patch);
            ColdWarMassBribe.Install(patch);
            ColdWarDirectFaction.Install(patch);
            ColdWarBatchFaction.Install(patch);
            ColdWarBatchDiplomacy.Install(patch);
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

    internal static int IncomeMultiplier(GameState state)
    {
        return HasNativeCheat(state, Cheats.DoubleIncome) ? 1 : Multiplier(state);
    }

    private static IEnumerable<CodeInstruction> PatchMonthlyIncome(IEnumerable<CodeInstruction> input)
    {
        var instructions = new List<CodeInstruction>(input);
        var incomeField = AccessTools.DeclaredField(typeof(TreasuryMonth), "income");
        var expensesField = AccessTools.DeclaredField(typeof(TreasuryMonth), "expenses");
        var reserveGetter = AccessTools.PropertyGetter(typeof(GameState), "Reserve");
        var reserveSetter = AccessTools.PropertySetter(typeof(GameState), "Reserve");
        int reserveStore = instructions.FindIndex(i => i.Calls(reserveSetter));
        int start = reserveStore - 7;
        // Match the income and expense values written to the ledger. The GDP
        // snapshot added in 1.2.5.9 shifted both locals by one slot.
        if (start < 6 ||
            instructions.FindLastIndex(i => i.Calls(reserveSetter)) != reserveStore ||
            instructions[start - 5].opcode != OpCodes.Stfld || !Equals(instructions[start - 5].operand, incomeField) ||
            instructions[start - 1].opcode != OpCodes.Stfld || !Equals(instructions[start - 1].operand, expensesField) ||
            instructions[start].opcode != OpCodes.Ldarg_0 || instructions[start + 1].opcode != OpCodes.Dup ||
            !instructions[start + 2].Calls(reserveGetter) ||
            !SameLocalLoad(instructions[start + 3], instructions[start - 6]) ||
            !SameLocalLoad(instructions[start + 4], instructions[start - 2]) ||
            instructions[start + 5].opcode != OpCodes.Sub ||
            instructions[start + 6].opcode != OpCodes.Add)
            throw new InvalidOperationException("Unexpected monthly treasury settlement");

        var arithmetic = instructions.GetRange(start + 1, 6);
        if (arithmetic.Exists(i => i.labels.Count != 0 || i.blocks.Count != 0))
            throw new InvalidOperationException("Unexpected branch within the monthly treasury calculation");
        instructions[reserveStore].opcode = OpCodes.Call;
        instructions[reserveStore].operand = Native(typeof(ColdWarPlayerGains), "ApplyMonthlyBalance");
        instructions.RemoveRange(start + 1, 6);
        return instructions;
    }

    private static bool SameLocalLoad(CodeInstruction a, CodeInstruction b)
    {
        return a.IsLdloc() && a.opcode == b.opcode && Equals(a.operand, b.operand);
    }

    private static void ApplyMonthlyBalance(GameState state)
    {
        var ledger = state.lastTreasuryMonth;
        long balance = (long)state.Reserve + ledger.income - ledger.expenses;
        int multiplier = IncomeMultiplier(state);
        if (multiplier > 1 && ledger.income > 0)
        {
            long requested = (long)ledger.income * (multiplier - 1);
            // Store and credit the same amount, even when the game's integer currency reaches its limit.
            long available = Math.Min(int.MaxValue - (long)ledger.income, Math.Max(0L, int.MaxValue - balance));
            int bonus = (int)Math.Min(requested, available);
            ledger.income += bonus;
            balance += bonus;
        }
        state.Reserve = (int)Math.Max(int.MinValue, Math.Min(balance, int.MaxValue));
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
