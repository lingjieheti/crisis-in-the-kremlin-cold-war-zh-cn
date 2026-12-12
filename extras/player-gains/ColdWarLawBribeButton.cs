using System;
using System.Runtime.CompilerServices;
using Frontend.ButtonActions;
using Frontend.Doctrines;
using Frontend.OtherTools;
using Frontend.UI;
using HarmonyLib;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

internal static class ColdWarLawBribeButton
{
    private const string VoteButtonName = "ColdWarLawBribeVote";
    private const string PinnedButtonName = "ColdWarLawBribeReferendum";
    private static readonly System.Reflection.FieldInfo HoverPopup =
        AccessTools.DeclaredField(typeof(PopUpHoverTrigger), "popUp");
    private static readonly System.Reflection.FieldInfo PopupPlace =
        AccessTools.DeclaredField(typeof(SimplePopUpShowerWithUpdate), "popUpPlace");
    // Do not retain a previous scene or register a fresh lambda on every native repaint.
    private static readonly ConditionalWeakTable<Button, Row> Rows = new ConditionalWeakTable<Button, Row>();

    private sealed class Row
    {
        private readonly Button button;
        private readonly TextMeshProUGUI title;
        private readonly TextMeshProUGUI detail;
        private readonly Image contrast;
        private readonly SimplePopUpShowerWithUpdate popup;
        private readonly bool modal;
        private ColdWarLawBribes.Offer displayed;
        private ColdWarLawBribeText lastText;

        internal Row(Button control, TextMeshProUGUI heading, SimplePopUpShowerWithUpdate hint, bool inModal)
        {
            button = control;
            title = heading;
            popup = hint;
            modal = inModal;
            button.onClick.AddListener(Submit);

            var badge = new GameObject("OfferStatus", typeof(RectTransform));
            var bounds = (RectTransform)badge.transform;
            bounds.SetParent(button.transform, false);
            bounds.anchorMin = modal ? new Vector2(.055f, .105f) : new Vector2(.545f, .15f);
            bounds.anchorMax = modal ? new Vector2(.945f, .47f) : new Vector2(.96f, .85f);
            bounds.offsetMin = bounds.offsetMax = Vector2.zero;
            contrast = badge.AddComponent<Image>();
            contrast.raycastTarget = false;

            var caption = new GameObject("Caption", typeof(RectTransform));
            var box = (RectTransform)caption.transform;
            box.SetParent(bounds, false);
            box.anchorMin = Vector2.zero;
            box.anchorMax = Vector2.one;
            box.offsetMin = new Vector2(3f, 0f);
            box.offsetMax = new Vector2(-3f, 0f);
            detail = caption.AddComponent<TextMeshProUGUI>();
            detail.font = title.font;
            detail.fontSharedMaterial = title.fontSharedMaterial;
            detail.color = new Color32(255, 248, 221, 255);
            detail.alignment = TextAlignmentOptions.Center;
            detail.raycastTarget = false;
            detail.enableWordWrapping = false;
            detail.enableAutoSizing = true;
            detail.fontSizeMin = 10f;
            detail.fontSizeMax = modal ? 18f : 22f;
        }

        internal void Show(ColdWarLawBribes.Offer offer)
        {
            var text = ColdWarLawBribeText.For(offer, lastText);
            var status = offer == null ? ColdWarLawBribes.Status.Unavailable : offer.Status;
            bool ready = status == ColdWarLawBribes.Status.Ready;
            displayed = ready ? offer : null;
            button.interactable = ready;
            // Always replace the click target, even when two distinct laws cost the same.
            if (ReferenceEquals(text, lastText) && title.text == text.Title && detail.text == text.Caption) return;
            if (title.text != text.Title) title.text = text.Title;
            if (detail.text != text.Caption) detail.text = text.Caption;
            contrast.color = ready ? new Color32(40, 68, 35, 226) :
                status == ColdWarLawBribes.Status.ShortOfMoney ? new Color32(109, 49, 29, 236) :
                new Color32(54, 52, 39, 208);
            if (lastText == null || lastText.Title != text.Title || lastText.Body != text.Body)
                popup.ChangeText(text.Body, text.Title);
            lastText = text;
        }

        private void Submit()
        {
            var quoted = displayed;
            if (quoted == null || !button.interactable || !button.gameObject.activeInHierarchy) return;
            popup.Hide();
            ColdWarLawBribes.Request(quoted, modal);
        }
    }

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
        if (HoverPopup == null) throw new MissingFieldException(typeof(PopUpHoverTrigger).FullName, "popUp");
        patch.Patch(left, postfix: new HarmonyMethod(AccessTools.DeclaredMethod(ui, "RefreshPinned")));
    }

    private static void RefreshVote(DoctrineSceneLocalController __instance, GameObject ___acceptWindowAcceptButton)
    {
        if (___acceptWindowAcceptButton == null) return;
        Refresh(__instance, ___acceptWindowAcceptButton.transform.parent, ___acceptWindowAcceptButton, null);
    }

    private static void RefreshPinned(DoctrineSceneLocalController __instance, GameObject ___acceptButton,
        GameObject ___acceptWindowAcceptButton)
    {
        if (___acceptButton == null) return;
        var scroll = ___acceptButton.GetComponentInParent<ScrollRect>(true);
        if (scroll == null || scroll.transform.parent == null) return;
        Refresh(__instance, scroll.transform.parent.parent, ___acceptWindowAcceptButton, (RectTransform)scroll.transform);
    }

    private static void Refresh(DoctrineSceneLocalController controller, Transform parent,
        GameObject modalAcceptButton, RectTransform scroll)
    {
        if (parent == null) return;
        bool modal = scroll == null;
        string name = modal ? VoteButtonName : PinnedButtonName;
        var existing = parent.Find(name);
        var button = existing == null
            ? CreateButton(parent, modalAcceptButton, name, scroll)
            : existing.GetComponent<Button>();
        if (button == null) return;
        Row row;
        if (!Rows.TryGetValue(button, out row)) return;
        var offer = ColdWarLawBribes.Inspect(controller);
        row.Show(offer);
        if (!modal && offer != null)
        {
            // The native layout first positions the panel when a proposal is selected.
            // Place the pinned row in the gap above the scroll view after that pass.
            LayoutRebuilder.ForceRebuildLayoutImmediate((RectTransform)parent);
            button.transform.position = scroll.TransformPoint(scroll.rect.center.x, scroll.rect.yMax + 6f, 0f);
        }
        if (!button.gameObject.activeSelf) button.gameObject.SetActive(true);
    }

    private static Button CreateButton(Transform parent, GameObject modalAcceptButton, string name, RectTransform scroll)
    {
        bool modal = scroll == null;
        if (modalAcceptButton == null) return null;
        var modalPanel = modalAcceptButton.transform.parent;
        var style = modalPanel == null ? null : modalPanel.Find("CloseButton");
        if (style == null || style.GetComponent<Button>() == null ||
            style.GetComponentInChildren<TextMeshProUGUI>(true) == null)
            return null;

        var clone = UnityEngine.Object.Instantiate(style.gameObject, parent, false);
        clone.SetActive(false);
        clone.name = name;
        foreach (var translator in clone.GetComponentsInChildren<SimpleTranslator>(true))
            translator.enabled = false;

        var button = clone.GetComponent<Button>();
        button.onClick = new Button.ButtonClickedEvent();
        // The native hover trigger works even when Button.interactable is false.
        var popup = clone.AddComponent<SimplePopUpShowerWithUpdate>();
        HoverPopup.SetValue(clone.AddComponent<PopUpHoverTrigger>(), popup);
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
            // The game fades out the entire details panel on deselection. Its sibling
            // stays visible, outside the scrolling description and the layout group.
            clone.AddComponent<LayoutElement>().ignoreLayout = true;
            rect.anchorMin = rect.anchorMax = new Vector2(.5f, 1f);
            rect.pivot = new Vector2(.5f, 0f);
            // Before selection the game disables the details panel. Keep the
            // button in the same row, safely below the always-visible Back button.
            rect.anchoredPosition = new Vector2(0f, -280f);
            rect.sizeDelta = new Vector2(428f, 54f);
            scroll.offsetMax -= new Vector2(0f, 60f);
        }

        if (PopupPlace != null)
        {
            var anchor = new GameObject("HintAnchor", typeof(RectTransform));
            var point = (RectTransform)anchor.transform;
            point.SetParent(rect, false);
            point.anchorMin = point.anchorMax = new Vector2(1f, 1f);
            point.anchoredPosition = new Vector2(12f, 0f);
            point.sizeDelta = Vector2.zero;
            PopupPlace.SetValue(popup, anchor);
        }

        // The original wide sprite keeps its aspect ratio and leaves the top of
        // the narrow two-line button empty unless it fills the whole rectangle.
        var image = button.image ?? clone.GetComponent<Image>();
        if (image == null)
        {
            image = clone.AddComponent<Image>();
            image.color = new Color32(89, 97, 51, 255);
            button.targetGraphic = image;
        }
        image.preserveAspect = false;
        image.raycastTarget = true;
        var label = button.GetComponentInChildren<TextMeshProUGUI>(true);
        var labelRect = label.rectTransform;
        // Preserve the native button sprite and position. The two lines in the
        // vote dialog and the two columns on the pinned button fit independently.
        labelRect.anchorMin = modal ? new Vector2(.035f, .47f) : new Vector2(.035f, .06f);
        labelRect.anchorMax = modal ? new Vector2(.965f, .94f) : new Vector2(.535f, .94f);
        labelRect.offsetMin = labelRect.offsetMax = Vector2.zero;
        label.raycastTarget = false;
        label.fontStyle |= FontStyles.Bold;
        label.enableAutoSizing = true;
        label.fontSizeMin = 10f;
        label.fontSizeMax = modal ? 21f : 26f;
        label.enableWordWrapping = false;
        label.alignment = TextAlignmentOptions.Center;
        label.margin = Vector4.zero;
        Rows.Add(button, new Row(button, label, popup, modal));
        return button;
    }
}
