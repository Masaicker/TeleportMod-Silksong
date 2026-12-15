using System;
using System.Collections.Generic;
using System.Linq;
using InControl;
using UnityEngine;

internal enum ModAction
{
    Panel, Save1, Save2, Save3, Save4, Save5,
    Load1, Load2, Load3, Load4, Load5,
    Entry, Bench, Rescue, Clear, Quit
}

// 录入与执行共用按键表示。旧版手柄配置同时使用 InControl 和 Unity 的原始按钮号。
internal readonly struct ModKey : IEquatable<ModKey>
{
    internal readonly KeyCode Key;
    internal readonly InputControlType Control;
    internal ModKey(KeyCode key) { Key = key; Control = 0; }
    internal ModKey(InputControlType control)
    {
        Key = 0;
        // v1.3.0 录入的是手柄专用名称。统一后，换手柄、查冲突和重新录入都按同一位置处理。
        Control = control switch
        {
            InputControlType.Back or InputControlType.View or InputControlType.Select or
                InputControlType.Share or InputControlType.Create or InputControlType.Minus => InputControlType.LeftCommand,
            InputControlType.Start or InputControlType.Menu or InputControlType.Options or
                InputControlType.Plus => InputControlType.RightCommand,
            _ => control
        };
    }
    public bool Equals(ModKey other) => Key == other.Key && Control == other.Control;
    public override bool Equals(object? obj) => obj is ModKey other && Equals(other);
    public override int GetHashCode() => (int)Key * 1000 + (int)Control;
    public override string ToString() => Control == 0 ? Key.ToString() : Control.ToString();

    internal bool Pressed(bool down)
    {
        if (Control == 0) return down ? Input.GetKeyDown(Key) : Input.GetKey(Key);
        var device = InputManager.ActiveDevice;
        return device != null && device.IsAttached &&
               (down ? device[Control].WasPressed : device[Control].IsPressed);
    }

    internal bool Modifier => Key == KeyCode.LeftControl || Key == KeyCode.RightControl ||
        Key == KeyCode.LeftAlt || Key == KeyCode.RightAlt || Key == KeyCode.LeftShift || Key == KeyCode.RightShift;

    internal string Label(InputDeviceStyle style, bool symbols)
    {
        if (Control == InputControlType.LeftCommand) return style.LeftCommandControl().ToString();
        if (Control == InputControlType.RightCommand) return style.RightCommandControl().ToString();
        bool ps = style is InputDeviceStyle.PlayStation2 or InputDeviceStyle.PlayStation3 or
            InputDeviceStyle.PlayStation4 or InputDeviceStyle.PlayStation5 or InputDeviceStyle.PlayStationVita;
        bool nintendo = style == InputDeviceStyle.NintendoSwitch;
        if (ps && Control >= InputControlType.Action1 && Control <= InputControlType.Action4)
            return Control switch
            {
                InputControlType.Action1 => symbols ? "×" : "Cross",
                InputControlType.Action2 => symbols ? "○" : "Circle",
                InputControlType.Action3 => symbols ? "□" : "Square",
                _ => symbols ? "△" : "Triangle"
            };
        return ToString() switch
        {
            "LeftControl" => "Ctrl", "RightControl" => "R Ctrl", "LeftAlt" => "Alt", "RightAlt" => "R Alt",
            "LeftShift" => "Shift", "RightShift" => "R Shift", "BackQuote" => "`", "Minus" => "-",
            "LeftBumper" => ps ? "L1" : nintendo ? "L" : "LB",
            "RightBumper" => ps ? "R1" : nintendo ? "R" : "RB",
            "LeftTrigger" => ps ? "L2" : nintendo ? "ZL" : "LT",
            "RightTrigger" => ps ? "R2" : nintendo ? "ZR" : "RT",
            "LeftStickButton" => "L3", "RightStickButton" => "R3",
            "DPadUp" => "D-Pad ↑", "DPadDown" => "D-Pad ↓", "DPadLeft" => "D-Pad ←", "DPadRight" => "D-Pad →",
            "Action1" => nintendo ? "B" : "A", "Action2" => nintendo ? "A" : "B",
            "Action3" => nintendo ? "Y" : "X", "Action4" => nintendo ? "X" : "Y",
            var name when name.StartsWith("Alpha") => name.Substring(5),
            var name when name.StartsWith("JoystickButton") => "Pad " + name.Substring(14),
            var name => name
        };
    }

    internal static bool TryParse(string name, bool pad, out ModKey key)
    {
        key = default;
        if (string.IsNullOrWhiteSpace(name) || !char.IsLetter(name[0]) || name.Contains(",")) return false;
        if (pad && Enum.TryParse(name, true, out InputControlType control) &&
            (control >= InputControlType.LeftStickUp && control <= InputControlType.Action4 ||
             control >= InputControlType.Back && control <= InputControlType.Guide ||
             control is InputControlType.LeftCommand or InputControlType.RightCommand))
        {
            key = new ModKey(control);
            return true;
        }
        if (!Enum.TryParse(name, true, out KeyCode code) || !Enum.IsDefined(typeof(KeyCode), code) ||
            code == KeyCode.None || (pad ? code < KeyCode.JoystickButton0 || code > KeyCode.JoystickButton19
                                       : code >= KeyCode.JoystickButton0)) return false;
        key = new ModKey(code);
        return true;
    }
}

internal sealed class Shortcut
{
    internal readonly ModKey[] Keys;
    internal Shortcut(params ModKey[] keys) => Keys = keys;

    internal string Label(InputDeviceStyle style = InputDeviceStyle.Unknown, bool symbols = true) =>
        Keys.Length == 0 ? "—" : string.Join(" + ", Keys.Select(k => k.Label(style, symbols)));

    internal bool BothSticks => Keys.Length == 2 && (
        Keys[0].Control == InputControlType.LeftStickButton && Keys[1].Control == InputControlType.RightStickButton ||
        Keys[1].Control == InputControlType.LeftStickButton && Keys[0].Control == InputControlType.RightStickButton);

    internal bool Triggered()
    {
        // 双摇杆同时按下时，两键到达的先后可能差一帧。旧版存取组合仍由末键触发。
        if (BothSticks)
            return Keys[0].Pressed(false) && Keys[1].Pressed(false) &&
                   (Keys[0].Pressed(true) || Keys[1].Pressed(true));
        if (Keys.Length == 0 || !Keys[Keys.Length - 1].Pressed(true)) return false;
        for (int i = 0; i < Keys.Length - 1; i++)
            if (!Keys[i].Pressed(false)) return false;
        return true;
    }

    public override string ToString() => string.Join("+", Keys.Select(k => k.ToString()));

    internal bool UnsafeSingleKey(ModAction action) =>
        Keys.Length == 1 && (action == ModAction.Clear || action == ModAction.Quit);

    internal static Shortcut? Parse(string text, bool pad)
    {
        if (text == "-") return new Shortcut();
        string[] parts = text.Split('+');
        if (parts.Length > 3) return null;
        var keys = new ModKey[parts.Length];
        for (int i = 0; i < parts.Length; i++)
            if (!ModKey.TryParse(parts[i].Trim(), pad, out keys[i]) || Array.IndexOf(keys, keys[i], 0, i) >= 0)
                return null;
        return new Shortcut(keys);
    }

    internal bool Conflicts(Shortcut other, bool gamepad = false)
    {
        if (Keys.Length == 0 || other.Keys.Length == 0) return false;
        // 同一个末键可以配不同的手柄修饰键，Read 会优先执行最长组合。
        // 单键若在另一组合中充当修饰键，按下时会提前触发，仍需阻止。
        if (gamepad && Keys.Length != other.Keys.Length && Keys[Keys.Length - 1].Equals(other.Keys[other.Keys.Length - 1]))
            return false;
        return Keys.All(other.Keys.Contains) || other.Keys.All(Keys.Contains);
    }
}

// 只在设置页录入期间轮询。松开第一个键后结束，不把打开对话框的点击算进去。
internal sealed class KeyCapture
{
    private static readonly ModKey[] Keyboard = Enum.GetValues(typeof(KeyCode)).Cast<KeyCode>()
        .Where(k => k > KeyCode.None && k < KeyCode.Mouse0 && k != KeyCode.Escape)
        .Distinct().Select(k => new ModKey(k)).OrderByDescending(k => k.Modifier).ToArray();
    private static readonly ModKey[] Pad = new[]
    {
        InputControlType.LeftBumper, InputControlType.RightBumper, InputControlType.LeftTrigger,
        InputControlType.RightTrigger, InputControlType.LeftStickButton, InputControlType.RightStickButton,
        InputControlType.LeftCommand, InputControlType.RightCommand,
        InputControlType.DPadUp, InputControlType.DPadDown, InputControlType.DPadLeft, InputControlType.DPadRight,
        InputControlType.Action1, InputControlType.Action2, InputControlType.Action3, InputControlType.Action4
    }.Select(c => new ModKey(c)).ToArray();
    private static readonly ModKey[] RawPad = Enumerable.Range(0, 20)
        .Select(i => new ModKey(KeyCode.JoystickButton0 + i)).ToArray();

    private readonly List<ModKey> keys = new List<ModKey>();
    private bool ready, pendingRaw;
    private InputDevice? recordedDevice;
    internal bool Disconnected => recordedDevice != null &&
        (!recordedDevice.IsAttached || recordedDevice != InputManager.ActiveDevice);
    internal string? GameAction { get; private set; }
    internal ModAction? PadConflict { get; private set; }
    internal Shortcut? Preview { get; private set; }
    internal bool TooMany => keys.Count > 3;

    internal Shortcut? Poll(TeleportBindings bindings, TeleportBindings.Binding edited, HeroActions actions)
    {
        bool pad = edited.Pad;
        var device = InputManager.ActiveDevice;
        bool known = device != null && device.IsAttached && device.IsKnown;
        if (!ready)
        {
            var candidates = !pad ? Keyboard : known ? Pad : RawPad;
            ready = !candidates.Any(k => k.Pressed(false));
            return null;
        }
        if (pad)
        {
            // 首次唤醒手柄时 Unity 可能先上报编号，给 InControl 一帧确定活动设备。
            bool logical = keys.Count == 0 ? known : recordedDevice != null;
            if (!logical && keys.Count == 0 && (device == null || !device.IsAttached))
            {
                bool wasPending = pendingRaw;
                pendingRaw = RawPad.Any(k => k.Pressed(false));
                if (!wasPending || !pendingRaw) return null;
            }
            foreach (var key in logical ? Pad : RawPad)
                if (key.Pressed(false) && !keys.Contains(key)) keys.Add(key);
            if (logical && keys.Count > 0) recordedDevice = device;
        }
        else
        {
            foreach (var key in Keyboard)
                if (key.Pressed(true) && !keys.Contains(key)) keys.Add(key);
        }
        if (keys.Count == 0 || TooMany) return null;
        if (Preview?.Keys.Length != keys.Count)
        {
            Preview = new Shortcut(keys.ToArray());
            // 录入时两套输入源都能读到，借此识别旧编号和新命名按键之间的冲突。
            if (pad) PadConflict = bindings.HeldConflict(edited, keys.Count);
            GameAction = null;
            foreach (var action in actions.Actions)
            {
                if (action.Bindings.Any(b => pad
                    ? b is DeviceBindingSource source && keys.Contains(new ModKey(source.Control))
                    : b is KeyBindingSource && b.GetState(InputManager.ActiveDevice)))
                {
                    GameAction = action.Name;
                    break;
                }
            }
        }
        if (keys.All(k => k.Pressed(false))) return null;
        return Preview;
    }
}
