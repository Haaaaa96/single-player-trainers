using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppGame.InputHandler;
using Il2CppLubanDatas;
using UnityEngine.EventSystems;

namespace WorldApartMod;

/// <summary>
/// Owns one game input layer and the EventSystems disabled for one overlay opening.
/// This does not pause the game or prove interception of direct/raw input polling.
/// </summary>
public sealed class InputCapture
{
    private const string Owner = "WorldApartTrainerMod";
    // bool? field; accessed through raw IL2CPP field calls, not the interop wrapper (see SetNullableBool).
    private const string BlockOverrideField = "BlockOtherOverride";
    private readonly List<DisabledEventSystem> _disabled = new();
    private Il2CppGame.InputManager? _manager;
    private InputLayerGroup? _group;
    private InputActionsLayer? _layer;
    private bool _active;
    private bool _pushAttempted;
    private bool _popAttempted;
    private bool _poisoned;

    public bool IsAcquired => _active;
    public string LastError { get; private set; } = "";

    public void Acquire()
    {
        Il2CppApi.AssertMainThread();
        if (_active) throw new InvalidOperationException("修改器输入层已经启用，未重复添加。");
        if (_poisoned || _group != null || _layer != null || _disabled.Count != 0)
            throw new InvalidOperationException("上次输入层清理未能确认，暂不重复开启。" + LastError);
        LastError = "";
        _pushAttempted = false;
        _popAttempted = false;
        try
        {
            _manager = ResolveCanonicalManager();
            _group = FirstGroup(_manager);
            _pushAttempted = true;
            _layer = _group.Push(KeybindingSet.BlockAll, Owner, 0);
            if (_layer == null) throw new InvalidOperationException("游戏没有返回本次创建的输入层。");
            new Il2CppObject(_layer.Pointer).SetNullableBool(BlockOverrideField, true);
            RequireOwnTopLayer();

            foreach (var system in UnityEngine.Object.FindObjectsOfType<EventSystem>())
            {
                if (system == null || !system.enabled) continue;
                var original = new DisabledEventSystem(system, system.Pointer, system.GetInstanceID());
                _disabled.Add(original);
                system.enabled = false;
                if (system != null && system.enabled)
                    throw new InvalidOperationException("游戏界面输入尚未停用，修改器窗口未打开。");
            }
            _active = true;
            if (!Validate()) throw new InvalidOperationException(LastError);
        }
        catch (Exception error)
        {
            string reason = error.Message;
            // A thrown Push with no returned handle has an unknown result: never issue it again.
            if (_pushAttempted && _layer == null && !_popAttempted) _poisoned = true;
            Release();
            LastError = reason + (LastError.Length == 0 ? "" : " 清理：" + LastError);
            throw new InvalidOperationException(LastError, error);
        }
    }

    /// <summary>Call on Update; false means the caller must hide the overlay.</summary>
    public bool Validate()
    {
        Il2CppApi.AssertMainThread();
        if (!_active) return false;
        try
        {
            var current = ResolveCanonicalManager();
            if (_manager == null || current.Pointer != _manager.Pointer ||
                _group == null || FirstGroup(current).Pointer != _group.Pointer)
                throw new InvalidOperationException("游戏界面或输入管理器已变化，修改器窗口已收起。");
            RequireOwnTopLayer();
            foreach (var item in _disabled)
            {
                if (item.System == null || item.System.Pointer != item.Pointer ||
                    item.System.GetInstanceID() != item.InstanceId || item.System.enabled)
                    throw new InvalidOperationException("游戏输入界面的状态已变化，修改器窗口已收起。");
            }
            foreach (var system in UnityEngine.Object.FindObjectsOfType<EventSystem>())
                if (system != null && system.enabled)
                    throw new InvalidOperationException("游戏出现新的输入界面，修改器窗口已收起。");
            return true;
        }
        catch (Exception error)
        {
            string reason = error.Message;
            Release();
            LastError = reason + (LastError.Length == 0 ? "" : " 清理：" + LastError);
            return false;
        }
    }

    /// <summary>Removes only our layer and restores only the surviving recorded EventSystems.</summary>
    public bool Release()
    {
        var errors = new List<string>();
        try { Il2CppApi.AssertMainThread(); }
        catch (Exception error) { LastError = error.Message; return false; }
        _active = false;
        if (_layer != null && _group != null)
        {
            try
            {
                if (ContainsOwnLayer())
                {
                    if (_popAttempted)
                        throw new InvalidOperationException("输入层移除曾出现未确认结果，未重复调用游戏方法。");
                    _popAttempted = true;
                    bool removed = _group.Pop(_layer, Owner, 0);
                    if (!removed || ContainsOwnLayer())
                        throw new InvalidOperationException("本次创建的输入层未能确认移除。");
                }
                _layer = null;
                _group = null;
            }
            catch (Exception error)
            {
                _poisoned = true;
                errors.Add(error.Message);
            }
        }
        else if (!_pushAttempted)
        {
            _group = null;
        }
        else if (_group != null)
        {
            _poisoned = true;
            errors.Add("创建输入层没有返回可确认的对象，保留异常状态，未猜测或删除其它输入层。");
        }

        for (int i = _disabled.Count - 1; i >= 0; i--)
        {
            var item = _disabled[i];
            try
            {
                if (item.System != null)
                {
                    if (item.System.Pointer != item.Pointer || item.System.GetInstanceID() != item.InstanceId)
                        throw new InvalidOperationException("原输入界面身份不匹配，未修改新对象。");
                    if (!item.System.enabled) item.System.enabled = true;
                    if (item.System != null && !item.System.enabled)
                        throw new InvalidOperationException("原输入界面尚未恢复。");
                }
                _disabled.RemoveAt(i);
            }
            catch (Exception error) { errors.Add(error.Message); }
        }
        if (!_poisoned && _group == null && _layer == null && _disabled.Count == 0)
        {
            _manager = null;
            _pushAttempted = false;
            _popAttempted = false;
        }
        if (_poisoned && errors.Count == 0) errors.Add("先前输入层结果未确认，暂不重复开启。");
        LastError = string.Join(" ", errors);
        return errors.Count == 0;
    }

    private static Il2CppGame.InputManager ResolveCanonicalManager() =>
        new(GameManagers.FindUnique("Game.InputManager", "输入管理器"));

    private static InputLayerGroup FirstGroup(Il2CppGame.InputManager manager)
    {
        var enumerable = manager.EnumerateGroupsTopToBottom();
        if (enumerable == null) throw new InvalidOperationException("游戏没有返回当前输入层顺序。");
        var iterator = enumerable.GetEnumerator();
        if (iterator == null) throw new InvalidOperationException("游戏没有返回输入层迭代器。");
        try
        {
            if (!iterator.Cast<Il2CppSystem.Collections.IEnumerator>().MoveNext())
                throw new InvalidOperationException("当前没有可接管的游戏输入层。");
            var first = iterator.Current;
            var group = first?.TryCast<InputLayerGroup>();
            if (group == null) throw new InvalidOperationException("最前输入层类型未受支持，未接管输入。");
            return group;
        }
        finally { iterator.Cast<Il2CppSystem.IDisposable>().Dispose(); }
    }

    private void RequireOwnTopLayer()
    {
        if (_group == null || _layer == null) throw new InvalidOperationException("缺少本次输入层身份。");
        var layers = _group._layers;
        if (layers == null || layers.Count is < 1 or > 1024 || layers[layers.Count - 1].Pointer != _layer.Pointer)
            throw new InvalidOperationException("游戏输入层顺序已变化，修改器窗口已收起。");
        var bindingSet = _layer.BindingSet;
        bool? block = new Il2CppObject(_layer.Pointer).NullableBool(BlockOverrideField);
        if (bindingSet != KeybindingSet.BlockAll || block != true)
            throw new InvalidOperationException(
                $"本次输入层的拦截状态已变化（绑定={bindingSet}，拦截={(block.HasValue ? block.Value.ToString() : "未设置")}），修改器窗口已收起。");
    }

    private bool ContainsOwnLayer()
    {
        if (_group == null || _layer == null) return false;
        var layers = _group._layers;
        if (layers == null || layers.Count is < 0 or > 1024)
            throw new InvalidOperationException("原输入层清单无效，未猜测清理。");
        for (int i = 0; i < layers.Count; i++)
            if (layers[i] != null && layers[i].Pointer == _layer.Pointer) return true;
        return false;
    }

    private sealed record DisabledEventSystem(EventSystem System, IntPtr Pointer, int InstanceId);
}
