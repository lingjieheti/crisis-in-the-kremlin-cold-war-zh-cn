using System;
using System.Collections.Generic;
using System.Linq;
using Backend.Gamedesign;
using Backend.Gamedesign.DiplomacyButtonsSystem;
using Backend.Gamedesign.DiplomacyButtonsSystem.Utils;
using Backend.Gamedesign.Utils;
using Backend.Managers;
using Backend.Mod.DataContent;
using Frontend.Map;
using Frontend.MapWindow;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

internal static class ColdWarBatchDiplomacy
{
    private const int Trade = 2, Aid = 11, Investment = 55, Support = 58;
    private const string Row = "ColdWarBatchDiplomacyRow", Picker = "ColdWarCooperationPicker";

    internal static void Install(Harmony harmony)
    {
        harmony.Patch(AccessTools.DeclaredMethod(typeof(CountryInfoPanelController), "RepaintButtons"),
            postfix: new HarmonyMethod(typeof(ColdWarBatchDiplomacy), "Attach"));
    }

    private static void Attach(CountryInfoPanelController __instance, List<GameObject> ___diplomacyButtons,
        int ___selectedButtonsType)
    {
        if (___diplomacyButtons == null || ___diplomacyButtons.Count == 0 || ___diplomacyButtons[0] == null) return;
        var template = ___diplomacyButtons[0].transform;
        var parent = template.parent;
        bool economic = ___selectedButtonsType == (int)DiplomacyButtonDrawInfo.DiplomacyButtonType.Economic;
        var existing = parent.Find(Row);
        if (existing != null)
        {
            existing.gameObject.SetActive(economic);
            return;
        }
        if (!economic) return;

        // Leave the game's button pool, event handlers and multi-selection intact.
        var caption = template.GetComponentInChildren<TextMeshProUGUI>(true);
        if (caption == null) return;
        var font = caption.font;
        var row = new GameObject(Row, typeof(RectTransform), typeof(LayoutElement));
        row.transform.SetParent(parent, false);
        row.transform.SetAsFirstSibling();
        ((RectTransform)row.transform).sizeDelta = new Vector2(430f, 50f);
        var layout = row.GetComponent<LayoutElement>();
        layout.layoutPriority = 100;
        layout.minWidth = layout.preferredWidth = 430f;
        layout.minHeight = layout.preferredHeight = 50f;
        var trade = ColdWarDirectFaction.MakeButton(row.transform, "ColdWarTradeAll", Title(Trade), font,
            new Vector2(-105f, 0f), new Vector2(200f, 50f), () => Request(__instance, Trade));
        var cooperate = ColdWarDirectFaction.MakeButton(row.transform, "ColdWarCooperate", Cooperation(), font,
            new Vector2(105f, 0f), new Vector2(200f, 50f), () => Choose(__instance, font));
        trade.GetComponentInChildren<TextMeshProUGUI>(true).fontSizeMax = 26f;
        cooperate.GetComponentInChildren<TextMeshProUGUI>(true).fontSizeMax = 26f;
    }

    private static void Choose(CountryInfoPanelController panel, TMP_FontAsset font)
    {
        if (panel == null || !panel.isActiveAndEnabled || MessageManager.inst.IsShowing) return;
        var root = panel.GetComponentInParent<Canvas>().rootCanvas.transform;
        if (root.Find(Picker) != null) return;
        var plate = ColdWarDirectFaction.CreatePicker(root, Picker, font, Cooperation(),
            L("选择一项，查看所有符合条件的国家和总费用。", "Выберите действие для просмотра стран и расходов.",
              "Choose an action to preview eligible countries and total cost."), 630f, 364f);
        var overlay = plate.parent.gameObject;
        int index = 0;
        foreach (int choice in new[] { Aid, Investment, Support })
        {
            int id = choice;
            string unit = id == Support ? L("政治资本", "политкап.", "political power") : L("储备", "резерв", "reserves");
            var text = string.Format(L("{0}    每国 {1} {2}", "{0}   {1} {2} на страну", "{0}   {1} {2} per country"),
                Title(id), id == Aid ? 10 : 25, unit);
            ColdWarDirectFaction.MakeButton(plate, "ColdWarCooperate" + id, text, font,
                new Vector2(0f, 48f - 56f * index++), new Vector2(554f, 46f), delegate
                {
                    ColdWarDirectFaction.Close(overlay);
                    if (panel != null && panel.isActiveAndEnabled) Request(panel, id);
                });
        }
        ColdWarDirectFaction.MakeButton(plate, "ColdWarCooperateCancel", Cancel(), font,
            new Vector2(0f, -132f), new Vector2(200f, 42f), () => ColdWarDirectFaction.Close(overlay));
    }

    private sealed class Plan
    {
        internal readonly List<Countries> Targets = new List<Countries>();
        internal float Reserve, Power;
        internal bool Affordable(GameState state)
        {
            return (Reserve == 0 || state.Reserve >= Reserve) && (Power == 0 || state.PoliticalPower >= Power);
        }
    }

    private static bool Eligible(GameState state, int id, Countries target)
    {
        if (!CountrySelectionUtils.IsSelectable(state, target)) return false;
        // Trade is a toggle. Even asking for its tooltip can synchronize the two records.
        if (id == Trade && (state.countries[target].trade ||
            (state.activeDiplomacyButtons.ContainsKey(Trade) && state.activeDiplomacyButtons[Trade].ContainsKey(target))))
            return false;
        var button = DiplomacyButtonsManager.inst.GetButton(id);
        if (button == null || !button.CheckDisplayConditions(state, target)) return false;
        var info = button.GetButtonDrawInfo(state, target);
        return info != null && info.conditionsMet && info.isActive;
    }

    private static Plan Build(GameState state, int id)
    {
        var plan = new Plan();
        if ((id != Trade && id != Aid && id != Investment && id != Support) ||
            ModWarsUtils.IsContentMuted(ModWarContent.DiplomacyButton, id)) return plan;
        var selection = CountryUtils.MultiSelectionContext;
        try
        {
            CountryUtils.MultiSelectionContext = null;
            foreach (var country in state.countries.Keys.OrderBy(c => (int)c))
            {
                if (!Eligible(state, id, country)) continue;
                plan.Targets.Add(country);
                if (id == Trade)
                {
                    int cost = 3 * CountryUtils.GetTradeValue(state, country);
                    plan.Reserve += cost;
                    plan.Power += cost;
                }
                else if (id == Support) plan.Power += 25;
                else plan.Reserve += id == Aid ? 10 : 25;
            }
            return plan;
        }
        finally { CountryUtils.MultiSelectionContext = selection; }
    }

    private static string Preview(GameState state, int id, Plan plan)
    {
        string text = string.Format(L("全部可用国家，共 {0} 国", "Все доступные страны ({0})", "All eligible countries ({0})"),
            plan.Targets.Count);
        if (plan.Reserve > 0)
            text += string.Format(L("\n储备支出 {0}，现有 {1:0.##}", "\nРезерв: {0} из {1:0.##}", "\nReserves: {0} of {1:0.##}"), plan.Reserve, state.Reserve);
        if (plan.Power > 0)
            text += string.Format(L("\n政治资本支出 {0}，现有 {1:0.##}", "\nПолиткапитал: {0} из {1:0.##}", "\nPolitical power: {0} of {1:0.##}"), plan.Power, state.PoliticalPower);
        if (id == Trade)
        {
            text += string.Format(L("\n贸易量 {0:0.##}，新增权重 {1}，上限 {2:0.##}\n只签新协定，保留已有协定。",
                "\nТорговля: {0:0.##}, новый вес {1}, лимит {2:0.##}\nТолько новые соглашения.",
                "\nTrade: {0:0.##}, added weight {1}, limit {2:0.##}\nExisting agreements stay in place."),
                CountryUtils.GetSumOfTradeValues(state), plan.Reserve / 3, CountryUtils.GetTradeLimit(state));
        }
        else text += L("\n一次性支出，按游戏规则冷却 3 个月。", "\nРазово. Перерыв 3 месяца.", "\nOne-time cost. 3-month cooldown.");

        // The game's short enumeration hides every name after the sixth.
        var selection = CountryUtils.MultiSelectionContext;
        try
        {
            CountryUtils.MultiSelectionContext = null;
            return text + "\n\n" + string.Join(L("、", ", ", ", "),
                plan.Targets.Select(c => CountryUtils.GetCountryName(state, c)));
        }
        finally { CountryUtils.MultiSelectionContext = selection; }
    }

    private static void Request(CountryInfoPanelController panel, int id)
    {
        var manager = GameStateManager.inst;
        if (manager == null || manager.GameState == null || MessageManager.inst == null ||
            MessageManager.inst.IsShowing || DiplomacyButtonsManager.inst == null) return;
        var state = manager.GameState;
        var date = state.date;
        var player = state.playerCountry;
        var reserve = state.Reserve;
        var power = state.PoliticalPower;
        var plan = Build(state, id);
        if (plan.Targets.Count == 0)
        {
            Notice(id, id == Trade
                ? L("没有可新签贸易协定的国家。已有协定保持不变。", "Нет новых доступных соглашений.", "No new trade agreements available.")
                : L("没有符合条件的国家，请检查资源和冷却期。", "Нет доступных стран. Проверьте ресурсы и сроки.", "No eligible countries. Check resources and cooldowns."));
            return;
        }
        var text = Preview(state, id, plan);
        if (!plan.Affordable(state))
        {
            Notice(id, L("整批资源不足，未执行。\n", "Недостаточно ресурсов. Отмена.\n", "Insufficient resources. Nothing spent.\n") + text);
            return;
        }
        bool handled = false;
        Show(new MessageManager.Message
        {
            headerText = Title(id), messageText = text, buttonsNumber = 2,
            firstButtonText = id == Trade ? L("确认签约", "Подписать", "Sign") : L("确认执行", "Применить", "Confirm"),
            secondButtonText = Cancel(), backPressesSecond = true, skipJournal = true,
            callBackReceiver = delegate(int clicked)
            {
                if (handled) return;
                handled = true;
                if (clicked != 0 || manager == null || !ReferenceEquals(state, manager.GameState) ||
                    (!ReferenceEquals(panel, null) && (panel == null || !panel.isActiveAndEnabled))) return;
                var current = Build(state, id);
                if (state.date != date || state.playerCountry != player || reserve != state.Reserve ||
                    power != state.PoliticalPower || !current.Affordable(state) || current.Reserve != plan.Reserve ||
                    current.Power != plan.Power || !current.Targets.SequenceEqual(plan.Targets))
                {
                    Notice(id, L("条件已变化，未执行。请重新确认。", "Условия изменились. Повторите запрос.", "Conditions changed. Please review again."));
                    return;
                }
                Execute(panel, state, id, plan);
            }
        });
    }

    private static void Execute(CountryInfoPanelController panel, GameState state, int id, Plan plan)
    {
        int done = 0;
        var selection = CountryUtils.MultiSelectionContext;
        try
        {
            CountryUtils.MultiSelectionContext = null;
            foreach (var country in plan.Targets)
            {
                if ((SuperEventManager.inst != null && SuperEventManager.inst.IsOpen) ||
                    !ReferenceEquals(GameStateManager.inst.GameState, state) || !Eligible(state, id, country)) break;
                // Use the native single-country action for costs, relations, treaties and cooldowns.
                DiplomacyButtonsManager.inst.DoButton(state, country, id);
                done++;
            }
        }
        finally { CountryUtils.MultiSelectionContext = selection; }
        if (panel != null && panel.isActiveAndEnabled)
        {
            var fields = Traverse.Create(panel);
            fields.Field("multiOwnDrawCache").GetValue<DiplomacyButtonsManager.MultiSelectionDrawCache>().Clear();
            fields.Field("windowController").GetValue<MapWindowController>().Repaint(true);
        }
        Notice(id, string.Format(L("已完成 {0} / {1} 国。", "Выполнено: {0} из {1}.", "Completed {0} of {1} countries."), done, plan.Targets.Count));
    }

    private static void Show(MessageManager.Message message)
    {
        var manager = MessageManager.inst;
        bool queued = manager.IsShowing;
        manager.AddMessage(message);
        // The shared dialog retains its previous scroll offset. Always open a new
        // preview at the price, without scrolling an unrelated message in front.
        if (queued) return;
        var scroll = manager.GetComponentInChildren<ScrollRect>();
        if (scroll == null || scroll.content == null) return;
        Canvas.ForceUpdateCanvases();
        scroll.StopMovement();
        scroll.verticalNormalizedPosition = 1f;
    }

    private static void Notice(int id, string text)
    {
        Show(new MessageManager.Message(text, Title(id), L("确定", "ОК", "OK")) { skipJournal = true });
    }

    private static string Title(int id)
    {
        switch (id)
        {
            case Trade: return L("一键贸易", "Торговля", "Trade with all");
            case Aid: return L("财政援助", "Финансовая помощь", "Financial aid");
            case Investment: return L("基建投资", "Инвестиции в инфраструктуру", "Infrastructure investment");
            case Support: return L("政治支持", "Политическая поддержка", "Political support");
            default: throw new ArgumentOutOfRangeException("id");
        }
    }

    private static string Cooperation() { return L("批量合作", "Сотрудничество", "Cooperation"); }
    private static string Cancel() { return L("取消", "Отмена", "Cancel"); }
    private static string L(string zh, string ru, string en) { return ColdWarMassBribe.L(zh, ru, en); }
}
