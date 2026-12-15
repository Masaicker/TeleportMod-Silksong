using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using GlobalEnums;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Networking;
using static Words;

[BepInPlugin("Mhz.TeleportMod", "Teleport Mod", "1.3.2")]
public partial class TeleportMod : BaseUnityPlugin
{
    public new static ManualLogSource? Logger;
    public static ConfigEntry<bool>? enableDetailedLogging;
    private BindingPanel? settings;
    private TeleportBindings bindings = null!;
    private static LocationStore locations = null!;
    private TeleportService travel = null!;
    private TeleportUIManager? panel;
    private Harmony? harmony;
    private AudioSource? audioSource;
    private AudioClip? normalClip, alternateClip;
    private float lastSound = -1f;
    private int consumedFrame = -1;

    private void Awake()
    {
        Logger = base.Logger;
        bool autoSave = Config.SaveOnConfigSet;
        try
        {
            Config.SaveOnConfigSet = false;
            bindings = new TeleportBindings(Config);
            enableDetailedLogging = bindings.DetailedLogging;
            try
            {
                var file = new FileInfo(Config.ConfigFilePath);
                if (!file.Exists || file.Length == 0) Config.Save();
            }
            catch (IOException error) { Logger.LogWarning(error.Message); }
            catch (UnauthorizedAccessException error) { Logger.LogWarning(error.Message); }
        }
        finally { Config.SaveOnConfigSet = autoSave; }

        locations = new LocationStore(Path.Combine(Application.persistentDataPath, "TeleportMod", "savedata.json"));
        locations.Load(message => Logger.LogWarning(message));
        travel = new TeleportService(this, locations);
        settings = new BindingPanel(bindings);
        harmony = new Harmony("Mhz.TeleportMod");
        try { harmony.PatchAll(); }
        catch (Exception ex) { Logger.LogError(ex); }
        StartCoroutine(LoadAudio(false));
        StartCoroutine(LoadAudio(true));
        Logger.LogInfo($"Teleport loaded • {locations.Count} locations");
    }

    public static void LogInfo(string message)
    {
        if (enableDetailedLogging?.Value == true) Logger?.LogInfo(message);
    }

    public static bool CanPerformTeleportOperations() => TeleportService.Ready();

    private void OnEnable() => InControl.InputManager.OnUpdate += OnInputUpdate;

    private void OnInputUpdate(ulong tick, float delta)
    {
        // 原版 PlayMaker 也会读取 R3。仅在组合命中且能够打开面板时消费这一次嘲讽。
        if (bindings == null || TeleportUIManager.Visible || !bindings.StickPanelPressed() ||
            !CanPerformTeleportOperations()) return;
        var actions = GameManager.UnsafeInstance.inputHandler?.inputActions;
        var hero = HeroController.instance;
        if (actions != null && actions.Taunt.WasPressed &&
            actions.Taunt.LastInputType == InControl.BindingSourceType.DeviceBindingSource &&
            hero.CanInput() && !hero.controlReqlinquished && !hero.IsInputBlocked())
            actions.Taunt.ClearInputState();
    }

    public static Dictionary<string, ExtendedSaveSlot> GetAllSaveSlots()
    {
        var result = new Dictionary<string, ExtendedSaveSlot>();
        if (locations == null) return result;
        foreach (var item in locations.Quick)
            result["traditional_" + item.Key] = new ExtendedSaveSlot(item.Value)
                { displayName = $"快捷存档 {item.Key} | Hotkey {item.Key}" };
        foreach (var item in locations.Manual) result[item.Key] = item.Value.Copy();
        return result;
    }

    private void Update()
    {
        if (consumedFrame == Time.frameCount) return;
        try
        {
            var gm = GameManager.UnsafeInstance;
            if (panel != null && panel.Tick()) return;
            if (settings != null && settings.Tick(gm, this)) return;
            if (gm == null || gm.GameState != GameState.PLAYING && gm.GameState != GameState.PAUSED) return;
            var action = bindings.Read();
            if (action == ModAction.Panel && gm.GameState == GameState.PAUSED)
            {
                if (BindingPanel.Available(gm)) settings?.Open();
                return;
            }
            if (action == ModAction.Quit)
            {
                Execute(action.Value);
                return;
            }
            if (!CanPerformTeleportOperations()) return;
            travel.ObserveScene(gm.sceneName);
            if (panel == null && bindings.MapPins && locations.Quick.Count > 0)
                panel = new TeleportUIManager(this, bindings, locations);
            if (action.HasValue) Execute(action.Value);
        }
        catch (Exception ex)
        {
            settings?.Hide();
            panel?.Close();
            Logger?.LogError(ex);
        }
    }

    internal void Execute(ModAction action, bool confirmed = false)
    {
        consumedFrame = Time.frameCount;
        var gm = GameManager.UnsafeInstance;
        if (gm == null) return;
        if (action == ModAction.Quit)
        {
            var hero = HeroController.instance;
            if (gm.IsInSceneTransition || (gm.GameState != GameState.PLAYING && gm.GameState != GameState.PAUSED) ||
                hero == null || TeleportService.DeadOrRespawning(gm, hero)) return;
            travel.Cancel();
            panel?.Close();
            Logger?.LogWarning("紧急返回主菜单，不保存进度 | Returning to menu without saving");
            gm.ReturnToMainMenuNoSave();
            return;
        }
        if (!CanPerformTeleportOperations()) return;
        if (action == ModAction.Panel || (action == ModAction.Clear && !confirmed))
        {
            Words.DetectLanguage();
            panel ??= new TeleportUIManager(this, bindings, locations);
            panel.Open();
            if (action == ModAction.Clear) panel.ConfirmClear();
            return;
        }
        if (action == ModAction.Clear)
        {
            Edit((quick, manual) => { quick.Clear(); manual.Clear(); });
            return;
        }
        if (action >= ModAction.Save1 && action <= ModAction.Save5)
        {
            int number = action - ModAction.Save1 + 1;
            var slot = new SaveSlot(HeroController.instance.transform.position, gm.sceneName);
            Edit((quick, _) => quick[number] = slot, true);
            return;
        }
        panel?.Close();
        if (action >= ModAction.Load1 && action <= ModAction.Load5)
            travel.LoadQuick(action - ModAction.Load1 + 1);
        else if (action == ModAction.Entry) travel.Entry();
        else if (action == ModAction.Bench) travel.Bench();
        else if (action == ModAction.Rescue) travel.Rescue();
    }

    internal void LoadManual(string id)
    {
        if (!CanPerformTeleportOperations() || !locations.Manual.TryGetValue(id, out var slot)) return;
        panel?.Close();
        travel.Go(slot.scene, slot.position);
    }

    internal void SaveManual(string? id = null)
    {
        if (!CanPerformTeleportOperations()) return;
        var position = HeroController.instance.transform.position;
        string scene = GameManager.UnsafeInstance.sceneName;
        if (id != null && !locations.Manual.ContainsKey(id)) return;
        Edit((_, manual) =>
        {
            var slot = new ExtendedSaveSlot(position, scene, assignNewSerial: id == null);
            if (id != null)
            {
                slot.serialNumber = manual[id].serialNumber;
                slot.customNote = manual[id].customNote;
            }
            manual[id ?? Guid.NewGuid().ToString()] = slot;
        }, true);
    }

    internal void Delete(int number, string? id)
    {
        if (!CanPerformTeleportOperations()) return;
        Edit((quick, manual) =>
        {
            if (id == null) quick.Remove(number);
            else manual.Remove(id);
        });
    }

    private void Edit(Action<Dictionary<int, SaveSlot>, Dictionary<string, ExtendedSaveSlot>> edit,
        bool sound = false)
    {
        if (locations.ReadOnly)
        {
            Notify("坐标只读，请检查备份", "Read-only. Check backup.");
            return;
        }
        try { locations.Commit(edit); }
        catch (Exception ex)
        {
            Logger?.LogError(ex);
            Notify("写入失败，原坐标未更改", "Write failed. Locations unchanged.");
            return;
        }
        panel?.Refresh();
        var clip = bindings.Alternate ? alternateClip ?? normalClip : normalClip;
        if (sound && clip != null && bindings.Volume > 0 && Time.time - lastSound > 0.1f)
        {
            lastSound = Time.time;
            if (audioSource == null)
            {
                audioSource = gameObject.AddComponent<AudioSource>();
                audioSource.playOnAwake = false;
                audioSource.spatialBlend = 0;
            }
            audioSource.PlayOneShot(clip, bindings.Volume);
        }
    }

    internal void Notify(string zh, string en)
    {
        Words.DetectLanguage();
        panel ??= new TeleportUIManager(this, bindings, locations);
        panel.Toast(T(zh, en));
    }

    private IEnumerator LoadAudio(bool alternate)
    {
        string name = alternate ? "manbo.wav" : "Gamesave.wav";
        string path = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location)!, name);
        if (!File.Exists(path)) { LogInfo($"Audio not found: {path}"); yield break; }
        using var request = UnityWebRequestMultimedia.GetAudioClip(new Uri(path).AbsoluteUri, AudioType.WAV);
        request.timeout = 10;
        yield return request.SendWebRequest();
        if (request.result == UnityWebRequest.Result.Success)
        {
            var clip = DownloadHandlerAudioClip.GetContent(request);
            if (alternate) alternateClip = clip;
            else normalClip = clip;
        }
        else Logger?.LogWarning(request.error);
    }

    private void LateUpdate() => panel?.UpdateMarkers();

    private void OnDisable()
    {
        InControl.InputManager.OnUpdate -= OnInputUpdate;
        settings?.Hide();
        travel?.Cancel();
        panel?.Close();
        panel?.HideOverlays();
    }

    private void OnDestroy()
    {
        settings?.Dispose();
        panel?.Dispose();
        harmony?.UnpatchSelf();
        if (audioSource != null) Destroy(audioSource);
        if (normalClip != null) Destroy(normalClip);
        if (alternateClip != null) Destroy(alternateClip);
    }
}

// 沿用原补丁范围。关闭面板时鼠标由游戏接管。
[HarmonyPatch(typeof(InputHandler), "SetCursorVisible")]
internal static class InputHandlerPatch
{
    private static bool Prefix(bool value) => value || !TeleportUIManager.Visible;
}
