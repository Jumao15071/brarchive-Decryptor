# brarchive解包器 · Windows

Windows v1.5.3 双击启动后先说明权限用途。点击「确定」后，按 Windows 提示批准或输入管理员凭据。点击「取消」退出。已获得管理员权限时直接进入主界面。管理员权限适用于整个程序，请只打开可信的文件。命令行请从管理员终端运行。若无法拖入文件，请用「选择文件」或「选择文件夹」。网址若仍被拒绝，请复制链接到浏览器，并查看提示中的 Win32 错误码。

## 外部 Schema

在「导入或切换规则」中选择 ZIP 或文件夹。加载完成后核对版本、文件数和来源，再选择要解包的游戏文件。可从本次会话记录重新加载，也可切回六类内置规则。外部模式独立解码，缺失定义时保留 MCB 并列出原因。一次选择一份导出，重新启动后默认使用内置规则。

Windows 工具版本为 **v1.5.3**，归档读取器以 C# 实现 [上游 brarchive v0.5.0](https://github.com/bedrock-crustaceans/brarchive/tree/v0.5.0) 的文件格式。窗口底部显示两个版本，并提供 [原项目地址](https://github.com/bedrock-crustaceans/brarchive)。适用于安装了 .NET Framework 4.8 或更新版本的 Windows 10／11，可离线使用。

界面跟随 Windows 显示语言，支持简体中文、繁体中文、英语、法语、俄语、西班牙语和韩语。其他语言环境默认显示英语。

## 使用

1. 双击 `dist/brarchive解包器-v1.5.3.exe`。
2. 选择 Minecraft `data` 文件夹、单个资源包文件夹、ZIP、MCPACK、BRArchive、二进制 JSON 或 MCB 文件。
3. 点击「开始解包」，选择新的 ZIP 保存位置，程序会自动处理所有子目录。完成后可点击「打开输出目录」。

程序递归扫描文件夹和 ZIP 内的目录，保留散装资源，并按原资源包结构展开 `__brarchive` 下的归档。`__root__.brarchive` 展开到包根目录，其他位置的 `foo.brarchive` 展开到同级 `foo/`。散装文件优先，内容不一致的归档副本保存在 ZIP 内的 `_conflicts/` 或带编号的同名目录。单个归档失败时会列出路径并继续处理其余归档。

JSON／JSONC 默认用两个空格缩进，短数字数组保持单行。注释、重复键及数字和字符串的写法会保留。支持的 MCB 默认转换为可读 JSON。独立的 `.mcb` 输出为 ZIP 内的 `.json`。解码失败时保留 MCB 原始字节并显示原因。取消勾选可关闭还原和格式化。

源文件保留，输出路径必须是新文件。处理 ZIP 输入时，超过 16 MiB 的单个归档会暂存到输出目录，关闭后自动清理。

## 构建

在此目录执行 `./build-exe.ps1`。脚本使用 Windows 自带的 .NET Framework C# 编译器，输出单个 EXE。改版时在 `src/Program.cs` 更新 Windows 工具版本，第三段用作热修复号。在验证了新版上游格式后，在 `src/Archive.cs` 更新上游版本。

Windows 和安卓共用项目根目录下的 `localization/strings.tsv`，翻译会嵌入构建产物。

如需脚本调用，使用 `--unpack <文件夹、ZIP、MCPACK、BRArchive、二进制 JSON 或 MCB> <新输出.zip> [--raw] [--mcb-only] [--schema <ZIP 或目录>]`。`--raw` 关闭 MCB 还原和 JSON／JSONC 格式化。退出码 `0` 表示处理成功，`2` 表示输出已生成但有归档或 MCB 未能处理，`1` 表示没有生成输出。从 PowerShell 调用时可用 `Start-Process -Wait -PassThru` 获取退出码。

勾选「仅提取 MCB」可跳过其他资源。关闭「还原 MCB 为 JSON」后可收集原始 MCB。底部「参考项目与许可」可打开项目主页或离线查看许可全文。 命令行 --mcb-only 仅导出 MCB 并尝试还原。
