using System;
using UnityEngine;

// 以屏幕上的徽标尺寸判断重叠。合并时保留最低编号的落点，缩放后逐帧重新分组。
internal sealed class MarkerLayout
{
    internal const int Limit = 5;
    internal const int Height = 58;
    internal const float Scale = .85f;
    // 原版地图落点用针尖定位，区域用圆心定位。
    internal static float Bottom(bool area) => (area ? -Height / 2f : 18f) * Scale;
    internal readonly Vector2[] Points = new Vector2[Limit];
    internal readonly int[] Masks = new int[Limit];
    internal readonly bool[] Approximate = new bool[Limit];
    internal int Count { get; private set; }

    internal static Vector2 InRoom(Vector3 point, float width, float height, Vector3 spriteSize)
        => new Vector2((point.x / width - .5f) * spriteSize.x, (point.y / height - .5f) * spriteSize.y);

    internal static bool TryOffset(Vector3 position, float[]? roomSize, Vector3? spriteSize, out Vector2 offset,
        bool mapped = false)
    {
        offset = Vector2.zero;
        // Organ_01 等房间没有独立轮廓，原版指南针直接使用已绘制房间的节点。
        if (!spriteSize.HasValue) return mapped;
        var bounds = spriteSize.Value;
        if (roomSize == null || roomSize.Length != 2 || !float.IsFinite(roomSize[0]) || !float.IsFinite(roomSize[1]) ||
            roomSize[0] <= 0 || roomSize[1] <= 0 || bounds.x <= 0 || bounds.y <= 0) return false;
        offset = InRoom(position, roomSize[0], roomSize[1], bounds);
        return true;
    }

    internal static bool TryProject(Vector3 viewport, Vector2 viewSize, out Vector2 point)
    {
        point = new Vector2((viewport.x - .5f) * viewSize.x, (viewport.y - .5f) * viewSize.y);
        return viewport.z > 0 && viewport.x >= 0 && viewport.x <= 1 && viewport.y >= 0 && viewport.y <= 1;
    }

    // 缩放时同一编号在两张地图上的坐标不同，先淡出旧位置再显示新位置。
    internal static void LayerOpacity(bool detailActive, float wideAlpha, out float detail, out float overview)
    {
        detail = detailActive ? Math.Max(0, 1 - 2 * wideAlpha) : 0;
        overview = detailActive ? Math.Max(0, 2 * wideAlpha - 1) : wideAlpha;
    }

    internal static int Width(int mask)
    {
        int width = Height;
        while ((mask &= mask - 1) != 0) width += 30;
        return width;
    }

    internal void Reset() => Count = 0;

    internal void Add(int slot, Vector2 point, bool approximate = false)
    {
        Points[Count] = point;
        Approximate[Count] = approximate;
        Masks[Count++] = 1 << (slot - 1);
        // 徽标变宽后可能与前面的组再次相交。
        for (int i = 0; i < Count; i++)
        for (int j = i + 1; j < Count; j++)
        {
            if (!Overlap(i, j)) continue;
            Masks[i] |= Masks[j];
            Approximate[i] |= Approximate[j];
            Count--;
            Array.Copy(Points, j + 1, Points, j, Count - j);
            Array.Copy(Masks, j + 1, Masks, j, Count - j);
            Array.Copy(Approximate, j + 1, Approximate, j, Count - j);
            i = -1;
            break;
        }
    }

    private bool Overlap(int i, int j)
    {
        const float margin = 3;
        float halfWidths = (Width(Masks[i]) + Width(Masks[j])) * Scale * .5f;
        if (Math.Abs(Points[i].x - Points[j].x) >= halfWidths + margin) return false;
        float Top(int slot) => Points[slot].y + Bottom(Approximate[slot]) + Height * Scale;
        float Base(int slot) => Points[slot].y + Math.Min(0, Bottom(Approximate[slot]));
        return Top(i) + margin > Base(j) && Top(j) + margin > Base(i);
    }
}
