using System;
using System.Collections.Generic;

namespace WorldApartMod;

// Presentation data contains no live game object. Each operation re-resolves its
// captured identity in the feature layer immediately before dispatch.
public sealed record MenuRow(string Key, string Name, string Value, string Hint,
    string Input, bool Enabled, string Button, Func<string, string>? Execute, bool RequiresWrite = true, string Category = "", bool FocusResult = false);

public sealed record MenuSection(string Name, Func<IReadOnlyList<MenuRow>> Read);

public sealed class MenuModel
{
    public List<MenuSection> Sections { get; } = new();
    public IReadOnlyList<MenuRow> Rows { get; private set; } = Array.Empty<MenuRow>();
    public int Selected { get; private set; }
    public string Message { get; private set; } = "先进入存档，再读取本页。内部测试版，尚未完成全部验收。";
    public bool Busy => _pending != null || _executing;
    public long Sequence { get; private set; }
    private Action? _pending;
    private bool _executing;
    public Action<string>? Log;
    public Action? TargetsInvalidated;
    public bool WritesEnabled { get; set; }

    public void Report(string message) { Message = message; Log?.Invoke(message); }

    public void Select(int index)
    {
        if (Busy || index < 0 || index >= Sections.Count) return;
        Selected = index;
        Rows = Array.Empty<MenuRow>();
        QueueRefresh();
    }

    public bool QueueRefresh() => Queue(() =>
    {
        // Drop stale rows before reading so a failed refresh cannot keep write targets.
        Rows = Array.Empty<MenuRow>();
        TargetsInvalidated?.Invoke();
        Rows = Sections[Selected].Read();
        Message = $"已读取 {Rows.Count} 项。修改后请在游戏内核对，需保留时手动存档。";
    });

    public bool QueueOperation(MenuRow row, string input)
    {
        if (!row.Enabled || row.Execute == null || row.RequiresWrite && !WritesEnabled || !ContainsReference(row)) return false;
        return Queue(() =>
        {
            if (row.RequiresWrite && !WritesEnabled) throw new InvalidOperationException("当前为只读模式，排队的修改尚未执行。");
            Rows = Array.Empty<MenuRow>();
            Message = row.Execute(input);
            // A refresh failure must never repeat the already-dispatched operation.
            try { Rows = Sections[Selected].Read(); }
            catch (Exception ex) { Message += "；自动刷新失败：" + ex.Message + "。请仅刷新核对，勿重复执行。"; }
        });
    }

    public const string ReadAgainHint = "列表已清空，重新打开后请点“读取 / 刷新”。";

    public void ClearReadTargets()
    {
        // Keep the last result visible, but never let it read as a description of the now-empty list.
        if (Rows.Count > 0 && !Message.Contains(ReadAgainHint))
            Message = Message.TrimEnd() + (Message.TrimEnd().EndsWith("。") ? "" : "。") + ReadAgainHint;
        Rows = Array.Empty<MenuRow>();
        TargetsInvalidated?.Invoke();
        // Scene/input ownership was lost before dispatch. Cancel the intent,
        // rather than letting the next Tick act on a no-longer-visible selection.
        if (!_executing) _pending = null;
    }

    private bool ContainsReference(MenuRow row)
    {
        foreach (var current in Rows) if (ReferenceEquals(current, row)) return true;
        return false;
    }

    private bool Queue(Action action)
    {
        if (Busy) return false;
        _pending = action;
        return true;
    }

    // Called exactly once per Unity Update, never from OnGUI/Layout/Repaint.
    public void Tick()
    {
        if (_executing || _pending == null) return;
        var action = _pending;
        _pending = null;
        _executing = true;
        Sequence++;
        try { action(); }
        catch (Exception ex)
        {
            Rows = Array.Empty<MenuRow>();
            TargetsInvalidated?.Invoke();
            Message = ex.Message;
            Log?.Invoke($"request={Sequence}: {ex}");
        }
        finally { _executing = false; }
    }
}
