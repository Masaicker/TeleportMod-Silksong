using System;
using System.Collections.Generic;
using System.Linq;
using GlobalEnums;
using HarmonyLib;
using UnityEngine;
using static TeleportMod;

// 与原生地图一样，详细地图使用房间坐标，区域总览使用区域内最近的指南针节点。
internal sealed class MapProjection
{
    private readonly GameMap map;
    private readonly Camera? pinCamera;
    private readonly InventoryWideMap? wide;
    private readonly Func<Vector2, MapZone, Vector2>? normalize;
    private readonly List<Room> rooms = new List<Room>();
    private Dictionary<int, SaveSlot>? indexed;
    internal int PinSortingLayer { get; }
    internal Camera? DetailCamera => pinCamera != null && pinCamera.isActiveAndEnabled &&
        pinCamera.targetTexture != null ? pinCamera : null;
    internal float OverviewAlpha => wide != null && wide.gameObject.activeInHierarchy && wide.FadeGroup != null
        ? Mathf.Clamp01(wide.FadeGroup.AlphaTotal) : 0;

    private sealed class Room
    {
        internal int Number;
        internal Transform Root = null!;
        internal GameMapScene? Scene;
        internal SpriteRenderer? Renderer;
        internal MapZone Zone;
        internal InventoryItemWideMapZone? Area;
    }

    internal MapProjection(GameMap map)
    {
        this.map = map;
        var manager = AccessTools.Field(typeof(GameMap), "mapManager")?.GetValue(map) as InventoryMapManager
            ?? map.GetComponentInParent<InventoryMapManager>(true);
        if (manager != null)
        {
            var mapCamera = AccessTools.Field(typeof(InventoryMapManager), "mapCamera")?.GetValue(manager) as Camera;
            wide = AccessTools.Field(typeof(InventoryMapManager), "wideMap")?.GetValue(manager) as InventoryWideMap;
            // 房间轮廓与原版图钉由不同相机绘制。用原版图钉的深度找出负责图标的相机。
            var pin = map.GetComponentInChildren<MapPin>(true);
            var renderer = pin != null ? pin.GetComponentInChildren<SpriteRenderer>(true) : null;
            if (mapCamera != null && mapCamera.transform.parent != null && renderer != null)
            {
                PinSortingLayer = renderer.sortingLayerID;
                foreach (var camera in mapCamera.transform.parent.GetComponentsInChildren<Camera>(true))
                {
                    if (!camera.orthographic || camera.GetComponent<CameraRenderToMesh>() == null ||
                        (camera.cullingMask & (1 << renderer.gameObject.layer)) == 0) continue;
                    float depth = camera.WorldToViewportPoint(renderer.transform.position).z;
                    if (depth <= camera.nearClipPlane || depth >= camera.farClipPlane) continue;
                    pinCamera = camera;
                    break;
                }
            }
        }
        var method = AccessTools.Method(typeof(GameMap), "GetPositionLocalBounds", new[] { typeof(Vector2), typeof(MapZone) });
        if (method != null)
            normalize = (Func<Vector2, MapZone, Vector2>)method.CreateDelegate(typeof(Func<Vector2, MapZone, Vector2>), map);
        if (pinCamera == null || wide == null)
            TeleportMod.Logger?.LogWarning($"Map references: pin camera={pinCamera != null}, overview={wide != null}");
    }

    internal bool Matches(GameMap? current) => map != null && map == current;

    private void Index(Dictionary<int, SaveSlot> slots)
    {
        rooms.Clear();
        // 部分地图子节点没有 GameMapScene，按游戏实际使用的节点名查找。
        var children = map.GetComponentsInChildren<Transform>(true).ToLookup(t => t.name);
        for (int number = 1; number <= MarkerLayout.Limit; number++)
        {
            if (!slots.TryGetValue(number, out var slot)) continue;
            foreach (var root in children[slot.scene])
            {
                var zone = map.GetMapZoneForScene(root);
                if (zone == MapZone.NONE) continue;
                var room = new Room
                {
                    Number = number, Root = root, Zone = zone,
                    Scene = root.GetComponent<GameMapScene>(),
                    Renderer = root.GetComponent<SpriteRenderer>()
                };
                if (wide != null)
                    room.Area = wide.DefaultSelectables.FirstOrDefault(a => a != null && a.EnumerateMapZones().Contains(zone));
                rooms.Add(room);
            }
        }
        indexed = slots;
    }

    internal void Project(Camera camera, Vector2 viewSize, bool overview, Dictionary<int, SaveSlot> slots,
        Dictionary<string, float[]> sizes, MarkerLayout layout)
    {
        layout.Reset();
        if (indexed != slots) Index(slots);
        int drawn = 0;
        foreach (var room in rooms)
        {
            if (room.Root == null || (drawn & (1 << room.Number)) != 0) continue;
            var slot = slots[room.Number];
            if (overview)
            {
                if (room.Area == null || !room.Area.gameObject.activeInHierarchy || !room.Area.IsUnlocked ||
                    !map.HasMapForScene(slot.scene, out _)) continue;
            }
            else if (!room.Root.gameObject.activeInHierarchy || !map.HasMapForScene(slot.scene, out _)) continue;

            var sprite = room.Scene != null ? room.Scene.BoundsSprite : null;
            if (sprite == null && room.Renderer != null) sprite = room.Renderer.sprite;
            sizes.TryGetValue(slot.scene, out var size);
            bool pin = MarkerLayout.TryOffset(slot.position, size, sprite != null ? sprite.bounds.size : null,
                out var offset, sprite == null && room.Scene != null && room.Scene.IsMapped);
            var world = room.Root.TransformPoint(offset);

            if (overview)
            {
                var area = room.Area!;
                var pos = normalize?.Invoke(map.transform.InverseTransformPoint(world), room.Zone) ?? new Vector2(.5f, .5f);
                if (!float.IsFinite(pos.x) || !float.IsFinite(pos.y)) pos = new Vector2(.5f, .5f);
                world = area.transform.TransformPoint(area.GetClosestNodePosLocalBounds(pos));
            }
            var viewport = camera.WorldToViewportPoint(world);
            if (!MarkerLayout.TryProject(viewport, viewSize, out var point)) continue;
            layout.Add(room.Number, point, overview || !pin);
            drawn |= 1 << room.Number;
        }
    }
}
