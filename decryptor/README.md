# brarchive-Decryptor

Windows v1.5.3 双击启动后先说明权限用途。点击「确定」后，按 Windows 提示批准或输入管理员凭据。点击「取消」退出。已获得管理员权限时直接进入主界面。管理员权限适用于整个程序，请只打开可信的文件。命令行请从管理员终端运行。若无法拖入文件，请用「选择文件」或「选择文件夹」。网址若仍被拒绝，请复制链接到浏览器，并查看提示中的 Win32 错误码。

## 外部 Schema

在「导入或切换规则」中选择 ZIP 或文件夹。加载完成后核对版本、文件数和来源，再选择要解包的游戏文件。可从本次会话记录重新加载，也可切回六类内置规则。外部模式独立解码，缺失定义时保留 MCB 并列出原因。一次选择一份导出，重新启动后默认使用内置规则。

brarchive 解包器适用于 Android（v1.5.1）和 Windows（v1.5.3）。递归处理 Minecraft Bedrock 的 `.brarchive` 文件，可从文件夹或 ZIP 读取，按原目录结构导出 ZIP，并可格式化 JSON／JSONC。Android 版也可从 APK 提取行为包和资源包。

Android（Java）和 Windows（C#）离线读取独立的 `.mcb` 文件，以及文件夹、ZIP 或归档里的 MCB 条目。默认将支持的 MCB 还原为可读 JSON，转换失败时保留原始字节并在结果中列出原因。关闭「还原 MCB 为 JSON」和「格式化 JSON / JSONC」可保留原始字节。

## bedrock-server-1.26.70.3 示例

直接选择解压后的服务端目录或它的原始 ZIP，导出新的 ZIP。这个版本的 MCB 以 `.json` 命名，实际存储在 `.brarchive` 的条目中。比如 `behavior_packs/vanilla/__brarchive/shapes.brarchive` 内的 `anvil.json` 会还原到 `behavior_packs/vanilla/shapes/anvil.json`。

两端共用内置的 [MCB schema](localization/mcb-schema.txt)。此样本覆盖体素形状、物品目录、交易表、物品、兴趣点方块和兴趣点标签。其他文档类型、版本和当前 schema 未涵盖的字段组合会保留原始 MCB。格式依据见 [MCB 结构说明](https://github.com/LPaicen/brarchive-extractor/blob/main/docs/mcb-format.md)。

## 构建 Android APK

安装 JDK 17 或 21、Gradle 8.9、Android SDK Platform 35 和 SDK Build Tools 34.0.0。将 `ANDROID_HOME` 指向本机 SDK，然后从项目根目录执行：

```sh
cd app
gradle assembleDebug
```

APK 会生成在 `app/build/outputs/apk/debug/`。也可以在 Android Studio 打开 `app/`，或在 Windows 用 `app/build-apk.ps1` 指定本机 SDK、JDK 和 R8 路径进行离线构建。离线脚本首次运行时会生成本机调试密钥，并把 APK 写入 `app/dist/`。正式发布时使用自己的签名密钥。构建选项见 [Android 说明](app/README.md) 和 [Android Gradle Plugin 8.7 兼容性文档](https://developer.android.com/build/releases/agp-8-7-0-release-notes)。

## 构建 Windows EXE

在 Windows 10／11 的 PowerShell 中，从项目根目录执行：

```powershell
./windows/build-exe.ps1
```

脚本使用 Windows .NET Framework 4.8 或更新版本自带的 C# 编译器，生成 `windows/dist/brarchive解包器-v1.5.3.exe`。命令行解包用法见 [Windows 说明](windows/README.md)。

两端共用 `localization/strings.tsv`，构建时会把它嵌入产物。上游格式版本为 [brarchive v0.5.0](https://github.com/bedrock-crustaceans/brarchive/tree/v0.5.0)。上游署名和许可证见 [第三方声明](THIRD_PARTY_NOTICES.md)。

勾选「仅提取 MCB」可跳过其他资源。关闭「还原 MCB 为 JSON」后可收集原始 MCB。底部「参考项目与许可」可打开项目主页或离线查看许可全文。
