using System;
using Backend.Gamedesign;
using Backend.Gamedesign.Utils;
using Backend.Managers;
using Frontend.Doctrines;
using Frontend.OtherTools;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

internal static class ColdWarLawBribeButton
{
    private const string VoteButtonName = "ColdWarLawBribeVote";
    private const string ReferendumButtonName = "ColdWarLawBribeReferendum";

    internal static void Install(Harmony patch)
    {
        var controller = typeof(DoctrineSceneLocalController);
        var ui = typeof(ColdWarLawBribeButton);
        var modal = new HarmonyMethod(AccessTools.DeclaredMethod(ui, "RefreshVote"));
        foreach (string name in new[] { "RepaintAcceptByPartyWindow", "RepaintAcceptByParliamentWindow" })
        {
            var method = AccessTools.DeclaredMethod(controller, name);
            if (method == null) throw new MissingMethodException(controller.FullName, name);
            patch.Patch(method, postfix: modal);
        }

        var left = AccessTools.DeclaredMethod(controller, "RepaintLeftPanel");
        if (left == null) throw new MissingMethodException(controller.FullName, "RepaintLeftPanel");
        patch.Patch(left, postfix: new HarmonyMethod(AccessTools.DeclaredMethod(ui, "RefreshReferendum")));
    }

    private static void RefreshVote(DoctrineSceneLocalController __instance, GameObject ___acceptWindowAcceptButton)
    {
        Refresh(__instance, ___acceptWindowAcceptButton, ___acceptWindowAcceptButton, true);
    }

    private static void RefreshReferendum(DoctrineSceneLocalController __instance, GameObject ___acceptButton,
        GameObject ___acceptWindowAcceptButton)
    {
        Refresh(__instance, ___acceptButton, ___acceptWindowAcceptButton, false);
    }

    private static void Refresh(DoctrineSceneLocalController controller, GameObject nearbyButton,
        GameObject modalAcceptButton, bool modal)
    {
        if (nearbyButton == null) return;
        var parent = nearbyButton.transform.parent;
        if (parent == null) return;
        string name = modal ? VoteButtonName : ReferendumButtonName;
        var existing = parent.Find(name);
        var manager = GameStateManager.inst;
        var state = manager == null ? null : manager.GameState;
        int fee;
        bool canPay;
        if (state == null || !ShowsIn(DoctrineUtils.GetCurrentLawEnactmentType(state), modal) ||
            !ColdWarLawBribes.TryGetOffer(controller, out fee, out canPay) || fee < 0)
        {
            if (existing != null && existing.gameObject.activeSelf)
            {
                existing.gameObject.SetActive(false);
                if (!modal) LayoutRebuilder.MarkLayoutForRebuild((RectTransform)parent);
            }
            return;
        }

        var button = existing == null
            ? CreateButton(controller, nearbyButton.transform, modalAcceptButton, name, modal)
            : existing.GetComponent<Button>();
        if (button == null) return;
        var label = button.GetComponentInChildren<TextMeshProUGUI>(true);
        if (label == null) return;
        label.text = Label(fee, canPay);
        button.interactable = canPay;
        if (!button.gameObject.activeSelf)
        {
            button.gameObject.SetActive(true);
            if (!modal) LayoutRebuilder.MarkLayoutForRebuild((RectTransform)parent);
        }
    }

    private static bool ShowsIn(LawEnactmentType mode, bool modal)
    {
        return modal ? mode == LawEnactmentType.Party || mode == LawEnactmentType.Parliament
            : mode == LawEnactmentType.Referendum;
    }

    private static Button CreateButton(DoctrineSceneLocalController controller, Transform nearby,
        GameObject modalAcceptButton, string name, bool modal)
    {
        if (modalAcceptButton == null) return null;
        var modalPanel = modalAcceptButton.transform.parent;
        var style = modalPanel == null ? null : modalPanel.Find("CloseButton");
        if (style == null || style.GetComponent<Button>() == null ||
            style.GetComponentInChildren<TextMeshProUGUI>(true) == null)
            return null;

        var clone = UnityEngine.Object.Instantiate(style.gameObject, nearby.parent, false);
        clone.SetActive(false);
        clone.name = name;
        foreach (var translator in clone.GetComponentsInChildren<SimpleTranslator>(true))
            translator.enabled = false;

        var button = clone.GetComponent<Button>();
        button.onClick = new Button.ButtonClickedEvent();
        button.onClick.AddListener(delegate { ColdWarLawBribes.Request(controller); });
        var navigation = button.navigation;
        navigation.mode = Navigation.Mode.Automatic;
        button.navigation = navigation;

        var rect = (RectTransform)clone.transform;
        if (modal)
        {
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, 0f);
            rect.anchoredPosition = new Vector2(0f, 44f);
            rect.sizeDelta = new Vector2(164f, 64f);
        }
        else
        {
            rect.sizeDelta = new Vector2(293f, 64f);
            rect.SetSiblingIndex(nearby.GetSiblingIndex());
        }

        // The original wide sprite keeps its aspect ratio and leaves the top of
        // the narrow two-line button empty unless it fills the whole rectangle.
        var image = button.image;
        if (image != null) image.preserveAspect = false;
        var label = button.GetComponentInChildren<TextMeshProUGUI>(true);
        var labelRect = label.rectTransform;
        labelRect.anchorMin = Vector2.zero;
        labelRect.anchorMax = Vector2.one;
        labelRect.offsetMin = labelRect.offsetMax = Vector2.zero;
        label.enableAutoSizing = true;
        label.fontSizeMin = 10f;
        label.fontSizeMax = modal ? 23f : 26f;
        label.enableWordWrapping = false;
        label.alignment = TextAlignmentOptions.Center;
        label.margin = new Vector4(5f, 2f, 5f, 2f);
        return button;
    }

    private static string Label(int fee, bool canPay)
    {
        var language = LanguageManager.inst;
        string code = language == null ? null : language.CurrentCode;
        string translated = language == null ? null : language["doctrines_window", "bribe_button_header"];
        if ((!string.IsNullOrEmpty(code) && code.StartsWith("zh", StringComparison.OrdinalIgnoreCase)) ||
            HasChinese(translated))
            return "一键贿赂并通过\n额外国库 −" + fee + (canPay ? "" : "（余额不足）");
        if (!string.IsNullOrEmpty(code) && code.StartsWith("ru", StringComparison.OrdinalIgnoreCase))
            return "Подкупить и принять\nДоплата −" + fee + (canPay ? "" : " (не хватает)");
        return "Bribe & Pass\nExtra cost −" + fee + (canPay ? "" : " (insufficient)");
    }

    private static bool HasChinese(string value)
    {
        if (string.IsNullOrEmpty(value)) return false;
        foreach (char character in value)
            if (character >= '\u3400' && character <= '\u9fff') return true;
        return false;
    }
}
