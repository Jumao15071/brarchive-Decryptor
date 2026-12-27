# brarchive解包器 · Windows

Windows 默认以当前用户权限运行。把一个文件夹、ZIP、MCPACK、BRARCHIVE、JSON 或 MCB 文件拖到主窗口，也可以拖到 EXE 图标上启动。核对路径后点击「开始解包」。如果曾在 EXE 属性的「兼容性」中勾选「以管理员身份运行此程序」，请取消勾选后重新打开。

如需读写受保护目录，请先拖入文件，再点「管理员解包」。通过 Windows 权限确认后，在单独的任务窗口中选择保存位置并核对路径。普通解包遇到拒绝访问也会提示是否以管理员权限重试。任务窗口只负责本次解包，主窗口保留拖放功能。仅处理可信输入，选择新的 ZIP 文件名。

## 高级解包与下载页

高级解包使用原生 WinForms 控件和离线 QuickJS 计算库，支持管理员保存与写回。WebView2 只显示规则下载页。主界面提供清理应用网页缓存的入口。项目链接可复制网址。

## 外部 Schema

在「导入或切换规则」中选择 ZIP 或文件夹。加载完成后核对版本、文件数和来源，再选择要解包的游戏文件。可从本次会话记录重新加载，也可切回十套内置规则。外部模式独立解码，缺失定义时保留 MCB 并列出原因。一次选择一份导出，重新启动后自动识别游戏版本。

Windows 工具版本为 **v1.8.0**，归档读取器以 C# 实现 [上游 brarchive v0.5.0](https://github.com/bedrock-crustaceans/brarchive/tree/v0.5.0) 的文件格式。窗口底部显示两个版本，并提供 [原项目地址](https://github.com/bedrock-crustaceans/brarchive)。适用于安装了 .NET Framework 4.8 或更新版本的 Windows 10／11，可离线使用。

界面跟随 Windows 显示语言，支持简体中文、繁体中文、英语、法语、俄语、西班牙语和韩语。其他语言环境默认显示英语。

## 使用

1. 双击 `dist/brarchive解包器-v1.8.0.exe`。
2. 选择 Minecraft `data` 文件夹、单个资源包文件夹、ZIP、MCPACK、BRArchive、二进制 JSON 或 MCB 文件。
3. 点击「开始解包」，选择新的 ZIP 保存位置，程序会自动处理所有子目录。完成后可点击「打开输出目录」。

程序递归扫描文件夹和 ZIP 内的目录，保留散装资源，并按原资源包结构展开 `__brarchive` 下的归档。`__root__.brarchive` 展开到包根目录，其他位置的 `foo.brarchive` 展开到同级 `foo/`。散装文件优先，内容不一致的归档副本保存在 ZIP 内的 `_conflicts/` 或带编号的同名目录。单个归档失败时会列出路径并继续处理其余归档。

JSON／JSONC 默认用两个空格缩进，短数字数组保持单行。注释、重复键及数字和字符串的写法会保留。支持的 MCB 默认转换为可读 JSON。独立的 `.mcb` 输出为 ZIP 内的 `.json`。解码失败时保留 MCB 原始字节并显示原因。取消勾选可关闭还原和格式化。

源文件保留，输出路径必须是新文件。处理 ZIP 输入时，超过 16 MiB 的单个归档会暂存到输出目录，关闭后自动清理。

## 构建

在此目录使用 PowerShell 7 执行 `./build-exe.ps1`。首次构建会从 NuGet 下载 Microsoft.Web.WebView2 1.0.2903.40 到 build 目录并校验哈希。离线构建可使用 `./build-exe.ps1 -WebViewPackage <本地 nupkg 路径>`。脚本使用 Windows 自带的 .NET Framework C# 编译器，输出单个 EXE。改版时在 `src/Program.cs` 更新 Windows 工具版本，第三段用作热修复号。在验证了新版上游格式后，在 `src/Archive.cs` 更新上游版本。

Windows 和安卓共用项目根目录下的 `localization/strings.tsv`，翻译会嵌入构建产物。

如需脚本调用，使用 `--unpack <文件夹、ZIP、MCPACK、BRArchive、二进制 JSON 或 MCB> <新输出.zip> [--raw] [--mcb-only] [--schema <ZIP 或目录>]`。`--raw` 关闭 MCB 还原和 JSON／JSONC 格式化。退出码 `0` 表示处理成功，`2` 表示输出已生成但有归档或 MCB 未能处理，`1` 表示没有生成输出。从 PowerShell 调用时可用 `Start-Process -Wait -PassThru` 获取退出码。

勾选「仅提取 MCB」可跳过其他资源。关闭「还原 MCB 为 JSON」后可收集原始 MCB。底部「参考项目与许可」可查看项目网址和许可全文。 命令行 --mcb-only 仅导出 MCB 并尝试还原。

## 在线规则

1. 在「导入或切换规则」或「使用说明」第 3 条点「按版本下载规则」。按 26.XX 或 27.XX 填写，例如 26.51、27.0、27.10，也可输入完整版本号。默认查找正式版，预览版需主动勾选。
2. Windows 点「打开下载网页」，Android 点「用浏览器打开下载页」。程序先读取 [BDS Docs](https://github.com/bedrock-apis/bds-docs) 的版本信息，核对无误才打开对应分支。版本不符时保留原选择，不用预览版兜底。
3. Windows 直接在内嵌网页右上角点「下载 BDS 原包」，选择 ZIP 保存位置，下载完成后关闭内嵌网页。Android 在 GitHub 点 Code → Download ZIP，在浏览器下载记录中查看位置。手机上若看不到 Code，可切换为桌面版网站。
4. 保留 ZIP 原样，回到同一窗口点「导入已下载的 ZIP」，选择刚才的文件。若已关掉窗口，重新输入版本后可直接点第二个按钮。导入成功后启用并在应用内保留精简的离线规则，可从「已下载」重复使用。下载的原文件不变。

1.26.50 和 1.26.51 共用规则。Android 的 INTERNET 权限用于查询版本信息。每组只缓存一份筛选后的规则 ZIP。

## 原生计算库构建

请使用 PowerShell 7.3+ 并将 Zig 0.14.1 加入 PATH，或设置 BRAX_ZIG 指向 zig.exe。首次构建从 QuickJS-NG v0.19.0 发布页获取 quickjs-amalgam.zip 并校验 SHA-256。离线时请放入 windows/build/quickjs-0.19.0.zip，同时按上文提供 WebView2 SDK。native.ps1 将 engine.c 分别编译为 x86、x64 和 ARM64 库并压缩进 EXE。
