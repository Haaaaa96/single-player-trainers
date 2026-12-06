using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Text.Json;

namespace WorldApartMod;

/// <summary>Process-wide once-only write guard; hiding or rebuilding the menu cannot clear unknown results.</summary>
public static class MutationSafety
{
    private static bool _busy;
    public static bool Blocked { get; private set; }
    private static readonly string Journal = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "WorldApartMod", "logs", "operations-" + Environment.ProcessId + "-" + Process.GetCurrentProcess().StartTime.ToUniversalTime().Ticks + ".jsonl");
    public static void Execute(string operation, Action mutate, Action verify)
    {
        Il2CppApi.AssertMainThread();
        StandaloneExclusion.Current.AssertHeld();
        Il2CppApi.Check(!_busy && !Blocked, Blocked ? "先前操作结果未确认，已停用修改；请保留日志并检查游戏。" : "另一个修改正在进行中。");
        _busy = true; bool entered = false; string token = Guid.NewGuid().ToString("N");
        try
        {
            Record(operation, token, "prepared", null);
            Record(operation, token, "dispatched", null);
            entered = true;
            mutate(); verify();
            Record(operation, token, "verified", null);
        }
        catch (Exception ex)
        {
            if (entered) Blocked = true;
            try { Record(operation, token, entered ? "unknown" : "not_dispatched", ex.Message); } catch { }
            throw;
        }
        finally { _busy = false; }
    }
    private static void Record(string operation, string token, string state, string? reason)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Journal)!);
        byte[] bytes = Encoding.UTF8.GetBytes(JsonSerializer.Serialize(new { utc = DateTime.UtcNow, operation, token, state, reason }) + "\n");
        using var stream = new FileStream(Journal, FileMode.Append, FileAccess.Write, FileShare.Read);
        stream.Write(bytes, 0, bytes.Length); stream.Flush(true);
    }
}
