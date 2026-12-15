using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx.Configuration;
using UnityEngine;

internal sealed class TeleportBindings
{
    internal static readonly ModAction[] Actions = (ModAction[])Enum.GetValues(typeof(ModAction));
    internal static readonly Shortcut BackupLeft = Shortcut.Parse("LeftControl+BackQuote", false)!;
    internal static readonly Shortcut BackupRight = Shortcut.Parse("RightControl+BackQuote", false)!;
    private const string Legacy = "旧版按键。可在暂停菜单的传送设置内改键 | Legacy binding. Rebind in Teleport settings.";
    private readonly ConfigFile config;
    private DateTime loadedAt;
    private readonly ConfigEntry<bool> gamepad, mapPins;
    private readonly Binding keyboardPanel, padPanel;
    private readonly ConfigEntry<float> volume;
    private readonly ConfigEntry<bool> alternate;
    internal readonly ConfigEntry<bool> DetailedLogging;
    internal float VolumeDraft;
    internal bool AlternateDraft, LoggingDraft;
    internal float Volume => float.IsFinite(volume.Value) ? Math.Clamp(volume.Value, 0f, 1f) : .5f;
    internal bool Alternate => alternate.Value;
    internal bool PadDraft, MapDraft;
    internal bool MapPins => mapPins.Value;
    private readonly List<Binding> bindings = new List<Binding>();

    internal sealed class Binding
    {
        internal readonly ModAction Action;
        internal readonly bool Pad;
        internal readonly ConfigEntry<string> Override;
        internal readonly Shortcut Factory;
        private readonly ConfigEntry<string>[] oldKeys;
        internal Shortcut Original { get; private set; } = null!;
        internal Shortcut Current = null!;
        internal Shortcut Draft = null!;

        internal Binding(ConfigFile config, ModAction action, bool pad, string fallback, params ConfigEntry<string>[] oldKeys)
        {
            Action = action;
            Pad = pad;
            Factory = Shortcut.Parse(fallback, pad)!;
            Override = config.Bind(pad ? "Gamepad shortcuts" : "Keyboard shortcuts", action.ToString(), "",
                "留空沿用旧配置，- 表示未绑定 | Blank inherits legacy keys, - disables.");
            this.oldKeys = oldKeys;
        }

        internal void ReadConfig()
        {
            // v1.2 的默认编号按当时文档里的键位解释。用户改过的字段仍按原值读取。
            var original = string.Join("+", oldKeys.Select((k, i) =>
                Pad && k.Value == (string)k.DefaultValue ? Factory.Keys[i].ToString() : k.Value));
            Original = oldKeys.Length == 0 ? Factory : Shortcut.Parse(original, Pad) ?? new Shortcut();
            var custom = Shortcut.Parse(Override.Value, Pad);
            Current = Draft = custom == null || custom.UnsafeSingleKey(Action) ? Original : custom;
        }
    }

    internal TeleportBindings(ConfigFile config)
    {
        this.config = config;
        DetailedLogging = config.Bind("日志设置 | Logging", "启用详细日志 | Enable Detailed Logging", false, "详细日志 | Detailed logging");
        alternate = config.Bind("音效设置 | Audio Settings", "启用彩蛋音效 | Enable Easter Egg Audio", false, "保存时使用彩蛋音效 | Alternate save sound");
        volume = config.Bind("音效设置 | Audio Settings", "音效音量 | Audio Volume", 0.5f, "0–1");
        mapPins = config.Bind("Markers", "Map", true, "快捷栏地图标记 | Quick slot markers on the map");
        gamepad = config.Bind("控制设置 | Controls", "启用手柄支持 | Enable Gamepad Support", true, "手柄快捷键 | Gamepad shortcuts");
        var saveModifierKey = config.Bind("按键设置 | Key Settings", "保存修饰键 | Save Modifier Key", "LeftControl", Legacy);
        var teleportModifierKey = config.Bind("按键设置 | Key Settings", "传送修饰键 | Teleport Modifier Key", "LeftAlt", Legacy);
        var resetModifierKey = config.Bind("按键设置 | Key Settings", "重置修饰键 | Reset Modifier Key", "LeftAlt", Legacy);
        var gamepadSlot1Key = config.Bind("手柄存档槽按键 | Gamepad Slot Keys", "手柄存档槽1 | Gamepad Slot 1", "DPadUp", Legacy);
        var gamepadSlot2Key = config.Bind("手柄存档槽按键 | Gamepad Slot Keys", "手柄存档槽2 | Gamepad Slot 2", "DPadDown", Legacy);
        var gamepadSlot3Key = config.Bind("手柄存档槽按键 | Gamepad Slot Keys", "手柄存档槽3 | Gamepad Slot 3", "DPadLeft", Legacy);
        var gamepadSlot4Key = config.Bind("手柄存档槽按键 | Gamepad Slot Keys", "手柄存档槽4 | Gamepad Slot 4", "DPadRight", Legacy);
        var gamepadSlot5Key = config.Bind("手柄存档槽按键 | Gamepad Slot Keys", "手柄存档槽5 | Gamepad Slot 5", "JoystickButton0", Legacy);
        var gamepadTeleportModifier1 = config.Bind("手柄修饰键 | Gamepad Modifiers", "传送修饰键1 | Teleport Modifier 1", "LeftBumper", Legacy);
        var gamepadTeleportModifier2 = config.Bind("手柄修饰键 | Gamepad Modifiers", "传送修饰键2 | Teleport Modifier 2", "RightBumper", Legacy);
        var gamepadSaveModifier = config.Bind("手柄修饰键 | Gamepad Modifiers", "保存修饰键 | Save Modifier", "LeftBumper", Legacy);
        var gamepadSaveTrigger = config.Bind("手柄修饰键 | Gamepad Modifiers", "保存触发键 | Save Trigger", "JoystickButton7", Legacy);
        var gamepadSafeRespawnKey = config.Bind("手柄特殊功能 | Gamepad Special", "安全重生按键 | Safe Respawn", "JoystickButton3", Legacy);
        var gamepadHardcodedTeleportKey = config.Bind("手柄特殊功能 | Gamepad Special", "硬编码传送按键 | Hardcoded Teleport", "JoystickButton2", Legacy);
        var gamepadBenchTeleportKey = config.Bind("手柄特殊功能 | Gamepad Special", "椅子传送按键 | Bench Teleport", "JoystickButton1", Legacy);
        var gamepadClearAllModifier1 = config.Bind("手柄重置组合 | Gamepad Reset Combo", "重置修饰键1 | Reset Modifier 1", "LeftBumper", Legacy);
        var gamepadClearAllModifier2 = config.Bind("手柄重置组合 | Gamepad Reset Combo", "重置修饰键2 | Reset Modifier 2", "JoystickButton6", Legacy);
        var gamepadClearAllTrigger = config.Bind("手柄重置组合 | Gamepad Reset Combo", "重置触发键 | Reset Trigger", "JoystickButton7", Legacy);
        var slot1Key = config.Bind("键盘存档槽按键 | Keyboard Slot Keys", "键盘存档槽1 | Keyboard Slot 1", "Alpha1", Legacy);
        var slot2Key = config.Bind("键盘存档槽按键 | Keyboard Slot Keys", "键盘存档槽2 | Keyboard Slot 2", "Alpha2", Legacy);
        var slot3Key = config.Bind("键盘存档槽按键 | Keyboard Slot Keys", "键盘存档槽3 | Keyboard Slot 3", "Alpha3", Legacy);
        var slot4Key = config.Bind("键盘存档槽按键 | Keyboard Slot Keys", "键盘存档槽4 | Keyboard Slot 4", "Alpha4", Legacy);
        var slot5Key = config.Bind("键盘存档槽按键 | Keyboard Slot Keys", "键盘存档槽5 | Keyboard Slot 5", "Alpha5", Legacy);
        var safeRespawnKey = config.Bind("键盘特殊功能 | Keyboard Special", "键盘安全重生 | Keyboard Safe Respawn", "Alpha6", Legacy);
        var resetAllKey = config.Bind("键盘特殊功能 | Keyboard Special", "键盘重置所有 | Keyboard Reset All", "Alpha0", Legacy);
        var hardcodedTeleportKey = config.Bind("键盘特殊功能 | Keyboard Special", "键盘硬编码传送 | Keyboard Hardcoded Teleport", "Minus", Legacy);
        var benchTeleportKey = config.Bind("键盘特殊功能 | Keyboard Special", "键盘椅子传送 | Keyboard Bench Teleport", "Alpha7", Legacy);
        void Add(ModAction action, bool pad, string fallback, params ConfigEntry<string>[] keys)
            => bindings.Add(new Binding(config, action, pad, fallback, keys));

        var slots = new[] { slot1Key, slot2Key, slot3Key, slot4Key, slot5Key };
        var padSlots = new[] { gamepadSlot1Key, gamepadSlot2Key, gamepadSlot3Key, gamepadSlot4Key, gamepadSlot5Key };
        for (int i = 0; i < slots.Length; i++)
        {
            Add(ModAction.Save1 + i, false, $"LeftControl+Alpha{i+1}", saveModifierKey, slots[i]);
            Add(ModAction.Load1 + i, false, $"LeftAlt+Alpha{i+1}", teleportModifierKey, slots[i]);
            string slot = i == 4 ? "Action1" : (string)padSlots[i].DefaultValue;
            Add(ModAction.Save1 + i, true, $"LeftBumper+RightCommand+{slot}", gamepadSaveModifier, gamepadSaveTrigger, padSlots[i]);
            Add(ModAction.Load1 + i, true, $"LeftBumper+RightBumper+{slot}", gamepadTeleportModifier1, gamepadTeleportModifier2, padSlots[i]);
        }
        Add(ModAction.Entry, false, "LeftAlt+Alpha6", resetModifierKey, safeRespawnKey);
        Add(ModAction.Rescue, false, "LeftAlt+Minus", resetModifierKey, hardcodedTeleportKey);
        Add(ModAction.Bench, false, "LeftAlt+Alpha7", teleportModifierKey, benchTeleportKey);
        Add(ModAction.Clear, false, "LeftAlt+Alpha0", resetModifierKey, resetAllKey);
        Add(ModAction.Quit, false, "LeftControl+F9");
        Add(ModAction.Entry, true, "LeftBumper+RightBumper+Action4", gamepadTeleportModifier1, gamepadTeleportModifier2, gamepadSafeRespawnKey);
        Add(ModAction.Rescue, true, "LeftBumper+RightBumper+Action3", gamepadTeleportModifier1, gamepadTeleportModifier2, gamepadHardcodedTeleportKey);
        Add(ModAction.Bench, true, "LeftBumper+RightBumper+Action2", gamepadTeleportModifier1, gamepadTeleportModifier2, gamepadBenchTeleportKey);
        Add(ModAction.Clear, true, "LeftBumper+LeftCommand+RightCommand", gamepadClearAllModifier1, gamepadClearAllModifier2, gamepadClearAllTrigger);
        Add(ModAction.Quit, true, "-");
        Add(ModAction.Panel, false, "F6");
        Add(ModAction.Panel, true, "LeftStickButton+RightStickButton");
        keyboardPanel = Get(ModAction.Panel, false);
        padPanel = Get(ModAction.Panel, true);
        ReadConfig();
    }

    private void ReadConfig()
    {
        foreach (var b in bindings) b.ReadConfig();
        foreach (var panel in bindings.Where(b => b.Action == ModAction.Panel))
            if (Conflict(panel, panel.Current) != null) panel.Current = panel.Draft = new Shortcut();
        Discard();
        loadedAt = File.GetLastWriteTimeUtc(config.ConfigFilePath);
    }

    internal bool EditedExternally => File.GetLastWriteTimeUtc(config.ConfigFilePath) != loadedAt;

    // 只在进入设置时访问文件。录入过程中保留草稿，不自动覆盖外部改动。
    internal void ReloadSettings()
    {
        if (!EditedExternally) return;
        bool autoSave = config.SaveOnConfigSet;
        try
        {
            config.SaveOnConfigSet = false;
            config.Reload();
            ReadConfig();
        }
        finally { config.SaveOnConfigSet = autoSave; }
    }

    internal bool PadEnabled => gamepad.Value;
    internal Binding Get(ModAction action, bool pad) => bindings.First(b => b.Action == action && b.Pad == pad);
    internal bool Changed => PadDraft != PadEnabled || MapDraft != MapPins ||
        VolumeDraft != Volume || AlternateDraft != Alternate || LoggingDraft != DetailedLogging.Value ||
        bindings.Any(b => b.Draft != b.Current);
    internal void Discard()
    {
        VolumeDraft = Volume;
        AlternateDraft = Alternate;
        LoggingDraft = DetailedLogging.Value;
        PadDraft = PadEnabled;
        MapDraft = MapPins;
        foreach (var b in bindings) b.Draft = b.Current;
    }
    internal bool HasCustomLegacy(bool pad) =>
        bindings.Any(b => b.Pad == pad && !b.Original.Keys.SequenceEqual(b.Factory.Keys));

    internal void ResetPage(bool pad, bool legacy)
    {
        foreach (var b in bindings)
        {
            if (b.Pad != pad) continue;
            var target = legacy ? b.Original : b.Factory;
            b.Draft = target.ToString() == b.Current.ToString() ? b.Current : target;
        }
        var panel = Get(ModAction.Panel, pad);
        if (legacy && Conflict(panel, panel.Draft) != null)
            panel.Draft = panel.Current.Keys.Length == 0 ? panel.Current : new Shortcut();
    }

    internal Binding? Conflict(Binding edited, Shortcut candidate)
        => bindings.FirstOrDefault(b => b != edited && b.Pad == edited.Pad && candidate.Conflicts(b.Draft, edited.Pad));

    // 只比较完整的按键组合。旧版按钮号与 InControl 名称可能指向同一物理按键。
    internal ModAction? HeldConflict(Binding edited, int held)
    {
        foreach (var b in bindings)
        {
            if (b == edited || !b.Pad || b.Draft.Keys.Length == 0) continue;
            if (b.Draft.Keys.Length == held && b.Draft.Keys.All(k => k.Pressed(false)))
                return b.Action;
        }
        return null;
    }

    internal static bool Reserved(Shortcut shortcut)
        => shortcut.Conflicts(BackupLeft) || shortcut.Conflicts(BackupRight);

    internal bool PadPanelPressed() => PadEnabled && padPanel.Current.Triggered();
    internal bool StickPanelPressed() => padPanel.Current.BothSticks && PadPanelPressed();
    internal bool KeyboardPanelPressed() => BackupLeft.Triggered() || BackupRight.Triggered() || keyboardPanel.Current.Triggered();
    internal bool TogglePressed() => KeyboardPanelPressed() || PadPanelPressed();

    internal ModAction? Read()
    {
        if (BackupLeft.Triggered() || BackupRight.Triggered()) return ModAction.Panel;
        Binding? result = null;
        foreach (var b in bindings)
        {
            if (b.Pad && !PadEnabled) continue;
            if (b.Current.Triggered() && (result == null || b.Current.Keys.Length > result.Current.Keys.Length))
                result = b;
        }
        return result?.Action;
    }

    internal void Apply()
    {
        if (bindings.Any(b => b.Draft.UnsafeSingleKey(b.Action)))
            throw new InvalidOperationException("A destructive shortcut needs at least two keys");
        var changed = bindings.Where(b => b.Current != b.Draft).ToArray();
        if (!Changed) return;
        if (EditedExternally) throw new IOException("Configuration changed on disk");
        var flags = (PadEnabled, MapPins, volume.Value, Alternate, DetailedLogging.Value);
        var previous = changed.Select(b => b.Override.Value).ToArray();
        bool autoSave = config.SaveOnConfigSet;
        string path = config.ConfigFilePath;
        bool backedUp = File.Exists(path);
        if (backedUp) File.Copy(path, path + ".bak", true);
        try
        {
            config.SaveOnConfigSet = false;
            (gamepad.Value, mapPins.Value) = (PadDraft, MapDraft);
            if (VolumeDraft != Volume) volume.Value = Math.Clamp(VolumeDraft, 0f, 1f);
            alternate.Value = AlternateDraft;
            DetailedLogging.Value = LoggingDraft;
            foreach (var b in changed)
                b.Override.Value = b.Draft.ToString() == b.Original.ToString() ? "" :
                    b.Draft.Keys.Length == 0 ? "-" : b.Draft.ToString();
            config.Save();
            loadedAt = File.GetLastWriteTimeUtc(path);
            foreach (var b in changed) b.Current = b.Draft;
        }
        catch
        {
            (gamepad.Value, mapPins.Value, volume.Value, alternate.Value, DetailedLogging.Value) = flags;
            for (int i = 0; i < changed.Length; i++) changed[i].Override.Value = previous[i];
            if (backedUp)
            {
                File.Copy(path + ".bak", path, true);
                loadedAt = File.GetLastWriteTimeUtc(path);
            }
            throw;
        }
        finally { config.SaveOnConfigSet = autoSave; }
    }
}
