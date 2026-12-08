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

    internal static void Attach(NewGameController panel)
    {
        if (panel == null) return;
        if (panel == owner && controls != null)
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
        language = MenuLanguage();
        lastEnabled = 2;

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

        var title = Label(Box("ColdWarPlayerGainTitle", controls, .035f, .13f, .547f, .87f),
            sample.font, Wording("玩家收益倍率", "Player gain multiplier", "Множитель игрока"), 20f);
        title.alignment = TextAlignmentOptions.MidlineLeft;

        TextMeshProUGUI unused;
        decrease = AddButton(Box("ColdWarPlayerGainDecrease", controls, .56f, .16f, .664f, .84f),
            sample.font, "-", Decrease, out unused);
        toggle = AddButton(Box("ColdWarPlayerGainToggle", controls, .676f, .16f, .854f, .84f),
            sample.font, "", Toggle, out value);
        increase = AddButton(Box("ColdWarPlayerGainIncrease", controls, .866f, .16f, .97f, .84f),
            sample.font, "+", Increase, out unused);

        Refresh();
    }

    private static void Refresh()
    {
        int multiplier = Mathf.Clamp(ColdWarPlayerGains.PendingMultiplier, 1, 10);
        if (multiplier > 1) lastEnabled = multiplier;
        value.text = multiplier == 1 ? Wording("关闭", "Off", "Выкл.") : "×" + multiplier;
        decrease.interactable = multiplier > 1;
        increase.interactable = multiplier < 10;
        toggle.image.color = multiplier == 1 ? new Color32(218, 199, 158, 255) : new Color32(204, 214, 173, 255);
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
        label.color = new Color32(64, 43, 31, 255);
        label.alignment = TextAlignmentOptions.Center;
        label.fontSize = size;
        label.enableAutoSizing = true;
        label.fontSizeMin = 12f;
        label.fontSizeMax = size;
        label.raycastTarget = false;
        return label;
    }

    private static Button AddButton(RectTransform rect, TMP_FontAsset font, string caption, UnityAction click,
        out TextMeshProUGUI label)
    {
        var image = rect.gameObject.AddComponent<Image>();
        image.color = new Color32(226, 207, 168, 255);
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        var colors = button.colors;
        colors.highlightedColor = new Color32(255, 244, 207, 255);
        colors.pressedColor = new Color32(196, 174, 137, 255);
        colors.disabledColor = new Color32(210, 210, 210, 145);
        button.colors = colors;
        button.onClick.AddListener(click);
        label = Label(Box("Text", rect, .05f, .055f, .95f, .945f), font, caption, 23f);
        return button;
    }
}
