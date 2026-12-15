using BepInEx.Configuration;
using GlobalEnums;
using InControl;
using UnityEngine;
using static TeleportMod;

int count = 0;
void Check(bool value, string name)
{
    if (!value) throw new Exception(name);
    Console.WriteLine($"PASS  {name}");
    count++;
}

string root = Directory.CreateDirectory(Path.Combine(AppContext.BaseDirectory, "fixtures", Guid.NewGuid().ToString("N"))).FullName;
string file = Path.Combine(root, "savedata.json");
const string legacy = """
{"saveSlots":{"1":{"scene":"Bay_Island_Test","x":291.9,"y":26.6,"z":0.004,"hasData":true,"saveTimeString":"2025-12-24 11:55:03"}}}
""";
File.WriteAllText(file, legacy);
var store = new LocationStore(file);
store.Load(Console.WriteLine);
Check(store.Quick[1].saveTime == new DateTime(2025,12,24,11,55,3) && store.Quick[1].position.z == .004f, "legacy coordinates and timestamp");
var point = new Vector3(1, 2, 3);
store.Commit((_, manual) =>
{
    for (int i = 0; i < 100; i++) manual.Add("id"+i, new ExtendedSaveSlot(point, "room", "显示名称", "note"));
});
Check(File.ReadAllText(file + ".bak") == legacy, "previous file backed up");
var reloaded = new LocationStore(file);
reloaded.Load(Console.WriteLine);
Check(reloaded.Count == 101 && reloaded.Manual["id99"].serialNumber == 100 && reloaded.Manual["id0"].customNote == "note" &&
    reloaded.Manual["id7"].displayName == "显示名称", "100 locations round trip");
reloaded.Commit((_, m) => m.Remove("id99"));
string before = File.ReadAllText(file);
using (File.Open(file + ".tmp", FileMode.Create, FileAccess.ReadWrite, FileShare.None))
{
    bool failed = false;
    try { reloaded.Commit((_, m) => m.Add("failed", new ExtendedSaveSlot(point, "room"))); }
    catch (IOException) { failed = true; }
    Check(failed && !reloaded.Manual.ContainsKey("failed") && File.ReadAllText(file) == before, "locked temp file rolls back");
}
reloaded.Commit((_, m) => m.Add("ok", new ExtendedSaveSlot(point, "room")));
Check(reloaded.Manual["ok"].serialNumber == 101 && File.ReadAllText(file + ".bak") == before, "serial rollback and repeated replace");
File.WriteAllText(file, "{broken");
var recovered = new LocationStore(file);
recovered.Load(_ => {});
bool blocked = false;
try { recovered.Commit((q,m) => m.Clear()); } catch (InvalidOperationException) { blocked = true; }
Check(recovered.ReadOnly && blocked && recovered.Count == 100 && File.ReadAllText(file) == "{broken", "backup read-only on corruption");
File.WriteAllText(file, "{}");
File.WriteAllText(file + ".bak", "bad");
recovered = new LocationStore(file);
recovered.Load(_ => {});
Check(recovered.ReadOnly && recovered.Count == 0, "both files invalid");

Shortcut Parse(string s, bool pad = false) => Shortcut.Parse(s,pad) ?? throw new Exception(s);
Check(Parse("LeftControl+Alpha1").Conflicts(Parse("Alpha1")) && !Parse("LeftControl+Alpha1").Conflicts(Parse("LeftControl+Alpha2")), "subset conflicts and shared modifiers");
Check(Parse("RightControl+BackQuote").Conflicts(Parse("BackQuote+RightControl")) && TeleportBindings.Reserved(Parse("BackQuote")), "backup shortcut reserved");
Check(Shortcut.Parse("X+X",false) == null && Shortcut.Parse("LeftBumper",false) == null &&
    Shortcut.Parse("JoystickButton0", false) == null && Shortcut.Parse("JoystickButton20",true) == null, "reject duplicate and invalid keys");
Check(Parse("LeftBumper+RightBumper+RightStickButton",true).Label() == "LB + RB + R3" &&
    Parse("LeftBumper+JoystickButton7+LeftStickUp",true).Keys.Length == 3, "gamepad legacy inputs");

const InputDeviceStyle ps5 = InputDeviceStyle.PlayStation5;
const InputDeviceStyle xbox = InputDeviceStyle.XboxSeriesX;
const InputDeviceStyle pro = InputDeviceStyle.NintendoSwitch;
var faces = Enumerable.Range(1, 4).Select(i => Parse("Action" + i, true)).ToArray();
string Faces(InputDeviceStyle style) => string.Join("", faces.Select(s => s.Label(style)));
Check(Faces(ps5) == "×○□△" && Faces(xbox) == "ABXY" && Faces(pro) == "BAYX",
    "same face controls follow PS5, Xbox and Switch layouts");
Check(faces.Select(s => s.Label(ps5, false)).SequenceEqual(new[] { "Cross", "Circle", "Square", "Triangle" }),
    "PlayStation buttons remain readable when the menu font lacks symbols");
var options = Parse("LeftBumper+Options+Action1", true);
Check(options.Label(ps5) == "L1 + Options + ×" && options.Label(xbox) == "LB + Menu + A" &&
    options.Label(pro) == "L + Plus + B" && options.ToString() == "LeftBumper+RightCommand+Action1",
    "v1.3 Options binding follows controller changes without changing the saved position");
Check(options.Conflicts(Parse("LeftBumper+Start+Action1", true), true) &&
    options.Conflicts(Parse("LeftBumper+Plus+Action1", true), true) &&
    Shortcut.Parse("Menu+Options", true) == null, "command aliases cannot bypass conflict or duplicate detection");
var clear = Parse("LeftBumper+Back+Start", true);
Check(clear.Label(ps5) == "L1 + Create + Options" && clear.Label(InputDeviceStyle.PlayStation4) == "L1 + Share + Options" &&
    clear.Label(xbox) == "LB + View + Menu" && clear.Label(pro) == "L + Minus + Plus" &&
    clear.Label(InputDeviceStyle.Xbox360) == "LB + Back + Start", "both system keys match each device");

var defaultLoad = Parse("LeftBumper+RightBumper+DPadUp", true);
Check(!defaultLoad.Conflicts(Parse("DPadUp", true), true) &&
    defaultLoad.Conflicts(Parse("LeftBumper", true), true) &&
    defaultLoad.Conflicts(Parse("RightBumper+LeftBumper+DPadUp", true), true),
    "gamepad trigger can be reused without accepting a conflicting modifier or duplicate");

var local = MarkerLayout.InRoom(new Vector3(75, 10, 0), 100, 40, new Vector3(8, 4, 1));
Check(local.x == 2 && local.y == -1, "room projection uses independent axes");
var layout = new MarkerLayout();
for (int i = 1; i <= 5; i++) layout.Add(i, new Vector2(i, i));
Check(layout.Count == 1 && layout.Masks[0] == 31, "five overlapping pins merge");
layout.Reset();
for (int i = 1; i <= 5; i++) layout.Add(i, new Vector2(i * 60, i * 60));
Check(layout.Count == 5 && layout.Masks[4] == 16, "zoom separates pins");
var spriteSize = new Vector3(8, 4, 1);
Check(!MarkerLayout.TryOffset(point, null, spriteSize, out var center) && center.x == 0 && center.y == 0,
    "old slots use the room center before calibration");
Check(!MarkerLayout.TryOffset(point, new[] { float.NaN, 3f }, spriteSize, out _) &&
    !MarkerLayout.TryOffset(point, new[] { 12f, 0f }, spriteSize, out _), "damaged map cache falls back to a room marker");
Check(MarkerLayout.TryOffset(new Vector3(75, 10, 0), new[] { 100f, 40f }, spriteSize, out var accurate) &&
    accurate.x == 2 && accurate.y == -1, "known room restores exact position");
Check(MarkerLayout.TryOffset(new Vector3(56.88f, 31.57f, 0), new[] { 160f, 229f }, null, out var organ, mapped: true)
    && organ.x == 0 && organ.y == 0, "Organ_01 uses the native compass anchor without a room sprite");
Check(!MarkerLayout.TryOffset(point, new[] { 160f, 229f }, null, out _, mapped: false) &&
    !MarkerLayout.TryOffset(point, null, spriteSize, out _, mapped: true), "unmapped or uncalibrated rooms keep the area badge");
var view = new Vector2(1600, 900);
Check(MarkerLayout.TryProject(new Vector3(.25f, .75f, 1), view, out var screen) && screen.x == -400 && screen.y == 225 &&
    MarkerLayout.TryProject(new Vector3(.25f, .75f, 1), new Vector2(2560, 1080), out screen) && screen.x == -640 && screen.y == 270,
    "map positions track the camera aspect ratio");
Check(!MarkerLayout.TryProject(new Vector3(1.1f, .4f, 1), view, out _) &&
    !MarkerLayout.TryProject(new Vector3(float.NaN, 0, 1), view, out _) &&
    !MarkerLayout.TryProject(new Vector3(.5f, .5f, -1), view, out _), "map viewport clipping");
MarkerLayout.LayerOpacity(false, .25f, out var detail, out var wide);
Check(detail == 0 && wide == .25f, "overview follows the native menu fade on open and close");
MarkerLayout.LayerOpacity(true, 0, out detail, out wide);
Check(detail == 1 && wide == 0, "native camera controls quick map fade without a second fade");
bool singleLayer = true;
for (int i = 0; i <= 100; ++i)
{
    MarkerLayout.LayerOpacity(true, i / 100f, out detail, out wide);
    singleLayer &= detail * wide == 0 && detail >= 0 && wide >= 0;
}
Check(singleLayer && wide == 1, "zoom never shows the same slot twice");
layout.Reset();
layout.Add(2, new Vector2(10, 10), true);
layout.Add(5, new Vector2(10, 10), true);
Check(layout.Count == 1 && layout.Approximate[0] && layout.Masks[0] == 18, "two old slots in one room share a numbered area pin");
layout.Reset();
layout.Add(1, new Vector2(0, 0));
layout.Add(2, new Vector2(0, 85), true);
Check(layout.Count == 1 && layout.Approximate[0], "a pin above its tip overlaps a higher centered badge");
layout.Reset();
layout.Add(1, new Vector2(0, 0), true);
layout.Add(2, new Vector2(0, 41));
Check(layout.Count == 2, "a higher exact point clears the lower room badge");
layout.Reset();
layout.Add(2, new Vector2(10, 10));
Check(!layout.Approximate[0] && layout.Masks[0] == 2, "area style clears on return to gameplay");

string cfg = Path.Combine(root, "test.cfg");
File.WriteAllText(cfg, "[键盘存档槽按键 | Keyboard Slot Keys]\n键盘存档槽1 | Keyboard Slot 1 = Q\n");
TeleportBindings LoadBindings() => new TeleportBindings(new ConfigFile(cfg, false) { SaveOnConfigSet = false });
var settings = LoadBindings();
Check(settings.Volume == .5f && !settings.Alternate && !settings.DetailedLogging.Value, "old configs inherit sound and logging defaults");
settings.VolumeDraft = .2f;
settings.AlternateDraft = settings.LoggingDraft = true;
settings.Discard();
Check(settings.VolumeDraft == .5f && !settings.AlternateDraft && !settings.LoggingDraft && !settings.Changed, "discard all general settings");
var save = settings.Get(ModAction.Save1, false);
Check(save.Current.ToString() == "LeftControl+Q", "legacy cfg inherited");
Check(settings.HasCustomLegacy(false) && !settings.HasCustomLegacy(true), "offer legacy keys only for a customized device");
Check(new[] { ModAction.Load5, ModAction.Bench, ModAction.Rescue, ModAction.Entry }
    .Select(a => settings.Get(a, true).Current.ToString()).SequenceEqual(faces.Select(s => "LeftBumper+RightBumper+" + s)) &&
    settings.Get(ModAction.Save5, true).Current.ToString() == options.ToString() &&
    settings.Get(ModAction.Clear, true).Current.ToString() == clear.ToString(), "factory gamepad bindings use logical buttons");

string padCfg = Path.Combine(root, "gamepad.cfg");
TeleportBindings LoadPad() => new(new ConfigFile(padCfg, false) { SaveOnConfigSet = false });
const string oldPad = """
[手柄存档槽按键 | Gamepad Slot Keys]
手柄存档槽1 | Gamepad Slot 1 = JoystickButton12
手柄存档槽5 | Gamepad Slot 5 = JoystickButton0
[手柄修饰键 | Gamepad Modifiers]
保存触发键 | Save Trigger = JoystickButton7
传送修饰键1 | Teleport Modifier 1 = LeftTrigger
[手柄特殊功能 | Gamepad Special]
椅子传送按键 | Bench Teleport = JoystickButton0
""";
File.WriteAllText(padCfg, oldPad);
var oldBindings = LoadPad();
Check(oldBindings.Get(ModAction.Save1, true).Current.Label(ps5) == "L1 + Options + Pad 12" &&
    oldBindings.Get(ModAction.Load1, true).Current.Label(ps5) == "L2 + R1 + Pad 12" &&
    oldBindings.Get(ModAction.Bench, true).Current.Label(ps5) == "L2 + R1 + Pad 0" &&
    oldBindings.Get(ModAction.Load5, true).Current.Label(ps5) == "L2 + R1 + ×" &&
    oldBindings.HasCustomLegacy(true) && File.ReadAllText(padCfg) == oldPad,
    "v1.2 custom numbers and modifiers survive alongside positional defaults without rewriting cfg");
File.AppendAllText(padCfg, """

[Gamepad shortcuts]
Save1 = LeftBumper+Options+Action4
Save5 = LeftBumper+Options+Action1
Load5 =
Bench = -
Rescue = JoystickButton2
""");
var mixed = LoadPad();
Check(mixed.Get(ModAction.Save1, true).Current.Label(ps5) == "L1 + Options + △" &&
    mixed.Get(ModAction.Load1, true).Current.Label(ps5) == "L2 + R1 + Pad 12" &&
    mixed.Get(ModAction.Save5, true).Current.Label(ps5) == "L1 + Options + ×" &&
    mixed.Get(ModAction.Load5, true).Current.Label(ps5) == "L2 + R1 + ×" &&
    mixed.Get(ModAction.Bench, true).Current.Keys.Length == 0 &&
    mixed.Get(ModAction.Rescue, true).Current.ToString() == "JoystickButton2", "per-action overrides, unbinds and blank inheritance");
mixed.Get(ModAction.Save1, true).Draft = Parse("RightTrigger+Create+Action3", true);
mixed.Apply();
var rebound = LoadPad();
Check(rebound.Get(ModAction.Save1, true).Override.Value == "RightTrigger+LeftCommand+Action3" &&
    rebound.Get(ModAction.Save1, true).Current.Label(pro) == "ZR + Minus + Y" &&
    rebound.Get(ModAction.Save5, true).Override.Value == "LeftBumper+Options+Action1" &&
    rebound.Get(ModAction.Bench, true).Current.Keys.Length == 0, "only the edited action is saved in portable form");
rebound.ResetPage(true, false);
rebound.Apply();
var padDefaults = LoadPad();
Check(padDefaults.Get(ModAction.Load5, true).Current.Label(ps5) == "L1 + R1 + ×" &&
    padDefaults.Get(ModAction.Bench, true).Current.Label(ps5) == "L1 + R1 + ○", "factory reset overrides custom legacy gamepad fields");
padDefaults.ResetPage(true, true);
padDefaults.Apply();
var restoredPad = LoadPad();
Check(restoredPad.Get(ModAction.Save1, true).Current.Label(ps5) == "L1 + Options + Pad 12" &&
    restoredPad.Get(ModAction.Bench, true).Current.Label(ps5) == "L2 + R1 + Pad 0", "restore old gamepad fields after reset and restart");

save.Draft = Parse("RightShift+K");
settings.Discard();
Check(save.Current == save.Draft && !settings.Changed, "draft discarded");
save.Draft = Parse("RightShift+K");
settings.MapDraft = false;
settings.VolumeDraft = .3f;
settings.AlternateDraft = settings.LoggingDraft = true;
settings.Apply();
var saved = LoadBindings();
Check(saved.Volume == .3f && saved.Alternate && saved.DetailedLogging.Value, "sound and logging use the same config as keys");
Check(!saved.MapPins && saved.PadEnabled && saved.Get(ModAction.Save1,false).Current.ToString() == "RightShift+K" &&
    saved.Get(ModAction.Load1,false).Current.ToString() == "LeftAlt+Q" && File.Exists(cfg + ".bak"), "restart preserves independent changes");

string external = Path.Combine(root, "external.cfg");
File.WriteAllText(external, "[Gamepad shortcuts]\nPanel = RightStickButton\n[Markers]\nMap = false\n");
var externalBindings = new TeleportBindings(new ConfigFile(external, false) { SaveOnConfigSet = false });
var externalPanel = externalBindings.Get(ModAction.Panel, true);
Check(externalPanel.Current.Label() == "R3" && !externalBindings.MapPins, "gamepad and map cfg values respected");
File.WriteAllText(external, "[Gamepad shortcuts]\nPanel = LeftStickButton\n[Markers]\nMap = true\n");
File.SetLastWriteTimeUtc(external, DateTime.UtcNow.AddSeconds(-5));
externalBindings.PadDraft = false;
bool conflictBlocked = false;
try { externalBindings.Apply(); } catch (IOException) { conflictBlocked = true; }
Check(conflictBlocked && File.ReadAllText(external).Contains("Map = true"), "external cfg edit survives pending UI changes");
externalBindings.Discard();
externalBindings.ReloadSettings();
Check(externalBindings.MapDraft && externalPanel.Current.Label() == "L3", "reopening settings reads cfg");

var trip = new TeleportRequest("Bay_Island_Test", null);
Check(trip.Load.EntryGateName == "left1" && !trip.Load.EntrySkip &&
    trip.IsCurrent(trip.Load, "source", true, GameState.LOADING, false) &&
    trip.IsCurrent(trip.Load, "Bay_Island_Test", false, GameState.PLAYING, false), "DLC native entry and arrival");
var again = new TeleportRequest("Bay_Island_Test", "door2");
Check(again.Load.EntryGateName == "door2" &&
    !trip.IsCurrent(again.Load, "Bay_Island_Test", false, GameState.PLAYING, false), "same room with a different load");
Check(!again.IsCurrent(again.Load, "Bay_Island_Test", false, GameState.PLAYING, true) &&
    !again.IsCurrent(again.Load, "Bay_Island_Test", false, GameState.PLAYING, false), "respawn permanently cancels positioning");
var aborted = new TeleportRequest("room", null);
aborted.Cancel();
Check(!aborted.IsCurrent(aborted.Load, "room", false, GameState.PLAYING, false), "cancelled requests cannot reposition");
var wrong = new TeleportRequest("room", null);
Check(!wrong.IsCurrent(wrong.Load, "other", false, GameState.PLAYING, false), "wrong scene cancels positioning");
var menu = new TeleportRequest("room", null);
Check(!menu.IsCurrent(menu.Load, "room", true, GameState.MAIN_MENU, false), "menu cancels positioning");

string invalid = Path.Combine(root, "invalid.json");
foreach (var bad in new[] { legacy.Replace("291.9", "\"NaN\""), legacy.Replace("\"x\":291.9,", ""),
    legacy.Replace("\"x\":291.9,", "\"x\":1,\"x\":2,") })
{
    File.WriteAllText(invalid, bad);
    var broken = new LocationStore(invalid);
    broken.Load(_ => {});
    Check(broken.ReadOnly && File.ReadAllText(invalid) == bad, "invalid coordinate file protected");
}
Check(saved.Get(ModAction.Panel, true).Current.Label() == "L3 + R3", "default panel requires both stick buttons");
externalBindings.ResetPage(true, false);
Check(externalPanel.Draft.Label() == "L3 + R3" && externalPanel.Current.Label() == "L3", "factory reset previews both sticks without changing custom L3");
var padPanel = saved.Get(ModAction.Panel, true);
var customPad = Parse("RightStickButton+DPadRight", true);
padPanel.Draft = customPad;
saved.Apply();
Check(LoadBindings().Get(ModAction.Panel, true).Current.ToString() == customPad.ToString(),
    "custom gamepad binding survives cfg round trip");
saved.MapDraft = true;
using (File.Open(cfg + ".bak", FileMode.Open, FileAccess.ReadWrite, FileShare.None))
{
    bool failed = false;
    try { saved.Apply(); } catch (IOException) { failed = true; }
    Check(failed && !saved.MapPins && !LoadBindings().MapPins, "failed config backup keeps prior settings");
}
string occupied = Path.Combine(root, "occupied.cfg");
File.WriteAllText(occupied, "[键盘存档槽按键 | Keyboard Slot Keys]\n键盘存档槽1 | Keyboard Slot 1 = F6\n");
var custom = new TeleportBindings(new ConfigFile(occupied, false) { SaveOnConfigSet = false });
Check(custom.Get(ModAction.Panel, false).Current.Keys.Length == 0 &&
    custom.Get(ModAction.Load1, false).Current.ToString() == "LeftAlt+F6", "old F6 binding takes precedence");
custom.ResetPage(false, true);
Check(!custom.Changed, "restore legacy keys keeps occupied F6 disabled");
var quit = custom.Get(ModAction.Quit, false);
quit.Draft = Parse("Q");
bool unsafeRejected = false;
try { custom.Apply(); } catch (InvalidOperationException) { unsafeRejected = true; }
Check(unsafeRejected && quit.Current.ToString() == "LeftControl+F9" &&
    Parse("Action1", true).UnsafeSingleKey(ModAction.Clear), "destructive single key rejected");
custom.Discard();
custom.ResetPage(false, false);
custom.Apply();
var factory = new TeleportBindings(new ConfigFile(occupied, false) { SaveOnConfigSet = false });
Check(factory.Get(ModAction.Panel, false).Current.Label() == "F6" &&
    factory.Get(ModAction.Save1, false).Current.ToString() == "LeftControl+Alpha1", "factory reset after legacy override");
factory.ResetPage(false, true);
factory.Apply();
var restored = new TeleportBindings(new ConfigFile(occupied, false) { SaveOnConfigSet = false });
Check(restored.Get(ModAction.Panel, false).Current.Keys.Length == 0 &&
    restored.Get(ModAction.Save1, false).Current.ToString() == "LeftControl+F6", "restore legacy after factory reset");

var missing = Path.Combine(root, "fresh.json");
var fresh = new LocationStore(missing);
fresh.Load(_ => {});
fresh.Commit((q, _) => q[5] = new SaveSlot(point, "room"));
Check(File.Exists(missing) && !File.Exists(missing + ".bak") && fresh.Quick[5].position.y == 2, "initial save creates file");
fresh.Commit((q, m) => { q.Clear(); m.Clear(); });
var empty = new LocationStore(missing);
empty.Load(_ => {});
Check(empty.Count == 0 && !empty.ReadOnly && File.Exists(missing + ".bak"), "clear all keeps valid empty file and backup");
Console.WriteLine($"Passed {count} checks");
