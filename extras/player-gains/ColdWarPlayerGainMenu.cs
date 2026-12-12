using System;
using Backend.Managers;
using Frontend.NewGame;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

internal static class ColdWarPlayerGainMenu
{
    private static NewGameController owner;
    private static RectTransform controls;
    private static TextMeshProUGUI value;
    private static Button decrease;
    private static Button increase;
    private static Button toggle;
    private static int language;
    private static int lastEnabled;
    private static int displayed;
    private static readonly Image[] scale = new Image[9];
    private static readonly Color32 Ink = new Color32(60, 42, 27, 255);
    private static readonly Color32 Olive = new Color32(72, 93, 51, 255);
    private static readonly Color32 Paper = new Color32(255, 248, 222, 255);

    internal static void Attach(NewGameController panel)
    {
        if (panel == null) return;
        int currentLanguage = MenuLanguage();
        if (panel == owner && controls != null && currentLanguage == language)
        {
            Refresh();
            return;
        }

        RectTransform info = null;
        foreach (var sceneRoot in panel.gameObject.scene.GetRootGameObjects())
        {
            if (sceneRoot.name != "Canvas") continue;
            info = sceneRoot.transform.Find("CenterPanelPlace/CenterPanel/InfoSystem") as RectTransform;
            if (info != null) break;
        }
        if (info == null) return;

        var sample = info.GetComponentInChildren<TextMeshProUGUI>(true);
        if (sample == null || sample.font == null) return;
        if (controls != null) UnityEngine.Object.Destroy(controls.gameObject);
        owner = panel;
        language = currentLanguage;
        lastEnabled = 2;
        displayed = 0;

        controls = Rect("ColdWarPlayerGainControls", info);
        controls.anchorMin = controls.anchorMax = new Vector2(.5f, 0f);
        controls.anchoredPosition = new Vector2(0f, 31f);
        controls.sizeDelta = new Vector2(313f, 54f);
        var background = controls.gameObject.AddComponent<Image>();
        background.color = new Color32(241, 231, 201, 240);
        background.raycastTarget = false;
        var border = controls.gameObject.AddComponent<Outline>();
        border.effectColor = new Color32(151, 125, 94, 235);
        border.effectDistance = Vector2.one;

        var title = Label(Box("ColdWarPlayerGainTitle", controls, .033f, .26f, .48f, .95f),
            sample.font, Wording("玩家收益倍率", "Player gain multiplier", "Множитель игрока"), 20f);
        title.alignment = TextAlignmentOptions.MidlineLeft;
        title.fontStyle = FontStyles.Bold;

        // The nine marks represent the nine optional levels. Off leaves all of them empty.
        for (int i = 0; i < scale.Length; i++)
        {
            float x = .035f + i * .049f;
            scale[i] = Box("MultiplierLevel" + (i + 2), controls, x, .125f, x + .041f, .196f)
                .gameObject.AddComponent<Image>();
            scale[i].raycastTarget = false;
        }

        TextMeshProUGUI unused;
        // Keep the original 313 x 54 footprint but reserve at least 42 x 44 for each action.
        decrease = AddButton(Box("ColdWarPlayerGainDecrease", controls, .488f, .085f, .624f, .915f),
            sample.font, "-", Decrease, out unused);
        toggle = AddButton(Box("ColdWarPlayerGainToggle", controls, .633f, .085f, .833f, .915f),
            sample.font, "", Toggle, out value);
        increase = AddButton(Box("ColdWarPlayerGainIncrease", controls, .842f, .085f, .978f, .915f),
            sample.font, "+", Increase, out unused);

        Refresh();
    }

    private static void Refresh()
    {
        int multiplier = Mathf.Clamp(ColdWarPlayerGains.PendingMultiplier, 1, 10);
        if (displayed == multiplier) return;
        displayed = multiplier;
        if (multiplier > 1) lastEnabled = multiplier;
        value.text = multiplier == 1 ? Wording("关闭", "Off", "Выкл.") : "×" + multiplier;
        decrease.interactable = multiplier > 1;
        increase.interactable = multiplier < 10;
        bool active = multiplier > 1;
        value.color = active ? Paper : Ink;
        var colors = toggle.colors;
        colors.normalColor = active ? Olive : new Color32(218, 199, 158, 255);
        colors.selectedColor = colors.highlightedColor = active
            ? new Color32(86, 109, 58, 255) : new Color32(244, 221, 171, 255);
        colors.pressedColor = active ? new Color32(50, 68, 35, 255) : new Color32(198, 167, 116, 255);
        toggle.colors = colors;
        for (int i = 0; i < scale.Length; i++)
            scale[i].color = i < multiplier - 1 ? Olive : new Color32(186, 164, 129, 255);
    }

    private static void Decrease() { Choose(ColdWarPlayerGains.PendingMultiplier - 1); }
    private static void Increase() { Choose(ColdWarPlayerGains.PendingMultiplier + 1); }
    private static void Toggle() { Choose(ColdWarPlayerGains.PendingMultiplier > 1 ? 1 : lastEnabled); }

    private static void Choose(int multiplier)
    {
        if (owner == null || controls == null || !controls.gameObject.activeInHierarchy) return;
        ColdWarPlayerGains.PendingMultiplier = Mathf.Clamp(multiplier, 1, 10);
        Refresh();
    }

    private static int MenuLanguage()
    {
        var manager = LanguageManager.inst;
        if (manager == null) return 0;
        string label = manager["gamestart", "game_settings"];
        if (!string.IsNullOrEmpty(label))
            foreach (char ch in label)
                if (ch >= '\u3400' && ch <= '\u9fff') return 1;
        string code = manager.CurrentCode;
        if (!string.IsNullOrEmpty(code) && code.StartsWith("zh", StringComparison.OrdinalIgnoreCase)) return 1;
        return !string.IsNullOrEmpty(code) && code.StartsWith("ru", StringComparison.OrdinalIgnoreCase) ? 2 : 0;
    }

    private static string Wording(string chinese, string english, string russian)
    {
        return language == 1 ? chinese : language == 2 ? russian : english;
    }

    private static RectTransform Rect(string name, Transform parent)
    {
        var rect = (RectTransform)new GameObject(name, typeof(RectTransform)).transform;
        rect.SetParent(parent, false);
        return rect;
    }

    private static RectTransform Box(string name, Transform parent, float left, float bottom, float right, float top)
    {
        var rect = Rect(name, parent);
        rect.anchorMin = new Vector2(left, bottom);
        rect.anchorMax = new Vector2(right, top);
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        return rect;
    }

    private static TextMeshProUGUI Label(RectTransform rect, TMP_FontAsset font, string text, float size)
    {
        var label = rect.gameObject.AddComponent<TextMeshProUGUI>();
        label.font = font;
        label.text = text;
        label.color = Ink;
        label.alignment = TextAlignmentOptions.Center;
        label.fontSize = size;
        label.enableAutoSizing = true;
        label.enableWordWrapping = false;
        label.fontSizeMin = 12f;
        label.fontSizeMax = size;
        label.raycastTarget = false;
        return label;
    }

    private static Button AddButton(RectTransform rect, TMP_FontAsset font, string caption, UnityAction click,
        out TextMeshProUGUI label)
    {
        var image = rect.gameObject.AddComponent<Image>();
        image.color = Color.white;
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        var colors = button.colors;
        colors.normalColor = new Color32(226, 207, 168, 255);
        colors.selectedColor = colors.highlightedColor = new Color32(255, 244, 207, 255);
        colors.pressedColor = new Color32(196, 174, 137, 255);
        colors.disabledColor = new Color32(197, 178, 142, 100);
        colors.fadeDuration = .08f;
        button.colors = colors;
        button.onClick.AddListener(click);
        label = Label(Box("Text", rect, .05f, .055f, .95f, .945f), font, caption, 23f);
        label.fontStyle = FontStyles.Bold;
        return button;
    }
}
