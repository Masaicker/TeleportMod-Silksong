using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using GlobalEnums;
using UnityEngine;
using static TeleportMod;

internal sealed class TeleportService
{
    private readonly TeleportMod owner;
    private readonly LocationStore store;
    private TeleportRequest? pending;
    private int currentEntryPointIndex;
    private string lastUsedScene = "";

    // 早期游戏没有走上岸的方法，也不会逐帧锁定水面高度。
    private static readonly MethodInfo? ExitSwimming = typeof(HeroWaterController)
        .GetMethod(nameof(HeroWaterController.ExitedWaterWalking), Type.EmptyTypes);

    private static readonly Vector3[] NearbyOffsets =
    {
        new Vector3(0, 2), new Vector3(0, 4), new Vector3(-1, 2),
        new Vector3(1, 2), new Vector3(-2, 0), new Vector3(2, 0)
    };

    internal TeleportService(TeleportMod owner, LocationStore store)
    {
        this.owner = owner;
        this.store = store;
    }

    internal static bool DeadOrRespawning(GameManager gm, HeroController hero)
    {
        var state = hero.cState;
        return gm.RespawningHero || gm.playerData == null || gm.playerData.health <= 0 ||
               state == null || state.dead || state.hazardDeath || state.hazardRespawning || hero.DoingHazardRespawn;
    }

    internal static bool Ready()
    {
        var gm = GameManager.UnsafeInstance;
        if (gm == null || gm.GameState != GameState.PLAYING || gm.isPaused || gm.IsInSceneTransition)
            return false;
        var hero = HeroController.instance;
        return hero != null && !DeadOrRespawning(gm, hero) && !hero.cState.transitioning &&
               hero.isHeroInPosition && !gm.playerData.atBench && gm.playerData.bindCutscenePlayed &&
               !gm.playerData.isInventoryOpen;
    }

    internal void Cancel()
    {
        pending?.Cancel();
        pending = null;
    }

    internal void LoadQuick(int number)
    {
        if (!store.Quick.TryGetValue(number, out var slot))
        {
            Bench();
            return;
        }
        Go(slot.scene, slot.position, number);
    }

    internal void Rescue() => Go("Bellway_01", new Vector3(71.42231f, 9.597684f, 0.004f));

    internal void Bench()
    {
        var bench = GetBenchPositionAndScene();
        if (bench.position == Vector3.zero || string.IsNullOrEmpty(bench.scene))
        {
            owner.Notify("未找到椅子", "Bench not found");
            return;
        }
        Go(bench.scene, ApplyBenchSafeOffset(bench.position), bench: true);
    }

    internal void ObserveScene(string scene)
    {
        if (lastUsedScene != scene)
        {
            currentEntryPointIndex = 0;
            lastUsedScene = scene;
        }
    }

    internal void Entry()
    {
        var gm = GameManager.UnsafeInstance;
        if (gm == null) return;
        string scene = gm.sceneName;
        string? gate = GetNextSafeEntryPointForCurrentScene();
        if (string.IsNullOrEmpty(gate)) Bench();
        else Go(scene, Vector3.zero, entry: gate);
    }

    internal void Go(string scene, Vector3 position, int quick = 0, bool bench = false, string? entry = null)
    {
        var gm = GameManager.UnsafeInstance;
        if (gm == null || !Ready() || string.IsNullOrWhiteSpace(scene)) return;
        Cancel();
        if (entry == null && gm.sceneName == scene)
        {
            // 仅快捷栏使用旧版同图预检。手动记录保留精确落点。
            if (quick > 0) position = CheckAndFixPositionInCurrentScene(position, quick);
            PerformTeleport(position);
            return;
        }
        pending = new TeleportRequest(scene, entry);
        owner.StartCoroutine(ChangeScene(gm, pending, position, bench, entry != null));
    }

    private IEnumerator ChangeScene(GameManager gm, TeleportRequest request, Vector3 position, bool bench, bool entryOnly)
    {
        var hero = HeroController.instance;
        var load = request.Load;
        string scene = load.SceneName;
        LogInfo($"切换场景 | Scene transition: {scene}, {load.EntryGateName}");
        try { gm.BeginSceneTransition(load); }
        catch (Exception ex)
        {
            TeleportMod.Logger?.LogError($"传送失败 | Scene transition failed: {ex}");
            owner.Notify("切换场景失败", "Scene transition failed");
            yield break;
        }
        // 安全重生只需要原生入场，不追加定位。
        if (entryOnly) yield break;

        bool Current() => gm != null && gm == GameManager.UnsafeInstance && hero != null &&
            hero == HeroController.instance && request.IsCurrent(gm.LastSceneLoad?.SceneLoadInfo,
                gm.sceneName, gm.IsInSceneTransition, gm.GameState, DeadOrRespawning(gm, hero));

        float deadline = Time.realtimeSinceStartup + 90f;
        do
        {
            yield return null;
            if (!Current()) yield break;
            if (Time.realtimeSinceStartup >= deadline)
            {
                TeleportMod.Logger?.LogWarning($"等待入场超时 | Timed out waiting for input: {scene}, {gm.GameState}");
                owner.Notify("等待超时，已取消定位", "Timed out. Position change cancelled.");
                yield break;
            }
            // 保留原来的镜头等待和坐船动画，特殊入场可能暂时接管角色。
        } while (!Ready() || !hero.CanInput() || hero.controlReqlinquished || hero.IsInputBlocked());

        if (bench)
        {
            var actual = GetBenchPositionAndScene();
            if (actual.scene != scene || actual.position == Vector3.zero || actual.position == Vector3.one)
            {
                owner.Notify("未找到椅子，停留在入口", "Bench not found. Staying at the entrance.");
                yield break;
            }
            position = ApplyBenchSafeOffset(actual.position);
        }
        PerformTeleport(position);

        // 地形修正也属于同一次请求，暂停、受伤重生或再次传送时不再修正。
        float checkAt = Time.time + 0.1f;
        do
        {
            yield return null;
            if (!Current() || !Ready() || !hero.CanInput() || hero.controlReqlinquished ||
                hero.IsInputBlocked() || Time.realtimeSinceStartup >= deadline) yield break;
        } while (Time.time < checkAt);
        CheckTeleportSafety(position);
    }

    private static Vector3 ApplyBenchSafeOffset(Vector3 position) =>
        position == Vector3.one || position == Vector3.zero ? position : position + Vector3.up * 2f;

    private static (Vector3 position, string scene) GetBenchPositionAndScene()
    {
        var gm = GameManager.UnsafeInstance;
        if (gm == null) return (Vector3.zero, "");
        var data = gm.playerData;
        if (data == null || string.IsNullOrEmpty(data.respawnScene) || string.IsNullOrEmpty(data.respawnMarkerName))
            return (Vector3.zero, "");

        // 跨图时椅子的实体还未加载。入场之后再找实体，加一次偏移。
        if (gm.sceneName != data.respawnScene) return (Vector3.one, data.respawnScene);
        var marker = RespawnMarker.Markers?.FirstOrDefault(m => m != null && m.gameObject.name == data.respawnMarkerName);
        return marker == null ? (Vector3.zero, "") : (marker.transform.position, data.respawnScene);
    }

    private string? GetNextSafeEntryPointForCurrentScene()
    {
        var points = TransitionPoint.TransitionPoints;
        if (points == null) return null;
        var active = points.Where(p => p != null && !p.isInactive).Select(p => p.name).ToList();
        if (active.Count == 0) return null;
        var gates = active.Where(n => n.Contains("door")).ToList();
        gates.AddRange(active.Where(n => !n.Contains("door") &&
            (n.Contains("left") || n.Contains("right") || n.Contains("top") || n.Contains("bot"))));
        if (gates.Count == 0) gates = active;
        if (currentEntryPointIndex >= gates.Count) currentEntryPointIndex = 0;
        return gates[currentEntryPointIndex++];
    }

    private Vector3 CheckAndFixPositionInCurrentScene(Vector3 position, int number)
    {
        var safe = FindCorrection(position, false);
        if (!safe.HasValue) return position;
        var original = store.Quick[number];
        if (!store.ReadOnly) store.Quick[number] = new SaveSlot(safe.Value, original.scene, original.saveTime);
        return safe.Value;
    }

    private void CheckTeleportSafety(Vector3 position)
    {
        var safe = FindCorrection(position, true);
        if (safe.HasValue) PerformTeleport(safe.Value);
    }

    private Vector3? FindCorrection(Vector3 position, bool afterArrival)
    {
        try
        {
            var collider = HeroController.instance.GetComponent<Collider2D>();
            if (collider == null) return null;
            int terrain = LayerMask.GetMask("Terrain");
            var bounds = collider.bounds;
            bool Blocked(Vector3 point) => Physics2D.OverlapBox(point, bounds.size, 0f, terrain) != null;
            // 同图预检沿用保存坐标。跨图先等物理步完成，再检查碰撞盒的实际中心。
            if (!Blocked(afterArrival ? bounds.center : position)) return null;
            foreach (var offset in NearbyOffsets)
            {
                var candidate = position + offset;
                if (!Blocked(candidate)) return candidate;
            }
            owner.Notify("附近未找到安全落点，可尝试安全重生", "No clear spot nearby. Try cycling entrances.");
        }
        catch (Exception ex) { TeleportMod.Logger?.LogWarning($"Terrain check failed: {ex.Message}"); }
        return null;
    }

    private void PerformTeleport(Vector3 position)
    {
        var hero = HeroController.instance;
        if (hero == null || !Ready()) return;
        try
        {
            // 先解除水面锁高，保留水域触发器状态，让同一水域内的落点能自然恢复游泳。
            if (hero.cState.swimming && hero.TryGetComponent<HeroWaterController>(out var water) && water.IsInWater)
                ExitSwimming?.Invoke(water, null);

            hero.transform.position = position;
            var body = hero.GetComponent<Rigidbody2D>();
            if (body != null) body.linearVelocity = Vector2.zero;
            hero.cState.recoiling = false;
            LogInfo($"传送完成 | Teleported: {position}");
        }
        catch (Exception ex)
        {
            TeleportMod.Logger?.LogError(ex);
            owner.Notify("定位失败", "Position change failed");
        }
    }
}
