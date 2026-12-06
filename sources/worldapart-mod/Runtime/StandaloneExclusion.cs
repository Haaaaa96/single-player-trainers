using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;

namespace WorldApartMod;

/// <summary>
/// Uses the existing standalone trainer's two mutexes. Success owns them until process exit:
/// do not release on menu close, scene change, component destruction, or a failed write.
/// It never starts/connects to a broker, alters its history, or unloads an agent.
/// </summary>
public sealed class StandaloneExclusion
{
    public static StandaloneExclusion Current { get; } = new(new WindowsExclusionPlatform());
    private readonly IExclusionPlatform _platform;
    private readonly List<IDisposable> _leases = new();
    private bool _attempted;
    private uint _thread;
    private string[] _roots = Array.Empty<string>();
    private readonly List<Paths> _paths = new();
    private int _lockCount;
    private ExclusionIdentity _identity;
    public bool CanWrite { get; private set; }
    public string Reason { get; private set; } = "尚未取得独立版互斥保护。";
    internal StandaloneExclusion(IExclusionPlatform platform) { _platform = platform; }

    public bool TryAcquireLifetime()
    {
        Il2CppApi.AssertMainThread();
        if (_attempted) return CanWrite;
        _attempted = true;
        try
        {
            _thread = _platform.CurrentThreadId;
            _identity = _platform.Identity;
            if (_identity.Pid <= 0 || _identity.Created == 0) throw new InvalidOperationException("游戏进程身份无效。");
            _roots = _platform.SafetyRoots();
            if (_roots.Length is < 1 or > 256) throw new InvalidOperationException("安全记录目录数量异常。");
            string stem = _identity.Pid.ToString(CultureInfo.InvariantCulture) + "-" + _identity.Created.ToString(CultureInfo.InvariantCulture);
            foreach (string root in _roots)
            {
                string endpoint = Path.Combine(root, "native-hosts", stem + ".json");
                string host = Path.ChangeExtension(endpoint, ".host-lock");
                _paths.Add(new Paths(endpoint, host, Path.Combine(root, "native-epochs", stem + ".json"),
                    Path.Combine(root, "acquisition-native-epochs.json"), _platform.ResolvePath(endpoint), _platform.ResolvePath(host)));
            }
            // Acquire all startup locks before all host-lifetime locks. Never wait on Unity's thread.
            var names = _paths.Select(p => MutexName(p.CanonicalEndpoint)).Distinct(StringComparer.Ordinal)
                .Concat(_paths.Select(p => MutexName(p.CanonicalHost)).Distinct(StringComparer.Ordinal)).Distinct(StringComparer.Ordinal).ToArray();
            foreach (string name in names) _leases.Add(_platform.AcquireMutex(name));
            _lockCount = names.Length;
            CheckEvidence();
            CanWrite = true;
            Reason = "已独占本次游戏会话；独立版不能同时修改。";
            return true;
        }
        catch (Exception ex)
        {
            CanWrite = false; Reason = "内置面板未启用：" + ex.Message;
            // No MOD operation was allowed yet. Undo only our own partial claim.
            for (int i = _leases.Count - 1; i >= 0; i--)
                try { _leases[i].Dispose(); } catch (Exception cleanup) { Reason += " 清理：" + cleanup.Message; }
            _leases.Clear();
            return false;
        }
    }

    /// <summary>Call before MutationSafety records dispatched, and before native input capture.</summary>
    public void RequireExclusive()
    {
        Il2CppApi.AssertMainThread();
        if (!CanWrite) throw new InvalidOperationException(Reason);
        try
        {
            if (_platform.CurrentThreadId != _thread || _platform.Identity != _identity || _leases.Count != _lockCount || _lockCount < 2)
                throw new InvalidOperationException("互斥保护的线程或游戏身份已变化。");
            CheckEvidence();
        }
        catch (Exception ex)
        {
            CanWrite = false; Reason = "内置面板已停用：" + ex.Message;
            // Retain successful lifetime ownership; an unknown outcome is not permission
            // for a second writer to enter or to reload an agent into this game.
            throw new InvalidOperationException(Reason, ex);
        }
    }

    public void AssertHeld() => RequireExclusive();

    private void CheckEvidence()
    {
        if (!_platform.SafetyRoots().SequenceEqual(_roots, StringComparer.Ordinal))
            throw new InvalidOperationException("出现新的安全记录目录，无法确认既有互斥范围。");
        foreach (var p in _paths)
        {
            if (_platform.ResolvePath(p.Endpoint) != p.CanonicalEndpoint || _platform.ResolvePath(p.HostLock) != p.CanonicalHost)
                throw new InvalidOperationException("独立版安全记录路径发生变化，无法核对同一把锁。");
            _platform.CheckHistory(p.Endpoint, p.Epoch, p.Legacy, _identity);
        }
        if (_platform.HasFridaImage()) throw new InvalidOperationException("当前游戏已有独立版原生组件；不接管或卸载，请正常保存退出后选择一种修改方式。");
    }
    private sealed record Paths(string Endpoint, string HostLock, string Epoch, string Legacy, string CanonicalEndpoint, string CanonicalHost);

    internal static string MutexName(string resolvedPath) => "Local\\WorldApartTrainer-NativeHost-" +
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(PythonCaseFoldVerified(resolvedPath)))).ToLowerInvariant();

    // The legacy protocol hashes Python casefold(), not .NET ToLowerInvariant().
    // Accept an exactly verified alphabet; unsupported cased Unicode fails closed.
    internal static string PythonCaseFoldVerified(string value)
    {
        var result = new StringBuilder();
        foreach (var rune in value.EnumerateRunes())
        {
            int v = rune.Value;
            if (v is >= 32 and <= 126) result.Append((char)(v is >= 65 and <= 90 ? v + 32 : v));
            else if (v is >= 0x3000 and <= 0x30ff or >= 0x3400 and <= 0x4dbf or >= 0x4e00 and <= 0x9fff or >= 0xac00 and <= 0xd7a3 or >= 0xf900 and <= 0xfaff or >= 0x20000 and <= 0x2fa1f)
                result.Append(rune.ToString());
            else throw new InvalidOperationException("用户目录包含尚未验证的大小写规范字符，无法与独立版安全锁可靠匹配。");
        }
        return result.ToString();
    }
}

internal readonly record struct ExclusionIdentity(int Pid, ulong Created);
internal interface IExclusionPlatform
{
    uint CurrentThreadId { get; }
    ExclusionIdentity Identity { get; }
    string[] SafetyRoots();
    string ResolvePath(string path);
    IDisposable AcquireMutex(string name);
    void CheckHistory(string endpoint, string epoch, string legacy, ExclusionIdentity identity);
    bool HasFridaImage();
}

internal sealed class WindowsExclusionPlatform : IExclusionPlatform
{
    public uint CurrentThreadId => Native.GetCurrentThreadId();
    public ExclusionIdentity Identity
    {
        get
        {
            if (!Native.GetProcessTimes(Native.GetCurrentProcess(), out ulong created, out _, out _, out _))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            return new ExclusionIdentity(Environment.ProcessId, created);
        }
    }
    public string LocalAppData
    {
        get
        {
            string? value = Environment.GetEnvironmentVariable("LOCALAPPDATA");
            if (string.IsNullOrWhiteSpace(value) || !Path.IsPathFullyQualified(value) || value.StartsWith(@"\\?\", StringComparison.Ordinal))
                throw new InvalidOperationException("LOCALAPPDATA 路径不可核对。");
            return value;
        }
    }
    public string[] SafetyRoots()
    {
        string local = LocalAppData;
        var roots = new List<string> { Path.Combine(local, "WorldApartTrainer", "logs") };
        string packages = Path.Combine(local, "Packages");
        if (Exists(packages))
        {
            int checkedPackages = 0;
            // Inspect only the known trainer log path beneath each current-user package;
            // do not enumerate, read, or report unrelated application data.
            foreach (string package in Directory.EnumerateDirectories(packages))
            {
                if (++checkedPackages > 4096) throw new InvalidOperationException("应用容器目录数量超出可核对范围。");
                string logs = Path.Combine(package, "LocalCache", "Local", "WorldApartTrainer", "logs");
                if (Exists(logs)) roots.Add(logs);
                if (roots.Count > 256) throw new InvalidOperationException("修改器安全目录数量异常。");
            }
        }
        return roots.Distinct(StringComparer.Ordinal).OrderBy(p => p, StringComparer.Ordinal).ToArray();
    }
    public string ResolvePath(string path)
    {
        string current = Path.GetFullPath(path);
        if (current.StartsWith(@"\\?\", StringComparison.Ordinal)) throw new InvalidOperationException("未支持扩展前缀路径。");
        var tail = new Stack<string>();
        while (true)
        {
            using var handle = Native.CreateFileW(current, 0, 7, IntPtr.Zero, 3, 0x02000000, IntPtr.Zero);
            if (!handle.IsInvalid)
            {
                var name = new StringBuilder(32768);
                uint length = Native.GetFinalPathNameByHandleW(handle, name, (uint)name.Capacity, 0);
                if (length == 0 || length >= name.Capacity) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
                string resolved = name.ToString();
                if (resolved.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)) resolved = @"\\" + resolved.Substring(8);
                else if (resolved.StartsWith(@"\\?\", StringComparison.Ordinal)) resolved = resolved.Substring(4);
                while (tail.Count > 0) resolved = Path.Combine(resolved, tail.Pop());
                return resolved;
            }
            int error = Marshal.GetLastWin32Error();
            if (error != 2 && error != 3) throw new System.ComponentModel.Win32Exception(error, "无法规范化独立版安全路径。");
            string? parent = Path.GetDirectoryName(current);
            if (string.IsNullOrEmpty(parent) || parent == current) throw new InvalidOperationException("安全记录路径没有可解析的父目录。");
            tail.Push(Path.GetFileName(current)); current = parent;
        }
    }
    public IDisposable AcquireMutex(string name)
    {
        IntPtr handle = Native.CreateMutexW(IntPtr.Zero, false, name);
        if (handle == IntPtr.Zero) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        uint result = Native.WaitForSingleObject(handle, 0);
        if (result == 0) return new MutexLease(handle, CurrentThreadId);
        if (result == 0x80) Native.ReleaseMutex(handle); // Ownership was granted, but state is unknown.
        Native.CloseHandle(handle);
        throw new InvalidOperationException(result == 0x102 ? "独立修改器或其原生后台正在使用本次游戏。" : "现有互斥锁异常或曾被遗弃，未接管该游戏会话。");
    }
    public void CheckHistory(string endpoint, string epoch, string legacy, ExclusionIdentity identity)
    {
        if (Exists(endpoint) || Exists(epoch)) throw new InvalidOperationException("当前游戏已有独立版连接记录；保留记录并拒绝同时操作。");
        if (!Exists(legacy)) return;
        var info = new FileInfo(legacy);
        if (info.Length is < 1 or > 4 * 1024 * 1024) throw new InvalidOperationException("旧连接记录大小无效。");
        using var stream = new FileStream(legacy, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var json = JsonDocument.Parse(stream, new JsonDocumentOptions { MaxDepth = 32 });
        var root = json.RootElement;
        if (!root.TryGetProperty("version", out var version) || !version.TryGetInt32(out int v) || v != 1 ||
            !root.TryGetProperty("processes", out var processes) || processes.ValueKind != JsonValueKind.Object)
            throw new InvalidOperationException("旧连接记录格式无效，未猜测其状态。");
        string key = identity.Pid.ToString(CultureInfo.InvariantCulture) + ":" + identity.Created.ToString(CultureInfo.InvariantCulture);
        if (processes.TryGetProperty(key, out _)) throw new InvalidOperationException("当前游戏曾由旧版原生连接使用，不能再次接管。");
    }
    private static bool Exists(string path)
    {
        try { _ = File.GetAttributes(path); return true; }
        catch (FileNotFoundException) { return false; }
        catch (DirectoryNotFoundException) { return false; }
    }
    public bool HasFridaImage()
    {
        if (IntPtr.Size != 8) throw new InvalidOperationException("仅支持已核对的 Windows x64 进程。");
        Native.GetSystemInfo(out var limits);
        ulong maximum = checked((ulong)limits.MaximumApplicationAddress.ToInt64());
        if (maximum == 0) throw new InvalidOperationException("无法核对进程地址空间范围。");
        var seen = new HashSet<IntPtr>();
        ulong address = 0; int regions = 0;
        while (address <= maximum)
        {
            UIntPtr read = Native.VirtualQuery(new IntPtr((long)address), out var region, (UIntPtr)Marshal.SizeOf<MemoryInfo>());
            if (read == UIntPtr.Zero)
            {
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
            }
            ulong next = checked((ulong)region.BaseAddress.ToInt64() + region.RegionSize.ToUInt64());
            if (next <= address || ++regions > 1000000) throw new InvalidOperationException("进程内存映像列表异常。");
            if (region.Type == 0x1000000 && seen.Add(region.AllocationBase))
            {
                var path = new StringBuilder(32768);
                uint length = Native.GetMappedFileNameW(Native.GetCurrentProcess(), region.AllocationBase, path, (uint)path.Capacity);
                if (length == 0 || length >= path.Capacity) throw new InvalidOperationException("游戏已加载映像无法核对。");
                string name = Path.GetFileName(path.ToString());
                if (name.StartsWith("frida-agent", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase)) return true;
            }
            address = next;
        }
        if (seen.Count == 0) throw new InvalidOperationException("未读取到进程映像，不能确认没有旧组件。");
        return false;
    }
    private sealed class MutexLease : IDisposable
    {
        private IntPtr _handle; private readonly uint _thread;
        internal MutexLease(IntPtr handle, uint thread) { _handle = handle; _thread = thread; }
        public void Dispose()
        {
            if (_handle == IntPtr.Zero) return;
            if (Native.GetCurrentThreadId() != _thread || !Native.ReleaseMutex(_handle))
                throw new InvalidOperationException("互斥锁只能由原线程释放。");
            Native.CloseHandle(_handle); _handle = IntPtr.Zero;
        }
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct SystemInfo
    {
        internal ushort Architecture, Reserved;
        internal uint PageSize;
        internal IntPtr MinimumApplicationAddress, MaximumApplicationAddress;
        internal UIntPtr ActiveProcessorMask;
        internal uint NumberOfProcessors, ProcessorType, AllocationGranularity;
        internal ushort ProcessorLevel, ProcessorRevision;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryInfo
    {
        internal IntPtr BaseAddress, AllocationBase;
        internal uint AllocationProtect;
        internal ushort PartitionId;
        internal UIntPtr RegionSize;
        internal uint State, Protect, Type;
    }
    private static class Native
    {
        [DllImport("kernel32.dll")] internal static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] internal static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll")] internal static extern void GetSystemInfo(out SystemInfo info);
        [DllImport("kernel32.dll", SetLastError=true)] [return:MarshalAs(UnmanagedType.Bool)] internal static extern bool GetProcessTimes(IntPtr process,out ulong created,out ulong exited,out ulong kernel,out ulong user);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)] internal static extern IntPtr CreateMutexW(IntPtr attributes,[MarshalAs(UnmanagedType.Bool)] bool owner,string name);
        [DllImport("kernel32.dll", SetLastError=true)] internal static extern uint WaitForSingleObject(IntPtr handle,uint timeout);
        [DllImport("kernel32.dll", SetLastError=true)] [return:MarshalAs(UnmanagedType.Bool)] internal static extern bool ReleaseMutex(IntPtr handle);
        [DllImport("kernel32.dll", SetLastError=true)] [return:MarshalAs(UnmanagedType.Bool)] internal static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)] internal static extern SafeFileHandle CreateFileW(string path,uint access,uint share,IntPtr security,uint disposition,uint flags,IntPtr template);
        [DllImport("kernel32.dll", CharSet=CharSet.Unicode, SetLastError=true)] internal static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle,StringBuilder result,uint size,uint flags);
        [DllImport("kernel32.dll", SetLastError=true)] internal static extern UIntPtr VirtualQuery(IntPtr address,out MemoryInfo info,UIntPtr size);
        [DllImport("psapi.dll", CharSet=CharSet.Unicode, SetLastError=true)] internal static extern uint GetMappedFileNameW(IntPtr process,IntPtr address,StringBuilder name,uint size);
    }
}
