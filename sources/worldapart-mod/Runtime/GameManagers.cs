using System;
using System.Linq;

namespace WorldApartMod;

/// <summary>
/// Returns the object pointer of one of the game's own managers in <c>Game.A1Main._managers</c>,
/// only while the game is fully running.
/// </summary>
public static class GameManagers
{
    /// <param name="fullName">IL2CPP class full name, e.g. <c>Game.InputManager</c>.</param>
    /// <param name="label">Chinese name used in the error text.</param>
    public static IntPtr FindUnique(string fullName, string label)
    {
        var main = Il2CppApi.FindClass("Game", "A1Main").StaticObject("_instance");
        main.RequireClass("Game.A1Main");
        if (main.PointerField("m_CachedPtr") == IntPtr.Zero || !main.Bool("<IsInitialized>k__BackingField"))
            throw new InvalidOperationException("游戏主界面尚未初始化。");
        foreach (string field in new[] { "_isDestroying", "m_IsStarting", "m_QuitRequested", "m_QuitAllowed", "m_ManagersDestroyed" })
            if (main.Bool(field)) throw new InvalidOperationException("游戏正在初始化或退出，暂不接管" + label + "。");
        var matches = main.Object("_managers").ListObjects(128)
            .Where(item => !item.IsNull && item.Class.FullName == fullName).ToArray();
        if (matches.Length != 1) throw new InvalidOperationException("无法唯一确认游戏当前" + label + "。");
        return matches[0].Pointer;
    }
}
