# 构建与打包指南

本文档说明 Fluent Steam Lua 的调试运行、三种发布产物及完整构建命令。所有命令在**仓库根目录**执行，均使用相对路径与 PATH 查找工具，不依赖特定开发机的安装位置。

| 产物 | 命令要点 | 目标机器是否需装运行时 | 适用场景 |
| --- | --- | --- | --- |
| 散文件便携版 | `--self-contained false` | 需 .NET 8 Desktop Runtime | 已有运行时的环境、免安装携带 |
| 单文件便携版 | `--self-contained false -p:PublishSingleFile=true` | 需 .NET 8 Desktop Runtime | 只想要一个 exe、可接受装运行时 |
| 二进制安装包 | `--self-contained true` + VC++ DLL + Inno Setup 7 | **无需任何依赖** | 推荐给新手小白，双击下一步安装 |

所有产物默认输出到 `publish/`，该目录已被 `.gitignore` 忽略，**不要把构建产物提交进仓库**。

## 一、开发环境要求

- **Visual Studio 2022 或更高版本，安装「.NET 桌面开发」工作负载**即可满足编译与发布：它提供 .NET 8 SDK、MSBuild、NuGet 与 `dotnet` 命令行，无需单独手动配置 SDK 路径。
- **仅制作二进制安装包时额外需要 [Inno Setup 7](https://jrsoftware.org/isinfo.php)**：Visual Studio 不自带 Inno Setup；安装后确保其编译器 `ISCC.exe` 可被命令行调用（加入 PATH，或直接使用 Inno Setup 自带的 Compiler IDE 打开 `installer\FluentSteamLua.iss` 编译）。
- **目标系统**：Windows 10 1809+ / Windows 11（x64），项目最低平台 `10.0.18362.0`。
- **构建期需联网**：NuGet 还原；`CloudRedirect` 原生 DLL 构建时从自家保留仓拉取并验签（默认 `latest`，可用 `-p:CloudRedirectVersion=v2.7.1` 固定；离线时自动复用 `obj\CloudRedirectDll` 缓存）。

项目内置资源随构建自动生成，无需手工准备：

- `OpenSteamTool\*.dll`（`OpenSteamTool.dll`、`dwmapi.dll`、`xinput1_4.dll`）通过 `<EmbeddedResource>` 打进程序集；替换该目录 DLL 后重新编译即可更新内置内核版本（版本从 DLL 二进制标记位读取，不写死）。
- `Updater.zip`、`SvcMonitor.zip`、`Bridge.zip`、`CloudRedirectDll.zip` 由 `BeforeBuild` 目标自动打包。
- `obj\Generated\FeedbackSecrets.g.cs` 取环境变量 `RESEND_API_KEY`；未设置时反馈通道为未配置态，不影响构建。

## 二、调试运行（Debug）

Debug 配置带 `.pdb` 符号，可直接打断点调试。仓库根目录没有 `.sln` / `.slnx`，用 Visual Studio 直接打开 `SteamLuaManager.csproj` 即可。

**Visual Studio（推荐）**：工具栏选 `Debug`，按 `F5` 附加调试器启动；按 `Ctrl+F5` 则不附加调试器直接运行。

**命令行**：

```cmd
dotnet build SteamLuaManager.csproj -c Debug
bin\Debug\net8.0-windows\SteamLuaManager.exe
```

也可一步编译并启动：

```cmd
dotnet run --project SteamLuaManager.csproj -c Debug
```

**实时查看日志（排查问题推荐）**：程序是 GUI 应用，`LogService` 只写 exe 同目录的 `app.log`（`AutoFlush` + `FileShare.ReadWrite`），不会输出到终端或 VS「输出」窗口，且默认关闭（`settings.json` 中 `"EnableLogging": false`）。先在设置页打开「记录日志」开关，或关闭程序后把 `bin\Debug\net8.0-windows\settings.json` 的 `"EnableLogging"` 改为 `true`。

终端 A 先实时跟踪日志：

```powershell
New-Item -ItemType File -Path bin\Debug\net8.0-windows\app.log -Force | Out-Null
Get-Content -LiteralPath bin\Debug\net8.0-windows\app.log -Wait -Tail 50 -Encoding UTF8
```

终端 B 按上面的命令运行 exe，或直接在 VS 按 `F5` 打断点调试，日志会同步滚动显示；按 `Ctrl+C` 结束跟踪。启动日志包含屏幕尺寸与渲染模式（`App_LogScreen`），可用于排查 DPI/界面偏移；`app.log` 超过 5 MB 会转存为 `app.log.old`。

说明：

- `dotnet build` / `dotnet run` 同样会执行 `BeforeBuild` 目标（打包 Updater/SvcMonitor/Bridge、拉取 `CloudRedirect` DLL、生成 `obj\Generated\*.g.cs`），因此仍需 PATH 中的 `dotnet` 与联网（离线时复用 `obj\CloudRedirectDll` 缓存，或用 `-p:CloudRedirectVersion=v2.6.5` 固定版本）。
- 若要附加调试器到已启动的进程，先直接运行上面的 exe，再在 VS 中「调试 → 附加到进程」选择 `SteamLuaManager.exe`。
- 需要调试反馈通道时，在启动终端前设置环境变量 `RESEND_API_KEY`（构建时写入 `obj\Generated\FeedbackSecrets.g.cs`）；未设置则反馈通道为未配置态。

## 三、散文件便携版

```cmd
dotnet publish SteamLuaManager.csproj -c Release -r win-x64 --self-contained false -p:DebugType=none -o publish/loose
```

产物：`publish/loose/` 整个目录（主程序 + 托管依赖 + 原生 DLL）。目标机器需先安装 [.NET 8 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/8.0)。

打成 zip（与 Release 附件一致）：

```powershell
Compress-Archive -Path publish/loose/* -DestinationPath Fluent-Steam-Lua-2.0.0-loose-file.zip
```

## 四、单文件便携版

```cmd
dotnet publish SteamLuaManager.csproj -c Release -r win-x64 --self-contained false -p:DebugType=none -p:AppExeName="Fluent Steam Lua" -p:PublishSingleFile=true -o publish/single
```

产物：`publish/single/Fluent Steam Lua.exe`。依赖仍由系统 .NET 8 Desktop Runtime 提供；项目已开启 `IncludeNativeLibrariesForSelfExtract`，原生 DLL 首次运行时释放到临时目录。

打成 zip：

```powershell
Compress-Archive -Path publish/single/* -DestinationPath Fluent-Steam-Lua-2.0.0-single-file.zip
```

## 五、二进制安装包（自包含、零依赖）

分三步：自包含发布 → 随程序附带 VC++ 运行库 DLL → Inno Setup 编译 Setup.exe。

```cmd
dotnet publish SteamLuaManager.csproj -c Release -r win-x64 --self-contained true -p:DebugType=none -p:AppExeName="Fluent Steam Lua" -o publish/installer
powershell -NoProfile -ExecutionPolicy Bypass -File installer\copy-vc-runtime.ps1 -TargetDir publish/installer
ISCC.exe /DAppVersion=2.0.0 installer\FluentSteamLua.iss
```

产物：`publish\installer-output\Fluent-Steam-Lua-2.0.0-Setup.exe`（约 57 MB）。

**为什么还要第二步**：`cloud_redirect.dll` 由 MSVC 14.52 链接，依赖 `msvcp140.dll`、`msvcp140_atomic_wait.dll`、`vcruntime140.dll`、`vcruntime140_1.dll`。.NET 自包含不会带上 VC++ 运行库；`installer\copy-vc-runtime.ps1` 优先复用构建机系统目录中 ≥14.52 的 DLL，否则从微软官方 `vc_redist.x64.exe` 解包提取（无需在构建机安装），做 app-local 部署。`Services\VcRuntimeChecker.cs` 会优先识别这些随附 DLL，因此干净系统不会弹"请下载 VC++ 运行库"提示。脚本为纯 ASCII，避免 Windows PowerShell 5.1 读取 UTF-8 中文注释乱码。

**安装体验**（`installer\FluentSteamLua.iss`，简体中文向导）：

- 默认安装到当前用户目录（Inno Setup 的 `{localappdata}\Programs\{#AppName}`），`PrivilegesRequired=lowest`，不弹 UAC；
- 显示「选择安装位置」页，可自定义目录；若选到系统保护目录，`[Code]` 会提前检查写权限并提示改选用户目录或以管理员身份运行；
- 桌面快捷方式默认勾选，自动创建开始菜单项与卸载入口，安装完成后可选立即启动；
- 使用 Inno Setup 7 语法：任务默认勾选（无 `checked` 标志）、写权限检查用 `TFileStream`、架构标识 `x64compatible`。脚本文件保持 UTF-8 BOM。

> Inno Setup 7 对非商业用途免费，编译时提示 `Non-commercial use only`；商业分发需购买其授权。

## 六、CI / Release 自动化

- `.github/workflows/ci.yml`：push 到 `feature` 或向 `feature` 提 PR 时，构建上述三种产物并上传 `loose-file`、`single-file`、`installer` 三个 artifact。
- `.github/workflows/release.yml`：`workflow_dispatch` 输入版本号后，更新 `SteamLuaManager.csproj` 的 `<Version>`、推送 tag，并发布 `Fluent-Steam-Lua-<版本>-Setup.exe` 与两个便携 zip 到 GitHub Release；发布说明模板见 `.github/RELEASE_FOOTER.md`。
- CI 中从官方 GitHub Release 下载固定版本 Inno Setup 7.1.1 x64 静默安装，并自动定位 `ISCC.exe`。

## 七、环境与构建排错

- **`dotnet` 不是内部或外部命令 / MSBuild 预构建目标报 `dotnet publish` 退出码 9009**：构建机的 PATH 未包含 `dotnet.exe`。用 Visual Studio 的「Developer PowerShell for VS」或「Developer Command Prompt for VS」执行构建，或把 Visual Studio 安装的 .NET SDK 中 `dotnet.exe` 所在目录加入系统 PATH 后重启终端与 Visual Studio；用 `dotnet --version` 与 `where dotnet` 验证。本项目 `BeforeBuild` 会在进程内再次调用 `dotnet publish` 打包 Updater/SvcMonitor/Bridge，因此 PATH 必须可用。
- **首次运行 `dotnet` 卡住或被网络策略拦截**：可先设置环境变量 `DOTNET_CLI_TELEMETRY_OPTOUT=1` 关闭遥测，并在不受限的普通终端中构建。
- **SDK 版本不匹配**：`dotnet --list-sdks` 确认已装 .NET 8 SDK（Visual Studio「.NET 桌面开发」工作负载自带）；项目目标框架为 `net8.0-windows`。
- **NuGet 还原失败 / 离线构建**：首次构建需联网还原依赖；`CloudRedirect` 拉取失败时会复用 `obj\CloudRedirectDll` 缓存，也可用 `-p:CloudRedirectVersion=v2.7.1` 固定版本。
- **`ISCC.exe` 不识别**：把 Inno Setup 7 编译器目录加入 PATH 后重开终端，或改用 Inno Setup Compiler IDE 打开 `installer\FluentSteamLua.iss` 点编译；注意不要用 6.x（脚本按 7 的默认勾选任务等语法编写）。
- **PowerShell 执行 `.ps1` 被策略拦截**：命令中已带 `-ExecutionPolicy Bypass`。
- **新加 `.cs` 文件报 `CS0246: 未能找到 MemoryStream / Path / File`**：本工程开启 WPF/WinForms 后生成的全局 using 只有 `System`、`System.Collections.Generic`、`System.Linq`、`System.Threading`、`System.Threading.Tasks`，需在文件顶部显式 `using System.IO;`（参考 `Services/OpenSteamToolService.Bundled.cs`）。
- **`MSB3026` / `MSB3027` 无法覆盖 `SteamLuaManager.exe`**：有正在运行的实例锁住文件，先关闭程序再构建。
- **改 exe 名称用 `-p:AppExeName="Fluent Steam Lua"`**，不要全局传 `-p:AssemblyName`，否则 NuGet restore 会与主工程及 `SteamAutoCrack.Core` 同名冲突。
- **分支切换后新增文件丢失**：`git stash` 默认不带未跟踪文件；`OpenSteamTool/`、新增服务与窗口文件需确认在当前分支已提交。
