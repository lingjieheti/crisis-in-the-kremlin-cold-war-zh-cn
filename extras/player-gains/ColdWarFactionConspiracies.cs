using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Backend.Gamedesign;
using Backend.Gamedesign.ConspiracySystem.Conspiracies.GameConspiracies;
using Backend.Gamedesign.Utils.ConditionsFormatter;
using HarmonyLib;

internal static class ColdWarFactionConspiracies
{
    internal static void Install(Harmony harmony)
    {
        var factionChanges = new[]
        {
            typeof(Conspiracy9), typeof(Conspiracy10), typeof(Conspiracy11), typeof(Conspiracy12),
            typeof(Conspiracy13), typeof(Conspiracy14), typeof(Conspiracy15), typeof(Conspiracy16)
        };
        const string statusMethod = "GetStatusAndDescriptionForPlayer";
        var transpiler = new HarmonyMethod(typeof(ColdWarFactionConspiracies), "AllowPolitburoTargets");
        foreach (var factionChange in factionChanges)
        {
            var status = AccessTools.DeclaredMethod(factionChange, statusMethod,
                new[] { typeof(GameState), typeof(Characters) });
            if (status == null)
                throw new MissingMethodException(factionChange.FullName, statusMethod);
            harmony.Patch(status, transpiler: transpiler);
        }
    }

    private static IEnumerable<CodeInstruction> AllowPolitburoTargets(IEnumerable<CodeInstruction> instructions,
        MethodBase original)
    {
        var code = new List<CodeInstruction>(instructions);
        var restriction = AccessTools.DeclaredMethod(typeof(ConditionsExtensions),
            "AddPolitburoMemberCondition");
        if (restriction == null)
            throw new MissingMethodException(typeof(ConditionsExtensions).FullName, "AddPolitburoMemberCondition");
        int call = code.FindIndex(i => i.Calls(restriction));
        if (call < 1 || code[call - 1].opcode != OpCodes.Ldc_I4_0 ||
            code.FindLastIndex(i => i.Calls(restriction)) != call)
            throw new InvalidOperationException("Unexpected Politburo eligibility check in " + original.DeclaringType.FullName);

        // Omit this one condition from both the native eligibility result and its tooltip.
        code[call].operand = AccessTools.DeclaredMethod(typeof(ColdWarFactionConspiracies), "WithoutMembershipCheck");
        return code;
    }

    private static ConditionsFormatter WithoutMembershipCheck(ConditionsFormatter formatter,
        GameState state, Characters target, bool mustBeMember)
    {
        return formatter;
    }
}
