using System;
using System.Collections.Generic;
using System.Linq;

namespace WorldApartMod;

// Resolve the registry afresh on every read. Unity heap searches can return old panels.
public static class ActivePanels
{
    public static Il2CppObject Singleton(string ns, string name)
    {
        Il2CppApi.AssertMainThread();
        return Il2CppApi.ExistingSingleton(ns, name);
    }

    public static IReadOnlyList<Il2CppObject> Registered()
    {
        var manager = Singleton("Game", "UIManager");
        Require(!manager.Class.StaticBool("<IsWorldUiTeardown>k__BackingField") && !manager.Bool("m_IsShuttingDown"),
            "游戏界面正在切换或关闭。");
        var registry = manager.Object("_panelRegistry");
        Require(!registry.IsNull && registry.Class.FullName == "Game.PanelRegistry", "当前面板注册表尚未就绪。");
        var members = registry.Object("_instances").ListIntDictionary(512).Values.Where(x => !x.IsNull).ToArray();
        Require(members.Select(x => x.Pointer).Distinct().Count() == members.Length, "面板重复注册，不能唯一确认当前局。");
        return members;
    }

    public static bool IsVisible(Il2CppObject panel) => !panel.IsNull &&
        panel.PointerField("m_CachedPtr") != IntPtr.Zero && panel.Bool("isShowing") && panel.Bool("isInitialized") &&
        !panel.Bool("<IsInVisualHide>k__BackingField");

    public static bool IsActionable(Il2CppObject panel) => IsVisible(panel) &&
        panel.Bool("<IsInteractable>k__BackingField") && !panel.Bool("<IsPaused>k__BackingField");

    public static Il2CppObject Current(string fullName, bool actionable = true)
    {
        var matches = Registered().Where(p => p.Class.FullName == fullName && IsVisible(p)).ToArray();
        Require(matches.Length == 1, matches.Length == 0 ? "请先在游戏中进入对应小游戏，再刷新。" : "存在多个活动界面，未选择操作对象。");
        if (actionable) Require(IsActionable(matches[0]), "小游戏已暂停、被遮挡或尚不可交互。");
        return matches[0];
    }

    public static void RequireClosed(params string[] names)
    {
        Require(!Registered().Any(p => names.Contains(p.Class.FullName) && p.Bool("isShowing")), "请先关闭相关小游戏及天赋界面，再修改此数值。");
    }

    public static string Identity(Il2CppObject panel, params object[] parts) =>
        panel.Pointer.ToString("X") + ":" + panel.Int("<HandleToken>k__BackingField") + ":" +
        string.Join(":", parts.Select(x => x is Il2CppObject obj ? obj.Pointer.ToString("X") : Convert.ToString(x, System.Globalization.CultureInfo.InvariantCulture)));

    public static void Require(bool condition, string reason)
    {
        if (!condition) throw new InvalidOperationException(reason);
    }
}
