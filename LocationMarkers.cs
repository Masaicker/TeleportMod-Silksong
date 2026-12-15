using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GlobalEnums;
using Newtonsoft.Json;
using UnityEngine;
using static TeleportMod;

internal sealed class LocationMarkers : IDisposable
{
    private readonly LocationStore store;
    private readonly TeleportBindings settings;
    private readonly Canvas overlay;
    private readonly Font font;
    private readonly PanelArt art;
    private readonly MarkerLayout layout = new MarkerLayout();
    private MarkerLayer? detail;
    private MarkerLayer? overview;
    private readonly string sizePath = Path.Combine(Application.persistentDataPath, "TeleportMod", "map-sizes.json");
    private readonly Dictionary<string, float[]> sizes = new Dictionary<string, float[]>();
    private MapProjection? projection;
    private GameMap? failedMap;
    private Dictionary<int, SaveSlot>? previous;
    private string lastScene = "";

    internal LocationMarkers(Canvas overlay, Font font, PanelArt art, LocationStore store, TeleportBindings settings)
    {
        this.overlay = overlay;
        this.settings = settings;
        this.store = store;
        this.font = font;
        this.art = art;
        try
        {
            if (File.Exists(sizePath))
                sizes = JsonConvert.DeserializeObject<Dictionary<string, float[]>>(File.ReadAllText(sizePath)) ?? sizes;
        }
        catch (Exception error) { TeleportMod.Logger?.LogWarning(error.Message); }
    }

    // 未知尺寸时先用区域徽章标示房间，进入房间后自动校准。
    private void RememberSize(GameManager gm, bool changed)
    {
        if (gm.IsInSceneTransition || gm.GameState != GameState.PLAYING || gm.tilemap == null ||
            gm.sceneWidth <= 0 || gm.sceneHeight <= 0 || !changed && lastScene == gm.sceneName) return;
        lastScene = gm.sceneName;
        var names = new HashSet<string>();
        for (int i = 1; i <= MarkerLayout.Limit; i++)
            if (store.Quick.TryGetValue(i, out var slot)) names.Add(slot.scene);
        bool dirty = false;
        foreach (var name in sizes.Keys.ToArray())
            if (!names.Contains(name)) dirty |= sizes.Remove(name);
        if (names.Contains(lastScene) && (!sizes.TryGetValue(lastScene, out var old) || old == null ||
            old.Length != 2 || old[0] != gm.sceneWidth || old[1] != gm.sceneHeight))
        {
            sizes[lastScene] = new[] { gm.sceneWidth, gm.sceneHeight };
            dirty = true;
        }
        if (!dirty || store.ReadOnly) return;
        try { File.WriteAllText(sizePath, JsonConvert.SerializeObject(sizes)); }
        catch (Exception error) { TeleportMod.Logger?.LogWarning(error.Message); }
    }

    internal void Tick()
    {
        var gm = GameManager.UnsafeInstance;
        if (gm == null || !settings.MapPins || overlay == null || gm.playerData == null ||
            gm.IsInSceneTransition || gm.GameState != GameState.PLAYING && gm.GameState != GameState.PAUSED)
        {
            Hide();
            return;
        }
        RememberSize(gm, previous != store.Quick);
        previous = store.Quick;
        if (store.Quick.Count == 0 || TeleportUIManager.Visible || gm.gameMap == null || gm.gameMap == failedMap)
        {
            Hide();
            return;
        }
        try
        {
            if (projection == null || !projection.Matches(gm.gameMap))
            {
                detail?.Dispose();
                detail = null;
                projection = new MapProjection(gm.gameMap);
            }
            var cameras = gm.gameCams;
            if (cameras == null || cameras.hudCamera == null || cameras.hudCamera.pixelHeight <= 0 || overlay.scaleFactor <= 0)
            {
                Hide();
                return;
            }
            var hud = cameras.hudCamera;
            var camera = projection.DetailCamera;
            MarkerLayout.LayerOpacity(camera != null, projection.OverviewAlpha, out float detailAlpha, out float wideAlpha);
            if (camera != null && detailAlpha > 0)
            {
                detail ??= new MarkerLayer(camera.transform, font, art, camera, projection.PinSortingLayer);
                float height = hud.pixelHeight / overlay.scaleFactor;
                var size = new Vector2(height * camera.aspect, height);
                projection.Project(camera, size, false, store.Quick, sizes, layout);
                detail.Show(layout, size, 2 * camera.orthographicSize / height, detailAlpha);
            }
            else detail?.Hide();

            if (wideAlpha > 0)
            {
                overview ??= new MarkerLayer(overlay.transform, font, art);
                var size = hud.pixelRect.size / overlay.scaleFactor;
                projection.Project(hud, size, true, store.Quick, sizes, layout);
                overview.Show(layout, size, 1, wideAlpha);
            }
            else overview?.Hide();
        }
        catch (Exception ex)
        {
            failedMap = gm.gameMap;
            Dispose();
            TeleportMod.Logger?.LogWarning($"Map projection unavailable: {ex}");
        }
    }

    internal void Hide()
    {
        detail?.Hide();
        overview?.Hide();
    }

    public void Dispose()
    {
        detail?.Dispose();
        overview?.Dispose();
        detail = overview = null;
        projection = null;
    }
}
