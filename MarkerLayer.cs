using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using static PanelView;

// 缩放时原版总览和详细地图会交叉淡化，两层各自合并和显示编号。
internal sealed class MarkerLayer : IDisposable
{
    private readonly RectTransform root;
    private readonly CanvasGroup fade;
    private readonly Image[] tips = new Image[MarkerLayout.Limit];
    private readonly RectTransform[] badges = new RectTransform[MarkerLayout.Limit];
    private readonly Text[] numbers = new Text[MarkerLayout.Limit];
    private static readonly string[] labels = new string[1 << MarkerLayout.Limit];

    static MarkerLayer()
    {
        for (int mask = 1; mask < labels.Length; mask++)
            labels[mask] = string.Join("·", Enumerable.Range(1, MarkerLayout.Limit).Where(i => (mask & (1 << (i - 1))) != 0));
    }

    internal MarkerLayer(Transform parent, Font font, PanelArt art, Camera? camera = null, int sortingLayer = 0)
    {
        var go = new GameObject("Teleport map pins", typeof(RectTransform));
        root = (RectTransform)go.transform;
        root.SetParent(parent, false);
        if (camera != null)
        {
            // 让原版图标相机和遮罩处理边缘裁切、图例遮挡和地图淡入淡出。
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.worldCamera = camera;
            canvas.sortingLayerID = sortingLayer;
            canvas.sortingOrder = 1000;
            root.localPosition = Vector3.forward * ((camera.nearClipPlane + camera.farClipPlane) * .5f);
        }
        fade = go.AddComponent<CanvasGroup>();
        fade.blocksRaycasts = false;
        for (int i = 0; i < badges.Length; i++)
        {
            var box = badges[i] = Box(root, "Quick slot", Color.white);
            box.GetComponent<Image>().enabled = false;
            box.pivot = new Vector2(.5f, 0);
            var face = Box(box, "Number", Color.white);
            face.anchorMin = Vector2.zero;
            face.anchorMax = Vector2.one;
            face.offsetMin = face.offsetMax = Vector2.zero;
            var icon = face.GetComponent<Image>();
            icon.raycastTarget = false;
            art.Surface(icon, "MapBadge");
            var tip = tips[i] = Box(box, "Tip", Color.white).GetComponent<Image>();
            tip.raycastTarget = false;
            tip.sprite = art.Get("MapTip");
            var text = numbers[i] = MakeText(box, font);
            text.alignment = TextAnchor.MiddleCenter;
            text.resizeTextMaxSize = text.fontSize = 34;
            text.fontStyle = FontStyle.Bold;
            text.color = BadgeInk;
            box.localScale = Vector3.one * MarkerLayout.Scale;
            box.gameObject.SetActive(false);
        }
        if (camera != null)
            foreach (var child in root.GetComponentsInChildren<Transform>(true))
                child.gameObject.layer = camera.gameObject.layer;
    }

    internal void Show(MarkerLayout layout, Vector2 size, float scale, float alpha)
    {
        if (layout.Count == 0)
        {
            Hide();
            return;
        }
        if (fade.alpha != alpha) fade.alpha = alpha;
        if (root.localScale.x != scale) root.localScale = Vector3.one * scale;
        if (root.sizeDelta != size) root.sizeDelta = size;
        if (!root.gameObject.activeSelf) root.gameObject.SetActive(true);
        for (int i = 0; i < badges.Length; i++)
        {
            var box = badges[i];
            if (box == null) continue;
            box.gameObject.SetActive(i < layout.Count);
            if (i >= layout.Count) continue;
            bool area = layout.Approximate[i];
            int width = MarkerLayout.Width(layout.Masks[i]);
            box.sizeDelta = new Vector2(width, MarkerLayout.Height);
            box.localPosition = layout.Points[i] + Vector2.up * MarkerLayout.Bottom(area);
            tips[i].gameObject.SetActive(!area);
            if (!area) Place(tips[i].rectTransform, (width - 32) * .5f, MarkerLayout.Height - 10, 32, 28);
            Place(numbers[i].rectTransform, 8, -3, width - 16, MarkerLayout.Height);
            numbers[i].text = labels[layout.Masks[i]];
        }
    }

    internal void Hide()
    {
        if (root != null && root.gameObject.activeSelf) root.gameObject.SetActive(false);
    }

    public void Dispose()
    {
        if (root != null) Object.Destroy(root.gameObject);
    }
}
