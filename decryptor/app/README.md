# brarchive解包器 · Android

在 Android 8.0（API 26）及以上版本离线运行。应用支持从本机文件夹、ZIP 或 APK 中解包资源。

v1.2.0 支持简体中文、繁体中文、英语、法语、俄语、西班牙语和韩语。默认跟随系统语言，Android 13 及以上也可以在系统设置中单独设置本应用的语言。

## 手机上使用

1. 在应用里选择「选择文件夹」或「选择 ZIP 文件」。文件夹模式会搜索子文件夹，ZIP 模式会搜索 ZIP 中的全部目录。
2. 选择输出位置，应用开始处理并显示进度。ZIP 模式需要临时空间容纳来源 ZIP 和正在读取的单个归档。
3. 处理完成后，从保存位置打开 `*-unpacked.zip`。结果保留原目录结构和散装资源，替换其中的 BRArchive 归档。解包会在应用运行期间执行，可以在界面取消。

文件夹和 ZIP 均使用 Android 系统文件选择器授权。原始文件夹和 ZIP 会保留。

- 「从 APK 提取行为包和资源包」会扫描 APK 的 `assets/`，把找到的包整理到输出 ZIP 顶层的 `behavior_packs/` 和 `resource_packs/`，展开其中的 BRArchive 并保留散装资源。APK 模式也支持没有 BRArchive 的包。处理时需要临时空间容纳来源 APK。
- 右上角的太阳或月亮图标切换浅色和深色外观。应用会记住选择。
- 页面底部显示当前 APK 版本和解包器所依据的上游 brarchive 版本。可分别打开原项目首页和对应的 Git 标签。

选好目录后，可用「打开已选文件夹」进入兼容的文件管理器。没有直接处理目录链接的应用时，会尝试在系统文件选择器中定位该目录。解包成功后，可用「打开输出 ZIP」选择支持 ZIP 的应用。MT 管理器是否出现在选择列表中，取决于安装版本支持的文件类型和 URI。

## 还原规则

- `RP/__brarchive/textures/ui.brarchive` 中的 `example.json` 还原为 `RP/textures/ui/example.json`。每个包的 `__brarchive/__root__.brarchive` 还原到该包的根目录。
- 普通位置的 `foo.brarchive` 展开到同级的 `foo/`。空归档仅作占位。散装文件优先，内容不同的归档副本另存在输出 ZIP 的 `_conflicts/`（如名称已占用，则使用带编号的目录）。
- 「格式化 JSON / JSONC」默认开启，使用两空格缩进，短数字数组保持单行。保留注释、重复键及数字和字符串的原文。关闭开关可保留所有原始字节。MCB、其他二进制、无法解析或超过 4 MiB 的 JSON 以及冲突副本按原样导出。
- 单个归档失败时继续处理其他归档，并在完成页面列出失败项。若整个任务失败或被取消，应用会尝试移除未完成的输出。

解包器依据 [brarchive v0.5.0](https://github.com/bedrock-crustaceans/brarchive/tree/v0.5.0) 的上游格式和目录规则，以 Java 实现。应用逐个暂存归档并按字节范围读取条目，可处理较大的文件。BRArchive 是 Bedrock 的归档格式。MCB 数据会解出为原始文件。

## 构建

在 Android Studio 中打开本 `app` 目录，使用 JDK 17 或 21、Android SDK Platform 35、SDK Build Tools 34.0.0 和 Gradle 8.9。也可在安装这些组件并设置 `ANDROID_HOME` 后运行：

```powershell
cd app
gradle assembleDebug
```

可安装的调试包会生成在 `build/outputs/apk/debug/`。也可通过 Android Studio 的 Run 安装到手机或模拟器。

Windows 上安装 JDK、Android SDK Platform 35 和 Build Tools 34.0.0，并下载 [Google Maven 的 R8 8.7.18](https://dl.google.com/dl/android/maven2/com/android/tools/r8/8.7.18/r8-8.7.18.jar) 后，也可在本目录用 PowerShell 7.3 或更高版本离线打包：

```powershell
./build-apk.ps1 -Sdk 'D:\Android\Sdk' -Jdk 'C:\Program Files\Java\jdk-21' -R8Jar 'D:\Android\r8-8.7.18.jar'
```

此命令生成并校验 `dist/brarchive解包器-v1.2.0.apk`，使用 `build/debug.p12` 中的本机调试密钥。

Gradle 和离线脚本都从 `version.json` 读取 APK 版本号。文件名为 `brarchive解包器-v主版本.次版本.热修复.apk`。发布热修复时，递增第三段和 Android 的 `versionCode`。

应用界面和 Windows 版共用项目根目录下的 `localization/strings.tsv`。安卓启动器的应用名称保存在各语言的 `res/values*/strings.xml` 中。

解包器的上游版本记录在 `Archive.UPSTREAM_TAG`。验证解包逻辑与新上游格式和目录规则兼容后，更新此处的标签及本文的上游引用。
