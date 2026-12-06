using System;
using System.Collections.Generic;
using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace WorldApartMod;

// IL2CPP metadata kinds, not CLR TypeCode values.
public enum Il2CppKind { Void = 1, Boolean = 2, I1 = 4, U1 = 5, I2 = 6, U2 = 7,
    I4 = 8, U4 = 9, I8 = 10, U8 = 11, R4 = 12, R8 = 13, String = 14,
    Ptr = 15, ByRef = 16, ValueType = 17, Class = 18, Var = 19, Array = 20,
    GenericInst = 21, I = 24, U = 25, Object = 28, SzArray = 29, MVar = 30 }

public sealed class Il2CppInvocationException : InvalidOperationException
{
    public Il2CppInvocationException(string message) : base(message) { }
}

/// <summary>One process-wide, main-thread-only IL2CPP gateway. No game RVA calls.</summary>
public static class Il2CppApi
{
    private static int _thread;
    private static readonly Dictionary<string, Il2CppClass> Classes = new();
    private static readonly ConcurrentQueue<IntPtr> ReleasedHandles = new();
    internal static int ObjectHeader { get; private set; }
    internal static int ArrayHeader { get; private set; }

    public static void InitializeForCurrentThread()
    {
        int current = Environment.CurrentManagedThreadId;
        int previous = Interlocked.CompareExchange(ref _thread, current, 0);
        if (previous != 0 && previous != current)
            throw new InvalidOperationException("IL2CPP 访问层已绑定另一线程。请仅在游戏主线程调用。");
        if (Native.il2cpp_domain_get() == IntPtr.Zero)
            throw new InvalidOperationException("IL2CPP domain 尚未就绪。");
        ObjectHeader = checked((int)Native.il2cpp_object_header_size());
        ArrayHeader = checked((int)Native.il2cpp_array_object_header_size());
        if (IntPtr.Size != 8 || ObjectHeader != 16 || ArrayHeader < ObjectHeader || ArrayHeader > 64)
            throw new InvalidOperationException("当前 IL2CPP 对象头布局未受支持。");
    }

    public static void AssertMainThread()
    {
        if (_thread == 0 || Environment.CurrentManagedThreadId != _thread)
            throw new InvalidOperationException("必须先在游戏主线程初始化，并从该线程读取或修改。");
        DrainReleasedHandles();
    }
    internal static void ReleaseHandleLater(IntPtr handle) => ReleasedHandles.Enqueue(handle);
    public static void DrainReleasedHandles()
    {
        if (_thread == 0 || Environment.CurrentManagedThreadId != _thread)
            throw new InvalidOperationException("只能在游戏主线程释放 IL2CPP 对象句柄。");
        while (ReleasedHandles.TryDequeue(out IntPtr handle)) Native.il2cpp_gchandle_free(handle);
    }

    public static Il2CppClass FindClass(string namespaze, string name, string? imageName = null)
    {
        AssertMainThread();
        if (string.IsNullOrEmpty(name)) throw new ArgumentException("类型名不能为空。");
        string key = (imageName ?? "*") + ":" + namespaze + "." + name;
        if (Classes.TryGetValue(key, out var cached)) return cached;
        IntPtr assemblies = Native.il2cpp_domain_get_assemblies(Native.il2cpp_domain_get(), out UIntPtr size);
        ulong n = size.ToUInt64();
        if (assemblies == IntPtr.Zero || n is < 1 or > 4096)
            throw new InvalidOperationException("游戏程序集列表无效。");
        var found = new List<IntPtr>();
        for (int i = 0; i < (int)n; i++)
        {
            IntPtr image = Native.il2cpp_assembly_get_image(Marshal.ReadIntPtr(assemblies, i * IntPtr.Size));
            if (image == IntPtr.Zero) continue;
            if (imageName != null && !string.Equals(Utf8(Native.il2cpp_image_get_name(image)), imageName, StringComparison.Ordinal)) continue;
            IntPtr klass = Native.il2cpp_class_from_name(image, namespaze, name);
            if (klass != IntPtr.Zero && !found.Contains(klass)) found.Add(klass);
        }
        if (found.Count != 1) throw new InvalidOperationException("无法唯一定位游戏类型：" + namespaze + "." + name);
        var result = new Il2CppClass(found[0]);
        if (result.FullName != (namespaze.Length == 0 ? name : namespaze + "." + name))
            throw new InvalidOperationException("游戏类型全名不匹配。");
        Classes.Add(key, result);
        return result;
    }

    public static Il2CppObject ExistingSingleton(string namespaze, string name)
    {
        var klass = FindClass(namespaze, name);
        var parent = klass.Parent ?? throw new InvalidOperationException("单例父类型不存在。");
        if (parent.FullName != "Game.Singleton`1")
            throw new InvalidOperationException("单例父类型未匹配：" + klass.FullName);
        var lazy = parent.StaticObject("lazyInstance");
        if (lazy.IsNull || lazy.Class.FullName != "System.Lazy`1" || !lazy.Object("_state").IsNull)
            throw new InvalidOperationException("游戏单例尚未完成初始化；请先进入存档。");
        var instance = lazy.Object("_value");
        instance.RequireClass(klass.FullName);
        return instance;
    }

    internal static string Utf8(IntPtr p) => p == IntPtr.Zero ? "" : Marshal.PtrToStringUTF8(p) ?? "";
    internal static Il2CppKind Kind(IntPtr type)
    {
        if (type == IntPtr.Zero) throw new InvalidOperationException("缺少 IL2CPP 类型信息。");
        if (Native.il2cpp_type_is_byref(type)) throw new InvalidOperationException("此入口不接受 by-ref 参数。");
        return (Il2CppKind)Native.il2cpp_type_get_type(type);
    }
    internal static bool IsReference(IntPtr type)
    {
        var k = Kind(type);
        return k is Il2CppKind.Class or Il2CppKind.String or Il2CppKind.Object or Il2CppKind.Array or Il2CppKind.SzArray ||
            k == Il2CppKind.GenericInst && !Native.il2cpp_class_is_valuetype(Native.il2cpp_class_from_type(type));
    }
    internal static bool IsInt32(IntPtr type)
    {
        if (Kind(type) == Il2CppKind.I4) return true;
        var k = Native.il2cpp_class_from_type(type);
        return Kind(type) == Il2CppKind.ValueType && k != IntPtr.Zero && Native.il2cpp_class_is_enum(k) &&
               Kind(Native.il2cpp_class_enum_basetype(k)) == Il2CppKind.I4;
    }
    internal static bool IsIntWrapper(IntPtr type, string? exactName = null)
    {
        if (Kind(type) != Il2CppKind.ValueType) return false;
        IntPtr klass = Native.il2cpp_class_from_type(type);
        if (klass == IntPtr.Zero || Native.il2cpp_class_is_enum(klass) || Native.il2cpp_class_value_size(klass, out _) != 4) return false;
        var name = new Il2CppClass(klass).FullName;
        if (exactName != null ? name != exactName : !name.StartsWith("LubanDatas.Tb", StringComparison.Ordinal)) return false;
        IntPtr iterator = IntPtr.Zero; int count = 0;
        while (true)
        {
            IntPtr field = Native.il2cpp_class_get_fields(klass, ref iterator); if (field == IntPtr.Zero) break;
            if ((Native.il2cpp_field_get_flags(field) & 0x10) != 0) continue;
            if (++count > 1 || Kind(Native.il2cpp_field_get_type(field)) != Il2CppKind.I4 || Native.il2cpp_field_get_offset(field).ToUInt64() != (ulong)ObjectHeader) return false;
        }
        return count == 1;
    }
    internal static bool IsIntStorage(IntPtr type) => IsInt32(type) || IsIntWrapper(type);
    internal static int ValueSize(IntPtr type)
    {
        var k = Kind(type);
        if (IsReference(type)) return IntPtr.Size;
        return k switch {
            Il2CppKind.Boolean or Il2CppKind.I1 or Il2CppKind.U1 => 1,
            Il2CppKind.I2 or Il2CppKind.U2 => 2,
            Il2CppKind.I4 or Il2CppKind.U4 or Il2CppKind.R4 => 4,
            Il2CppKind.I8 or Il2CppKind.U8 or Il2CppKind.R8 or Il2CppKind.Ptr or Il2CppKind.I or Il2CppKind.U => 8,
            Il2CppKind.ValueType or Il2CppKind.GenericInst => Native.il2cpp_class_value_size(Native.il2cpp_class_from_type(type), out _),
            _ => throw new InvalidOperationException("尚不支持该 IL2CPP 值类型：" + k)
        };
    }
    internal static void Check([DoesNotReturnIf(false)] bool condition, string message)
    { if (!condition) throw new InvalidOperationException(message); }

    internal static class Native
    {
        private const string Dll = "GameAssembly.dll";
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_domain_get();
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_domain_get_assemblies(IntPtr domain, out UIntPtr count);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_assembly_get_image(IntPtr assembly);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_image_get_name(IntPtr image);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_class_from_name(IntPtr image, [MarshalAs(UnmanagedType.LPUTF8Str)] string ns, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_class_get_name(IntPtr klass);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_class_get_namespace(IntPtr klass);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_class_get_parent(IntPtr klass);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_class_get_declaring_type(IntPtr klass);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_class_get_type(IntPtr klass);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_class_from_type(IntPtr type);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.I1)] internal static extern bool il2cpp_class_is_valuetype(IntPtr klass);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.I1)] internal static extern bool il2cpp_class_is_enum(IntPtr klass);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.I1)] internal static extern bool il2cpp_class_has_references(IntPtr klass);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.I1)] internal static extern bool il2cpp_class_is_assignable_from(IntPtr expected, IntPtr actual);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_class_enum_basetype(IntPtr klass);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern int il2cpp_class_value_size(IntPtr klass, out uint alignment);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern int il2cpp_class_instance_size(IntPtr klass);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_class_get_static_field_data(IntPtr klass);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_class_get_field_from_name(IntPtr klass, [MarshalAs(UnmanagedType.LPUTF8Str)] string name);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_class_get_methods(IntPtr klass, ref IntPtr iterator);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_class_get_fields(IntPtr klass, ref IntPtr iterator);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_class_get_element_class(IntPtr klass);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern int il2cpp_array_element_size(IntPtr klass);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern uint il2cpp_array_length(IntPtr array);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern uint il2cpp_array_get_byte_length(IntPtr array);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern uint il2cpp_object_header_size();
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern uint il2cpp_array_object_header_size();
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_object_get_class(IntPtr obj);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_object_unbox(IntPtr obj);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_gchandle_new(IntPtr obj, [MarshalAs(UnmanagedType.I1)] bool pinned);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_gchandle_get_target(IntPtr handle);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern void il2cpp_gchandle_free(IntPtr handle);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_field_get_type(IntPtr field);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern int il2cpp_field_get_flags(IntPtr field);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern UIntPtr il2cpp_field_get_offset(IntPtr field);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_field_get_parent(IntPtr field);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern void il2cpp_field_get_value(IntPtr obj, IntPtr field, IntPtr value);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_field_get_value_object(IntPtr field, IntPtr obj);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern void il2cpp_field_set_value(IntPtr obj, IntPtr field, IntPtr value);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern int il2cpp_type_get_type(IntPtr type);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] [return: MarshalAs(UnmanagedType.I1)] internal static extern bool il2cpp_type_is_byref(IntPtr type);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_method_get_name(IntPtr method);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern uint il2cpp_method_get_param_count(IntPtr method);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_method_get_param(IntPtr method, uint index);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_method_get_return_type(IntPtr method);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern uint il2cpp_method_get_flags(IntPtr method, out uint iflags);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_method_get_declaring_type(IntPtr method);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_runtime_invoke(IntPtr method, IntPtr obj, IntPtr parameters, out IntPtr exception);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern void il2cpp_format_exception(IntPtr exception, [Out] byte[] message, int size);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern int il2cpp_string_length(IntPtr str);
        [DllImport(Dll, CallingConvention = CallingConvention.Cdecl)] internal static extern IntPtr il2cpp_string_chars(IntPtr str);
    }
}

public sealed class Il2CppClass
{
    public IntPtr Pointer { get; }
    public Il2CppClass(IntPtr pointer) { Il2CppApi.AssertMainThread(); Il2CppApi.Check(pointer != IntPtr.Zero, "类型指针为空。"); Pointer = pointer; }
    public string FullName { get { Il2CppApi.AssertMainThread(); string ns = Il2CppApi.Utf8(Il2CppApi.Native.il2cpp_class_get_namespace(Pointer)); string name = Il2CppApi.Utf8(Il2CppApi.Native.il2cpp_class_get_name(Pointer)); return ns.Length == 0 ? name : ns + "." + name; } }
    public Il2CppClass? Parent { get { Il2CppApi.AssertMainThread(); IntPtr p = Il2CppApi.Native.il2cpp_class_get_parent(Pointer); return p == IntPtr.Zero ? null : new Il2CppClass(p); } }
    public Il2CppClass? DeclaringType { get { Il2CppApi.AssertMainThread(); IntPtr p = Il2CppApi.Native.il2cpp_class_get_declaring_type(Pointer); return p == IntPtr.Zero ? null : new Il2CppClass(p); } }
    public bool IsValueType { get { Il2CppApi.AssertMainThread(); return Il2CppApi.Native.il2cpp_class_is_valuetype(Pointer); } }
    internal IntPtr Field(string name, bool isStatic = false)
    {
        Il2CppApi.AssertMainThread();
        IntPtr f = Il2CppApi.Native.il2cpp_class_get_field_from_name(Pointer, name);
        Il2CppApi.Check(f != IntPtr.Zero, FullName + " 缺少字段：" + name);
        int flags = Il2CppApi.Native.il2cpp_field_get_flags(f);
        Il2CppApi.Check(((flags & 0x10) != 0) == isStatic && (flags & 0x40) == 0, "字段静态性/常量属性不匹配：" + name);
        return f;
    }
    public bool HasField(string name) { Il2CppApi.AssertMainThread(); return Il2CppApi.Native.il2cpp_class_get_field_from_name(Pointer, name) != IntPtr.Zero; }
    public Il2CppObject StaticObject(string name)
    {
        IntPtr field = Field(name, true);
        Il2CppApi.Check(Il2CppApi.IsReference(Il2CppApi.Native.il2cpp_field_get_type(field)), "静态字段不是对象引用：" + name);
        // field_static_get_value may initialize a cctor; read the existing static area only.
        IntPtr data = Il2CppApi.Native.il2cpp_class_get_static_field_data(Il2CppApi.Native.il2cpp_field_get_parent(field));
        if (data == IntPtr.Zero) return new Il2CppObject(IntPtr.Zero);
        ulong offset = Il2CppApi.Native.il2cpp_field_get_offset(field).ToUInt64();
        Il2CppApi.Check(offset <= 1048576, "静态字段偏移超出范围。");
        return new Il2CppObject(Marshal.ReadIntPtr(data, (int)offset));
    }
    private IntPtr StaticAddress(string name, Il2CppKind kind, int size)
    {
        IntPtr field = Field(name, true), type = Il2CppApi.Native.il2cpp_field_get_type(field);
        Il2CppApi.Check(Il2CppApi.Kind(type) == kind && Il2CppApi.ValueSize(type) == size, "静态字段类型不符：" + name);
        IntPtr data = Il2CppApi.Native.il2cpp_class_get_static_field_data(Il2CppApi.Native.il2cpp_field_get_parent(field));
        ulong offset = Il2CppApi.Native.il2cpp_field_get_offset(field).ToUInt64();
        Il2CppApi.Check(data != IntPtr.Zero && offset <= 1048576, "静态字段尚未就绪。");
        return IntPtr.Add(data, (int)offset);
    }
    public bool StaticBool(string name) { byte value = Marshal.ReadByte(StaticAddress(name, Il2CppKind.Boolean, 1)); Il2CppApi.Check(value <= 1, "静态布尔值非法。"); return value != 0; }
    public int StaticInt(string name) => Marshal.ReadInt32(StaticAddress(name, Il2CppKind.I4, 4));
    public float StaticFloat(string name) => BitConverter.Int32BitsToSingle(Marshal.ReadInt32(StaticAddress(name, Il2CppKind.R4, 4)));
    public Il2CppMethod FindMethod(string name, Il2CppKind returnKind, params Il2CppKind[] parameters)
    {
        Il2CppApi.AssertMainThread();
        for (Il2CppClass? current = this; current != null; current = current.Parent)
        {
            var matches = new List<IntPtr>(); IntPtr iterator = IntPtr.Zero; int count = 0;
            while (true)
            {
                IntPtr m = Il2CppApi.Native.il2cpp_class_get_methods(current.Pointer, ref iterator);
                if (m == IntPtr.Zero) break;
                if (++count > 16384) throw new InvalidOperationException("类型方法列表异常。");
                if (Il2CppApi.Utf8(Il2CppApi.Native.il2cpp_method_get_name(m)) != name || Il2CppApi.Native.il2cpp_method_get_param_count(m) != parameters.Length) continue;
                if (Il2CppApi.Kind(Il2CppApi.Native.il2cpp_method_get_return_type(m)) != returnKind) continue;
                bool ok = true;
                for (uint i = 0; i < parameters.Length; i++) if (Il2CppApi.Kind(Il2CppApi.Native.il2cpp_method_get_param(m, i)) != parameters[i]) { ok = false; break; }
                if (ok) matches.Add(m);
            }
            if (matches.Count > 1) throw new InvalidOperationException("同名方法签名存在歧义：" + name);
            if (matches.Count == 1) return new Il2CppMethod(matches[0], returnKind, parameters);
        }
        throw new InvalidOperationException("未找到已核对签名的方法：" + FullName + "." + name);
    }
    public Il2CppMethod FindMethodExact(string name, Il2CppKind returnKind, params string[] parameterFullNames)
    {
        Il2CppApi.AssertMainThread();
        for (Il2CppClass? current = this; current != null; current = current.Parent)
        {
            var matches = new List<IntPtr>(); IntPtr iterator = IntPtr.Zero; int count = 0;
            while (true)
            {
                IntPtr m = Il2CppApi.Native.il2cpp_class_get_methods(current.Pointer, ref iterator); if (m == IntPtr.Zero) break;
                if (++count > 16384) throw new InvalidOperationException("类型方法列表异常。");
                if (Il2CppApi.Utf8(Il2CppApi.Native.il2cpp_method_get_name(m)) != name || Il2CppApi.Native.il2cpp_method_get_param_count(m) != parameterFullNames.Length || Il2CppApi.Kind(Il2CppApi.Native.il2cpp_method_get_return_type(m)) != returnKind) continue;
                bool ok = true;
                for (uint i = 0; i < parameterFullNames.Length; i++)
                {
                    IntPtr t = Il2CppApi.Native.il2cpp_method_get_param(m, i); _ = Il2CppApi.Kind(t);
                    if (new Il2CppClass(Il2CppApi.Native.il2cpp_class_from_type(t)).FullName != parameterFullNames[i]) { ok = false; break; }
                }
                if (ok) matches.Add(m);
            }
            if (matches.Count > 1) throw new InvalidOperationException("精确方法参数仍存在歧义：" + name);
            if (matches.Count == 1)
            {
                var kinds = Enumerable.Range(0, parameterFullNames.Length).Select(i => Il2CppApi.Kind(Il2CppApi.Native.il2cpp_method_get_param(matches[0], (uint)i))).ToArray();
                return new Il2CppMethod(matches[0], returnKind, kinds);
            }
        }
        throw new InvalidOperationException("未找到精确类型签名的方法：" + FullName + "." + name);
    }
}

internal sealed class Il2CppObjectLease
{
    private readonly IntPtr _handle;
    internal Il2CppObjectLease(IntPtr pointer)
    {
        Il2CppApi.AssertMainThread();
        _handle=Il2CppApi.Native.il2cpp_gchandle_new(pointer,false);
        Il2CppApi.Check(_handle!=IntPtr.Zero,"未能保护临时 IL2CPP 对象。");
    }
    internal IntPtr Target
    {
        get
        {
            Il2CppApi.AssertMainThread();
            IntPtr value=Il2CppApi.Native.il2cpp_gchandle_get_target(_handle);
            Il2CppApi.Check(value!=IntPtr.Zero,"临时 IL2CPP 对象已不可用。");
            GC.KeepAlive(this);return value;
        }
    }
    ~Il2CppObjectLease() { if(_handle!=IntPtr.Zero) Il2CppApi.ReleaseHandleLater(_handle); }
}

public readonly struct Il2CppObject
{
    private readonly IntPtr _pointer;
    private readonly Il2CppObjectLease? _lease;
    internal bool OwnsHandle => _lease != null;
    public IntPtr Pointer => _lease==null?_pointer:_lease.Target;
    public bool IsNull => Pointer == IntPtr.Zero;
    public Il2CppObject(IntPtr pointer) { _pointer=pointer;_lease=null; }
    private Il2CppObject(IntPtr pointer, bool owned) { _pointer=pointer;_lease=owned&&pointer!=IntPtr.Zero?new Il2CppObjectLease(pointer):null; }
    internal static Il2CppObject Owned(IntPtr pointer)=>new(pointer,true);
    public Il2CppClass Class { get { Il2CppApi.AssertMainThread(); Il2CppApi.Check(!IsNull, "对象尚不存在。"); return new Il2CppClass(Il2CppApi.Native.il2cpp_object_get_class(Pointer)); } }
    public void RequireClass(string fullName) { Il2CppApi.Check(!IsNull, "对象尚不存在：" + fullName); Il2CppApi.Check(Class.FullName == fullName, "对象类型不匹配：" + fullName); }
    private byte[] Read(string name, Func<IntPtr, bool> predicate, int size)
    {
        IntPtr f = Class.Field(name); IntPtr type = Il2CppApi.Native.il2cpp_field_get_type(f);
        Il2CppApi.Check(predicate(type) && Il2CppApi.ValueSize(type) == size, "字段类型/宽度不匹配：" + name);
        IntPtr p = Marshal.AllocHGlobal(size);
        try { Il2CppApi.Native.il2cpp_field_get_value(Pointer, f, p); var bytes = new byte[size]; Marshal.Copy(p, bytes, 0, size); return bytes; }
        finally { Marshal.FreeHGlobal(p); }
    }
    public Il2CppObject Object(string name)
    {
        IntPtr pointer=new(BitConverter.ToInt64(Read(name,Il2CppApi.IsReference,IntPtr.Size),0));
        var result=_lease==null?new Il2CppObject(pointer):Owned(pointer);GC.KeepAlive(this);return result;
    }
    public int Int(string name) => BitConverter.ToInt32(Read(name, Il2CppApi.IsIntStorage, 4), 0);
    public int IntValue(string name, string fullName) => BitConverter.ToInt32(Read(name, t => Il2CppApi.IsIntWrapper(t, fullName), 4), 0);
    public int? NullableInt(string name, string innerFullName)
    {
        bool Valid(IntPtr type)
        {
            if (Il2CppApi.Kind(type) != Il2CppKind.GenericInst) return false;
            var c = new Il2CppClass(Il2CppApi.Native.il2cpp_class_from_type(type));
            if (c.FullName != "System.Nullable`1" || !c.IsValueType || Il2CppApi.ValueSize(type) != 8) return false;
            IntPtr has = c.Field("hasValue"), value = c.Field("value");
            IntPtr inner = Il2CppApi.Native.il2cpp_field_get_type(value);
            return Il2CppApi.Kind(Il2CppApi.Native.il2cpp_field_get_type(has)) == Il2CppKind.Boolean &&
                Il2CppApi.Native.il2cpp_field_get_offset(has).ToUInt64() == (ulong)Il2CppApi.ObjectHeader &&
                Il2CppApi.Native.il2cpp_field_get_offset(value).ToUInt64() == (ulong)(Il2CppApi.ObjectHeader + 4) &&
                (innerFullName == "System.Int32" ? Il2CppApi.Kind(inner) == Il2CppKind.I4 : Il2CppApi.IsIntWrapper(inner, innerFullName));
        }
        var bytes = Read(name, Valid, 8); Il2CppApi.Check(bytes[0] <= 1, "Nullable has_value非法。");
        return bytes[0] == 0 ? null : BitConverter.ToInt32(bytes, 4);
    }
    /// <summary>Layout check for a bool? field: hasValue at byte 0, value at byte 1.</summary>
    private static bool IsNullableBoolLayout(IntPtr type)
    {
        if (Il2CppApi.Kind(type) != Il2CppKind.GenericInst) return false;
        var c = new Il2CppClass(Il2CppApi.Native.il2cpp_class_from_type(type));
        if (c.FullName != "System.Nullable`1" || !c.IsValueType || Il2CppApi.ValueSize(type) != 2) return false;
        IntPtr has = c.Field("hasValue"), value = c.Field("value");
        return Il2CppApi.Kind(Il2CppApi.Native.il2cpp_field_get_type(has)) == Il2CppKind.Boolean && Il2CppApi.Kind(Il2CppApi.Native.il2cpp_field_get_type(value)) == Il2CppKind.Boolean &&
            Il2CppApi.Native.il2cpp_field_get_offset(has).ToUInt64() == (ulong)Il2CppApi.ObjectHeader && Il2CppApi.Native.il2cpp_field_get_offset(value).ToUInt64() == (ulong)(Il2CppApi.ObjectHeader + 1);
    }
    public bool? NullableBool(string name)
    {
        var bytes = Read(name, IsNullableBoolLayout, 2); Il2CppApi.Check(bytes[0] <= 1 && bytes[1] <= 1, "Nullable 布尔值非法。");
        return bytes[0] == 0 ? null : bytes[1] != 0;
    }
    /// <summary>Writes a bool? field directly. Il2CppInterop's Nullable field wrapper cannot be trusted:
    /// il2cpp_value_box turns a Nullable into a bare Boolean (or null), so its getter misreads the bytes.</summary>
    public void SetNullableBool(string name, bool? value) =>
        Write(name, new byte[] { value.HasValue ? (byte)1 : (byte)0, value == true ? (byte)1 : (byte)0 }, IsNullableBoolLayout);
    public Il2CppObject ValueObject(string name, string fullName)
    {
        IntPtr field = Class.Field(name), type = Il2CppApi.Native.il2cpp_field_get_type(field);
        var declared = new Il2CppClass(Il2CppApi.Native.il2cpp_class_from_type(type));
        Il2CppApi.Check(declared.IsValueType && declared.FullName == fullName, "值字段类型不符：" + name);
        var result=Owned(Il2CppApi.Native.il2cpp_field_get_value_object(field,Pointer));GC.KeepAlive(this);return result;
    }
    public long Long(string name) => BitConverter.ToInt64(Read(name, t => Il2CppApi.Kind(t) == Il2CppKind.I8, 8), 0);
    public IntPtr PointerField(string name) => new(BitConverter.ToInt64(Read(name, t => Il2CppApi.Kind(t) is Il2CppKind.I or Il2CppKind.U or Il2CppKind.Ptr, 8), 0));
    public float Float(string name) => BitConverter.ToSingle(Read(name, t => Il2CppApi.Kind(t) == Il2CppKind.R4, 4), 0);
    public bool Bool(string name) { byte value = Read(name, t => Il2CppApi.Kind(t) == Il2CppKind.Boolean, 1)[0]; Il2CppApi.Check(value <= 1, "布尔字段非法。"); return value != 0; }
    public string Text(string name) => Object(name).AsString();
    private void Write(string name, byte[] value, Func<IntPtr, bool> predicate)
    {
        IntPtr f = Class.Field(name); IntPtr type = Il2CppApi.Native.il2cpp_field_get_type(f);
        Il2CppApi.Check(predicate(type) && Il2CppApi.ValueSize(type) == value.Length, "写入字段类型不匹配：" + name);
        IntPtr p = Marshal.AllocHGlobal(value.Length);
        try { Marshal.Copy(value, 0, p, value.Length); Il2CppApi.Native.il2cpp_field_set_value(Pointer, f, p); }
        finally { Marshal.FreeHGlobal(p); }
    }
    public void SetInt(string name, int value) => Write(name, BitConverter.GetBytes(value), Il2CppApi.IsInt32);
    public void SetFloat(string name, float value) { Il2CppApi.Check(float.IsFinite(value), "不接受非有限数值。"); Write(name, BitConverter.GetBytes(value), t => Il2CppApi.Kind(t) == Il2CppKind.R4); }
    public void SetBool(string name, bool value) => Write(name, new byte[] { value ? (byte)1 : (byte)0 }, t => Il2CppApi.Kind(t) == Il2CppKind.Boolean);
    public int AsInt() { RequireClass("System.Int32"); return Marshal.ReadInt32(Il2CppApi.Native.il2cpp_object_unbox(Pointer)); }
    public float AsFloat() { RequireClass("System.Single"); return BitConverter.Int32BitsToSingle(Marshal.ReadInt32(Il2CppApi.Native.il2cpp_object_unbox(Pointer))); }
    public bool AsBool() { RequireClass("System.Boolean"); byte b = Marshal.ReadByte(Il2CppApi.Native.il2cpp_object_unbox(Pointer)); Il2CppApi.Check(b <= 1, "返回布尔值非法。"); return b != 0; }
    public string AsString()
    {
        if (IsNull) return "";
        RequireClass("System.String"); int length = Il2CppApi.Native.il2cpp_string_length(Pointer);
        Il2CppApi.Check(length >= 0 && length <= 1048576, "字符串长度异常。");
        return Marshal.PtrToStringUni(Il2CppApi.Native.il2cpp_string_chars(Pointer), length) ?? "";
    }
    public IReadOnlyList<Il2CppObject> ListObjects(int max = 4096) => Il2CppCollections.ListObjects(this, max);
    public IReadOnlyDictionary<int, Il2CppObject> ListIntDictionary(int max = 4096) => Il2CppCollections.DictionaryObjects(this, max);
    public IReadOnlyDictionary<int, int> ListIntValues(int max = 4096) => Il2CppCollections.DictionaryInts(this, max);
    public IReadOnlyDictionary<int, float> ListFloatValues(int max = 4096) => Il2CppCollections.DictionaryFloats(this, max);
    public IReadOnlyDictionary<string, string> StringDictionary(int max = 32) => Il2CppCollections.DictionaryStrings(this, max);
}

public sealed class Il2CppArg
{
    internal byte[]? Data { get; }
    internal Il2CppObject ReferenceValue { get; }
    internal Il2CppKind Kind { get; }
    internal bool IsReference { get; }
    internal bool IsZeroStruct { get; }
    internal bool IsIntStruct { get; }
    internal bool IsRawStruct { get; }
    internal string? TypeName { get; }
    internal string? InnerTypeName { get; }
    private Il2CppArg(Il2CppKind kind, byte[]? data = null, Il2CppObject reference = default, bool isReference = false, bool zeroStruct = false, string? typeName = null, bool intStruct = false, bool rawStruct = false, string? innerTypeName = null)
    { Kind = kind; Data = data; ReferenceValue = reference; IsReference = isReference; IsZeroStruct = zeroStruct; TypeName = typeName; IsIntStruct = intStruct; IsRawStruct = rawStruct; InnerTypeName = innerTypeName; }
    public static Il2CppArg Int(int value) => new(Il2CppKind.I4, BitConverter.GetBytes(value));
    public static Il2CppArg Long(long value) => new(Il2CppKind.I8, BitConverter.GetBytes(value));
    public static Il2CppArg Float(float value) { Il2CppApi.Check(float.IsFinite(value), "不接受非有限数值。"); return new(Il2CppKind.R4, BitConverter.GetBytes(value)); }
    public static Il2CppArg Bool(bool value) => new(Il2CppKind.Boolean, new byte[] { value ? (byte)1 : (byte)0 });
    public static Il2CppArg Enum(int value, string? fullName = null) => new(Il2CppKind.ValueType, BitConverter.GetBytes(value), typeName: fullName);
    public static Il2CppArg IntStruct(int value, string fullName) => new(Il2CppKind.ValueType, BitConverter.GetBytes(value), typeName: fullName, intStruct: true);
    public static Il2CppArg Struct(byte[] value, string fullName) { Il2CppApi.Check(value != null && value.Length is > 0 and <= 256, "结构参数大小异常。"); return new(Il2CppKind.ValueType, (byte[])value.Clone(), typeName: fullName, rawStruct: true); }
    public static Il2CppArg Reference(Il2CppObject value) => new(Il2CppKind.Object, reference: value, isReference: true);
    public static Il2CppArg Null() => Reference(default);
    public static Il2CppArg ZeroStruct(string fullName) => new(Il2CppKind.ValueType, zeroStruct: true, typeName: fullName);
    public static Il2CppArg ZeroNullable(string innerFullName) => new(Il2CppKind.GenericInst, zeroStruct: true, typeName: "System.Nullable`1", innerTypeName: innerFullName);
}

public sealed class Il2CppMethod
{
    public IntPtr Pointer { get; }
    private readonly Il2CppKind _returnKind;
    private readonly Il2CppKind[] _parameters;
    internal Il2CppMethod(IntPtr pointer, Il2CppKind returnKind, Il2CppKind[] parameters) { Pointer = pointer; _returnKind = returnKind; _parameters = (Il2CppKind[])parameters.Clone(); }
    public Il2CppObject Invoke(Il2CppObject target, params Il2CppArg[] args)
    {
        Il2CppApi.AssertMainThread();
        Il2CppApi.Check(args.Length == _parameters.Length && Il2CppApi.Native.il2cpp_method_get_param_count(Pointer) == args.Length && Il2CppApi.Kind(Il2CppApi.Native.il2cpp_method_get_return_type(Pointer)) == _returnKind, "方法签名变化，未调用。");
        bool isStatic = (Il2CppApi.Native.il2cpp_method_get_flags(Pointer, out _) & 0x10) != 0;
        Il2CppApi.Check(isStatic == target.IsNull, "方法静态性与调用对象不匹配。");
        if (!isStatic) Il2CppApi.Check(Il2CppApi.Native.il2cpp_class_is_assignable_from(Il2CppApi.Native.il2cpp_method_get_declaring_type(Pointer), target.Class.Pointer), "方法不属于当前对象。");
        var allocations = new List<IntPtr>();
        try
        {
            IntPtr array = args.Length == 0 ? IntPtr.Zero : Marshal.AllocHGlobal(args.Length * IntPtr.Size);
            if (array != IntPtr.Zero) allocations.Add(array);
            for (int i = 0; i < args.Length; i++)
            {
                IntPtr type = Il2CppApi.Native.il2cpp_method_get_param(Pointer, (uint)i); Il2CppKind kind = Il2CppApi.Kind(type);
                Il2CppApi.Check(kind == _parameters[i], "方法参数签名变化，未调用。");
                var arg = args[i]; IntPtr value;
                if (arg.IsReference)
                {
                    Il2CppApi.Check(Il2CppApi.IsReference(type), "引用参数不能用于值类型。");
                    if (!arg.ReferenceValue.IsNull) Il2CppApi.Check(Il2CppApi.Native.il2cpp_class_is_assignable_from(Il2CppApi.Native.il2cpp_class_from_type(type), arg.ReferenceValue.Class.Pointer), "引用参数对象类型不符。");
                    value = arg.ReferenceValue.Pointer;
                }
                else
                {
                    byte[] bytes;
                    if (arg.IsZeroStruct)
                    {
                        var klass = new Il2CppClass(Il2CppApi.Native.il2cpp_class_from_type(type));
                        int size = Il2CppApi.ValueSize(type);
                        Il2CppApi.Check(klass.IsValueType && klass.FullName == arg.TypeName && size is > 0 and <= 256, "零值结构参数类型/大小不符。");
                        if(arg.InnerTypeName!=null)
                        {
                            Il2CppApi.Check(kind==Il2CppKind.GenericInst&&Il2CppApi.Kind(Il2CppApi.Native.il2cpp_field_get_type(klass.Field("hasValue")))==Il2CppKind.Boolean&&new Il2CppClass(Il2CppApi.Native.il2cpp_class_from_type(Il2CppApi.Native.il2cpp_field_get_type(klass.Field("value")))).FullName==arg.InnerTypeName,"Nullable 参数内层类型不符。");
                        }
                        bytes = new byte[size];
                    }
                    else
                    {
                        Il2CppApi.Check(arg.Kind == kind && arg.Data != null && arg.Data.Length == Il2CppApi.ValueSize(type), "值参数类型或宽度不符。");
                        if (arg.Kind == Il2CppKind.ValueType)
                        {
                            var klass = new Il2CppClass(Il2CppApi.Native.il2cpp_class_from_type(type));
                            Il2CppApi.Check(arg.IsRawStruct ? klass.IsValueType && klass.FullName == arg.TypeName && !Il2CppApi.Native.il2cpp_class_has_references(klass.Pointer) : arg.IsIntStruct ? Il2CppApi.IsIntWrapper(type, arg.TypeName) : Il2CppApi.Native.il2cpp_class_is_enum(klass.Pointer) && Il2CppApi.IsInt32(type) && (arg.TypeName == null || klass.FullName == arg.TypeName), "枚举或结构参数类型不符。");
                        }
                        bytes = arg.Data!;
                    }
                    value = Marshal.AllocHGlobal(bytes.Length); allocations.Add(value); Marshal.Copy(bytes, 0, value, bytes.Length);
                }
                Marshal.WriteIntPtr(array, i * IntPtr.Size, value);
            }
            IntPtr thisPtr = target.IsNull ? IntPtr.Zero : target.Class.IsValueType ? Il2CppApi.Native.il2cpp_object_unbox(target.Pointer) : target.Pointer;
            IntPtr result = Il2CppApi.Native.il2cpp_runtime_invoke(Pointer, thisPtr, array, out IntPtr exception);
            // CoreCLR locals are not IL2CPP roots. Keep argument leases alive across native allocation.
            GC.KeepAlive(target);GC.KeepAlive(args);
            if (exception != IntPtr.Zero)
            {
                var exceptionRoot=Il2CppObject.Owned(exception);
                var message = new byte[4096];
                Il2CppApi.Native.il2cpp_format_exception(exceptionRoot.Pointer, message, message.Length);
                int end = Array.IndexOf(message, (byte)0); if (end < 0) end = message.Length;
                GC.KeepAlive(exceptionRoot);
                throw new Il2CppInvocationException("游戏方法抛出异常；不要自动重试：" + Encoding.UTF8.GetString(message, 0, end));
            }
            return Il2CppObject.Owned(result);
        }
        finally { foreach (IntPtr p in allocations) Marshal.FreeHGlobal(p); }
    }
}

public static class Il2CppCollections
{
    public static IReadOnlyDictionary<string, string> DictionaryStrings(Il2CppObject dictionary, int max = 32)
    {
        dictionary.RequireClass("System.Collections.Generic.Dictionary`2");
        int count = dictionary.Int("_count"), free = dictionary.Int("_freeCount"), version = dictionary.Int("_version");
        Il2CppApi.Check(max is > 0 and <= 128 && free >= 0 && count >= free && count <= max, "字符串字典长度异常。");
        var result = new Dictionary<string, string>(StringComparer.Ordinal); var array = dictionary.Object("_entries");
        if (array.IsNull) { Il2CppApi.Check(count == 0, "字符串字典缺少数组。"); return result; }
        int stride = Il2CppApi.Native.il2cpp_array_element_size(array.Class.Pointer);
        var element = new Il2CppClass(Il2CppApi.Native.il2cpp_class_get_element_class(array.Class.Pointer));
        int Offset(string name, Il2CppKind kind, int width)
        {
            IntPtr f = element.Field(name); int o = checked((int)Il2CppApi.Native.il2cpp_field_get_offset(f).ToUInt64()) - Il2CppApi.ObjectHeader;
            Il2CppApi.Check(Il2CppApi.Kind(Il2CppApi.Native.il2cpp_field_get_type(f)) == kind && o >= 0 && o <= stride - width, "字符串字典布局不符。"); return o;
        }
        Il2CppApi.Check(stride is > 0 and <= 128 && count <= Il2CppApi.Native.il2cpp_array_length(array.Pointer) && Il2CppApi.Native.il2cpp_array_length(array.Pointer) <= max * 4, "字符串字典数组异常。");
        int hash = Offset("hashCode", Il2CppKind.I4, 4), key = Offset("key", Il2CppKind.String, IntPtr.Size), value = Offset("value", Il2CppKind.String, IntPtr.Size);
        for (int i = 0; i < count; i++)
        {
            IntPtr entry = IntPtr.Add(array.Pointer, checked(Il2CppApi.ArrayHeader + i * stride));
            if (Marshal.ReadInt32(entry, hash) < 0) continue;
            Il2CppObject Wrap(IntPtr pointer)=>array.OwnsHandle?Il2CppObject.Owned(pointer):new Il2CppObject(pointer);
            result.Add(Wrap(Marshal.ReadIntPtr(entry,key)).AsString(),Wrap(Marshal.ReadIntPtr(entry,value)).AsString());
        }
        Il2CppApi.Check(result.Count == count - free && dictionary.Int("_count") == count && dictionary.Int("_version") == version && dictionary.Object("_entries").Pointer == array.Pointer, "字符串字典在读取中变化。");
        return result;
    }
    private static (Il2CppObject Array, int Count, int Version) List(Il2CppObject list, int max)
    {
        Il2CppApi.AssertMainThread(); Il2CppApi.Check(max is > 0 and <= 20000, "集合上限不合法。");
        bool found = false;
        for (var c = list.Class; c != null; c = c.Parent) if (c.FullName == "System.Collections.Generic.List`1") { found = true; break; }
        Il2CppApi.Check(found, "对象并非已支持的 List<T> 或其派生类。");
        int count = list.Int("_size"), version = list.Int("_version"); var array = list.Object("_items");
        Il2CppApi.Check(count >= 0 && count <= max && !array.IsNull && Il2CppApi.Native.il2cpp_array_length(array.Pointer) >= count && Il2CppApi.Native.il2cpp_array_length(array.Pointer) <= Math.Max(max * 2, 4), "List 长度或容量异常。");
        return (array, count, version);
    }
    public static IReadOnlyList<Il2CppObject> ListObjects(Il2CppObject list, int max = 4096)
    {
        var snapshot = List(list, max); var arrayClass = snapshot.Array.Class;
        var element = new Il2CppClass(Il2CppApi.Native.il2cpp_class_get_element_class(arrayClass.Pointer));
        Il2CppApi.Check(!element.IsValueType && Il2CppApi.Native.il2cpp_array_element_size(arrayClass.Pointer) == IntPtr.Size, "List 元素不是引用类型。");
        var items = new List<Il2CppObject>(snapshot.Count);
        for (int i = 0; i < snapshot.Count; i++)
        {
            IntPtr pointer=Marshal.ReadIntPtr(snapshot.Array.Pointer,Il2CppApi.ArrayHeader+i*IntPtr.Size);
            items.Add(snapshot.Array.OwnsHandle?Il2CppObject.Owned(pointer):new Il2CppObject(pointer));
        }
        Il2CppApi.Check(list.Int("_size") == snapshot.Count && list.Int("_version") == snapshot.Version && list.Object("_items").Pointer == snapshot.Array.Pointer, "List 在读取中变化，请刷新。");
        return items;
    }
    private static Dictionary<int, T> Dictionary<T>(Il2CppObject dictionary, int max, Func<IntPtr, bool> valueType, int valueWidth, Func<IntPtr, T> read)
    {
        Il2CppApi.AssertMainThread(); var result = new Dictionary<int, T>();
        if (dictionary.IsNull) return result;
        dictionary.RequireClass("System.Collections.Generic.Dictionary`2");
        int count = dictionary.Int("_count"), free = dictionary.Int("_freeCount"), version = dictionary.Int("_version");
        Il2CppApi.Check(max is > 0 and <= 20000 && free >= 0 && count >= free && count <= max, "字典长度异常。");
        var array = dictionary.Object("_entries");
        if (array.IsNull) { Il2CppApi.Check(count == 0, "字典缺少条目数组。"); return result; }
        int capacity = checked((int)Il2CppApi.Native.il2cpp_array_length(array.Pointer));
        int stride = Il2CppApi.Native.il2cpp_array_element_size(array.Class.Pointer);
        Il2CppApi.Check(capacity >= count && capacity <= max * 4 && stride is > 0 and <= 256, "字典条目数组布局异常。");
        var element = new Il2CppClass(Il2CppApi.Native.il2cpp_class_get_element_class(array.Class.Pointer));
        Il2CppApi.Check(element.IsValueType, "字典条目不是值类型。");
        int Offset(string name, Func<IntPtr, bool> allowed, int width)
        {
            IntPtr field = element.Field(name); IntPtr type = Il2CppApi.Native.il2cpp_field_get_type(field);
            int offset = checked((int)Il2CppApi.Native.il2cpp_field_get_offset(field).ToUInt64()) - Il2CppApi.ObjectHeader;
            Il2CppApi.Check(allowed(type) && Il2CppApi.ValueSize(type) == width && offset >= 0 && offset <= stride - width, "字典字段布局不符：" + name);
            return offset;
        }
        int hash = Offset("hashCode", Il2CppApi.IsInt32, 4);
        int key = Offset("key", Il2CppApi.IsIntStorage, 4);
        int value = Offset("value", valueType, valueWidth);
        for (int i = 0; i < count; i++)
        {
            IntPtr entry = IntPtr.Add(array.Pointer, checked(Il2CppApi.ArrayHeader + i * stride));
            if (Marshal.ReadInt32(entry, hash) < 0) continue;
            int id = Marshal.ReadInt32(entry, key);
            Il2CppApi.Check(!result.ContainsKey(id), "字典键重复。");
            result.Add(id, read(IntPtr.Add(entry, value)));
        }
        Il2CppApi.Check(result.Count == count - free && dictionary.Int("_count") == count && dictionary.Int("_freeCount") == free && dictionary.Int("_version") == version && dictionary.Object("_entries").Pointer == array.Pointer, "字典读取期间变化或活条目数不符。");
        return result;
    }
    public static IReadOnlyDictionary<int, Il2CppObject> DictionaryObjects(Il2CppObject dictionary, int max = 4096) => Dictionary(dictionary, max, Il2CppApi.IsReference, IntPtr.Size, p => dictionary.OwnsHandle?Il2CppObject.Owned(Marshal.ReadIntPtr(p)):new Il2CppObject(Marshal.ReadIntPtr(p)));
    public static IReadOnlyDictionary<int, int> DictionaryInts(Il2CppObject dictionary, int max = 4096) => Dictionary(dictionary, max, Il2CppApi.IsInt32, 4, Marshal.ReadInt32);
    public static IReadOnlyDictionary<int, float> DictionaryFloats(Il2CppObject dictionary, int max = 4096) => Dictionary(dictionary, max, t => Il2CppApi.Kind(t) == Il2CppKind.R4, 4, p => BitConverter.Int32BitsToSingle(Marshal.ReadInt32(p)));
}
