using System;
using System.Collections.Generic;
using Backend.Gamedesign;
using Backend.Gamedesign.Utils;
using Backend.Managers;
using Offer = ColdWarLawBribes.Offer;
using Status = ColdWarLawBribes.Status;

internal sealed class ColdWarLawBribeText
{
    private readonly bool chinese;
    private readonly bool russian;
    private readonly Status kind;
    private readonly int fee, lawCost, politicalCost, reserve;
    private readonly bool transition;
    internal readonly string Title;
    internal readonly string Caption;
    internal readonly string Body;

    internal static ColdWarLawBribeText For(Offer offer, ColdWarLawBribeText previous)
    {
        var language = LanguageManager.inst;
        string code = language == null ? "" : language.CurrentCode ?? "";
        // The local Chinese translation may occupy the Russian language slot.
        bool zh = code.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ||
            (language != null && HasChinese(language["doctrines_window", "bribe_button_header"]));
        bool ru = code.StartsWith("ru", StringComparison.OrdinalIgnoreCase);
        if (previous != null && previous.chinese == zh && previous.russian == ru && previous.Matches(offer))
            return previous;
        return new ColdWarLawBribeText(offer, zh, ru);
    }

    // Cache only text with a complete, small set of inputs. A live state object can
    // change in place. Never reuse a blockers list, a transition date or a quote.
    private bool Matches(Offer offer)
    {
        if (offer == null || offer.Status != kind) return false;
        switch (kind)
        {
            case Status.Ready:
            case Status.ShortOfMoney:
                return fee == offer.Fee && lawCost == offer.LawTreasuryCost &&
                    politicalCost == offer.PoliticalCost && reserve == offer.State.Reserve &&
                    (kind != Status.Ready || transition == offer.Doctrine.SupportsTransition);
            case Status.Current:
            case Status.NoVote:
            case Status.FreeMode:
            case Status.EnoughVotes:
            case Status.NoVoters:
                return true;
            default:
                return false;
        }
    }

    private ColdWarLawBribeText(Offer offer, bool zh, bool ru)
    {
        chinese = zh;
        russian = ru;
        Title = L("一键贿赂并通过", "Подкупить и принять", "Bribe & Pass");
        var lines = new List<string>();
        kind = offer == null ? Status.Unavailable : offer.Status;
        if (kind == Status.Ready || kind == Status.ShortOfMoney)
        {
            fee = offer.Fee;
            lawCost = offer.LawTreasuryCost;
            politicalCost = offer.PoliticalCost;
            reserve = offer.State.Reserve;
            transition = kind == Status.Ready && offer.Doctrine.SupportsTransition;
        }
        switch (kind)
        {
            case Status.Ready:
                Caption = L("额外国库 −", "Доплата −", "Extra cost −") + offer.Fee;
                if (transition)
                    lines.Add(L("通过后将开始渐进过渡。", "Начнётся постепенный переход.", "Starts a gradual transition."));
                AddPrice(offer, lines);
                break;
            case Status.ShortOfMoney:
                long shortfall = (long)offer.Fee + offer.LawTreasuryCost - offer.State.Reserve;
                Caption = shortfall > 0 ? L("还差 ", "Не хватает ", "Short by ") + shortfall :
                    L("国库不足", "Мало средств", "Low treasury");
                AddPrice(offer, lines);
                break;
            case Status.Blocked:
                Caption = offer.State.activeModificators.ContainsKey(91)
                    ? L("入职适应期", "Адаптация", "Settling in")
                    : L("悬停查看条件", "См. условия", "Hover for details");
                AddBlockers(offer, lines);
                break;
            case Status.Current:
                Caption = L("当前法律", "Уже действует", "Already in force");
                lines.Add(L("该选项已生效，请选择其他方案。", "Этот вариант уже действует. Выберите другой.",
                    "This option is already in force. Select another one."));
                break;
            case Status.Changing:
                Caption = L("正在过渡", "Идёт переход", "In transition");
                lines.Add(L("这项法律正在过渡，预计结束于 ", "Переход завершится ", "Transition ends on ") +
                    Date(offer.State.doctrineTransitions[offer.Law].transitionEndDate));
                break;
            case Status.NoVote:
                Caption = L("无需表决", "Без голосования", "No vote needed");
                lines.Add(L("当前制度由领袖直接决定，请使用原有通过按钮。", "Решает правитель. Используйте обычную кнопку.",
                    "The ruler decides directly. Use the normal enactment button."));
                break;
            case Status.FreeMode:
                Caption = L("无需贿赂", "Подкуп не нужен", "No bribe needed");
                lines.Add(L("已开启忽略立法条件，可直接按原流程通过。", "Проверка условий отключена. Примите закон обычным способом.",
                    "Law requirements are disabled. Use the normal enactment button."));
                break;
            case Status.EnoughVotes:
                Caption = L("票数已够", "Голосов хватает", "Enough votes");
                lines.Add(L("支持已足够，按原流程通过即可，省下贿赂费。", "Голосов достаточно. Примите закон без подкупа.",
                    "You have enough support. Pass the law normally without a bribe."));
                break;
            case Status.NoVoters:
                Caption = L("暂无有效票", "Нет голосов", "No valid votes");
                lines.Add(L("当前没有可计入的选票，无法补票。", "Нет голосов для подкупа.", "There are no eligible votes to buy."));
                break;
            default:
                Caption = L("请选择方案", "Выберите закон", "Select an option");
                lines.Add(L("请先选择要改成的法律选项。", "Сначала выберите новый вариант закона.", "Select the proposed law first."));
                var manager = GameStateManager.inst;
                if (manager != null && manager.GameState != null && !manager.GameState.ignoreConditionsDoctrine)
                    AddProbation(manager.GameState, lines);
                break;
        }
        Body = lines.Count == 1 ? lines[0] : string.Join("\n", lines);
    }

    private void AddProbation(GameState state, List<string> lines)
    {
        ModificatorState period;
        if (!state.activeModificators.TryGetValue(91, out period)) return;
        string reason = L("入职适应期尚未解除", "Период адаптации ещё действует", "Settling-in period is still active");
        if (period != null && period.endingDate.HasValue)
        {
            var end = period.endingDate.Value;
            reason += L("，到期日 ", ". Срок до ", ". Expires ") + Date(end);
            // TickModifs removes expired entries only at the first monthly tick strictly after the end date.
            if (end.Year < 9999 || end.Month < 12)
            {
                var tick = new DateTime(end.Year, end.Month, 1).AddMonths(1);
                if (tick >= state.date)
                    reason += "\n" + L("预计在 " + Date(tick) + " 月结时解除。", "Ожидаемое снятие " + Date(tick),
                        "Expected removal at the monthly tick on " + Date(tick));
            }
        }
        lines.Add(reason);
    }

    private void AddBlockers(Offer offer, List<string> lines)
    {
        var state = offer.State;
        var language = LanguageManager.inst;
        AddProbation(state, lines);
        DateTime until;
        bool cooling = state.doctrineChangeBlocks.TryGetValue(offer.Law, out until) && until > state.date;
        if (cooling)
            lines.Add(L("这项法律处于冷却期，最早可在 " + Date(until) + " 再次修改。",
                "Повторное изменение с " + Date(until), "This law can be changed again on " + Date(until)));
        if (language == null)
        {
            if (lines.Count == 0) lines.Add("Check the conditions marked in red.");
            return;
        }
        foreach (string row in ColdWarLawBribes.UnmetConditions(offer))
        {
            if (row == language["doctrines_window", "noModif"] + " «" + language["modif_names", "modif91"] + "»" ||
                (cooling && row == string.Format(language["doctrines_window", "doctrine_blocked_until"], until)))
                continue;
            if (row == language["doctrines_window", "step_limit"])
            {
                var next = DoctrineUtils.GetNextStepTowardsDoctrineState(offer.Current, offer.Target, offer.Doctrine);
                var name = DoctrineUtils.GetDoctrineVariantName(offer.Law, next);
                lines.Add(L("只能逐级修改，请先通过「" + name + "」。", "Сначала примите «" + name + "».",
                    "Change one step at a time. Pass “" + name + "” first."));
            }
            else if (row == language["doctrines_window", "pp_more"] + " " + offer.PoliticalCost + " <sprite=4>")
                lines.Add(string.Format(L("政治点数不足，需要 {0}，现有 {1:0.##}。", "Нужно {0} полит. очков, есть {1:0.##}.",
                    "Requires {0} political power. Available {1:0.##}."), offer.PoliticalCost, state.PoliticalPower));
            else if (row != language["doctrines_window", "reserve_more"] + " " + offer.LawTreasuryCost + " <sprite=9>")
                lines.Add(row);
        }
        if (state.Reserve < (long)offer.Fee + offer.LawTreasuryCost) AddPrice(offer, lines);
        if (lines.Count == 0)
            lines.Add(L("请检查法律页中标红的条件。", "Проверьте условия, выделенные красным.", "Check the conditions marked in red."));
    }

    private void AddPrice(Offer offer, List<string> lines)
    {
        long total = (long)offer.Fee + offer.LawTreasuryCost;
        long missing = total - offer.State.Reserve;
        if (missing > 0)
            lines.Add(string.Format(L("国库还差 {0}，现有 {1}，共需 {2}。", "Не хватает {0}. Есть {1}, нужно {2}.",
                "Short by {0}. Treasury {1}, required {2}."), missing, offer.State.Reserve, total));
        if (offer.Fee > 0)
            lines.Add(string.Format(L("贿赂 {0} ＋ 立法 {1} ＝ 国库 {2}", "Подкуп {0} + закон {1} = {2} из казны",
                "Bribe {0} + law {1} = {2} treasury"), offer.Fee, offer.LawTreasuryCost, total));
        if (missing <= 0 && offer.PoliticalCost > 0)
            lines.Add(L("另需政治点数 ", "Политические очки ", "Political power required ") + offer.PoliticalCost);
    }

    private static string Date(DateTime date)
    {
        return date.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);
    }

    private string L(string zh, string ru, string en)
    {
        return chinese ? zh : russian ? ru : en;
    }

    private static bool HasChinese(string value)
    {
        if (string.IsNullOrEmpty(value)) return false;
        foreach (char c in value)
            if (c >= '\u3400' && c <= '\u9fff') return true;
        return false;
    }
}
