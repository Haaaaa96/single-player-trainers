using System;
using UnityEngine;

namespace WorldApartMod;

/// <summary>
/// In-game panel driven by the MelonLoader mod callbacks (Unity main thread).
///
/// This game's IL2CPP build strips most convenience IMGUI entry points (GUI.Window, GUI.TextField,
/// GUILayout horizontal groups, SelectionGrid, GUIStyle.fontSize/alignment/background ...). Layout and
/// visuals live in <see cref="PanelView"/> (shared with the offline preview) and are drawn through
/// <see cref="UnityPanelCanvas"/>, which only uses members present in the shipped metadata. This class
/// keeps the lifecycle: input capture, toggle key, exclusivity and dragging the window by its title bar.
/// </summary>
public sealed class TrainerPanel
{
    public static MenuModel? Model;
    private static TrainerPanel? _instance;
    private Rect _window = new(70, 70, 1000, 760);
    private bool _visible;
    private bool _dragging;
    private readonly PanelView _view = new();
    private UnityPanelCanvas? _canvas;
    private readonly InputCapture _capture = new();
    private readonly CursorOverlay _cursor = new();
    private bool _cursorReasonReported;
    private bool _initialized;
    private bool _shutdown;

    public TrainerPanel()
    {
        if (_instance != null) throw new InvalidOperationException("内置修改器面板已存在，未重复创建。");
        _instance = this;
    }

    // Deferred to the first Unity Update so the IL2CPP domain and game managers exist
    // and the access layer binds to Unity's main thread.
    private void Initialize()
    {
        _initialized = true;
        Il2CppApi.InitializeForCurrentThread();
        bool exclusive = StandaloneExclusion.Current.TryAcquireLifetime();
        Model = ModController.Create();
        Model.WritesEnabled &= exclusive;
        Model.Report(StandaloneExclusion.Current.Reason);
    }

    public void Update()
    {
        if (_instance != this || _shutdown) return;
        if (!_initialized) Initialize();
        Il2CppApi.DrainReleasedHandles();
        if (!StandaloneExclusion.Current.CanWrite)
        {
            if (Model != null) Model.WritesEnabled = false;
            if (_visible) { Close(); Model?.Report(StandaloneExclusion.Current.Reason); }
        }
        if (_visible && !_capture.Validate())
        {
            _visible = false;
            Model?.ClearReadTargets();
            Model?.Report(_capture.LastError);
        }
        var keyboard = UnityEngine.InputSystem.Keyboard.current;
        if (keyboard != null && TogglePressed(keyboard)) Toggle();
        Model?.Tick();
    }

    private static bool TogglePressed(UnityEngine.InputSystem.Keyboard keyboard)
    {
        var key = Plugin.ToggleKey switch
        {
            "F7" => keyboard.f7Key,
            "F9" => keyboard.f9Key,
            "F10" => keyboard.f10Key,
            "F11" => keyboard.f11Key,
            "F12" => keyboard.f12Key,
            "Insert" => keyboard.insertKey,
            _ => keyboard.backquoteKey,
        };
        return key != null && key.wasPressedThisFrame;
    }

    private void Toggle()
    {
        if (_visible) { Close(); return; }
        try { StandaloneExclusion.Current.AssertHeld(); _capture.Acquire(); _visible = true; }
        catch (Exception ex) { Model?.Report("无法打开内置面板：" + ex.Message); }
    }

    private void Close()
    {
        _visible = false;
        _dragging = false;
        Model?.ClearReadTargets();
        if (!_capture.Release()) Model?.Report(_capture.LastError);
    }

    public void Shutdown()
    {
        if (_instance != this || _shutdown) return;
        _shutdown = true;
        if (_initialized) Close();
    }

    public void OnGUI()
    {
        if (!_visible || _shutdown || _instance != this || Model == null) return;
        _canvas ??= new UnityPanelCanvas();
        SwallowToggleCharacter();
        _window.width = Mathf.Min(1000, Screen.width - 32);
        _window.height = Mathf.Min(760, Screen.height - 40);
        HandleDrag();
        _window.x = Mathf.Clamp(_window.x, 0, Mathf.Max(0, Screen.width - _window.width));
        _window.y = Mathf.Clamp(_window.y, 0, Mathf.Max(0, Screen.height - _window.height));
        bool originalEnabled = GUI.enabled;
        var originalColor = GUI.color;
        try
        {
            var window = new Box(_window.x, _window.y, _window.width, _window.height);
            if (_view.Draw(_canvas, Model, window, Plugin.PluginVersion, Plugin.ToggleKeyLabel, Plugin.TargetBuild)) Close();
        }
        finally { GUI.enabled = originalEnabled; GUI.color = originalColor; }
        if (!_visible) return;
        _cursor.Draw();
        if (_cursor.DisabledReason.Length != 0 && !_cursorReasonReported)
        {
            _cursorReasonReported = true;
            Model.Report(_cursor.DisabledReason);
        }
    }

    /// <summary>
    /// The default toggle key (backquote) is also a printable character. Its key event is handled by
    /// Update through the Input System, so the IMGUI copy is consumed here and never reaches a text field.
    /// </summary>
    private static void SwallowToggleCharacter()
    {
        if (Plugin.ToggleKey != "Backquote") return;
        var current = Event.current;
        if (current == null || current.type != EventType.KeyDown) return;
        if (current.keyCode == KeyCode.BackQuote || current.character == '`') current.Use();
    }

    private void HandleDrag()
    {
        var current = Event.current;
        if (current == null) return;
        var handle = PanelView.DragHandle(new Box(_window.x, _window.y, _window.width, _window.height));
        var type = current.type;
        var mouse = current.mousePosition;
        if (type == EventType.MouseDown && current.button == 0 && handle.Contains(mouse.x, mouse.y))
        {
            _dragging = true;
            current.Use();
        }
        else if (type == EventType.MouseDrag && _dragging)
        {
            var delta = current.delta;
            _window.x += delta.x;
            _window.y += delta.y;
            current.Use();
        }
        else if (type == EventType.MouseUp && _dragging)
        {
            _dragging = false;
            current.Use();
        }
    }
}
