using System;
using System.Collections.Generic;
using Backend.Gamedesign;
using Backend.Gamedesign.Utils;
using Backend.Managers;
using Frontend.PoliticsWindow;
using TMPro;
using UnityEngine;
using BanState = Backend.Gamedesign.FactionState.FactionBanState;

internal static class ColdWarUnban
{
    private const string Picker = "ColdWarUnbanPicker";

    internal static void Attach(PoliticsWindowController panel, Transform root, TMP_FontAsset font, RectTransform batch)
    {
        var button = ColdWarDirectFaction.MakeButton(batch.parent, "ColdWarUnbanButton", Title(), font,
            Vector2.zero, batch.sizeDelta, () => Open(panel, root, font));
        var rect = (RectTransform)button.transform;
        rect.anchorMin = batch.anchorMin;
        rect.anchorMax = batch.anchorMax;
        rect.pivot = batch.pivot;
        rect.anchoredPosition = batch.anchoredPosition - new Vector2(batch.rect.width + 14f, 0f);
    }

    private static List<Factions> Banned(GameState state)
    {
        var list = new List<Factions>();
        foreach (var pair in state.factionsStates)
            if (pair.Value.factionBanState == BanState.Banned) list.Add(pair.Key);
        list.Sort();
        return list;
    }

    private static string DisplayName(GameState state, Factions faction, bool twoLines = false)
    {
        var name = HighCouncilUtils.GetFactionName(state, faction, false);
        if (state.partyStates == null || !state.partyStates.ContainsKey(faction)) return name;
        var party = HighCouncilUtils.GetCurrentFactionName(state, faction, false, false);
        if (string.IsNullOrEmpty(party) || party == name) return name;
        return party + (twoLines ? "\n(" : " (") + name + ")";
    }

    private static void Open(PoliticsWindowController panel, Transform root, TMP_FontAsset font)
    {
        var manager = GameStateManager.inst;
        if (panel == null || !panel.isActiveAndEnabled || manager == null || manager.GameState == null ||
            MessageManager.inst == null || MessageManager.inst.IsShowing || root == null || root.Find(Picker) != null) return;

        var state = manager.GameState;
        var banned = Banned(state);
        if (banned.Count == 0)
        {
            Notice(L("当前没有被取缔的党派。", "Сейчас нет запрещённых фракций.", "No factions are currently banned."));
            return;
        }

        var date = state.date;
        var leader = state.gameCharacter;
        var summary = L("选择要解禁的党派。解禁不消耗政治点。", "Выберите фракцию. Политические очки не расходуются.",
            "Choose a faction. Lifting a ban costs no political power.");
        float height = 174f + 54f * ((banned.Count + 1) / 2);
        var plate = ColdWarDirectFaction.CreatePicker(root, Picker, font, Title(), summary, 640f, height);
        var overlay = plate.parent.gameObject;
        Action<Factions?> choose = selected =>
        {
            if (!overlay || !overlay.activeSelf) return;
            ColdWarDirectFaction.Close(overlay);
            if (!Current(panel, state, date, leader) || MessageManager.inst.IsShowing) return;
            var targets = selected.HasValue ? new List<Factions> { selected.Value } : banned;
            Confirm(panel, state, date, leader, targets, !selected.HasValue);
        };

        for (int i = 0; i < banned.Count; i++)
        {
            var faction = banned[i];
            float x = i % 2 == 1 ? 154f : (i == banned.Count - 1 ? 0f : -154f);
            ColdWarDirectFaction.MakeButton(plate, "ColdWarUnbanChoice" + (int)faction,
                DisplayName(state, faction, true), font, new Vector2(x, height / 2f - 133f - 54f * (i / 2)),
                new Vector2(296f, 46f), () => choose(faction));
        }
        float y = 34f - height / 2f;
        if (banned.Count > 1)
            ColdWarDirectFaction.MakeButton(plate, "ColdWarUnbanAll",
                L("全部解禁", "Снять все запреты", "Lift all bans"), font,
                new Vector2(-110f, y), new Vector2(202f, 38f), () => choose(null));
        ColdWarDirectFaction.MakeButton(plate, "ColdWarFactionClose", L("取消", "Отмена", "Cancel"), font,
            new Vector2(banned.Count > 1 ? 110f : 0f, y), new Vector2(202f, 38f), () => ColdWarDirectFaction.Close(overlay));
    }

    private static bool Current(PoliticsWindowController panel, GameState state, DateTime date, Characters leader)
    {
        return panel != null && panel.isActiveAndEnabled && GameStateManager.inst != null &&
            ReferenceEquals(GameStateManager.inst.GameState, state) && state.date == date && state.gameCharacter == leader;
    }

    private static bool StillBanned(GameState state, List<Factions> targets, bool all)
    {
        var now = Banned(state);
        return (!all || now.Count == targets.Count) && targets.TrueForAll(now.Contains);
    }

    private static void Confirm(PoliticsWindowController panel, GameState state, DateTime date, Characters leader,
        List<Factions> targets, bool all)
    {
        if (!StillBanned(state, targets, all)) { Changed(); return; }
        string label = all ? string.Format(L("全部 {0} 个党派", "всех фракций ({0})", "all {0} factions"), targets.Count)
                           : DisplayName(state, targets[0]);
        string text = string.Format(L(
            "确认解禁「{0}」？\n不扣政治点，人物好感、归属和职务不变。\n议席显示按游戏规则更新。\n后续法律或剧情仍可能重新取缔。",
            "Снять запрет для {0}?\nБез затрат и смены отношений, фракций или должностей.\nОтображение мест обновится по правилам игры.\nЗаконы или события могут вернуть запрет.",
            "Lift the ban on {0}?\nNo cost. Opinions, membership and posts stay unchanged.\nThe game may recalculate displayed seats.\nLaws or events may impose another ban."), label);
        bool handled = false;
        MessageManager.inst.AddMessage(new MessageManager.Message
        {
            headerText = Title(),
            messageText = text,
            buttonsNumber = 2,
            firstButtonText = L("确认解禁", "Снять запрет", "Lift ban"),
            secondButtonText = L("取消", "Отмена", "Cancel"),
            backPressesSecond = true,
            skipJournal = true,
            callBackReceiver = delegate(int clicked)
            {
                if (handled) return;
                handled = true;
                if (clicked != 0 || !Current(panel, state, date, leader)) return;
                if (!StillBanned(state, targets, all)) { Changed(); return; }

                // ChangeFactionBanState also grants opinion and can end managed democracy.
                // Only lift the ban, as the game's AddFactionLegal effect does.
                foreach (var target in targets)
                    state.factionsStates[target].factionBanState = BanState.Legal;
                panel.Repaint();
                Notice(string.Format(L("已解禁「{0}」。", "Запрет снят для {0}.", "Ban lifted for {0}."), label));
            }
        });
    }

    private static void Changed()
    {
        Notice(L("禁令已变化，请重新选择。", "Список запретов изменился. Выберите заново.", "The bans changed. Please choose again."));
    }

    private static void Notice(string text)
    {
        MessageManager.inst.AddMessage(new MessageManager.Message(text, Title(), L("确定", "ОК", "OK")) { skipJournal = true });
    }

    private static string Title() { return L("解禁党派", "Снять запрет", "Unban factions"); }
    private static string L(string zh, string ru, string en) { return ColdWarMassBribe.L(zh, ru, en); }
}
