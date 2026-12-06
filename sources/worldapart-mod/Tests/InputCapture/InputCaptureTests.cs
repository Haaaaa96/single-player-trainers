using Il2CppGame.InputHandler;
using UnityEngine.EventSystems;
using WorldApartMod;

static class TestRun
{
    private static int _passed;
    static void Main()
    {
        Run("normal acquire/release and repeat", () => {
            var (capture,group,system)=Setup();
            var disabled=new EventSystem { enabled=false }; UnityEngine.Object.All.Add(disabled);
            capture.Acquire(); Check(capture.IsAcquired && !system.enabled && !disabled.enabled && group._layers.Count==1);
            Check(capture.Validate()); Check(capture.Release()); Check(system.enabled && !disabled.enabled && group._layers.Count==0);
            Check(capture.Release()); capture.Acquire(); Check(capture.Release()); Check(group.PushCalls==2 && group.PopCalls==2);
        });
        Run("double acquire does not stack", () => {
            var(c,g,s)=Setup(); c.Acquire(); Throws(c.Acquire); Check(g.PushCalls==1 && g._layers.Count==1); Check(c.Release());
        });
        Run("group changes remove only old own layer", () => {
            var(c,g,s)=Setup(); c.Acquire(); var next=new InputLayerGroup(); var foreign=next.Push(Il2CppLubanDatas.KeybindingSet.Other,"game",0);
            Il2CppGame.InputManager.Groups=new() { next }; Check(!c.Validate() && !c.IsAcquired && s.enabled);
            Check(g._layers.Count==0 && next._layers.Single()==foreign && next.PopCalls==0);
        });
        Run("foreign layer on same group is preserved", () => {
            var(c,g,s)=Setup(); c.Acquire(); var foreign=g.Push(Il2CppLubanDatas.KeybindingSet.Other,"game",0);
            Check(!c.Validate()); Check(g._layers.Count==1 && g._layers[0]==foreign && s.enabled);
        });
        Run("new EventSystem closes safely", () => {
            var(c,g,s)=Setup(); c.Acquire(); var added=new EventSystem(); UnityEngine.Object.All.Add(added);
            Check(!c.Validate() && s.enabled && added.enabled && g._layers.Count==0);
        });
        Run("destroyed recorded EventSystem not restored", () => {
            var(c,g,s)=Setup(); c.Acquire(); s.Destroyed=true;
            Check(!c.Validate() && g._layers.Count==0 && s.EnableWrites==1); Check(c.Release());
        });
        Run("game-cleared own layer does not pop a replacement", () => {
            var(c,g,s)=Setup(); c.Acquire(); g._layers.Clear(); var foreign=g.Push(Il2CppLubanDatas.KeybindingSet.Other,"game",0);
            Check(c.Release() && g.PopCalls==0 && g._layers.Single()==foreign && s.enabled);
        });
        Run("throwing Push is not retried or guessed", () => {
            var(c,g,s)=Setup(); g.ThrowPushAfterAdd=true; Throws(c.Acquire); Throws(c.Acquire);
            Check(g.PushCalls==1 && g.PopCalls==0 && g._layers.Count==1 && s.enabled);
        });
        Run("throwing Pop is issued at most once", () => {
            var(c,g,s)=Setup(); c.Acquire(); g.ThrowPopBeforeRemove=true;
            Check(!c.Release() && s.enabled); Check(!c.Release()); Throws(c.Acquire);
            Check(g.PushCalls==1 && g.PopCalls==1 && g._layers.Count==1);
        });
        Run("canonical manager changes close safely", () => {
            var(c,g,s)=Setup(); c.Acquire(); Il2CppApi.ManagerPointer=new IntPtr(200);
            Check(!c.Validate() && g._layers.Count==0 && s.enabled);
        });
        Run("disable failure restores tracked EventSystems", () => {
            var(c,g,s)=Setup(); var failed=new EventSystem { ThrowDisable=true }; UnityEngine.Object.All.Add(failed);
            Throws(c.Acquire); Check(s.enabled && failed.enabled && g._layers.Count==0);
            failed.ThrowDisable=false; c.Acquire(); Check(c.Release());
        });
        Run("override not armed refuses to open and removes own layer", () => {
            var(c,g,s)=Setup(); Il2CppObject.CorruptNextWrite=true; Throws(c.Acquire);
            Check(!c.IsAcquired && g._layers.Count==0 && g.PopCalls==1 && s.enabled);
            c.Acquire(); Check(c.Validate() && c.Release());
        });
        Run("override cleared by game closes safely", () => {
            var(c,g,s)=Setup(); c.Acquire(); Il2CppObject.Store[(g._layers[0].Pointer,"BlockOtherOverride")]=null;
            Check(!c.Validate() && g._layers.Count==0 && s.enabled);
        });
        Run("off-main-thread Release retains ownership", () => {
            var(c,g,s)=Setup(); c.Acquire(); Il2CppApi.MainThread=false;
            Check(!c.Release() && c.IsAcquired && !s.enabled && g.PopCalls==0);
            Il2CppApi.MainThread=true; Check(c.Release());
        });
        Console.WriteLine($"Passed {_passed} InputCapture lifecycle cases using linked production source; fake game boundaries only.");
    }
    static (InputCapture,InputLayerGroup,EventSystem) Setup()
    {
        Il2CppApi.ManagerPointer=new IntPtr(100); Il2CppApi.MainThread=true; Il2CppObject.Store.Clear(); Il2CppObject.CorruptNextWrite=false;
        UnityEngine.Object.All.Clear(); var system=new EventSystem(); UnityEngine.Object.All.Add(system);
        var group=new InputLayerGroup(); Il2CppGame.InputManager.Groups=new() { group };
        return(new InputCapture(),group,system);
    }
    static void Check(bool good) { if(!good) throw new Exception("Assertion failed"); }
    static void Throws(Action action) { try { action(); } catch(InvalidOperationException) { return; } throw new Exception("Expected rejection"); }
    static void Run(string name,Action test) { test(); _passed++; Console.WriteLine("PASS "+name); }
}

namespace Il2CppSystem
{
    public class Object
    {
        static long next=1000; public IntPtr Pointer {get;}=new IntPtr(++next);
        public T Cast<T>() where T:class => (this as T)!;
        public T? TryCast<T>() where T:class => this as T;
    }
    public readonly struct Nullable<T> where T:struct { public bool HasValue {get;} public T Value {get;} public Nullable(T value){HasValue=true;Value=value;} }
    public interface IDisposable { void Dispose(); }
}
namespace Il2CppSystem.Collections { public interface IEnumerator { bool MoveNext(); } }
namespace UnityEngine
{
    public class Object:Il2CppSystem.Object
    {
        public static List<Object> All=new(); public bool Destroyed;
        public static T[] FindObjectsOfType<T>() where T:Object=>All.OfType<T>().Where(x=>!x.Destroyed).ToArray();
        public int GetInstanceID()=>Pointer.ToInt32();
        public static bool operator==(Object? a,Object? b)
        {
            bool an=ReferenceEquals(a,null)||a.Destroyed,bn=ReferenceEquals(b,null)||b.Destroyed;
            return an||bn?an&&bn:ReferenceEquals(a,b);
        }
        public static bool operator!=(Object? a,Object? b)=>!(a==b);
        public override bool Equals(object? value)=>ReferenceEquals(this,value);
        public override int GetHashCode()=>Pointer.GetHashCode();
    }
}
namespace UnityEngine.EventSystems
{
    public class EventSystem:UnityEngine.Object
    {
        bool value=true; public bool ThrowDisable; public int EnableWrites;
        public bool enabled {get=>value; set { if(!value&&ThrowDisable)throw new InvalidOperationException("disable rejected"); this.value=value;EnableWrites++; } }
    }
}
namespace Il2CppLubanDatas { public enum KeybindingSet { BlockAll=17,Other=20 } }
namespace Il2CppGame.InputHandler
{
    public class InputActionsLayer:Il2CppSystem.Object { public Il2CppLubanDatas.KeybindingSet BindingSet; public Il2CppSystem.Nullable<bool> BlockOtherOverride; }
    public class InputLayerGroup:Il2CppSystem.Object
    {
        public List<InputActionsLayer> _layers=new(); public int PushCalls,PopCalls; public bool ThrowPushAfterAdd,ThrowPopBeforeRemove;
        public InputActionsLayer Push(Il2CppLubanDatas.KeybindingSet set,string owner,int line)
        { PushCalls++;var layer=new InputActionsLayer {BindingSet=set};_layers.Add(layer);if(ThrowPushAfterAdd)throw new InvalidOperationException("push unknown");return layer; }
        public bool Pop(InputActionsLayer layer,string owner,int line)
        { PopCalls++;if(ThrowPopBeforeRemove)throw new InvalidOperationException("pop unknown");return _layers.Remove(layer); }
    }
}
namespace Il2CppGame
{
    public class InputManager
    {
        public IntPtr Pointer {get;} public static List<InputLayerGroup> Groups=new();
        public InputManager(IntPtr pointer){Pointer=pointer;}
        public GroupEnumerable EnumerateGroupsTopToBottom()=>new();
    }
    public class GroupEnumerable { public GroupIterator GetEnumerator()=>new(); }
    public class GroupIterator:Il2CppSystem.Object,Il2CppSystem.Collections.IEnumerator,Il2CppSystem.IDisposable
    {
        int index=-1;public Il2CppSystem.Object Current=>InputManager.Groups[index];
        public bool MoveNext()=>++index<InputManager.Groups.Count;public void Dispose(){}
    }
}
namespace WorldApartMod
{
    public static class Il2CppApi
    {
        public static bool MainThread=true;public static IntPtr ManagerPointer=new(100);
        public static void AssertMainThread(){if(!MainThread)throw new InvalidOperationException("wrong thread");}
        public static FakeClass FindClass(string ns,string name)=>new(ns+"."+name);
    }
    public class FakeClass
    {
        public string FullName {get;} public FakeClass(string full){FullName=full;}
        public FakeObject StaticObject(string name)=>new("Game.A1Main",new IntPtr(10));
    }
    /// <summary>Raw field access stand-in: bool? values stored per object pointer.</summary>
    public readonly struct Il2CppObject
    {
        public static Dictionary<(IntPtr,string),bool?> Store=new(); public static bool CorruptNextWrite;
        readonly IntPtr pointer; public Il2CppObject(IntPtr p){pointer=p;}
        public bool? NullableBool(string name)=>Store.TryGetValue((pointer,name),out var v)?v:null;
        public void SetNullableBool(string name,bool? value){Store[(pointer,name)]=CorruptNextWrite?false:value;CorruptNextWrite=false;}
    }
    public class FakeObject
    {
        public IntPtr Pointer {get;}public FakeClass Class {get;} public bool IsNull=>Pointer==IntPtr.Zero;
        public FakeObject(string type,IntPtr pointer){Class=new(type);Pointer=pointer;}
        public void RequireClass(string type){if(type!=Class.FullName)throw new InvalidOperationException();}
        public IntPtr PointerField(string name)=>new IntPtr(42);
        public bool Bool(string name)=>name=="<IsInitialized>k__BackingField";
        public FakeObject Object(string name)=>new("List",new IntPtr(50));
        public List<FakeObject> ListObjects(int max)=>new(){new("Game.InputManager",Il2CppApi.ManagerPointer)};
    }
}
