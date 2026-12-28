# Windows Studio 画面对照

在 PowerShell 7 中从仓库根目录运行。将路径换成自己的 v2.3.0 原版和完整运行时构建目录。

```powershell
.\tools\runtime\checks-studio\Compare-Studio.ps1 -Reference ..\v2.3.0 -Runtime .\bin\runtime -Output ..\studio-qa
```

- `-Reference` 接受 v2.3.0 的 `PawCursor.exe`、包含它的目录，或原版 Windows 源码目录。源码会在独立输出目录中按原版参数编译。
- `-Runtime` 接受 `tools/runtime/build.ps1` 生成的程序或目录。省略时，脚本在新目录调用 `build.ps1 -Offline`，需要已缓存的 Cargo 依赖和构建所需的 Python。两种方式都需要 Windows x64 和 .NET Framework 编译器。
- 每次运行在 `-Output` 下新建目录，默认使用系统临时目录。工具读取两份程序的绘制代码，不启动桌面主程序，不加载个人搭配或外部模型。运行时必须通过媒体校验、加载 Rust 光栅器，并包含 89 款内置动物。

同机对比五种语言下的伙伴首页、狐狸、鸟类、仓鼠和貂类。每页各测浅色 100% 和深色 125%，共 50 对 PNG。

每种语言和缩放组合单独启动一个进程。两版在各自的 .NET 应用域内加载程序和资源，共用同一条 STA 线程和进程内的 GDI+ 字体缓存。两版先按相同顺序各绘制五页预热，再各用新的窗口、设置和伙伴列表正式绘制一次。预热图立即释放，正式图直接保存，包含全部文字，差异不会触发重试。

两组原始 PNG 在 `reference/frames` 和 `runtime/frames`，完整文件的 SHA-256 在 `comparison.csv`。缺图、文件名不匹配或任一哈希不一致都会报错。有差异时，`diff` 中会保留对应的原图。

此脚本只比较静态画面。要测试新伙伴预览、翻页和搭配保存，可运行 `tools/runtime/build.ps1 -Tests` 生成的 `StudioPackChecks.exe`。
