using System;
using System.Collections.Generic;
using System.Reflection;
using Backend.Gamedesign;
using Backend.Gamedesign.Utils;
using Backend.Managers;
using Frontend.PoliticsWindow;
using HarmonyLib;
using TMPro;
using UnityEngine;

internal static class ColdWarBatchFaction
{
    private const string ButtonName = "ColdWarBatchFactionButton";
    private const string PickerName = "ColdWarBatchFactionPicker";
    private static readonly FieldInfo ShownPolitics =
        AccessTools.DeclaredField(typeof(PoliticsWindowController), "shownPolitics");

    internal static void Install(Harmony harmony)
    {
        if (ShownPolitics == null || ShownPolitics.FieldType != typeof(List<Characters>))
            throw new InvalidOperationException("The filtered politician roster could not be located.");
        harmony.Patch(AccessTools.DeclaredMethod(typeof(PoliticsWindowController), "Start"),
            postfix: new HarmonyMethod(typeof(ColdWarBatchFaction), "AddButton"));
    }

    private static void AddButton(PoliticsWindowController __instance, TextMeshProUGUI ___conspiracyLabel)
    {
        var search = GameObject.Find("CanvasMain/CenterPlace/NameFilterInput");
        if (search == null || ___conspiracyLabel == null) return;
        var searchRect = (RectTransform)search.transform;
        var canvas = search.GetComponentInParent<Canvas>();
        if (canvas == null) return;
        var upper = GameObject.Find("CanvasUpper");
        var root = upper == null ? canvas.rootCanvas.transform : upper.transform;
        var font = ___conspiracyLabel.font;
        var button = ColdWarDirectFaction.MakeButton(searchRect.parent, ButtonName, Title(), font,
            Vector2.zero, new Vector2(228f, 35f), () => Pick(__instance, root, font));
        var rect = (RectTransform)button.transform;
        rect.anchorMin = searchRect.anchorMin;
        rect.anchorMax = searchRect.anchorMax;
        rect.pivot = searchRect.pivot;
        rect.anchoredPosition = searchRect.anchoredPosition - new Vector2(searchRect.rect.width + 286f, 0f);
        ColdWarUnban.Attach(__instance, root, font, rect);
    }

    private static void Pick(PoliticsWindowController panel, Transform root, TMP_FontAsset font)
    {
        var manager = GameStateManager.inst;
        var messages = MessageManager.inst;
        if (!panel.isActiveAndEnabled || manager == null || manager.GameState == null ||
            messages == null || messages.IsShowing || root.Find(PickerName) != null) return;

        var state = manager.GameState;
        var date = state.date;
        var leader = state.gameCharacter;
        var roster = ReadRoster(panel, state);
        if (roster.Count == 0)
        {
            Notice(L("当前筛选没有可改派的人物。", "В текущем списке нет доступных политиков.",
                "No politicians in the filtered list can switch factions."));
            return;
        }

        ColdWarDirectFaction.ShowPicker(root, PickerName, font, Title(),
            string.Format(L("按当前筛选批量改派 · 可选 {0} 人\n每改派 1 人花费 100 政治点，目标派系的现有成员自动跳过。",
                "В текущем списке {0} доступных политиков.\n100 ПО за человека. Члены выбранной фракции пропускаются.",
                "Current filters match {0} eligible politicians.\n100 PP per switch. Members of the chosen faction are skipped."), roster.Count),
            state, ColdWarDirectFaction.Choices(null), to => CountSwitches(roster, to),
            type =>
            {
                if (!IsCurrent(panel, state, date, leader)) return;
                if (!SameRoster(roster, ReadRoster(panel, state))) { Changed(); return; }
                Confirm(panel, state, date, leader, roster, type);
            });
    }

    private static void Confirm(PoliticsWindowController panel, GameState state, DateTime date, Characters leader,
        List<Target> roster, ConspiracyType type)
    {
        var to = ConspiracyUtils.GetFactionTrait(type).Value;
        var targets = roster.FindAll(p => p.From != to);
        if (targets.Count == 0) return;
        int cost = targets.Count * ColdWarDirectFaction.Cost;
        if (!(state.PoliticalPower >= cost)) { Shortfall(state, targets.Count, cost); return; }

        bool banned = ColdWarDirectFaction.IsBanned(state, to);
        string faction = ColdWarDirectFaction.FactionName(state, to);
        string text = string.Format(L(
            "将当前筛选中的 {0} 人转入「{1}」，合计花费 {2:N0} 政治点。\n同派跳过 {3} 人。改派时保留职务和政治局席位。\n当前 {4:N2}，确认后剩余 {5:N2}。",
            "Перевести {0} политиков из текущего списка во фракцию «{1}» за {2:N0} ПО.\nУже в этой фракции: {3}. Должности и места в Политбюро сохраняются.\nСейчас {4:N2}, после оплаты {5:N2}.",
            "Switch {0} politicians matching the current filters to {1} for {2:N0} PP.\nSkip {3} already in that faction. Posts and Politburo seats are retained at the switch.\nAvailable {4:N2}, remaining {5:N2}."),
            targets.Count, faction, cost, roster.Count - targets.Count, state.PoliticalPower, state.PoliticalPower - cost);
        if (banned)
            text += "\n\n" + L("该派系处于取缔状态，改派后仍受游戏原有的派系禁令约束。",
                "Фракция запрещена. Ограничения запрета остаются в силе.",
                "This faction is banned. Its in-game restrictions still apply.");

        bool handled = false;
        MessageManager.inst.AddMessage(new MessageManager.Message
        {
            headerText = Title(),
            messageText = text,
            buttonsNumber = 2,
            firstButtonText = L("确认改派", "Подтвердить", "Confirm switch"),
            secondButtonText = L("取消", "Отмена", "Cancel"),
            backPressesSecond = true,
            skipJournal = true,
            callBackReceiver = delegate(int pressed)
            {
                if (handled) return;
                handled = true;
                if (pressed != 0 || !IsCurrent(panel, state, date, leader)) return;
                if (!SameRoster(roster, ReadRoster(panel, state)) || ColdWarDirectFaction.IsBanned(state, to) != banned)
                {
                    Changed();
                    return;
                }
                if (!(state.PoliticalPower >= cost)) { Shortfall(state, targets.Count, cost); return; }
                if (!SwitchEveryone(state, targets, type, to))
                {
                    Notice(L("批量改派未完成，政治点未扣除。", "Перевод не выполнен. Очки не списаны.",
                        "The batch did not complete. No political power was charged."));
                    return;
                }
                state.PoliticalPower -= cost;
                panel.Repaint();
                Notice(string.Format(L("已将 {0} 人转入「{1}」，花费 {2:N0} 政治点。",
                    "{0} политиков перешли во фракцию «{1}». Потрачено {2:N0} ПО.",
                    "Switched {0} politicians to {1}. Spent {2:N0} PP."), targets.Count, faction, cost));
            }
        });
    }

    private static bool SwitchEveryone(GameState state, List<Target> targets, ConspiracyType type, Traits to)
    {
        var before = new List<HashSet<Traits>>(targets.Count);
        try
        {
            foreach (var target in targets)
            {
                var traits = state.characters[target.Character].traits;
                before.Add(new HashSet<Traits>(traits));
                ColdWarDirectFaction.ApplyOutcome(state, target.Character, type);
                if (!traits.Contains(to) || traits.Contains(target.From))
                    throw new InvalidOperationException("Faction outcome did not change " + target.Character);
            }
            return true;
        }
        catch (Exception error)
        {
            // The native outcome changes only the target's faction trait for an untracked conspiracy.
            for (int i = 0; i < before.Count; i++)
            {
                var traits = state.characters[targets[i].Character].traits;
                traits.Clear();
                traits.UnionWith(before[i]);
            }
            Debug.LogException(error);
            return false;
        }
    }

    private static List<Target> ReadRoster(PoliticsWindowController panel, GameState state)
    {
        // The game populates the full filtered list before painting individual cards.
        var shown = (List<Characters>)ShownPolitics.GetValue(panel);
        var roster = new List<Target>(shown.Count);
        foreach (Characters character in shown)
        {
            Traits from;
            if (ColdWarDirectFaction.TryGetCurrent(state, character, out from))
                roster.Add(new Target(character, from));
        }
        roster.Sort((a, b) => a.Character.CompareTo(b.Character));
        return roster;
    }

    private static bool SameRoster(List<Target> before, List<Target> after)
    {
        if (before.Count != after.Count) return false;
        for (int i = 0; i < before.Count; i++)
            if (before[i].Character != after[i].Character || before[i].From != after[i].From) return false;
        return true;
    }

    private static int CountSwitches(List<Target> roster, Traits to)
    {
        int count = 0;
        foreach (var member in roster)
            if (member.From != to) count++;
        return count;
    }

    private static bool IsCurrent(PoliticsWindowController panel, GameState state, DateTime date, Characters leader)
    {
        return panel != null && panel.isActiveAndEnabled && GameStateManager.inst != null &&
            ReferenceEquals(GameStateManager.inst.GameState, state) && state.date == date && state.gameCharacter == leader;
    }

    private static void Shortfall(GameState state, int people, int cost)
    {
        Notice(string.Format(L("改派 {0} 人需要 {1:N0} 政治点。当前 {2:N2}，还差 {3:N2}。",
            "Для перевода {0} политиков нужно {1:N0} ПО. Сейчас {2:N2}, не хватает {3:N2}.",
            "Switching {0} politicians costs {1:N0} PP. Available {2:N2}, short by {3:N2}."),
            people, cost, state.PoliticalPower, cost - state.PoliticalPower));
    }

    private static void Changed()
    {
        Notice(L("当前名单或派系状态已变化，请重新选择后再确认。",
            "Список или статус фракции изменились. Выберите заново.",
            "The roster or faction status changed. Choose again."));
    }

    private static void Notice(string text)
    {
        MessageManager.inst.AddMessage(new MessageManager.Message(text, Title(), L("确定", "ОК", "OK")) { skipJournal = true });
    }

    private static string Title() { return L("批量改派", "Смена фракции группы", "Batch switch faction"); }
    private static string L(string zh, string ru, string en) { return ColdWarMassBribe.L(zh, ru, en); }

    private struct Target
    {
        internal readonly Characters Character;
        internal readonly Traits From;

        internal Target(Characters character, Traits from)
        {
            Character = character;
            From = from;
        }
    }
}
