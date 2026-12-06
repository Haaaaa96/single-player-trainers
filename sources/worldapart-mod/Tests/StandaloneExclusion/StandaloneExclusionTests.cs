using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using WorldApartMod;

static class ExclusionTests
{
    static int passed;
    static readonly WindowsExclusionPlatform Windows = new();
    static int Main(string[] args)
    {
        if(args.Length>0) return Child(args);
        string fixtures=Path.GetFullPath(".tmp/standalone-exclusion-tests/fixtures-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(fixtures);
        Run("lifetime ownership is retained across repeated acquisition and assertions",()=>{
            var p=new FakePlatform();var guard=new StandaloneExclusion(p);
            Check(guard.TryAcquireLifetime()&&guard.CanWrite);guard.AssertHeld();Check(guard.TryAcquireLifetime());
            Check(p.Acquired.Count==2&&p.Leases.All(l=>!l.Disposed));
        });
        Run("busy host lifetime lock rolls back only our startup claim",()=>{
            var p=new FakePlatform{FailLockAt=2};var g=new StandaloneExclusion(p);
            Check(!g.TryAcquireLifetime()&&!g.CanWrite&&p.Leases.Single().Disposed);
            Check(!g.TryAcquireLifetime()&&p.Acquired.Count==2);Throws(g.AssertHeld);
        });
        Run("current epoch or endpoint prevents claim without modification",()=>{
            var p=new FakePlatform{HistoryError=true};var g=new StandaloneExclusion(p);
            Check(!g.TryAcquireLifetime()&&p.HistoryChecks==1&&p.Leases.All(l=>l.Disposed));
        });
        Run("frida residue refuses and never unloads or connects",()=>{
            var p=new FakePlatform{Frida=true};var g=new StandaloneExclusion(p);
            Check(!g.TryAcquireLifetime()&&p.Leases.All(l=>l.Disposed));
        });
        Run("identity change after claim stops writes but retains both locks",()=>{
            var p=new FakePlatform();var g=new StandaloneExclusion(p);Check(g.TryAcquireLifetime());
            p.CurrentIdentity=new(456,9999999999999);Throws(g.AssertHeld);
            Check(!g.CanWrite&&p.Leases.All(l=>!l.Disposed));
        });
        Run("wrong native thread is refused without releasing ownership",()=>{
            var p=new FakePlatform();var g=new StandaloneExclusion(p);Check(g.TryAcquireLifetime());p.ThreadId++;
            Throws(g.AssertHeld);Check(p.Leases.All(l=>!l.Disposed));
        });
        Run("new residue after claim is sticky read-only with locks retained",()=>{
            var p=new FakePlatform();var g=new StandaloneExclusion(p);Check(g.TryAcquireLifetime());p.Frida=true;
            Throws(g.AssertHeld);p.Frida=false;Check(!g.TryAcquireLifetime()&&p.Leases.All(l=>!l.Disposed));
        });
        Run("existing MSIX safety root adds both matching lock names",()=>{
            var p=new FakePlatform();p.Roots=new[]{@"C:\Users\Player\AppData\Local\WorldApartTrainer\logs",@"C:\Users\Player\AppData\Local\Packages\SamplePackage\LocalCache\Local\WorldApartTrainer\logs"};
            var g=new StandaloneExclusion(p);Check(g.TryAcquireLifetime());Check(p.Acquired.Count==4&&p.HistoryChecks==2);g.AssertHeld();
        });
        Run("a new container root after claim invalidates coverage",()=>{
            var p=new FakePlatform();var g=new StandaloneExclusion(p);Check(g.TryAcquireLifetime());p.Roots=p.Roots.Append(@"C:\new\logs").ToArray();
            Throws(g.AssertHeld);Check(p.Leases.All(l=>!l.Disposed));
        });
        Run("uncertain path resolution fails closed",()=>{
            var p=new FakePlatform{ResolveError=true};var g=new StandaloneExclusion(p);Check(!g.TryAcquireLifetime()&&p.Acquired.Count==0);
        });
        Run("unsupported Unicode never hashes using an incompatible lowercase",()=>{
            Throws(()=>StandaloneExclusion.MutexName(@"C:\Users\Straße\logs"));
            Throws(()=>StandaloneExclusion.MutexName(@"C:\Users\Σς\logs"));
        });
        Run("real Win32 canonical path and UTF8 hash match Python",()=>{
            foreach(string suffix in new[]{"ASCII-ABC", "中文-目录", "ひらがな-カタカナ", "한글"})
            {
                string folder=Path.Combine(fixtures,suffix);Directory.CreateDirectory(folder);
                foreach(string leaf in new[]{"new-endpoint.json","new-endpoint.host-lock"})
                {
                    string path=Path.Combine(folder,leaf);string resolved=Windows.ResolvePath(path);
                    string[] expected=Python("from pathlib import Path;import hashlib,sys;v=str(Path(sys.argv[1]).resolve());print(v);print('Local\\\\WorldApartTrainer-NativeHost-'+hashlib.sha256(v.casefold().encode('utf-8')).hexdigest())",path).TrimEnd().Split('\n').Select(x=>x.TrimEnd('\r')).ToArray();
                    Check(resolved==expected[0]&&StandaloneExclusion.MutexName(resolved)==expected[1]);
                }
            }
        });
        Run("raw FILETIME matches Python GetProcessTimes for this dedicated test process",()=>{
            string actual=Python("import ctypes,sys;from ctypes import wintypes as W;k=ctypes.WinDLL('kernel32',use_last_error=True);k.OpenProcess.restype=W.HANDLE;k.OpenProcess.argtypes=[W.DWORD,W.BOOL,W.DWORD];h=k.OpenProcess(0x1000,False,int(sys.argv[1]));a,b,c,d=(W.FILETIME() for _ in range(4));k.GetProcessTimes.argtypes=[W.HANDLE,ctypes.c_void_p,ctypes.c_void_p,ctypes.c_void_p,ctypes.c_void_p];assert k.GetProcessTimes(h,ctypes.byref(a),ctypes.byref(b),ctypes.byref(c),ctypes.byref(d));print((a.dwHighDateTime<<32)|a.dwLowDateTime)",Environment.ProcessId.ToString()).Trim();
            Check(actual==Windows.Identity.Created.ToString());
        });
        Run("existing trainer container paths resolve exactly like Python without reading record contents",()=>{
            var roots=Windows.SafetyRoots();Check(roots.Length>=1&&roots.Length<=256);
            foreach(string root in roots)
            {
                string directory=Path.Combine(root,"native-hosts");
                if(!Directory.Exists(directory))continue;
                foreach(string path in Directory.EnumerateFiles(directory,"*.json").Take(2))
                {
                    string expected=Python("from pathlib import Path;import sys;print(Path(sys.argv[1]).resolve())",path).TrimEnd();
                    Check(Windows.ResolvePath(path)==expected);
                }
            }
        });
        Run("real history parser rejects only matching game identity and malformed legacy",()=>{
            string dir=Path.Combine(fixtures,"history");Directory.CreateDirectory(dir);
            string endpoint=Path.Combine(dir,"endpoint.json"),epoch=Path.Combine(dir,"epoch.json"),legacy=Path.Combine(dir,"legacy.json");var id=new ExclusionIdentity(123,456);
            Windows.CheckHistory(endpoint,epoch,legacy,id);
            File.WriteAllText(legacy,"{\"version\":1,\"processes\":{\"123:455\":{}}}");Windows.CheckHistory(endpoint,epoch,legacy,id);
            File.WriteAllText(legacy,"{\"version\":1,\"processes\":{\"123:456\":{}}}");Throws(()=>Windows.CheckHistory(endpoint,epoch,legacy,id));
            File.WriteAllText(legacy,"bad json");ThrowsAny(()=>Windows.CheckHistory(endpoint,epoch,legacy,id));
            File.WriteAllText(endpoint,"must not be parsed or changed");Throws(()=>Windows.CheckHistory(endpoint,epoch,legacy,id));Check(File.ReadAllText(endpoint)=="must not be parsed or changed");
        });
        Run("real second process cannot acquire a held synthetic mutex",()=>{
            string name=StandaloneExclusion.MutexName(Windows.ResolvePath(Path.Combine(fixtures,"competition.json")));
            using var held=Windows.AcquireMutex(name);using var child=StartSelf("try-busy",name);Check(child.WaitForExit(10000)&&child.ExitCode==0);
        });
        Run("real abandoned synthetic mutex fails closed",()=>{
            string name=StandaloneExclusion.MutexName(Windows.ResolvePath(Path.Combine(fixtures,"abandon.json")));
            string ready=Path.Combine(fixtures,"ready"),finish=Path.Combine(fixtures,"finish");
            using var child=StartSelf("abandon",name,ready,finish);
            var deadline=Stopwatch.StartNew();while(!File.Exists(ready)&&deadline.ElapsedMilliseconds<5000)Thread.Sleep(20);Check(File.Exists(ready));
            IntPtr witness=CreateMutexW(IntPtr.Zero,false,name);Check(witness!=IntPtr.Zero);
            try {File.WriteAllText(finish,"finish dedicated process");Check(child.WaitForExit(10000)&&child.ExitCode==0);Throws(()=>Windows.AcquireMutex(name));}
            finally {CloseHandle(witness);}
        });
        Run("real process-image scan is read-only on the dedicated test process",()=>Check(!Windows.HasFridaImage()));
        Console.WriteLine($"Passed {passed} coexistence cases. No game or existing broker was touched.");return 0;
    }
    static int Child(string[] args)
    {
        if(args[0]=="try-busy"){try{using var unexpected=Windows.AcquireMutex(args[1]);return 2;}catch(InvalidOperationException){return 0;}}
        if(args[0]=="abandon"){
            var intentionallyHeld=Windows.AcquireMutex(args[1]);File.WriteAllText(args[2],"ready");
            var watch=Stopwatch.StartNew();while(!File.Exists(args[3])&&watch.ElapsedMilliseconds<10000)Thread.Sleep(20);
            GC.KeepAlive(intentionallyHeld);Environment.Exit(0);
        }
        return 3;
    }
    static Process StartSelf(params string[] args)
    {
        var start=new ProcessStartInfo(Environment.ProcessPath!){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true};
        if(string.Equals(Path.GetFileNameWithoutExtension(Environment.ProcessPath),"dotnet",StringComparison.OrdinalIgnoreCase))
            start.ArgumentList.Add(Assembly.GetExecutingAssembly().Location);
        foreach(string arg in args)start.ArgumentList.Add(arg);
        return Process.Start(start)!;
    }
    static string Python(string script,string arg)
    {
        string executable=Environment.GetEnvironmentVariable("WORLDAPART_TEST_PYTHON")??@"C:\Program Files\Python314\python.exe";
        var start=new ProcessStartInfo(executable){UseShellExecute=false,CreateNoWindow=true,RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=System.Text.Encoding.UTF8};
        foreach(string part in new[]{"-B","-X","utf8","-c",script,arg})start.ArgumentList.Add(part);
        using var process=Process.Start(start)!;string output=process.StandardOutput.ReadToEnd(),error=process.StandardError.ReadToEnd();
        Check(process.WaitForExit(10000)&&process.ExitCode==0);if(error.Length!=0)throw new Exception(error);return output;
    }
    static void Check(bool value){if(!value)throw new Exception("assertion failed");}
    static void Throws(Action action){try{action();}catch(InvalidOperationException){return;}throw new Exception("expected fail-closed refusal");}
    static void ThrowsAny(Action action){try{action();}catch{return;}throw new Exception("expected rejection");}
    static void Run(string name,Action action){action();passed++;Console.WriteLine("PASS "+name);}
    [DllImport("kernel32.dll",CharSet=CharSet.Unicode,SetLastError=true)]static extern IntPtr CreateMutexW(IntPtr attributes,bool owner,string name);
    [DllImport("kernel32.dll")]static extern bool CloseHandle(IntPtr handle);
}
sealed class FakePlatform:IExclusionPlatform
{
    internal uint ThreadId=1;internal ExclusionIdentity CurrentIdentity=new(123,134351111111111111);
    internal string[] Roots={@"C:\Users\Player\AppData\Local\WorldApartTrainer\logs"};
    internal bool HistoryError,Frida,ResolveError;internal int FailLockAt,HistoryChecks;
    internal readonly List<string> Acquired=new();internal readonly List<FakeLease> Leases=new();
    public uint CurrentThreadId=>ThreadId;public ExclusionIdentity Identity=>CurrentIdentity;
    public string[] SafetyRoots()=>(string[])Roots.Clone();
    public string ResolvePath(string value){if(ResolveError)throw new IOException("path unknown");return value;}
    public IDisposable AcquireMutex(string name){Acquired.Add(name);if(Acquired.Count==FailLockAt)throw new InvalidOperationException("busy");var l=new FakeLease();Leases.Add(l);return l;}
    public void CheckHistory(string endpoint,string epoch,string legacy,ExclusionIdentity identity){HistoryChecks++;if(HistoryError)throw new InvalidOperationException("current history exists");}
    public bool HasFridaImage()=>Frida;
}
sealed class FakeLease:IDisposable{internal bool Disposed;public void Dispose()=>Disposed=true;}
namespace WorldApartMod { internal static class Il2CppApi { internal static void AssertMainThread(){} } }
