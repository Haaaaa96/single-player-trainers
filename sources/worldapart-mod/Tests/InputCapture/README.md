# InputCapture 生命周期验证

项目直接编译 `../../UI/InputCapture.cs` 生产代码，测试替身仅提供 Unity、IL2CPP 和游戏输入层边界。覆盖普通开关与重复开启、输入组或管理器切换、外来输入层、新增和销毁 EventSystem、游戏先行清理、Push/Pop 异常、禁用失败恢复、错误线程释放。

从项目根目录执行：

```powershell
& '.tmp/dotnet/dotnet.exe' run --project 'WorldApartMod/Tests/InputCapture/InputCaptureTests.csproj' --configuration Release
```

编译输出和中间文件在已忽略的 `.tmp/input-capture-tests`。这些测试验证所有权、恢复和异常后不重复调用的逻辑；不证明真实 IL2CPP 方法兼容、原始键鼠输入已拦截或游戏实机没有输入穿透，后者仍需游戏内验收。
