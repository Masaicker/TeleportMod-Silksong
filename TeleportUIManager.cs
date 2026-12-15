using System;
using System.Linq;
using InControl;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using static TeleportMod;
using static PanelView;
using static Words;

internal sealed class TeleportUIManager : IDisposable
{
    internal static bool Visible { get; private set; }
    private const int PerPage = 5;
    private readonly TeleportMod mod;
    private readonly TeleportBindings bindings;
    private readonly LocationStore store;
    private readonly GameObject canvas, background, overlay, notice;
    private readonly Font font;
    private readonly PanelArt art = new PanelArt();
    private readonly Text noticeText;
    private readonly PanelView view, dialog;
    private HeroController? hero;
    private HeroActions? actions;
    private HollowKnightInputModule? module;
    private EventSystem? events;
    private bool wasEnabled, wasMouse, wasNavigation, wasCursor;
    private Vector3 lastPointer;
    private bool usingPad;
    private CursorLockMode wasLock;
    private float toastUntil, nextInfo;
    private Text? info;
    private int page;
    private bool manual;
    private int blockedFrame = -1;
    private float waitForReleaseUntil;
    private LocationMarkers? markers;
    private bool markerError;
    private bool Modal => overlay.activeSelf;

    internal TeleportUIManager(TeleportMod mod, TeleportBindings bindings, LocationStore store)
    {
        this.mod = mod;
        this.bindings = bindings;
        this.store = store;
        font = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei UI", "Microsoft YaHei", "Arial", "Noto Sans CJK SC" }, 22);
        canvas = new GameObject("TeleportCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        Object.DontDestroyOnLoad(canvas);
        var surface = canvas.GetComponent<Canvas>();
        surface.renderMode = RenderMode.ScreenSpaceOverlay;
        surface.sortingOrder = 1000;
        var scaler = canvas.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1600, 1000);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.Expand;

        background = Shade(canvas.transform);
        var panel = Center(background.transform, "Locations", 1040, 804);
        view = new PanelView(panel, font, art, Fail);
        overlay = Shade(background.transform);
        var prompt = Center(overlay.transform, "Dialog", 760, 386);
        dialog = new PanelView(prompt, font, art, Fail);
        var toast = Center(canvas.transform, "Alert", 650, 64);
        toast.anchorMin = toast.anchorMax = new Vector2(.5f, 1);
        toast.anchoredPosition = new Vector2(0, -60);
        var alert = toast.GetComponent<Image>();
        alert.raycastTarget = false;
        alert.color = Raised;
        var warning = Box(toast, "Warning", Accent);
        var symbol = warning.GetComponent<Image>();
        symbol.sprite = art.Get("triangle-alert");
        symbol.raycastTarget = false;
        Place(warning, 22, 17, 30, 30);
        notice = toast.gameObject;
        noticeText = MakeText(toast, font);
        noticeText.rectTransform.anchorMin = Vector2.zero;
        noticeText.rectTransform.anchorMax = Vector2.one;
        noticeText.rectTransform.offsetMin = new Vector2(64, 0);
        noticeText.rectTransform.offsetMax = new Vector2(-20, 0);
        noticeText.alignment = TextAnchor.MiddleCenter;
        noticeText.color = Ink;
        noticeText.fontSize = noticeText.resizeTextMaxSize = 26;
        background.SetActive(false);
        notice.SetActive(false);
    }

    private RectTransform Center(Transform parent, string name, int width, int height)
    {
        var rect = Box(parent, name, Surface);
        art.Surface(rect.GetComponent<Image>());
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(width, height);
        return rect;
    }

    private static GameObject Shade(Transform parent)
    {
        var rect = Box(parent, "Shade", new Color32(6, 10, 15, 166));
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        return rect.gameObject;
    }

    internal void Toast(string message, float seconds = 3)
    {
        noticeText.text = message;
        var rect = (RectTransform)notice.transform;
        rect.sizeDelta = new Vector2(Mathf.Clamp(noticeText.preferredWidth + 94, 230, 900), 64);
        notice.SetActive(true);
        toastUntil = Time.unscaledTime + seconds;
    }

    internal void Open()
    {
        var gm = GameManager.UnsafeInstance;
        if (Visible || gm == null || gm.inputHandler == null || !CanPerformTeleportOperations()) return;
        Words.DetectLanguage();
        events = EventSystem.current;
        module = gm.ui != null ? gm.ui.inputModule : null;
        actions = gm.inputHandler.inputActions;
        hero = HeroController.instance;
        if (events == null || module == null || actions == null) return;
        if (hero == null || hero.IsInputBlocked() || !hero.CanInput() || hero.controlReqlinquished) return;

        wasEnabled = actions.Enabled;
        wasNavigation = events.sendNavigationEvents;
        wasMouse = module.allowMouseInput;
        wasCursor = Cursor.visible;
        wasLock = Cursor.lockState;
        Visible = true;
        if (hero != null) hero.OnTakenDamage += Close;
        // 面板直接读取原始输入。关闭时只恢复打开前的值，不调用会改写游戏状态的 StartUIInput。
        actions.Enabled = false;
        events.sendNavigationEvents = false;
        Cursor.lockState = CursorLockMode.None;
        lastPointer = Input.mousePosition;
        var last = gm.inputHandler.lastActiveController;
        SetPadMode(bindings.PadPanelPressed() || !bindings.KeyboardPanelPressed() && bindings.PadEnabled &&
            (last == BindingSourceType.DeviceBindingSource || last == BindingSourceType.UnknownDeviceBindingSource));
        blockedFrame = Time.frameCount;
        overlay.SetActive(false);
        notice.SetActive(false);
        background.SetActive(true);
        Draw("new");
    }

    internal void Close()
    {
        if (!Visible) return;
        Visible = false;
        blockedFrame = Time.frameCount;
        if (hero != null) hero.OnTakenDamage -= Close;
        if (actions != null) actions.Enabled = wasEnabled;
        if (events != null && !events.sendNavigationEvents) events.sendNavigationEvents = wasNavigation;
        if (module != null) module.allowMouseInput = wasMouse;
        Cursor.lockState = wasLock;
        Cursor.visible = wasCursor;
        hero = null;
        actions = null;
        if (background != null) background.SetActive(false);
        WaitForRelease();
    }

    public void Dispose()
    {
        Close();
        HideOverlays();
        markers?.Dispose();
        if (canvas != null) Object.Destroy(canvas);
        if (font != null) Object.Destroy(font);
        art.Dispose();
    }

    internal void UpdateMarkers()
    {
        if (markerError || markers == null && (!bindings.MapPins || store.Quick.Count == 0)) return;
        try
        {
            markers ??= new LocationMarkers(canvas.GetComponent<Canvas>(), font, art, store, bindings);
            markers.Tick();
        }
        catch (Exception ex)
        {
            markerError = true;
            markers?.Dispose();
            markers = null;
            TeleportMod.Logger?.LogWarning($"Markers disabled: {ex}");
        }
    }

    internal void HideOverlays()
    {
        if (notice != null) notice.SetActive(false);
        markers?.Hide();
    }

    private void Fail(Exception ex)
    {
        Close();
        TeleportMod.Logger?.LogError(ex);
    }

    private void WaitForRelease() => waitForReleaseUntil = Time.unscaledTime + .75f;

    private void SetPadMode(bool pad)
    {
        usingPad = pad;
        module!.allowMouseInput = !pad;
        Cursor.visible = !pad;
    }

    private static bool MenuPressed(PlayerAction action, InputDevice device, InputControlType fallback)
    {
        for (int i = 0; i < action.Bindings.Count; i++)
            if (action.Bindings[i] is DeviceBindingSource source) return device[source.Control].WasPressed;
        return device[fallback].WasPressed;
    }

    private bool ContextValid(GameManager? gm)
    {
        if (gm == null || gm.inputHandler == null || gm.ui == null || events == null || module == null ||
            events != EventSystem.current || gm.inputHandler.inputActions != actions) return false;
        return CanPerformTeleportOperations() && gm.ui.uiState == GlobalEnums.UIState.PLAYING &&
            hero != null && hero == HeroController.instance && !hero.controlReqlinquished &&
            hero.CanInput() && !hero.IsInputBlocked();
    }

    internal bool Tick()
    {
        var gm = GameManager.UnsafeInstance;
        if (notice.activeSelf && (Time.unscaledTime > toastUntil || gm == null || gm.IsInSceneTransition)) notice.SetActive(false);
        if (Visible && !ContextValid(gm))
        {
            Close();
            return true;
        }
        if (Time.frameCount == blockedFrame) return true;
        if (waitForReleaseUntil > 0)
        {
            if (Time.unscaledTime < waitForReleaseUntil && (Input.anyKey || InputManager.ActiveDevice.AnyButtonIsPressed))
                return true;
            waitForReleaseUntil = 0;
        }
        if (!Visible) return false;

        if (info != null && Time.unscaledTime >= nextInfo)
        {
            info.text = CurrentPosition();
            nextInfo = Time.unscaledTime + .5f;
        }
        var device = InputManager.ActiveDevice;
        bool pad = bindings.PadEnabled && device != null && device.IsAttached;
        var pointer = Input.mousePosition;
        if (pad && (device!.AnyButtonWasPressed || device.DPadUp.WasPressed || device.DPadDown.WasPressed ||
                    device.DPadLeft.WasPressed || device.DPadRight.WasPressed))
        {
            if (!usingPad) SetPadMode(true);
            lastPointer = pointer;
        }
        else if (usingPad && (!pad || (pointer - lastPointer).sqrMagnitude > 4f ||
                 Input.GetMouseButtonDown(0) || Input.mouseScrollDelta.y != 0))
            SetPadMode(false);
        if (Input.GetKeyDown(KeyCode.Escape) || (pad && MenuPressed(actions!.MenuCancel, device!, InputControlType.Action2)) || bindings.TogglePressed())
        {
            if (Modal) Dismiss();
            else Close();
            return true;
        }

        var active = Modal ? dialog : view;
        if (Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) ||
            (pad && MenuPressed(actions!.MenuSubmit, device!, InputControlType.Action1))) active.Submit();
        else if (Input.GetKeyDown(KeyCode.UpArrow) || (pad && device!.DPadUp.WasPressed)) active.Move(0, -1);
        else if (Input.GetKeyDown(KeyCode.DownArrow) || (pad && device!.DPadDown.WasPressed)) active.Move(0, 1);
        else if (Input.GetKeyDown(KeyCode.LeftArrow) || (pad && device!.DPadLeft.WasPressed)) active.Move(-1, 0);
        else if (Input.GetKeyDown(KeyCode.RightArrow) || (pad && device!.DPadRight.WasPressed)) active.Move(1, 0);
        else if (!Modal && (Input.GetKeyDown(KeyCode.PageDown) || Input.mouseScrollDelta.y < 0)) Turn(1);
        else if (!Modal && (Input.GetKeyDown(KeyCode.PageUp) || Input.mouseScrollDelta.y > 0)) Turn(-1);
        return true;
    }

    private static string CurrentPosition()
    {
        var p = HeroController.instance.transform.position;
        return $"{p.x:F1}, {p.y:F1}";
    }

    private int Pages => manual ? Math.Max(1, (store.Manual.Count + PerPage - 1) / PerPage) : 1;

    private void Turn(int direction)
    {
        int next = Mathf.Clamp(page + direction, 0, Pages - 1);
        if (page == next) return;
        page = next;
        Draw();
    }

    internal void Refresh()
    {
        if (Visible) Draw();
    }

    private void Draw(string? focus = null)
    {
        page = Mathf.Clamp(page, 0, Pages - 1);
        view.Begin();
        info = null;
        DrawLocations();

        if (Pages > 1)
        {
            const int y = 634;
            view.Button("prev", "", 762, y, 62, 48, () => Turn(-1), Ink, Style.Button, "chevron-left");
            view.Label($"{page + 1} / {Pages}", 824, y, 118, 48, 24, Ink, TextAnchor.MiddleCenter);
            view.Button("next", "", 942, y, 62, 48, () => Turn(1), Ink, Style.Button, "chevron-right");
        }
        view.End(focus);
    }

    private void DrawLocations()
    {
        view.Label(T("传送", "Teleport"), 46, 18, 167, 78, 40, Ink);
        view.Rule(218, 39, 1, 36);
        view.Icon("map-pin", 237, 41, 32, 32, store.ReadOnly ? Danger : Muted);
        view.Label(SceneLabel(GameManager.UnsafeInstance.sceneName), 279, 21, 232, 72, 25, Ink);
        info = view.Label(CurrentPosition(), 516, 24, 146, 66, 23, Muted);
        view.Button("new", T("保存当前位置", "Save location"), 674, 26, 250, 62, () =>
        {
            int before = store.Manual.Count;
            mod.SaveManual();
            if (store.Manual.Count == before) return;
            manual = true;
            page = 0;
            Draw("new");
        }, style: Style.Primary, icon: "plus");

        view.Button("close", "", 944, 27, 60, 60, Close, Muted, icon: "x");
        view.Rule(46, 184, 948);
        view.Button("quick", T("快捷栏", "Quick slots"), 36, 114, 162, 60,
            () => { manual = false; page = 0; Draw(); }, manual ? Muted : Accent, manual ? Style.Plain : Style.Tab);
        view.Button("manual", T("我的位置", "My locations") + "  " + store.Manual.Count, 212, 114, 236, 60,
            () => { manual = true; page = 0; Draw(); }, manual ? Accent : Muted, manual ? Style.Tab : Style.Plain);
        if (store.ReadOnly)
            view.Label(T("只读", "Read-only"), 462, 114, 220, 60, 24, Danger);
        view.Button("manage", T("管理", "Manage"), 844, 114, 160, 60, Manage, Muted, icon: "sliders-horizontal");

        if (!manual)
        {
            for (int i = 1; i <= PerPage; i++)
            {
                var slot = store.Quick.TryGetValue(i, out var value) ? new ExtendedSaveSlot(value) : null;
                DrawLocation(i - 1, i, null, slot);
            }
        }
        else
        {
            var rows = store.Manual.OrderByDescending(p => p.Value.saveTime).ThenByDescending(p => p.Value.serialNumber)
                .Skip(page * PerPage).Take(PerPage);
            int i = 0;
            foreach (var pair in rows) DrawLocation(i++, 0, pair.Key, pair.Value);
            if (i == 0)
                view.Label(T("还没有保存的位置", "No saved locations"), 46, 383, 948, 90, 29, Muted, TextAnchor.MiddleCenter);
        }
        Footer(ModAction.Bench, 50, "Bench");
        Footer(ModAction.Entry, 379, "rotate-ccw");
        Footer(ModAction.Rescue, 708, "feather");
        view.Rule(46, 698, 948);
        view.Rule(355, 736, 1, 30);
        view.Rule(684, 736, 1, 30);
    }

    private void Footer(ModAction action, int x, string icon)
        => view.Button(action.ToString(), Name(action), x, 717, 282, 66, () => mod.Execute(action), Ink, icon: icon);

    private static string SceneLabel(string scene)
    {
        if (scene.Length < 19) return scene;
        int mid = scene.Length / 2;
        int before = scene.LastIndexOf('_', mid);
        int after = scene.IndexOf('_', mid);
        int split = before < 0 || after >= 0 && after - mid < mid - before ? after : before;
        return split > 0 && split < scene.Length - 1 ? scene.Insert(split + 1, "\n") : scene;
    }

    private void DrawLocation(int index, int number, string? id, ExtendedSaveSlot? slot)
    {
        int height = manual && Pages > 1 ? 86 : 98;
        int y = 196 + index * height;
        int buttonY = y + (height - 56) / 2;
        if (index > 0) view.Rule(46, y, 948, 1, Raised);
        if (id == null) view.Slot(number, y + height / 2, slot != null);
        else view.Label("#" + slot!.serialNumber, 37, y, 86, height, 24, Accent, TextAnchor.MiddleCenter);

        if (slot == null)
        {
            view.Label(T("空位", "Empty"), 132, y, 365, height, 28, Muted);
            view.Button("go" + index, T("存到这里", "Save here"), 800, buttonY, 194, 56,
                () => mod.Execute(ModAction.Save1 + (number - 1)), Accent, Style.Button, "plus", index == 0);
            return;
        }

        view.Label(SceneLabel(slot.scene), 132, y, 377, height, 28, Ink);
        var detail = id == null ? $"{slot.position.x:F1}, {slot.position.y:F1}" : slot.saveTime.ToString("MM-dd  HH:mm");
        view.Label(detail, 512, y, 188, height, 24, Muted, TextAnchor.MiddleRight);
        view.Button("more" + index, T("详情", "Details"), 734, buttonY, 108, 56, () => More(number, id, slot), Muted);
        view.Button("go" + index, T("传送", "Warp"), 860, buttonY, 134, 56, () =>
        {
            if (id == null) mod.Execute(ModAction.Load1 + (number - 1));
            else mod.LoadManual(id);
        }, Accent, Style.Button, rowStart: index == 0);
    }

    private void More(int number, string? id, ExtendedSaveSlot slot)
    {
        string title = id == null ? T("快捷栏 ", "Quick slot ") + number + "  ·  " + slot.scene :
            $"#{slot.serialNumber}   {slot.displayName}";
        string position = $"{slot.scene}    {slot.position.x:F1}, {slot.position.y:F1}";
        string note = string.IsNullOrWhiteSpace(slot.customNote) ? "" : "\n" + slot.customNote;
        BeginDialog(title, $"{position}\n{slot.saveTime:yyyy-MM-dd HH:mm:ss}{note}");
        dialog.Button("overwrite", T("覆盖", "Overwrite"), 52, 269, 205, 64, () =>
            Confirm(T("用当前位置覆盖？", "Overwrite with current position?"), title + $"\n{slot.position.x:F1}, {slot.position.y:F1}", () =>
            {
                if (id == null) mod.Execute(ModAction.Save1 + (number - 1));
                else mod.SaveManual(id);
            }, T("确认覆盖", "Overwrite")), Accent, Style.Button);
        dialog.Button("delete", T("删除", "Delete"), 277, 269, 205, 64, () =>
            Confirm(T("删除这个位置？", "Delete this location?"), title + $"\n{slot.position.x:F1}, {slot.position.y:F1}",
                () => mod.Delete(number, id), T("确认删除", "Delete")), Danger, Style.Button);
        CancelButton();
    }

    private void Manage()
    {
        BeginDialog(T("管理位置", "Manage locations"),
            T($"共 {store.Count} 个位置，清空不影响游戏存档", $"{store.Count} locations. Game saves are unaffected."));
        dialog.Button("clear", Name(ModAction.Clear), 52, 269, 430, 64, ConfirmClear, Danger, Style.Button);
        CancelButton();
    }

    internal void ConfirmClear()
    {
        if (!Visible) return;
        Confirm(T("清空全部传送坐标？", "Clear all teleport locations?"),
            T($"{store.Quick.Count} 个快捷位置，{store.Manual.Count} 条手动记录\n游戏存档不受影响",
              $"{store.Quick.Count} quick slots and {store.Manual.Count} manual locations\nGame saves are unaffected."),
            () => mod.Execute(ModAction.Clear, true), T("确认清空", "Clear all"));
    }

    private void BeginDialog(string title, string message)
    {
        overlay.SetActive(true);
        blockedFrame = Time.frameCount;
        dialog.Begin();
        dialog.Label(title, 52, 28, 656, 82, 34, Ink, TextAnchor.MiddleCenter);
        dialog.Rule(52, 115, 656);
        dialog.Label(message, 48, 117, 664, 142, 26, Muted, TextAnchor.MiddleCenter);
    }

    private void CancelButton()
    {
        dialog.Button("cancel", T("取消", "Cancel"), 502, 269, 206, 64, Dismiss, Ink, Style.Button);
        dialog.End("cancel");
    }

    private void Confirm(string title, string message, Action yes, string? confirm = null)
    {
        BeginDialog(title, message);
        // 上一层的覆盖、删除和清空都在左侧，连点时只会取消。
        dialog.Button("cancel", T("取消", "Cancel"), 52, 269, 430, 64, Dismiss, Ink, Style.Button);
        dialog.Button("confirm", confirm ?? T("确认", "Confirm"), 502, 269, 206, 64, () =>
        {
            Dismiss();
            if (ContextValid(GameManager.UnsafeInstance)) yes();
        }, confirm == null ? Accent : Danger, Style.Button);
        dialog.End("cancel");
    }

    private void Dismiss()
    {
        blockedFrame = Time.frameCount;
        overlay.SetActive(false);
    }
}
