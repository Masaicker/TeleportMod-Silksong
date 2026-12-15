using System;
using System.Collections.Generic;
using TeamCherry.Localization;
using UnityEngine;
using UnityEngine.UI;

internal static class Words
{
    private static bool chinese;
    internal static void DetectLanguage()
    {
        var language = Language.CurrentLanguage();
        chinese = language == LanguageCode.ZH || language == LanguageCode.ZH_TW;
    }

    internal static string T(string zh, string en) => chinese ? zh : en;

    internal static string Name(ModAction action)
    {
        if (action >= ModAction.Save1 && action <= ModAction.Save5)
            return T("保存位置 ", "Quick save ") + (action - ModAction.Save1 + 1);
        if (action >= ModAction.Load1 && action <= ModAction.Load5)
            return T("传送到位置 ", "Quick load ") + (action - ModAction.Load1 + 1);
        return action switch
        {
            ModAction.Panel => T("打开传送面板", "Open panel"),
            ModAction.Entry => T("安全重生", "Cycle entrances"),
            ModAction.Bench => T("回到椅子", "To bench"),
            ModAction.Rescue => T("紧急传送", "Emergency warp"),
            ModAction.Clear => T("清空全部坐标", "Clear locations"),
            _ => T("退出到菜单（不保存）", "Quit without saving")
        };
    }
}

// 固定大小的面板用设计坐标排版。文字与按钮按类型复用，控件数只随单页容量增长。
internal sealed class PanelView
{
    internal enum Style { Plain, Button, Primary, Tab }

    internal static readonly Color Ink = new Color32(242, 245, 248, 255);
    internal static readonly Color Muted = new Color32(169, 182, 195, 255);
    internal static readonly Color Accent = new Color32(130, 227, 206, 255);
    internal static readonly Color BadgeInk = new Color32(15, 37, 39, 255);
    internal static readonly Color Surface = new Color32(23, 29, 37, 255);
    internal static readonly Color Raised = new Color32(33, 41, 52, 255);
    private static readonly Color Tile = new Color32(43, 54, 66, 255);
    private static readonly Color Hover = new Color32(54, 69, 81, 255);
    private static readonly Color Pressed = new Color32(37, 49, 60, 255);
    internal static readonly Color Danger = new Color32(255, 146, 149, 255);
    private static readonly Color Divider = new Color32(53, 64, 76, 255);
    private readonly PanelArt art;
    private readonly List<Image> emblems = new List<Image>();
    private int emblemCount;
    private readonly Transform parent;
    private readonly Font font;
    private readonly List<Text> labels = new List<Text>();
    private readonly List<Item> items = new List<Item>();
    private readonly Action<Exception> error;
    private int labelCount, itemCount, focus;
    private string? restore, activeTab, firstRow;

    private sealed class Item
    {
        internal Button Button = null!;
        internal Text Label = null!;
        internal Image Ring = null!;
        internal Image? Icon;
        internal Action Click = null!;
        internal Vector2 Center;
        internal string Id = "";
    }

    internal PanelView(Transform parent, Font font, PanelArt art, Action<Exception> error)
    {
        this.parent = parent;
        this.font = font;
        this.art = art;
        this.error = error;
    }

    internal static RectTransform Box(Transform parent, string name, Color color)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        go.GetComponent<Image>().color = color;
        return rect;
    }

    internal static void Place(RectTransform rect, float x, float y, float w, float h)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
        rect.anchoredPosition = new Vector2(x, -y);
        rect.sizeDelta = new Vector2(w, h);
    }

    internal static Text MakeText(Transform parent, Font font)
    {
        var go = new GameObject("Label", typeof(RectTransform), typeof(Text));
        go.transform.SetParent(parent, false);
        var label = go.GetComponent<Text>();
        label.raycastTarget = false;
        label.supportRichText = false;
        label.font = font;
        label.resizeTextForBestFit = true;
        label.resizeTextMinSize = 14;
        return label;
    }

    internal void Begin()
    {
        labelCount = itemCount = emblemCount = 0;
        restore = activeTab = firstRow = null;
    }

    internal Text Label(string text, int x, int y, int w, int h, int size, Color color,
        TextAnchor alignment = TextAnchor.MiddleLeft)
    {
        if (labelCount == labels.Count) labels.Add(MakeText(parent, font));
        var label = labels[labelCount++];
        label.gameObject.SetActive(true);
        Place(label.rectTransform, x, y, w, h);
        label.resizeTextMinSize = Math.Min(21, size);
        label.text = text;
        label.resizeTextMaxSize = label.fontSize = size;
        label.alignment = alignment;
        label.color = color;
        return label;
    }

    private Image Decoration()
    {
        if (emblemCount == emblems.Count)
        {
            var image = Box(parent, "Decoration", Color.white).GetComponent<Image>();
            image.raycastTarget = false;
            emblems.Add(image);
        }
        var result = emblems[emblemCount++];
        result.gameObject.SetActive(true);
        return result;
    }

    internal void Icon(string name, int x, int y, int w, int h, Color tint)
    {
        var image = Decoration();
        image.sprite = art.Get(name);
        image.type = Image.Type.Simple;
        image.color = image.sprite != null ? tint : Color.clear;
        Place(image.rectTransform, x, y, w, h);
    }

    internal void Rule(int x, int y, int width, int height = 1, Color? color = null)
    {
        var line = Decoration();
        line.sprite = null;
        line.type = Image.Type.Simple;
        line.color = color ?? Divider;
        Place(line.rectTransform, x, y, width, height);
    }

    internal void Slot(int number, int y, bool occupied)
    {
        var badge = Decoration();
        badge.rectTransform.SetAsFirstSibling();
        art.Surface(badge);
        badge.color = occupied ? new Color32(37, 63, 65, 255) : Raised;
        Place(badge.rectTransform, 48, y - 24, 48, 48);
        Label(number.ToString(), 48, y - 25, 48, 48, 28, occupied ? Accent : Muted, TextAnchor.MiddleCenter);
    }

    internal void Button(string id, string title, int x, int y, int w, int h, Action onClick,
        Color? textColor = null, Style style = Style.Plain, string? icon = null, bool rowStart = false)
    {
        if (itemCount == items.Count)
        {
            var box = Box(parent, "Button", Color.white);
            var item = new Item
            {
                Button = box.gameObject.AddComponent<Button>(),
                Label = MakeText(box, font),
                Ring = Box(box, "Focus", Color.white).GetComponent<Image>()
            };
            item.Button.targetGraphic = box.GetComponent<Image>();
            item.Button.navigation = new Navigation { mode = Navigation.Mode.None };
            art.Surface(box.GetComponent<Image>());
            art.Surface(item.Ring, "Focus");
            item.Ring.color = Accent;
            item.Ring.raycastTarget = false;
            item.Label.alignment = TextAnchor.MiddleCenter;
            item.Label.resizeTextMinSize = 21;
            item.Button.onClick.AddListener(() =>
            {
                try { Focus(items.IndexOf(item)); item.Click(); }
                catch (Exception ex) { error(ex); }
            });
            items.Add(item);
        }
        var row = items[itemCount++];
        row.Id = id;
        row.Click = onClick;
        row.Center = new Vector2(x + w / 2f, y + h / 2f);
        row.Button.gameObject.SetActive(true);
        Place((RectTransform)row.Button.transform, x, y, w, h);
        bool primary = style == Style.Primary;
        Place(row.Ring.rectTransform, -5, -5, w + 10, h + 10);
        if (style == Style.Tab)
        {
            activeTab = id;
            Rule(x + 10, y + h + 7, w - 20, 3, Accent);
        }
        if (rowStart) firstRow = id;

        var foreground = textColor ?? (primary ? BadgeInk : style == Style.Tab ? Accent : Ink);
        row.Label.resizeTextMaxSize = row.Label.fontSize = primary ? 26 : 25;
        row.Label.text = title;
        int left = 10, right = 10;
        if (icon != null)
        {
            if (row.Icon == null)
            {
                row.Icon = Box(row.Button.transform, "Icon", Color.white).GetComponent<Image>();
                row.Icon.raycastTarget = false;
            }
            const int size = 29;
            int offset = Math.Max(12, (w - size - (int)row.Label.preferredWidth - 10) / 2);
            int start = title.Length == 0 ? (w - size) / 2 : offset;
            Place(row.Icon.rectTransform, start, (h - size) / 2, size, size);
            row.Icon.sprite = art.Get(icon);
            row.Icon.color = style == Style.Plain && textColor == Ink ? Accent : foreground;
            row.Icon.enabled = row.Icon.sprite != null;
            left = start + size + 9;
        }
        else if (row.Icon != null) row.Icon.enabled = false;
        Place(row.Label.rectTransform, left, -1, Math.Max(1, w - left - right), h);
        row.Label.alignment = icon == null ? TextAnchor.MiddleCenter : TextAnchor.MiddleLeft;
        row.Label.color = foreground;
        var colors = row.Button.colors;
        colors.normalColor = style switch
        {
            Style.Primary => Accent,
            Style.Button => Tile,
            _ => Color.clear
        };
        colors.selectedColor = colors.normalColor;
        colors.highlightedColor = primary ? new Color32(166, 242, 226, 255) : Hover;
        colors.pressedColor = primary ? new Color32(98, 195, 177, 255) : Pressed;
        colors.fadeDuration = .06f;
        row.Button.colors = colors;
        if (id == selected) restore = id;
    }

    private string? selected;
    internal void End(string? initial = null)
    {
        for (int i = emblemCount; i < emblems.Count; i++) emblems[i].gameObject.SetActive(false);
        for (int i = labelCount; i < labels.Count; i++) labels[i].gameObject.SetActive(false);
        for (int i = itemCount; i < items.Count; i++) items[i].Button.gameObject.SetActive(false);
        string? target = initial ?? restore;
        int index = items.FindIndex(0, itemCount, i => i.Id == target);
        Focus(index < 0 ? 0 : index);
    }

    internal void Submit()
    {
        if (itemCount > 0) items[focus].Button.onClick.Invoke();
    }

    private void Focus(int index)
    {
        if (index < 0 || index >= itemCount) return;
        focus = index;
        selected = items[index].Id;
        for (int i = 0; i < itemCount; i++) items[i].Ring.enabled = i == index;
    }

    internal void Move(int dx, int dy)
    {
        if (itemCount == 0) return;
        // 页签和列表按钮不在同一列，几何距离会跳到页脚。
        string? target = dy > 0 && (selected == "quick" || selected == "manual" || selected == "new") ? firstRow :
            dy < 0 && selected == firstRow ? activeTab : null;
        if (target != null)
        {
            Focus(items.FindIndex(0, itemCount, item => item.Id == target));
            return;
        }
        int best = focus;
        float score = float.MaxValue;
        for (int i = 0; i < itemCount; i++)
        {
            var delta = items[i].Center - items[focus].Center;
            float forward = dx * delta.x + dy * delta.y;
            if (forward < 16) continue;
            float side = Mathf.Abs(dx * delta.y - dy * delta.x);
            float distance = forward + side * 2f;
            if (distance < score) { best = i; score = distance; }
        }
        Focus(best);
    }
}
