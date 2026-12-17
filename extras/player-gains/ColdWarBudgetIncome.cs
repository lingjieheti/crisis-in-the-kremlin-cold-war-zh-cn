using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Backend.Gamedesign;
using Backend.Managers;
using Frontend.Economy;
using HarmonyLib;
using TMPro;

internal static class ColdWarBudgetIncome
{
    private static readonly FieldInfo DonutCenter = AccessTools.DeclaredField(typeof(BudgetDonut), "centerText");

    internal static void Install(Harmony patch)
    {
        var repaint = AccessTools.DeclaredMethod(typeof(EconomySceneController), "Repaint");
        if (repaint == null)
            throw new MissingMethodException(typeof(EconomySceneController).FullName, "Repaint");
        var structure = AccessTools.DeclaredMethod(typeof(EconomySceneController), "RepaintBudgetStructure");
        if (structure == null)
            throw new MissingMethodException(typeof(EconomySceneController).FullName, "RepaintBudgetStructure");
        if (DonutCenter == null || DonutCenter.FieldType != typeof(TextMeshProUGUI))
            throw new MissingFieldException(typeof(BudgetDonut).FullName, "centerText");
        patch.Patch(repaint, transpiler: new HarmonyMethod(
            AccessTools.DeclaredMethod(typeof(ColdWarBudgetIncome), "PatchIncomeDisplay")));
        patch.Patch(structure, transpiler: new HarmonyMethod(
            AccessTools.DeclaredMethod(typeof(ColdWarBudgetIncome), "PatchIncomeDonut")));
    }

    private static IEnumerable<CodeInstruction> PatchIncomeDisplay(IEnumerable<CodeInstruction> input)
    {
        var code = new List<CodeInstruction>(input);
        var income = AccessTools.DeclaredField(typeof(EconomySceneController), "income");
        int amount = code.FindIndex(i => i.opcode == OpCodes.Ldstr && Equals(i.operand, "{0:+0;-#}"));
        int hint = code.FindIndex(StoresIncomeLines);
        if (amount < 1 || hint <= amount + 3 || amount + 2 >= code.Count ||
            code[amount - 1].opcode != OpCodes.Ldfld || !Equals(code[amount - 1].operand, income) ||
            code[amount + 1].opcode != OpCodes.Ldloc_3 || code[amount + 2].opcode != OpCodes.Box ||
            !Equals(code[amount + 2].operand, typeof(int)) ||
            code.FindLastIndex(StoresIncomeLines) != hint || code[hint].labels.Count != 0 ||
            !code[hint - 1].Calls(typeof(object).GetMethod("ToString", Type.EmptyTypes)))
        {
            throw new InvalidOperationException("Unexpected budget income display");
        }

        // The live tooltip reads incomeLines from a closure in 1.2.5.9.
        // Keep its callback and the base total used by the chart intact.
        code.Insert(hint, new CodeInstruction(OpCodes.Ldloc_3));
        code.Insert(hint + 1, new CodeInstruction(OpCodes.Call,
            AccessTools.DeclaredMethod(typeof(ColdWarBudgetIncome), "WithIncomeBonus")));
        code.Insert(amount + 2, new CodeInstruction(OpCodes.Call,
            AccessTools.DeclaredMethod(typeof(ColdWarBudgetIncome), "DisplayIncome")));
        return code;
    }

    private static bool StoresIncomeLines(CodeInstruction instruction)
    {
        var field = instruction.operand as FieldInfo;
        return instruction.opcode == OpCodes.Stfld && field != null &&
            field.Name == "incomeLines" && field.FieldType == typeof(string) &&
            field.DeclaringType.DeclaringType == typeof(EconomySceneController);
    }

    private static IEnumerable<CodeInstruction> PatchIncomeDonut(IEnumerable<CodeInstruction> input)
    {
        var code = new List<CodeInstruction>(input);
        var repaint = AccessTools.DeclaredMethod(typeof(BudgetDonut), "Repaint");
        var income = AccessTools.DeclaredField(typeof(EconomySceneController), "incomeDonut");
        var expenses = AccessTools.DeclaredField(typeof(EconomySceneController), "expensesDonut");
        int incomeLoad = code.FindIndex(i => i.opcode == OpCodes.Ldfld && Equals(i.operand, income));
        int expensesLoad = code.FindIndex(i => i.opcode == OpCodes.Ldfld && Equals(i.operand, expenses));
        int call = code.FindIndex(i => i.opcode == OpCodes.Callvirt && Equals(i.operand, repaint));
        if (incomeLoad < 0 || call <= incomeLoad || expensesLoad <= call ||
            code.FindLastIndex(i => i.opcode == OpCodes.Callvirt && Equals(i.operand, repaint)) <= expensesLoad ||
            code[call].blocks.Count != 0)
            throw new InvalidOperationException("Unexpected budget income chart");

        // The cached native click hint branches straight to this call site.
        code[call].opcode = OpCodes.Ldarg_1;
        code[call].operand = null;
        code.Insert(call + 1, new CodeInstruction(OpCodes.Ldarg_2));
        code.Insert(call + 2, new CodeInstruction(OpCodes.Call,
            AccessTools.DeclaredMethod(typeof(ColdWarBudgetIncome), "RepaintIncomeDonut")));
        return code;
    }

    private static void RepaintIncomeDonut(BudgetDonut donut, string title, string totalText,
        IEnumerable<BudgetDonut.Slice> groups, string footer, Func<string> liveFooter, GameState state, int baseIncome)
    {
        var center = (TextMeshProUGUI)DonutCenter.GetValue(donut);
        if (center != null)
        {
            if (!center.enableAutoSizing)
            {
                center.fontSizeMax = center.fontSize;
                center.enableAutoSizing = true;
            }
            center.fontSizeMin = Math.Min(center.fontSizeMin, 6f);
            center.enableWordWrapping = false;
        }

        int settled = SettledIncome(state, baseIncome);
        string display = settled == baseIncome ? totalText : settled.ToString("+0;-#");
        string bonus = IncomeBonus(state, baseIncome);
        if (bonus != null) footer = string.IsNullOrEmpty(footer) ? bonus : footer + "\n" + bonus;
        donut.Repaint(title, display, groups, footer, liveFooter);
    }

    private static int DisplayIncome(int baseIncome)
    {
        var manager = GameStateManager.inst;
        return SettledIncome(manager == null ? null : manager.GameState, baseIncome);
    }

    private static int SettledIncome(GameState state, int baseIncome)
    {
        var month = state == null ? null : state.lastTreasuryMonth;
        // Starts and saves predating the ledger can carry its empty default.
        if (month == null || (month.income == 0 && month.expenses == 0 &&
            month.shadowLeak == 0 && month.bubbleLoss == 0))
            return baseIncome;
        return month.income;
    }

    private static string WithIncomeBonus(string detailsHint, int baseIncome)
    {
        var manager = GameStateManager.inst;
        var state = manager == null ? null : manager.GameState;
        string bonus = IncomeBonus(state, baseIncome);
        return bonus == null ? detailsHint : bonus + "\n" + detailsHint;
    }

    private static string IncomeBonus(GameState state, int baseIncome)
    {
        if (ColdWarPlayerGains.Multiplier(state) <= 1) return null;
        long bonus = (long)SettledIncome(state, baseIncome) - baseIncome;
        return bonus <= 0 ? null : BonusLabel() + " +" + bonus;
    }

    private static string BonusLabel()
    {
        var language = LanguageManager.inst;
        if (language == null) return "Income multiplier bonus:";
        string income = language["economic_window", "income"];
        if (!string.IsNullOrEmpty(income))
            foreach (char character in income)
                if (character >= '\u3400' && character <= '\u9fff') return "收入倍率加成";
        string code = language.CurrentCode;
        return !string.IsNullOrEmpty(code) && code.StartsWith("ru", StringComparison.OrdinalIgnoreCase)
            ? "Бонус множителя дохода:"
            : "Income multiplier bonus:";
    }
}
