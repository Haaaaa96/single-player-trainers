using System;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace WorldApartMod;

/// <summary>
/// The game hides the system mouse and draws its own cursor image on a UGUI canvas
/// (<c>Game.CursorManager</c>). IMGUI is drawn after every canvas, so the panel covers that image and
/// the mouse seems to vanish over the panel. This redraws the game's current cursor image, at the
/// rectangle the game placed it, on top of the panel. It only reads game state and changes nothing.
/// When the game shows the system (hardware) cursor instead, nothing is drawn: that cursor is always on top.
/// </summary>
public sealed class CursorOverlay
{
    private readonly Il2CppStructArray<Vector3> _corners = new(4);
    private IntPtr _managerPointer;
    private Il2CppGame.CursorManager? _manager;

    /// <summary>Why the overlay stopped for this run; empty while it works.</summary>
    public string DisabledReason { get; private set; } = "";

    /// <summary>Call last in OnGUI so the cursor lands above everything the panel drew.</summary>
    public void Draw()
    {
        if (DisabledReason.Length != 0) return;
        var current = Event.current;
        if (current == null || current.type != EventType.Repaint) return;
        try { DrawGameCursor(); }
        catch (Exception error) { DisabledReason = "鼠标指针补绘已停用：" + error.Message; }
    }

    private void DrawGameCursor()
    {
        var manager = ResolveManager();
        var image = manager.customCursorImage;
        if (image == null || !image.isActiveAndEnabled) return;
        var sprite = image.overrideSprite;
        if (sprite == null) return;
        var texture = sprite.texture;
        if (texture == null) return;
        var tint = image.color;
        if (tint.a <= 0) return;

        if (!TryScreenRect(image, out var rect)) return;
        var uv = SpriteUv(sprite, texture);
        // GUI.DrawTextureWithTexCoords has no native pointer in this build (MelonLoader re-creates it), so the
        // native Graphics.DrawTexture is used. Its color is a modulation whose neutral value is 0.5.
        var modulate = new Color(tint.r * 0.5f, tint.g * 0.5f, tint.b * 0.5f, tint.a * 0.5f);
        Graphics.DrawTexture(rect, texture, uv, 0, 0, 0, 0, modulate, null);
    }

    private Il2CppGame.CursorManager ResolveManager()
    {
        IntPtr found = GameManagers.FindUnique("Game.CursorManager", "鼠标管理器");
        if (_manager == null || found != _managerPointer)
        {
            _managerPointer = found;
            _manager = new Il2CppGame.CursorManager(found);
        }
        return _manager;
    }

    /// <summary>The image's rectangle in IMGUI coordinates (top-left origin), or false when it is degenerate.</summary>
    private bool TryScreenRect(UnityEngine.UI.Image image, out Rect rect)
    {
        rect = default;
        image.rectTransform.GetWorldCorners(_corners);
        var canvas = image.canvas;
        var root = canvas == null ? null : canvas.rootCanvas;
        Camera? camera = root != null && root.renderMode != RenderMode.ScreenSpaceOverlay ? root.worldCamera : null;
        float xMin = float.PositiveInfinity, yMin = float.PositiveInfinity;
        float xMax = float.NegativeInfinity, yMax = float.NegativeInfinity;
        for (int i = 0; i < 4; i++)
        {
            Vector3 point = camera != null ? camera.WorldToScreenPoint(_corners[i]) : _corners[i];
            xMin = Mathf.Min(xMin, point.x); xMax = Mathf.Max(xMax, point.x);
            yMin = Mathf.Min(yMin, point.y); yMax = Mathf.Max(yMax, point.y);
        }
        float width = xMax - xMin, height = yMax - yMin;
        if (!float.IsFinite(width) || !float.IsFinite(height) || width < 1 || height < 1) return false;
        if (width > Screen.width || height > Screen.height) return false; // not a cursor-sized image
        rect = new Rect(xMin, Screen.height - yMax, width, height);
        return true;
    }

    /// <summary>Normalized texture coordinates of the sprite inside its (possibly atlas) texture.</summary>
    private static Rect SpriteUv(Sprite sprite, Texture2D texture)
    {
        Rect pixels;
        try { pixels = sprite.textureRect; } // throws for tightly packed atlas sprites
        catch { pixels = sprite.rect; }
        float w = texture.width, h = texture.height;
        if (w <= 0 || h <= 0) return new Rect(0, 0, 1, 1);
        return new Rect(pixels.x / w, pixels.y / h, pixels.width / w, pixels.height / h);
    }
}
