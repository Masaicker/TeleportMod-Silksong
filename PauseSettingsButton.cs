using System;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// 只复用游戏的文字、游标和动效。原按钮携带的退出、应用游戏设置等回调不能复制。
internal sealed class PauseSettingsButton : MenuSelectable, ISubmitHandler, IPointerClickHandler, ICancelHandler, IDeselectHandler
{
    private Text caption = null!;
    private Text? value;
    private Animator? flash;
    private Action? submit, back;
    private Action<int>? change;

    private static PauseSettingsButton Create(Transform parent, Vector2 size)
    {
        var rect = PanelView.Box(parent, "Teleport option", Color.clear);
        rect.gameObject.SetActive(false);
        rect.sizeDelta = size;
        return rect.gameObject.AddComponent<PauseSettingsButton>();
    }

    internal static Text CopyText(Text source, Transform parent)
    {
        var text = Instantiate(source, parent, false);
        var localizer = text.GetComponent<AutoLocalizeTextUI>();
        if (localizer != null) localizer.enabled = false;
        text.supportRichText = false;
        text.raycastTarget = false;
        return text;
    }

    internal static void Write(Text label, string text)
    {
        label.text = text;
        label.GetComponent<FixVerticalAlign>()?.AlignAuto();
    }

    internal static PauseSettingsButton CreateButton(Transform parent, PauseMenuButton template)
    {
        var result = Create(parent, ((RectTransform)template.transform).sizeDelta);
        result.caption = CopyText(template.GetComponentInChildren<Text>(true), result.transform);
        var text = result.caption.transform;
        result.leftCursor = text.Find("CursorLeft").GetComponent<Animator>();
        result.rightCursor = text.Find("CursorRight").GetComponent<Animator>();
        result.flash = text.Find("FlashEffect")?.GetComponent<Animator>();
        return result;
    }

    internal static PauseSettingsButton CreateRow(Transform parent, MenuOptionHorizontal template)
    {
        var result = Create(parent, new Vector2(1300, 86));
        var label = template.GetComponentsInChildren<Text>(true).First(t =>
            t != template.optionText && t.transform.parent == template.transform && t.GetComponent<Animator>() == null);
        result.caption = CopyText(label, result.transform);
        result.value = CopyText(template.optionText, result.transform);
        result.leftCursor = Instantiate(template.leftCursor, result.transform, false);
        result.rightCursor = Instantiate(template.rightCursor, result.transform, false);
        Fit(result.caption, 0, 565, TextAnchor.MiddleLeft);
        Fit(result.value, 1, 715, TextAnchor.MiddleRight);
        return result;
    }

    private static void Fit(Text text, int side, float width, TextAnchor alignment)
    {
        var rect = text.rectTransform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(side, .5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(width, 86);
        text.alignment = alignment;
        text.resizeTextMaxSize = text.fontSize;
        text.resizeTextMinSize = 30;
        text.resizeTextForBestFit = true;
        text.horizontalOverflow = HorizontalWrapMode.Wrap;
    }

    internal void Show(string title, Action activate, Action cancel, string option = "", Action<int>? adjust = null)
    {
        submit = activate;
        back = cancel;
        change = adjust;
        Write(caption, title);
        SetValue(option);
        gameObject.SetActive(true);
    }

    internal void SetValue(string option)
    {
        if (value != null) Write(value, option);
    }

    internal void At(float x, float y, float width)
    {
        var rect = (RectTransform)transform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
        rect.anchoredPosition = new Vector2(x, y);
        rect.sizeDelta = new Vector2(width, rect.sizeDelta.y);
    }

    // 原版会在帧末校验失焦，可能隐藏本帧已重新选中的行。自有按钮只切换两侧游标。
    void IDeselectHandler.OnDeselect(BaseEventData data)
    {
        leftCursor.ResetTrigger("show");
        leftCursor.SetTrigger("hide");
        rightCursor.ResetTrigger("show");
        rightCursor.SetTrigger("hide");
    }

    public override void OnMove(AxisEventData data)
    {
        if (change != null && (data.moveDir == MoveDirection.Left || data.moveDir == MoveDirection.Right))
        {
            data.Use();
            Adjust(data.moveDir == MoveDirection.Left ? -1 : 1);
            return;
        }
        base.OnMove(data);
    }

    private void Adjust(int direction)
    {
        if (!IsInteractable()) return;
        if (uiAudioPlayer != null) uiAudioPlayer.PlaySlider();
        change?.Invoke(direction);
    }

    public void OnSubmit(BaseEventData data)
    {
        if (!IsInteractable()) return;
        if (change != null) { Adjust(1); return; }
        if (flash != null)
        {
            flash.ResetTrigger("Flash");
            flash.SetTrigger("Flash");
        }
        if (uiAudioPlayer != null) PlaySubmitSound();
        submit?.Invoke();
    }

    public void OnPointerClick(PointerEventData data)
    {
        if (change != null && RectTransformUtility.ScreenPointToLocalPointInRectangle(
            (RectTransform)transform, data.position, data.pressEventCamera, out var point))
            Adjust(point.x < 0 ? -1 : 1);
        else OnSubmit(data);
    }

    public new void OnCancel(BaseEventData data)
    {
        if (uiAudioPlayer != null) PlayCancelSound();
        back?.Invoke();
    }
}
