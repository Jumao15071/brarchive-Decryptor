# brarchive解包器 · Windows

Windows 工具版本为 **v1.2.0**，归档读取器以 C# 实现 [上游 brarchive v0.5.0](https://github.com/bedrock-crustaceans/brarchive/tree/v0.5.0) 的文件格式。窗口底部显示两个版本，并提供 [原项目地址](https://github.com/bedrock-crustaceans/brarchive)。适用于安装了 .NET Framework 4.8 或更新版本的 Windows 10／11，可离线使用。

界面跟随 Windows 显示语言，支持简体中文、繁体中文、英语、法语、俄语、西班牙语和韩语。其他语言环境默认显示英语。

## 使用

1. 双击 `dist/brarchive解包器-v1.2.0.exe`。
2. 选择 Minecraft `data` 文件夹、单个资源包文件夹或 ZIP。也可以把文件夹或 ZIP 拖到窗口。
3. 点击「开始解包」，选择新的 ZIP 保存位置，程序会自动处理所有子目录。完成后可点击「打开输出目录」。

程序递归扫描文件夹和 ZIP 内的目录，保留散装资源，并按原资源包结构展开 `__brarchive` 下的归档。`__root__.brarchive` 展开到包根目录，其他位置的 `foo.brarchive` 展开到同级 `foo/`。散装文件优先，内容不一致的归档副本保存在 ZIP 内的 `_conflicts/` 或带编号的同名目录。单个归档失败时会列出路径并继续处理其余归档。

JSON／JSONC 默认用两个空格缩进，短数字数组保持单行。注释、重复键及数字和字符串的写法会保留。MCB、其他二进制、无法解析或超过 4 MiB 的 JSON 以及冲突副本按原样导出。取消勾选可关闭格式化。

源文件保留，输出路径必须是新文件。处理 ZIP 输入时，系统临时目录需要足够空间暂存其中最大的单个 BRArchive。

## 构建

在此目录执行 `./build-exe.ps1`。脚本使用 Windows 自带的 .NET Framework C# 编译器，输出单个 EXE。改版时在 `src/Program.cs` 更新 Windows 工具版本，第三段用作热修复号。在验证了新版上游格式后，在 `src/Archive.cs` 更新上游版本。

Windows 和安卓共用项目根目录下的 `localization/strings.tsv`，翻译会嵌入构建产物。

如需脚本调用，使用 `--unpack <文件夹或ZIP> <新输出.zip> [--raw]`。`--raw` 关闭 JSON／JSONC 格式化。退出码 `0` 表示全部归档成功，`2` 表示输出已生成且部分归档失败，`1` 表示没有生成输出。从 PowerShell 调用时可用 `Start-Process -Wait -PassThru` 获取退出码。
