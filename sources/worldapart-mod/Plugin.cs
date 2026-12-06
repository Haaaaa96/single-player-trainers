using System;
using MelonLoader;

[assembly: MelonInfo(typeof(WorldApartMod.Plugin), WorldApartMod.Plugin.PluginName, WorldApartMod.Plugin.PluginVersion, "Haaaaa96")]
[assembly: MelonGame("Nuverse", "WorldApart")]

namespace WorldApartMod;

/// <summary>
/// MelonLoader entry. One resident mod drives the panel from MelonLoader's own Update/OnGUI
/// callbacks, so no custom MonoBehaviour is injected into the IL2CPP domain.
/// </summary>
public sealed class Plugin : MelonMod
{
    public const string PluginName = "WorldApartTrainerMod";
    public const string PluginVersion = "0.2.9";
    public const string TargetBuild = "27076172";
    internal static Action<string>? WriteLog;
    internal static bool EnableWrites;
    internal static string ToggleKey = "Backquote";
    private static readonly string[] SupportedKeys = { "Backquote", "F7", "F9", "F10", "F11", "F12", "Insert" };
    /// <summary>Display text for the configured toggle key.</summary>
    internal static string ToggleKeyLabel => ToggleKey == "Backquote" ? "`（反引号）" : ToggleKey;
    private static bool _loaded;
    private TrainerPanel? _panel;

    public override void OnInitializeMelon()
    {
        if (_loaded) { LoggerInstance.Error("重复的内置修改器实例被拒绝，请只保留一份 WorldApartMod.dll。"); return; }
        _loaded = true;
        WriteLog = message => LoggerInstance.Msg(message);
        var category = MelonPreferences.CreateCategory("WorldApartTrainerMod", "不问凡尘内置修改器");
        // Default on since 0.2.9 (public release). An existing entry keeps whatever the player saved.
        var writes = category.CreateEntry("EnableWrites", true, "开放修改",
            "true=可修改（默认）；false=只读查看，面板只读取不写入。不得与独立修改器同时操作。");
        EnableWrites = writes.Value;
        // F8/Home stay out of the list: they were the third-party "随身菜单" keys and other mods often use them.
        var key = category.CreateEntry("ToggleKey", "Backquote", "开关热键",
            "默认 Backquote（键盘左上角反引号 ` 键）；也可填 F7、F9、F10、F11、F12、Insert。");
        ToggleKey = Array.IndexOf(SupportedKeys, key.Value) >= 0 ? key.Value : "Backquote";
        if (ToggleKey != key.Value) LoggerInstance.Warning($"开关热键 {key.Value} 不受支持，已改用反引号键。");
        _panel = new TrainerPanel();
        LoggerInstance.Msg($"{PluginName} {PluginVersion} loaded; target build {TargetBuild}; PID={Environment.ProcessId}; writes={EnableWrites}; {ToggleKey} toggles menu.");
    }

    public override void OnUpdate()
    {
        try { _panel?.Update(); }
        catch (Exception error) { DisablePanel("更新", error); }
    }

    public override void OnGUI()
    {
        try { _panel?.OnGUI(); }
        catch (Exception error) { DisablePanel("界面绘制", error); }
    }

    public override void OnDeinitializeMelon() => _panel?.Shutdown();
    public override void OnApplicationQuit() => _panel?.Shutdown();

    private void DisablePanel(string stage, Exception error)
    {
        LoggerInstance.Error($"内置修改器在{stage}阶段出错，已停用本次运行的面板：{error}");
        try { _panel?.Shutdown(); } catch { }
        _panel = null;
    }
}
