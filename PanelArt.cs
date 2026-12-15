using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

// 面板与地图使用的本地图标。
internal sealed class PanelArt : IDisposable
{
    private readonly Dictionary<string, Sprite> images = new Dictionary<string, Sprite>();

    internal Sprite? Get(string name)
    {
        if (images.TryGetValue(name, out var cached)) return cached;
        using var stream = typeof(PanelArt).Assembly.GetManifestResourceStream("Teleport.Art." + name + ".png");
        if (stream == null) return null;
        using var reader = new BinaryReader(stream);
        var data = reader.ReadBytes((int)stream.Length);
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        if (!texture.LoadImage(data, true))
        {
            Object.Destroy(texture);
            return null;
        }
        texture.wrapMode = TextureWrapMode.Clamp;
        var rect = new Rect(0, 0, texture.width, texture.height);
        float edge = name == "MapBadge" ? 85 : name == "Focus" ? 32 : name == "Button" ? 24 : 0;
        var sprite = Sprite.Create(texture, rect, new Vector2(.5f, .5f), 100, 0, SpriteMeshType.FullRect,
            new Vector4(edge, edge, edge, edge));
        images.Add(name, sprite);
        return sprite;
    }

    internal void Surface(Image image, string name = "Button")
    {
        image.sprite = Get(name);
        image.type = Image.Type.Sliced;
        image.pixelsPerUnitMultiplier = name == "MapBadge" ? 3 : 2;
    }

    public void Dispose()
    {
        foreach (var sprite in images.Values)
        {
            if (sprite == null) continue;
            Object.Destroy(sprite.texture);
            Object.Destroy(sprite);
        }
        images.Clear();
    }
}
