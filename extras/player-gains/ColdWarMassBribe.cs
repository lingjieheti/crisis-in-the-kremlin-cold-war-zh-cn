using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection.Emit;
using Backend.Gamedesign;
using Backend.Gamedesign.Utils;
using Backend.Managers;
using Backend.Mod;
using Frontend.PoliticsWindow;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

internal static class ColdWarMassBribe
{
    private const string ModId = "coldwar-player-gains";
    private const string RelationSource = "coldwar-mass-bribe";
    private const string ButtonName = "ColdWarBribeAllButton";
    private static readonly Dictionary<Characters, string> OffsetKeys = MakeOffsetKeys();

    internal static void Install(Harmony harmony)
    {
        var own = typeof(ColdWarMassBribe);
        harmony.Patch(AccessTools.DeclaredMethod(typeof(PoliticsWindowController), "Start"),
            postfix: new HarmonyMethod(own, "AddButton"));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(PoliticUtils), "CalculateBotToPlayerRelationsCore"),
            transpiler: new HarmonyMethod(own, "PatchRelationCap"));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(PoliticUtils), "GetRelationsBreakdown"),
            postfix: new HarmonyMethod(own, "ShowPurchasedOffset"));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(PoliticUtils), "GetRelationSourceName"),
            postfix: new HarmonyMethod(own, "NameRelationSource"));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(PoliticUtils), "GenerateStatsForPoliticians"),
            postfix: new HarmonyMethod(own, "ClearReusedCharacterOffset"));
    }

    private static void AddButton(PoliticsWindowController __instance, TextMeshProUGUI ___conspiracyLabel)
    {
        var search = GameObject.Find("CanvasMain/CenterPlace/NameFilterInput");
        if (search == null || ___conspiracyLabel == null) return;
        var searchRect = (RectTransform)search.transform;
        var control = new GameObject(ButtonName, typeof(RectTransform), typeof(Image), typeof(Button));
        var rect = (RectTransform)control.transform;
        rect.SetParent(searchRect.parent, false);
        rect.anchorMin = searchRect.anchorMin;
        rect.anchorMax = searchRect.anchorMax;
        rect.pivot = searchRect.pivot;
        rect.sizeDelta = new Vector2(258f, 35f);
        rect.anchoredPosition = searchRect.anchoredPosition - new Vector2(searchRect.rect.width + 14f, 0f);

        var face = control.GetComponent<Image>();
        face.color = new Color32(255, 255, 255, 255);
        var button = control.GetComponent<Button>();
        button.targetGraphic = face;
        var colors = button.colors;
        colors.normalColor = new Color32(79, 65, 40, 255);
        colors.highlightedColor = new Color32(122, 97, 55, 255);
        colors.pressedColor = new Color32(58, 47, 29, 255);
        colors.selectedColor = colors.highlightedColor;
        button.colors = colors;

        var caption = new GameObject("Caption", typeof(RectTransform), typeof(TextMeshProUGUI));
        var label = caption.GetComponent<TextMeshProUGUI>();
        label.rectTransform.SetParent(rect, false);
        label.rectTransform.anchorMin = Vector2.zero;
        label.rectTransform.anchorMax = Vector2.one;
        label.rectTransform.offsetMin = new Vector2(6f, 1f);
        label.rectTransform.offsetMax = new Vector2(-6f, -1f);
        label.font = ___conspiracyLabel.font;
        label.color = new Color32(255, 245, 217, 255);
        label.fontSize = 21f;
        label.enableAutoSizing = true;
        label.fontSizeMin = 14f;
        label.fontSizeMax = 21f;
        label.enableWordWrapping = false;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        label.text = Title();
        button.onClick.AddListener(() => Request(__instance));
    }

    private static void Request(PoliticsWindowController panel)
    {
        var messages = MessageManager.inst;
        var manager = GameStateManager.inst;
        if (!panel.isActiveAndEnabled || manager == null || manager.GameState == null ||
            messages == null || messages.IsShowing) return;
        var state = manager.GameState;
        var plan = Quote(state, manager.GameRules);
        if (plan.Cost == 0)
        {
            Notice(L("所有在世政治家的好感都已达到 100。", "У всех живых политиков отношение уже 100.",
                "All living politicians already have 100 opinion."));
            return;
        }
        if (!(state.PoliticalPower >= plan.Cost))
        {
            ShowShortfall(state, plan);
            return;
        }

        bool handled = false;
        messages.AddMessage(new MessageManager.Message
        {
            headerText = Title(),
            messageText = string.Format(L(
                "将 {0} 位在世政治家对你的好感补到 100，合计花费 {1:N0} 政治点。\n每补 1 点好感花费 1 政治点。名单包含所有派系，与你当前的筛选无关。\n当前政治点 {2:N2}，确认后剩余 {3:N2}。",
                "Повысить отношение {0} живых политиков до 100 за {1:N0} политических очков.\nЦена — 1 очко за пункт отношения. Действует на весь список.\nСейчас {2:N2}, после оплаты {3:N2}.",
                "Raise the opinion of {0} living politicians to 100 for {1:N0} political power.\nEach point costs 1 political power. This covers the entire roster.\nAvailable {2:N2}, remaining {3:N2}."),
                plan.Targets.Count, plan.Cost, state.PoliticalPower, state.PoliticalPower - plan.Cost),
            buttonsNumber = 2,
            firstButtonText = L("确认贿赂", "Подтвердить", "Confirm bribe"),
            secondButtonText = L("取消", "Отмена", "Cancel"),
            backPressesSecond = true,
            skipJournal = true,
            callBackReceiver = delegate(int selected)
            {
                if (handled) return;
                handled = true;
                if (selected != 0 || panel == null || !panel.isActiveAndEnabled ||
                    !ReferenceEquals(manager.GameState, state) || state.date != plan.Date) return;
                var current = Quote(state, manager.GameRules);
                if (!plan.Matches(current))
                {
                    Notice(L("人物名单或好感已变化，请重新点击查看费用。",
                        "Список или отношение изменилось. Запросите новую цену.",
                        "The roster or opinions changed. Click again for the new price."));
                    return;
                }
                if (!(state.PoliticalPower >= current.Cost))
                {
                    ShowShortfall(state, current);
                    return;
                }
                foreach (var target in current.Targets) target.Apply(state);
                state.PoliticalPower -= current.Cost;
                panel.Repaint();
                Notice(string.Format(L("已花费 {0:N0} 政治点，将 {1} 位政治家的好感补到 100。",
                    "Потрачено {0:N0} политических очков. Отношение {1} политиков повышено до 100.",
                    "Spent {0:N0} political power. Raised the opinion of {1} politicians to 100."), current.Cost, current.Targets.Count));
            }
        });
    }

    private static Plan Quote(GameState state, GameRules rules)
    {
        var plan = new Plan(state.date);
        foreach (var pair in state.characters)
        {
            if (pair.Key == state.gameCharacter || pair.Value.status != Backend.Gamedesign.CharacterInfo.PoliticStatus.Alive) continue;
            int missing = 100 - PoliticUtils.CalculateBotToPlayerRelations(pair.Key, state, rules);
            if (missing <= 0) continue;

            float personal = pair.Value.RelationsToPlayer;
            int upper = PoliticUtils.CalculateBotToPlayerRelationsAfterChange(pair.Key, state, rules, 100f - personal);
            int low = (int)Math.Ceiling(personal);
            int high = 100;
            if (upper == 100)
            {
                while (low < high)
                {
                    int middle = low + (high - low) / 2;
                    if (PoliticUtils.CalculateBotToPlayerRelationsAfterChange(pair.Key, state, rules, middle - personal) >= 100)
                        high = middle;
                    else
                        low = middle + 1;
                }
            }
            plan.Targets.Add(new Purchase(pair.Key, missing, high, 100 - upper));
            plan.Cost += missing;
        }
        plan.Targets.Sort((a, b) => a.Character.CompareTo(b.Character));
        return plan;
    }

    private sealed class Plan
    {
        internal readonly DateTime Date;
        internal readonly List<Purchase> Targets = new List<Purchase>();
        internal int Cost;

        internal Plan(DateTime date) { Date = date; }

        internal bool Matches(Plan other)
        {
            if (Cost != other.Cost || Targets.Count != other.Targets.Count) return false;
            for (int i = 0; i < Targets.Count; ++i)
                if (Targets[i].Character != other.Targets[i].Character || Targets[i].Cost != other.Targets[i].Cost)
                    return false;
            return true;
        }
    }

    private sealed class Purchase
    {
        internal readonly Characters Character;
        internal readonly int Cost;
        private readonly int desiredPersonal;
        private readonly int additionalOffset;

        internal Purchase(Characters character, int cost, int personal, int offset)
        {
            Character = character;
            Cost = cost;
            desiredPersonal = personal;
            additionalOffset = offset;
        }

        internal void Apply(GameState state)
        {
            var info = state.characters[Character];
            // Adjust one native source without losing the existing event and timed entries.
            float increase = desiredPersonal - info.RawRelationsToPlayer;
            if (increase > 0f)
            {
                float paid;
                info.relationSources.TryGetValue(RelationSource, out paid);
                info.relationSources[RelationSource] = paid + increase + .001f;
            }
            if (additionalOffset > 0)
                ModStorage.SetInt(state, ModId, OffsetKey(Character), PaidOffset(state, Character) + additionalOffset);
        }
    }

    private static IEnumerable<CodeInstruction> PatchRelationCap(IEnumerable<CodeInstruction> input)
    {
        var code = new List<CodeInstruction>(input);
        var clamp = AccessTools.DeclaredMethod(typeof(Mathf), "Clamp", new[] { typeof(int), typeof(int), typeof(int) });
        int index = code.FindIndex(i => i.Calls(clamp));
        if (index < 0 || index != code.Count - 2 || code.FindLastIndex(i => i.Calls(clamp)) != index)
            throw new InvalidOperationException("Unexpected final politician opinion clamp.");
        code[index].opcode = OpCodes.Ldarg_0;
        code[index].operand = null;
        code.Insert(index + 1, new CodeInstruction(OpCodes.Ldarg_1));
        code.Insert(index + 2, new CodeInstruction(OpCodes.Call,
            AccessTools.DeclaredMethod(typeof(ColdWarMassBribe), "ClampPurchasedOpinion")));
        return code;
    }

    private static int ClampPurchasedOpinion(int value, int min, int max, Characters character, GameState state)
    {
        return Mathf.Clamp(value + PaidOffset(state, character), min, max);
    }

    private static Dictionary<Characters, string> MakeOffsetKeys()
    {
        var keys = new Dictionary<Characters, string>();
        foreach (Characters character in Enum.GetValues(typeof(Characters)))
            keys[character] = FormatOffsetKey(character);
        return keys;
    }

    private static string FormatOffsetKey(Characters character)
    {
        return "bribe-offset-" + ((int)character).ToString(CultureInfo.InvariantCulture);
    }

    private static string OffsetKey(Characters character)
    {
        string key;
        return OffsetKeys.TryGetValue(character, out key) ? key : FormatOffsetKey(character);
    }

    private static int PaidOffset(GameState state, Characters character)
    {
        Dictionary<string, string> values;
        string raw;
        int offset;
        if (state.modData == null || !state.modData.TryGetValue(ModId, out values) ||
            !values.TryGetValue(OffsetKey(character), out raw) ||
            !int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out offset))
            return 0;
        return Mathf.Clamp(offset, 0, 10);
    }

    private static void ClearReusedCharacterOffset(GameState __0, Backend.Gamedesign.CharacterInfo __1)
    {
        if (__0.modData == null || !__0.modData.ContainsKey(ModId)) return;
        foreach (var pair in __0.characters)
        {
            if (!ReferenceEquals(pair.Value, __1)) continue;
            // Native generation has already reset the character's relationship history.
            ModStorage.Remove(__0, ModId, OffsetKey(pair.Key));
            return;
        }
    }

    private static void ShowPurchasedOffset(GameState gameState, Characters char1, Characters char2,
        ref ValueTuple<string, string> __result)
    {
        if (char2 != gameState.gameCharacter || char1 == char2) return;
        int offset = PaidOffset(gameState, char1);
        if (offset > 0)
            __result.Item1 += "\n<color=#006400>— " +
                L("贿赂补足", "Доплата за подкуп", "Bribery adjustment") + " +" + offset + "</color>";
    }

    private static void NameRelationSource(string key, ref string __result)
    {
        if (key == RelationSource) __result = Title();
    }

    private static void ShowShortfall(GameState state, Plan plan)
    {
        Notice(string.Format(L("为 {0} 位政治家补满好感共需 {1:N0} 政治点。当前 {2:N2}，还差 {3:N2}。",
            "Для {0} политиков нужно {1:N0} политических очков. Сейчас {2:N2}, не хватает {3:N2}.",
            "Maxing the opinion of {0} politicians costs {1:N0} political power. Available {2:N2}, short by {3:N2}."),
            plan.Targets.Count, plan.Cost, state.PoliticalPower, plan.Cost - state.PoliticalPower));
    }

    private static void Notice(string text)
    {
        MessageManager.inst.AddMessage(new MessageManager.Message(text, Title(), L("确定", "ОК", "OK")) { skipJournal = true });
    }

    private static string Title()
    {
        return L("一键贿赂全员", "Подкупить всех", "Bribe all politicians");
    }

    internal static string L(string zh, string ru, string en)
    {
        var language = LanguageManager.inst;
        string code = language.CurrentCode ?? "";
        string label = language["politics_window", "conspiracies"];
        if (code.StartsWith("zh", StringComparison.OrdinalIgnoreCase) || label == "阴谋") return zh;
        return code.StartsWith("ru", StringComparison.OrdinalIgnoreCase) ? ru : en;
    }
}
