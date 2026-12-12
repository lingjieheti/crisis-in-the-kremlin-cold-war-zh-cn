using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection.Emit;
using System.Text;
using Backend.Gamedesign;
using Backend.Gamedesign.Utils;
using Backend.Managers;
using Frontend.ButtonActions;
using Frontend.Economy;
using HarmonyLib;
using Parts = System.ValueTuple<float, float, float, float, float, bool>;

internal static class ColdWarInflation
{
    internal static void Install(Harmony patch)
    {
        Patch(patch, "GetMarketInflationTerms", "PatchSpending");
        Patch(patch, "GetInflationText", "PatchPreview");
        var refresh = AccessTools.DeclaredMethod(typeof(EconomySceneController), "RepaintForecast");
        if (refresh == null) throw new MissingMethodException(typeof(EconomySceneController).FullName, "RepaintForecast");
        patch.Patch(refresh, postfix: new HarmonyMethod(
            AccessTools.DeclaredMethod(typeof(ColdWarInflation), "RefreshPreview")));
    }

    private static void Patch(Harmony patch, string method, string transpiler)
    {
        var target = AccessTools.DeclaredMethod(typeof(EconomyUtils), method);
        if (target == null) throw new MissingMethodException(typeof(EconomyUtils).FullName, method);
        patch.Patch(target, transpiler: new HarmonyMethod(
            AccessTools.DeclaredMethod(typeof(ColdWarInflation), transpiler)));
    }

    // Both the monthly tick and the UI use this sum. Adjust the stack value
    // before the per-capita threshold, never the ledger or the expense map.
    private static IEnumerable<CodeInstruction> PatchSpending(IEnumerable<CodeInstruction> input)
    {
        var code = new List<CodeInstruction>(input);
        var population = AccessTools.PropertyGetter(typeof(GameState), "Population");
        int at = code.FindIndex(i => i.Calls(population));
        if (at < 2 || at + 2 >= code.Count || code[at - 2].opcode != OpCodes.Ldloc_0 ||
            code[at - 1].opcode != OpCodes.Ldarg_0 || code[at + 1].opcode != OpCodes.Conv_R4 ||
            code[at + 2].opcode != OpCodes.Ldc_R4 || !Equals(code[at + 2].operand, 100f) ||
            code.FindAll(i => i.Calls(population)).Count != 2)
            throw new InvalidOperationException("Unexpected market inflation calculation");

        code.InsertRange(at - 1, new[] {
            new CodeInstruction(OpCodes.Ldarg_0),
            new CodeInstruction(OpCodes.Call, AccessTools.DeclaredMethod(typeof(ColdWarInflation), "Spending"))
        });
        return code;
    }

    private static float Spending(float total, GameState state)
    {
        return total / ColdWarPlayerGains.IncomeMultiplier(state);
    }

    // The budget scene delays forecasts while the user is dragging sliders.
    // Reuse its completed simulation instead of running a month on every edit.
    private static void RefreshPreview(SimplePopUpShowerWithUpdate ___inflationDesc)
    {
        var state = GameStateManager.inst.GameState;
        if (___inflationDesc == null || ColdWarPlayerGains.IncomeMultiplier(state) <= 1 ||
            DoctrineUtils.IsPlannedEconomy(state)) return;
        var hint = EconomyUtils.GetInflationText(state);
        ___inflationDesc.ChangeText(hint.Item2, hint.Item1);
    }

    // Keep native translations and the individual pressure terms. The original
    // tooltip omits the price floor applied by the PriceIndex setter.
    private static IEnumerable<CodeInstruction> PatchPreview(IEnumerable<CodeInstruction> input)
    {
        var code = new List<CodeInstruction>(input);
        var parts = AccessTools.DeclaredMethod(typeof(EconomyUtils), "GetMarketInflationParts");
        var ctor = AccessTools.Constructor(typeof(StringBuilder), Type.EmptyTypes);
        int start = code.FindIndex(i => i.Calls(parts));
        int at = code.FindIndex(i => i.opcode == OpCodes.Newobj && Equals(i.operand, ctor));
        if (start < 0 || at <= start + 8 || code[start + 1].opcode != OpCodes.Stloc_1 ||
            code[at - 8].opcode != OpCodes.Stloc_2 || code[at - 4].opcode != OpCodes.Ldloc_2 ||
            code[at - 2].opcode != OpCodes.Mul || code[at - 1].opcode != OpCodes.Stloc_3)
            throw new InvalidOperationException("Unexpected inflation preview");
        code.InsertRange(at + 1, new[] {
            new CodeInstruction(OpCodes.Ldarg_0),
            new CodeInstruction(OpCodes.Ldloc_1),
            new CodeInstruction(OpCodes.Ldloca_S, (byte)2),
            new CodeInstruction(OpCodes.Ldloca_S, (byte)3),
            new CodeInstruction(OpCodes.Call, AccessTools.DeclaredMethod(typeof(ColdWarInflation), "Preview"))
        });
        return code;
    }

    private static StringBuilder Preview(StringBuilder text, GameState state, Parts parts,
        ref float change, ref float next)
    {
        int multiplier = ColdWarPlayerGains.IncomeMultiplier(state);
        if (multiplier <= 1) return text;

        float price = state.PriceIndex;
        bool floor = price * (1f + (parts.Item1 + parts.Item2)) < 1f;
        var forecast = EconomyForecastUtils.GetLatestForecast(state);
        float projected;
        bool simulated = false;
        if (forecast != null && EconomyForecastUtils.IsForecastCurrent(state) &&
            forecast.next.TryGetValue("PriceIndex", out projected) && projected >= 1f)
        {
            next = projected;
            change = next / price - 1f;
            simulated = true;
        }
        else if (floor)
        {
            // Only the base step hits the floor. Titoism and an upswing
            // still add their own price increases afterwards.
            next = (1f + parts.Item3) * (1f + parts.Item4);
            change = next / price - 1f;
        }
        float total = 0;
        foreach (int amount in state.expenses.Values) total += amount;
        string title = LanguageManager.inst["economic_window", "inflation"];
        bool chinese = !string.IsNullOrEmpty(title) && title[0] >= '\u3400' && title[0] <= '\u9fff';
        bool russian = (LanguageManager.inst.CurrentCode ?? "").StartsWith("ru", StringComparison.OrdinalIgnoreCase);
        text.Append(chinese ? "通胀核算支出 " : russian ? "Расходы для инфляции " : "Spending for inflation ");
        text.AppendFormat(CultureInfo.InvariantCulture, "{0:0} ÷ {1} ≈ {2:0.##}\n", total, multiplier, total / multiplier);
        if (simulated)
            text.Append(chinese ? "总涨幅按月结推演，分项按当前供给估算\n" :
                russian ? "Прогноз за месяц, факторы по текущим данным\n" :
                "Monthly forecast with factors at current supply\n");
        else
            text.Append(chinese ? "按当前供给估算\n" : russian ? "По текущему предложению\n" : "At current supply\n");
        if (next == 1f && floor) text.Append(chinese ? "物价指数下限为 1\n" :
            russian ? "Нижний предел индекса цен равен 1\n" : "Price index floor is 1\n");
        return text;
    }
}
