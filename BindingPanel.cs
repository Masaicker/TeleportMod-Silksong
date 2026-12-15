using System;
using System.Collections.Generic;
using System.Linq;
using GlobalEnums;
using InControl;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;
using Binding = TeleportBindings.Binding;
using static Words;
using static PauseSettingsButton;

// 暂停页只拥有自己的控件与配置草稿。保留游戏原有的菜单状态、时间缩放和事件系统。
internal sealed class BindingPanel : IDisposable
{
    private const int PerPage = 8;
    private readonly TeleportBindings bindings;
    private MenuScreen? screen;
    private Transform container = null!;
    private PauseMenuButton options = null!;
    private PauseSettingsButton? entry;
    private Selectable? below, oldUp;
    private RectTransform? root;
    private Animator fleur = null!;
    private Text title = null!, status = null!, detail = null!;
    private readonly PauseSettingsButton[] rows = new PauseSettingsButton[PerPage];
    private readonly PauseSettingsButton[] buttons = new PauseSettingsButton[5];
    private readonly List<PauseSettingsButton> active = new List<PauseSettingsButton>();
    private int rowCount, buttonCount, blocked = -1, page;
    private bool open, padPage, linked;
    private InputHandler? input;
    private EventSystem? recordingEvents;
    private KeyCapture? capture;
    private InputDeviceStyle padStyle;
    private bool padSymbols;
    private Action? refreshPadLabels;
    private Binding editing = null!;
    private float deadline;
    private GameManager? resume;
    private string origin = "";
    private MenuScreen? failedScreen;
    private MenuSelectable? lastFocus;

    internal BindingPanel(TeleportBindings bindings) => this.bindings = bindings;

    internal static bool Available(GameManager? gm)
    {
        if (gm == null || gm.GameState != GameState.PAUSED || !gm.isPaused || gm.IsInSceneTransition) return false;
        var ui = gm.ui;
        return ui != null && ui.uiState == UIState.PAUSED && ui.menuState == MainMenuState.PAUSE_MENU &&
            !ui.IsFadingMenu && ui.pauseMenuScreen != null && ui.pauseMenuScreen.isActiveAndEnabled;
    }

    internal bool Tick(GameManager? gm, TeleportMod mod)
    {
        // 原版在淡入完成后才设置 PAUSE_MENU。提前挂到同一个 CanvasGroup，让父级控制显隐。
        if (gm != null && (gm.GameState == GameState.PLAYING || gm.GameState == GameState.PAUSED) &&
            gm.ui != null && gm.ui.pauseMenuScreen != null)
            PrepareEntry(gm.ui.pauseMenuScreen);
        if (resume != null)
        {
            var hero = HeroController.instance;
            if (gm == null || gm != resume || gm.ui == null || gm.inputHandler == null ||
                gm.IsInSceneTransition || gm.sceneName != origin || hero == null || TeleportService.DeadOrRespawning(gm, hero) ||
                Time.unscaledTime > deadline || gm.GameState != GameState.PAUSED && gm.GameState != GameState.PLAYING)
                resume = null;
            else if (gm.GameState == GameState.PLAYING && gm.ui.uiState == UIState.PLAYING &&
                !gm.ui.IsFadingMenu && gm.inputHandler.acceptingInput && TeleportMod.CanPerformTeleportOperations() &&
                Released() && hero.CanInput() && !hero.IsInputBlocked() && !hero.controlReqlinquished)
            {
                resume = null;
                mod.Execute(ModAction.Panel);
            }
            return true;
        }
        if (!Available(gm))
        {
            if (open) Close();
            if (input != null) RestoreInput();
            Unlink();
            return false;
        }
        if (entry == null || gm == null || gm.ui == null || screen != gm.ui.pauseMenuScreen) return false;
        if (Time.frameCount == blocked) return true;
        if (!open)
        {
            RestoreInput();
            if (!linked) Link();
            return false;
        }
        if (root == null || !root.gameObject.activeInHierarchy || gm.inputHandler != input || EventSystem.current == null)
        {
            Hide();
            return true;
        }
        if (refreshPadLabels != null && padStyle != InputManager.ActiveDevice.DeviceStyle)
        {
            padStyle = InputManager.ActiveDevice.DeviceStyle;
            refreshPadLabels();
        }
        if (capture != null) PollCapture();
        else if (recordingEvents != null)
        {
            if (Time.unscaledTime >= deadline || Released())
                RestoreNavigation();
        }
        // 原版鼠标悬停经过行间空隙会清空选择。保留最近的行，避免跳回第一项。
        if (EventSystem.current.currentSelectedGameObject == null && !EventSystem.current.alreadySelecting &&
            lastFocus != null && lastFocus.isActiveAndEnabled)
            UIManager.HighlightSelectableNoSound(lastFocus);
        return true;
    }

    private static bool Released() => !Input.anyKey && InputManager.ActiveDevice?.AnyButtonIsPressed != true;

    private void PrepareEntry(MenuScreen current)
    {
        if (current == failedScreen) return;
        if (screen == current && entry != null)
        {
            if (!entry.gameObject.activeSelf) entry.gameObject.SetActive(true);
            return;
        }
        Dispose();
        screen = current;
        try
        {
            options = current.GetComponentsInChildren<PauseMenuButton>(true)
                .First(b => b.pauseButtonType == PauseMenuButton.PauseButtonType.Options);
            container = options.transform.parent.parent;
            if (container.parent != current.transform) throw new InvalidOperationException("Unexpected pause layout");
            entry = CreateButton(options.transform.parent, options);
            entry.name = "Teleport settings";
            entry.transform.SetSiblingIndex(options.transform.GetSiblingIndex() + 1);
            RefreshEntry();
        }
        catch (Exception error)
        {
            failedScreen = current;
            Dispose();
            TeleportMod.Logger?.LogWarning($"Pause menu unavailable: {error.Message}");
        }
    }

    private void RefreshEntry()
    {
        DetectLanguage();
        entry!.Show(T("传送设置", "Teleport settings"), Open, () =>
        {
            var gm = GameManager.UnsafeInstance;
            if (Available(gm) && gm.inputHandler.PauseAllowed) gm.ui.TogglePauseGame();
        });
    }

    private void Link()
    {
        RefreshEntry();
        var nav = options.navigation;
        below = nav.selectOnDown;
        nav.selectOnDown = entry;
        options.navigation = nav;
        if (below != null)
        {
            var up = below.navigation;
            oldUp = up.selectOnUp;
            up.selectOnUp = entry;
            below.navigation = up;
        }
        entry!.navigation = new Navigation { mode = Navigation.Mode.Explicit, selectOnUp = options, selectOnDown = below };
        linked = true;
    }

    private void Unlink()
    {
        if (!linked) return;
        linked = false;
        if (options != null && options.navigation.selectOnDown == entry)
        {
            var nav = options.navigation;
            nav.selectOnDown = below;
            options.navigation = nav;
        }
        if (below != null && below.navigation.selectOnUp == entry)
        {
            var nav = below.navigation;
            nav.selectOnUp = oldUp;
            below.navigation = nav;
        }
    }

    private void Build(UIManager ui)
    {
        var go = new GameObject("TeleportSettings", typeof(RectTransform));
        go.SetActive(false);
        root = (RectTransform)go.transform;
        root.SetParent(screen!.transform, false);
        root.anchorMin = Vector2.zero;
        root.anchorMax = Vector2.one;
        root.offsetMin = root.offsetMax = Vector2.zero;
        title = CopyText(ui.optionsMenuScreen.transform.Find("Title").GetComponent<Text>(), root);
        fleur = Object.Instantiate(ui.optionsMenuScreen.topFleur, root, false);
        var option = ui.audioMenuScreen.GetComponentsInChildren<MenuOptionHorizontal>(true)
            .First(item => item.optionText != null && item.leftCursor != null && item.rightCursor != null);
        var font = option.optionText.font;
        padSymbols = font != null && "×○□△".All(font.HasCharacter);
        for (int i = 0; i < rows.Length; i++) rows[i] = CreateRow(root, option);
        for (int i = 0; i < buttons.Length; i++) buttons[i] = CreateButton(root, options);
        foreach (var item in rows.Concat(buttons)) item.OnSelected += selected => lastFocus = selected;
        status = Message(-620, 37);
        detail = Message(230, 50);

        Text Message(int y, int size)
        {
            var text = CopyText(option.optionText, root);
            var rect = text.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(.5f, .5f);
            rect.anchoredPosition = new Vector2(0, y);
            rect.sizeDelta = new Vector2(1650, 94);
            text.fontSize = text.resizeTextMaxSize = size;
            text.resizeTextMinSize = 30;
            text.resizeTextForBestFit = true;
            text.alignment = TextAnchor.MiddleCenter;
            return text;
        }
    }

    internal void Open()
    {
        var gm = GameManager.UnsafeInstance;
        if (!Available(gm) || open || !linked || gm.inputHandler == null ||
            !gm.inputHandler.acceptingInput || EventSystem.current == null || Time.frameCount == blocked) return;
        try
        {
            DetectLanguage();
            bool readError = false;
            try { bindings.ReloadSettings(); }
            catch (Exception ex)
            {
                readError = true;
                TeleportMod.Logger?.LogWarning(ex.Message);
            }
            bindings.Discard();
            if (root == null) Build(gm.ui);
            // Escape 同时绑定了 Pause 和 MenuCancel，交给原版菜单导航处理一次。
            input = gm.inputHandler;
            input.StopAcceptingInput();
            open = true;
            entry!.ForceDeselect();
            container.gameObject.SetActive(false);
            root!.gameObject.SetActive(true);
            fleur.SetTrigger("show");
            General();
            if (readError) Write(status, T("配置读取失败", "Could not read configuration"));
        }
        catch (Exception ex)
        {
            if (root != null) Object.Destroy(root.gameObject);
            root = null;
            Fail(ex);
        }
    }

    private void Begin(string heading, string message = "")
    {
        blocked = Time.frameCount;
        padStyle = InputManager.ActiveDevice.DeviceStyle;
        refreshPadLabels = null;
        Write(title, heading);
        Write(detail, message);
        Write(status, bindings.Changed ? T("尚未应用", "Unsaved changes") : "");
        rowCount = buttonCount = 0;
        active.Clear();
    }

    private void Button(string text, int x, int y, int width, Action click, Action back)
    {
        var button = buttons[buttonCount++];
        button.At(x, y, width);
        button.Show(text, () => Handle(click), () => Handle(back));
        active.Add(button);
    }

    private void Row(string name, string value, Action click, Action back, Action<int>? adjust = null)
    {
        var row = rows[rowCount];
        row.At(0, 355 - rowCount++ * 93, 1300);
        row.Show(name, () => Handle(click), () => Handle(back), value,
            adjust == null ? null : dir => Handle(() => adjust(dir)));
        active.Add(row);
    }

    private void End(int selected)
    {
        for (int i = rowCount; i < rows.Length; i++) rows[i].gameObject.SetActive(false);
        for (int i = buttonCount; i < buttons.Length; i++) buttons[i].gameObject.SetActive(false);
        for (int i = 0; i < active.Count; i++)
        {
            var prev = active[(i + active.Count - 1) % active.Count];
            var next = active[(i + 1) % active.Count];
            float y = active[i].transform.localPosition.y;
            active[i].navigation = new Navigation
            {
                mode = Navigation.Mode.Explicit,
                selectOnUp = prev, selectOnDown = next,
                selectOnLeft = prev.transform.localPosition.y == y ? prev : null,
                selectOnRight = next.transform.localPosition.y == y ? next : null
            };
        }
        lastFocus = active[Math.Clamp(selected, 0, active.Count - 1)];
        if (EventSystem.current.currentSelectedGameObject != lastFocus.gameObject)
            UIManager.HighlightSelectableNoSound(lastFocus);
    }

    private void Handle(Action action)
    {
        if (!open || Time.frameCount == blocked || !Available(GameManager.UnsafeInstance)) return;
        try { action(); }
        catch (Exception error) { Fail(error); }
    }

    private string KeyLabel(Shortcut shortcut) => shortcut.Label(padStyle, padSymbols);

    private void General(int focus = 0)
    {
        Begin(T("传送设置", "Teleport settings"));
        string On(bool yes) => yes ? T("开", "On") : T("关", "Off");
        void Setting(string label, string value, Action<int> change)
        {
            int index = rowCount;
            Row(label, value, () => { }, Back, dir => { change(dir); General(index); });
        }
        string PanelKeys() => bindings.Get(ModAction.Panel, false).Draft.Label() +
            (bindings.PadDraft ? "    " + KeyLabel(bindings.Get(ModAction.Panel, true).Draft) : "");
        Row(T("打开传送面板", "Open teleport panel"), PanelKeys(), Travel, Back);
        refreshPadLabels = () => rows[0].SetValue(PanelKeys());
        Setting(T("地图图钉", "Map pins"), On(bindings.MapDraft), _ => bindings.MapDraft = !bindings.MapDraft);
        Setting(T("音效音量", "Sound volume"), $"{Math.Round(bindings.VolumeDraft * 100)}%",
            dir => bindings.VolumeDraft = Math.Clamp((float)Math.Round(bindings.VolumeDraft + dir * .1f, 2), 0, 1));
        Setting(T("保存音效", "Save sound"), bindings.AlternateDraft ? T("彩蛋", "Alternate") : T("默认", "Default"),
            _ => bindings.AlternateDraft = !bindings.AlternateDraft);
        Setting(T("手柄快捷键", "Pad shortcuts"), On(bindings.PadDraft), _ => bindings.PadDraft = !bindings.PadDraft);
        Row(T("键盘改键", "Keyboard bindings"), "›", () => Keys(false, 0), Back);
        Row(T("手柄改键", "Gamepad bindings"), "›", () => Keys(true, 0), Back);
        Setting(T("详细日志", "Detailed logging"), On(bindings.LoggingDraft), _ => bindings.LoggingDraft = !bindings.LoggingDraft);
        Footer(Back);
        End(focus);
    }

    private void Footer(Action back)
    {
        Button(T("应用", "Apply"), -350, -505, 540, Apply, back);
        Button(T("返回", "Back"), 350, -505, 540, back, back);
    }

    private void Keys(bool pad, int index, int focus = 0)
    {
        padPage = pad;
        page = index;
        Begin(pad ? T("手柄改键", "Gamepad bindings") : T("键盘改键", "Keyboard bindings"));
        void Parent() => General(pad ? 6 : 5);
        foreach (var action in TeleportBindings.Actions.Skip(index * PerPage).Take(PerPage))
        {
            var b = bindings.Get(action, pad);
            var row = rows[rowCount];
            Row(Name(action), KeyLabel(b.Draft), () => Edit(b), Parent);
            if (pad) refreshPadLabels += () => row.SetValue(KeyLabel(b.Draft));
        }
        int pages = (TeleportBindings.Actions.Length + PerPage - 1) / PerPage;
        bool hasLegacy = bindings.HasCustomLegacy(pad);
        if (hasLegacy)
            Button(T("还原旧版组合", "Restore old keys"), -660, -395, 560,
                () => { bindings.ResetPage(pad, true); Keys(pad, index, PerPage); }, Parent);
        Button($"{(index == 0 ? T("下一页", "Next") : T("上一页", "Previous"))}   {index + 1} / {pages}",
            hasLegacy ? 0 : -350, -395, 540, () => Keys(pad, (index + 1) % pages, hasLegacy ? PerPage + 1 : PerPage), Parent);
        Button(T("恢复默认", "Defaults"), hasLegacy ? 660 : 350, -395, 540,
            () => { bindings.ResetPage(pad, false); Keys(pad, index, hasLegacy ? PerPage + 2 : PerPage + 1); }, Parent);
        Footer(Parent);
        End(focus);
    }

    private void ReturnToKeys() => Keys(padPage, page, (int)editing.Action % PerPage);

    private void Edit(Binding binding)
    {
        editing = binding;
        Begin(Name(binding.Action));
        void ShowKeys() => Write(detail, KeyLabel(binding.Draft));
        ShowKeys();
        if (binding.Pad) refreshPadLabels = ShowKeys;
        Button(T("更改", "Change"), 0, 70, 830, Record, ReturnToKeys);
        if (binding.Current != binding.Draft)
            Button(T("撤销", "Undo"), 0, -45, 830, () => SetDraft(binding.Current), ReturnToKeys);
        else if (binding.Draft.Keys.Length != 0)
            Button(T("解绑", "Unbind"), 0, -45, 830, () => SetDraft(new Shortcut()), ReturnToKeys);
        Button(T("返回", "Back"), 0, -160, 830, ReturnToKeys, ReturnToKeys);
        End(0);
    }

    private void Record()
    {
        Begin(Name(editing.Action), T("松开按键，再按住新组合（最多 3 键）", "Release all buttons, then hold up to three keys."));
        Button(T("取消", "Cancel"), 0, -145, 800, CancelRecording, CancelRecording);
        End(0);
        if (EventSystem.current.sendNavigationEvents)
        {
            recordingEvents = EventSystem.current;
            recordingEvents.sendNavigationEvents = false;
        }
        capture = new KeyCapture();
        deadline = Time.unscaledTime + 15;
    }

    private void CancelRecording()
    {
        capture = null;
        deadline = Time.unscaledTime + .75f;
        ReturnToKeys();
    }

    private void PollCapture()
    {
        if (Input.GetKeyDown(KeyCode.Escape) || Time.unscaledTime >= deadline || capture!.Disconnected)
        {
            CancelRecording();
            return;
        }
        var record = capture!;
        var previous = record.Preview;
        var result = record.Poll(bindings, editing, input!.inputActions);
        if (record.Preview != null && record.Preview != previous)
        {
            padStyle = InputManager.ActiveDevice.DeviceStyle;
            Write(detail, KeyLabel(record.Preview));
        }
        if (!record.TooMany && result == null) return;
        capture = null;
        deadline = Time.unscaledTime + .75f;
        if (record.TooMany || record.PadConflict.HasValue)
        {
            ReturnToKeys();
            Write(status, record.TooMany ? T("最多同时按 3 个键", "Up to three keys per shortcut") :
                T("冲突 · ", "Conflict · ") + Name(record.PadConflict!.Value));
        }
        else if (SetDraft(result!) && record.GameAction != null)
            Write(status, T("游戏占用 · ", "Game binding · ") + record.GameAction);
    }

    private string? Problem(Binding binding, Shortcut candidate)
    {
        if (candidate.Keys.Length == 0 || candidate == binding.Current) return null;
        if (candidate.Keys.All(k => k.Modifier)) return T("需要一个非修饰键", "Include a non-modifier key");
        if (candidate.UnsafeSingleKey(binding.Action))
            return T("危险操作至少需要两个按键", "Use at least two keys for this action");
        if (TeleportBindings.Reserved(candidate)) return T("与备用面板快捷键冲突", "Conflicts with the backup panel shortcut");
        var other = bindings.Conflict(binding, candidate);
        return other == null ? null : T("冲突 · ", "Conflict · ") + Name(other.Action);
    }

    private bool SetDraft(Shortcut candidate)
    {
        string? error = Problem(editing, candidate);
        if (error == null)
            editing.Draft = candidate.ToString() == editing.Current.ToString() ? editing.Current : candidate;
        ReturnToKeys();
        if (error != null) Write(status, error);
        return error == null;
    }

    private void Apply()
    {
        foreach (bool pad in new[] { false, true })
        foreach (var action in TeleportBindings.Actions)
        {
            var binding = bindings.Get(action, pad);
            var error = Problem(binding, binding.Draft);
            if (error == null) continue;
            Keys(pad, (int)action / PerPage, (int)action % PerPage);
            Write(status, Name(action) + "    " + error);
            return;
        }
        try { bindings.Apply(); }
        catch (Exception ex)
        {
            TeleportMod.Logger?.LogError(ex);
            Write(status, bindings.EditedExternally
                ? T("配置已变化，请重新打开设置", "Config changed. Reopen settings.")
                : T("配置保存失败", "Could not save settings"));
            return;
        }
        General(8);
    }

    private void Back()
    {
        if (!bindings.Changed) { Close(); return; }
        Begin(T("放弃未应用的更改？", "Discard unsaved changes?"));
        void Stay() => General(8);
        Button(T("继续编辑", "Keep editing"), 0, 60, 850, Stay, Stay);
        Button(T("放弃更改", "Discard"), 0, -70, 850, Close, Stay);
        End(0);
    }

    private void Travel()
    {
        var gm = GameManager.UnsafeInstance;
        if (bindings.Changed) { Write(status, T("请先应用更改", "Apply your changes first")); return; }
        var hero = HeroController.instance;
        if (!Available(gm) || hero == null || !gm.inputHandler.PauseAllowed ||
            TeleportService.DeadOrRespawning(gm, hero) || gm.playerData.atBench ||
            !gm.playerData.bindCutscenePlayed || gm.playerData.isInventoryOpen || hero.cState.transitioning)
        {
            Write(status, T("当前无法打开传送面板", "Teleport unavailable"));
            return;
        }
        Close();
        RestoreInput();
        origin = gm.sceneName;
        resume = gm;
        deadline = Time.unscaledTime + 1.5f;
        gm.ui.TogglePauseGame();
    }

    private void RestoreNavigation()
    {
        if (recordingEvents != null && recordingEvents == EventSystem.current && Available(GameManager.UnsafeInstance))
            recordingEvents.sendNavigationEvents = true;
        recordingEvents = null;
    }

    private void RestoreInput()
    {
        // 游戏的切图或菜单淡出已经接管输入时，由游戏自行恢复。
        var gm = GameManager.UnsafeInstance;
        if (input != null && !input.acceptingInput && gm != null && gm.inputHandler == input &&
            !gm.IsInSceneTransition && gm.ui != null && !gm.ui.IsFadingMenu) input.StartAcceptingInput();
        input = null;
    }

    private void Close()
    {
        if (!open) return;
        open = false;
        blocked = Time.frameCount;
        capture = null;
        RestoreNavigation();
        bindings.Discard();
        if (root != null) root.gameObject.SetActive(false);
        if (container != null) container.gameObject.SetActive(true);
        if (entry != null && screen != null && Available(GameManager.UnsafeInstance))
        {
            if (screen.topFleur != null) screen.topFleur.SetTrigger("show");
            if (screen.bottomFleur != null) screen.bottomFleur.SetTrigger("show");
            if (EventSystem.current != null && !EventSystem.current.alreadySelecting)
                UIManager.HighlightSelectableNoSound(entry);
        }
    }

    private void Fail(Exception error)
    {
        Hide();
        TeleportMod.Logger?.LogError(error);
    }

    internal void Hide()
    {
        resume = null;
        Close();
        RestoreInput();
        Unlink();
        if (entry != null) entry.gameObject.SetActive(false);
    }

    public void Dispose()
    {
        Hide();
        if (entry != null) Object.Destroy(entry.gameObject);
        if (root != null) Object.Destroy(root.gameObject);
        root = null;
        entry = null;
        screen = null;
    }
}
