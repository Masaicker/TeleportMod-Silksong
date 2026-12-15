using GlobalEnums;

// 一次原生加载对应一次定位权限。即使目标场景同名，换过加载对象也不能继续。
internal sealed class TeleportRequest
{
    internal readonly GameManager.SceneLoadInfo Load;
    private bool cancelled;

    internal TeleportRequest(string scene, string? entry)
    {
        Load = new GameManager.SceneLoadInfo
        {
            SceneName = scene,
            EntryGateName = entry ?? "left1",
            HeroLeaveDirection = GatePosition.unknown,
            EntryDelay = 0f,
            Visualization = GameManager.SceneLoadVisualizations.Default,
            AlwaysUnloadUnusedAssets = true
        };
    }

    internal void Cancel() => cancelled = true;

    internal bool IsCurrent(GameManager.SceneLoadInfo? latest, string scene, bool loading, GameState state, bool respawning)
    {
        if (latest != Load || !loading && scene != Load.SceneName || respawning ||
            state == GameState.MAIN_MENU || state == GameState.INACTIVE)
            Cancel();
        return !cancelled;
    }
}
