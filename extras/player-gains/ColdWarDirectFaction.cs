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
using UnityEngine.UI;

internal static class ColdWarDirectFaction
{
    internal const int Cost = 100;
    private const string ActionName = "ColdWarDirectFactionButton";
    private const string PickerName = "ColdWarFactionPicker";
    private static readonly FieldInfo Selected = AccessTools.DeclaredField(typeof(DetailedPoliticWindowController), "selectedCharacter");

    internal static void Install(Harmony harmony)
    {
        harmony.Patch(AccessTools.DeclaredMethod(typeof(DetailedPoliticWindowController), "Repaint"),
            postfix: new HarmonyMethod(typeof(ColdWarDirectFaction), "AttachAction"));
    }

    private static void AttachAction(DetailedPoliticWindowController __instance, GameObject ___buttonsSystem,
        GameObject ___enterPolitburoButton, TextMeshProUGUI ___header)
    {
        if (__instance.gameObject.scene.name != "PoliticsWindow" || ___buttonsSystem == null ||
            ___enterPolitburoButton == null || ___header == null)
            return;

        // Reopening or selecting another dossier invalidates any abandoned picker.
        var stale = __instance.transform.Find(PickerName);
        if (stale != null) Close(stale.gameObject);
        if (___buttonsSystem.transform.Find(ActionName) != null) return;

        var reference = (RectTransform)___enterPolitburoButton.transform;
        var action = MakeButton(___buttonsSystem.transform, ActionName,
            L("贿赂改派 · 100 政治点", "Подкуп: фракция · 100 ПО", "Bribe to switch · 100 PP"),
            ___header.font, Vector2.zero, reference.sizeDelta, () => PickFaction(__instance, ___header.font));
        var rect = (RectTransform)action.transform;
        rect.anchorMin = rect.anchorMax = reference.anchorMin;
        rect.pivot = reference.pivot;
        rect.anchoredPosition = reference.anchoredPosition - new Vector2(0f, 35f);
    }

    private static void PickFaction(DetailedPoliticWindowController detail, TMP_FontAsset font)
    {
        var manager = GameStateManager.inst;
        if (manager == null || manager.GameState == null || MessageManager.inst.IsShowing ||
            detail.transform.Find(PickerName) != null) return;
        var state = manager.GameState;
        var character = (Characters)Selected.GetValue(detail);
        Traits from;
        if (!TryGetCurrent(state, character, out from))
        {
            Notice(L("当前人物无法接受改派。", "Этот политик не может сменить фракцию.", "This politician cannot switch factions."));
            return;
        }
        if (!(state.PoliticalPower >= Cost))
        {
            MissingPoints(state);
            return;
        }
        ShowPicker(detail.transform, PickerName, font, Title(),
            PoliticUtils.GetPoliticFullName(state, character) + "\n" +
            L("当前派系  ", "Текущая фракция  ", "Current faction  ") + FactionName(state, from),
            state, Choices(from), null, type =>
                Confirm(detail, state, character, from, type, ConspiracyUtils.GetFactionTrait(type).Value));
    }

    internal static RectTransform CreatePicker(Transform parent, string name, TMP_FontAsset font,
        string title, string summary, float width, float height)
    {
        var picker = new GameObject(name, typeof(RectTransform), typeof(Image));
        var overlay = (RectTransform)picker.transform;
        overlay.SetParent(parent, false);
        Stretch(overlay, 0f);
        picker.GetComponent<Image>().color = new Color32(8, 7, 4, 180);

        var frame = new GameObject("FactionOptions", typeof(RectTransform), typeof(Image));
        var plate = (RectTransform)frame.transform;
        plate.SetParent(overlay, false);
        plate.sizeDelta = new Vector2(width, height);
        frame.GetComponent<Image>().color = new Color32(58, 48, 34, 255);
        MakeText(plate, "Heading", title, font, new Vector2(0f, height / 2f - 33f), new Vector2(width - 38f, 38f), 28f);
        MakeText(plate, "CurrentFaction", summary, font, new Vector2(0f, height / 2f - 80f), new Vector2(width - 38f, 58f), 21f);
        return plate;
    }

    internal static void ShowPicker(Transform parent, string name, TMP_FontAsset font, string title, string summary,
        GameState state, List<ConspiracyType> options, Func<Traits, int> affected, Action<ConspiracyType> select)
    {
        var plate = CreatePicker(parent, name, font, title, summary, 532f, 360f);
        var picker = plate.parent.gameObject;
        for (int i = 0; i < options.Count; i++)
        {
            var type = options[i];
            var to = ConspiracyUtils.GetFactionTrait(type).Value;
            string choiceLabel = FactionName(state, to);
            if (IsBanned(state, to))
                choiceLabel += L("（取缔中）", " (запрещена)", " (banned)");
            int count = affected == null ? 1 : affected(to);
            if (affected != null)
                choiceLabel += "\n" + string.Format(L("{0} 人 · {1:N0} 政治点", "{0} чел. · {1:N0} ПО", "{0} people · {1:N0} PP"),
                    count, count * Cost);
            var button = MakeButton(plate, "ColdWarFactionChoice" + (int)type, choiceLabel, font,
                new Vector2(i % 2 == 0 ? -124f : 124f, 47f - (i / 2) * 47f), new Vector2(234f, 40f), delegate
                {
                    Close(picker);
                    select(type);
                });
            button.interactable = count > 0;
        }
        MakeButton(plate, "ColdWarFactionClose", L("取消", "Отмена", "Cancel"), font,
            new Vector2(0f, -144f), new Vector2(180f, 38f), () => Close(picker));
    }

    private static void Confirm(DetailedPoliticWindowController detail, GameState state, Characters character,
        Traits from, ConspiracyType type, Traits to)
    {
        DateTime date = state.date;
        bool banned = IsBanned(state, to);
        string text = string.Format(L(
            "花费 {0} 政治点，让 {1} 立即改派。\n{2} → {3}。\n改派时保留现有职位和政治局席位。",
            "Потратить {0} политических очков на немедленную смену фракции политика {1}.\n{2} → {3}.\nПри смене сохраняются должности и место в Политбюро.",
            "Spend {0} political power to switch {1} immediately.\n{2} → {3}.\nThey keep their posts and Politburo seat at the time of the switch."),
            Cost, PoliticUtils.GetPoliticFullName(state, character), FactionName(state, from), FactionName(state, to));
        if (banned)
            text += "\n\n" + L("该派系处于取缔状态，改派后仍受游戏原有的派系禁令约束。",
                "Фракция запрещена. Ограничения запрета остаются в силе.",
                "This faction is banned. Its in-game restrictions still apply.");
        bool answered = false;
        MessageManager.inst.AddMessage(new MessageManager.Message
        {
            headerText = Title(),
            messageText = text,
            buttonsNumber = 2,
            firstButtonText = L("确认改派", "Подтвердить", "Confirm switch"),
            secondButtonText = L("取消", "Отмена", "Cancel"),
            backPressesSecond = true,
            skipJournal = true,
            callBackReceiver = delegate(int selected)
            {
                if (answered) return;
                answered = true;
                if (selected != 0 || detail == null || !detail.isActiveAndEnabled ||
                    !ReferenceEquals(GameStateManager.inst.GameState, state) || date != state.date ||
                    (Characters)Selected.GetValue(detail) != character) return;
                Traits current;
                if (!TryGetCurrent(state, character, out current) || current != from || IsBanned(state, to) != banned)
                {
                    Notice(L("人物或派系状态已变化，请重新选择。", "Положение изменилось. Выберите фракцию заново.",
                        "The politician or faction changed. Choose again."));
                    return;
                }
                if (!(state.PoliticalPower >= Cost))
                {
                    MissingPoints(state);
                    return;
                }
                ApplyOutcome(state, character, type);
                if (PoliticUtils.GetFactionFromPolitician(state, character) != PoliticUtils.GetFactionFromTrait(to)) return;
                state.PoliticalPower -= Cost;
                var politics = UnityEngine.Object.FindObjectOfType<PoliticsWindowController>();
                if (politics != null) politics.Repaint();
                detail.ChangeCharacter(character);
                Notice(string.Format(L("{0} 已加入 {1}。花费 {2} 政治点。", "{0}: новая фракция — {1}. Потрачено {2} ПО.",
                    "{0} joined {1}. Spent {2} political power."), PoliticUtils.GetPoliticFullName(state, character), FactionName(state, to), Cost));
            }
        });
    }

    internal static void ApplyOutcome(GameState state, Characters character, ConspiracyType type)
    {
        // Use the native outcome without adding a pending conspiracy or a success-history entry.
        ConspiracyUtils.EndConspiracy(state, new ConspiracyInfo
        {
            type = type,
            leader = state.gameCharacter,
            conspiracyPoliticTarget = character,
            dateStart = state.date,
            power = 100f
        }, true);
    }

    internal static bool TryGetCurrent(GameState state, Characters character, out Traits current)
    {
        current = default(Traits);
        Backend.Gamedesign.CharacterInfo info;
        if (character == state.gameCharacter || !state.characters.TryGetValue(character, out info) ||
            info.status != Backend.Gamedesign.CharacterInfo.PoliticStatus.Alive ||
            SteamCardEffectsUtils.IsHardConspiracyRulesActive(state) ||
            SteamCardEffectsUtils.IsCharacterProtectedBySquaw(state, character)) return false;
        int count = 0;
        foreach (var trait in info.traits)
        {
            if (trait < Traits.ProSocialPatriot || trait > Traits.ProNationalDemocrat) continue;
            current = trait;
            count++;
        }
        return count == 1;
    }

    internal static List<ConspiracyType> Choices(Traits? current)
    {
        var options = new List<ConspiracyType>();
        for (var type = ConspiracyType.ChangeFactionSocPat; type <= ConspiracyType.ChangeFactionDem; type++)
        {
            var trait = ConspiracyUtils.GetFactionTrait(type);
            if (trait.HasValue && trait.Value != current) options.Add(type);
        }
        return options;
    }

    internal static bool IsBanned(GameState state, Traits trait)
    {
        FactionState faction;
        return state.factionsStates.TryGetValue(PoliticUtils.GetFactionFromTrait(trait), out faction) &&
            faction.factionBanState == FactionState.FactionBanState.Banned;
    }

    internal static string FactionName(GameState state, Traits trait)
    {
        return HighCouncilUtils.GetFactionName(state, PoliticUtils.GetFactionFromTrait(trait));
    }

    internal static Button MakeButton(Transform parent, string name, string text, TMP_FontAsset font,
        Vector2 position, Vector2 size, UnityEngine.Events.UnityAction click)
    {
        var item = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
        var rect = (RectTransform)item.transform;
        rect.SetParent(parent, false);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        var button = item.GetComponent<Button>();
        button.targetGraphic = item.GetComponent<Image>();
        var colors = button.colors;
        colors.normalColor = new Color32(110, 85, 44, 255);
        colors.highlightedColor = new Color32(150, 118, 65, 255);
        colors.selectedColor = colors.highlightedColor;
        colors.pressedColor = new Color32(82, 64, 37, 255);
        colors.fadeDuration = 0.08f;
        button.colors = colors;
        var label = MakeText(rect, "Caption", text, font, Vector2.zero, size, 20f);
        Stretch(label.rectTransform, 6f);
        button.onClick.AddListener(click);
        return button;
    }

    private static TextMeshProUGUI MakeText(Transform parent, string name, string text, TMP_FontAsset font,
        Vector2 position, Vector2 size, float fontSize)
    {
        var item = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        var label = item.GetComponent<TextMeshProUGUI>();
        label.rectTransform.SetParent(parent, false);
        label.rectTransform.anchoredPosition = position;
        label.rectTransform.sizeDelta = size;
        label.font = font;
        label.text = text;
        label.color = new Color32(255, 246, 221, 255);
        label.alignment = TextAlignmentOptions.Center;
        label.enableAutoSizing = true;
        label.fontSizeMin = 13f;
        label.fontSizeMax = fontSize;
        label.raycastTarget = false;
        return label;
    }

    private static void Stretch(RectTransform rect, float inset)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(inset, 0f);
        rect.offsetMax = new Vector2(-inset, 0f);
    }

    internal static void Close(GameObject picker)
    {
        picker.SetActive(false);
        UnityEngine.Object.Destroy(picker);
    }

    private static void MissingPoints(GameState state)
    {
        Notice(string.Format(L("改派需要 {0} 政治点。当前 {1:N2}，还差 {2:N2}。",
            "Нужно {0} ПО. Сейчас {1:N2}, не хватает {2:N2}.",
            "Switching costs {0} political power. Available {1:N2}, short by {2:N2}."), Cost, state.PoliticalPower, Cost - state.PoliticalPower));
    }

    private static void Notice(string text)
    {
        MessageManager.inst.AddMessage(new MessageManager.Message(text, Title(), L("确定", "ОК", "OK")) { skipJournal = true });
    }

    private static string Title() { return L("贿赂改派", "Подкупить для смены фракции", "Bribe to switch faction"); }
    private static string L(string zh, string ru, string en) { return ColdWarMassBribe.L(zh, ru, en); }
}
