# brarchive解包器 · Android

## 外部 Schema

在「导入或切换规则」中选择 ZIP 或文件夹。加载完成后核对版本、文件数和来源，再选择要解包的游戏文件。可从本次会话记录重新加载，也可切回十套内置规则。外部模式独立解码，缺失定义时保留 MCB 并列出原因。一次选择一份导出，重新启动后自动识别游戏版本。

在 Android 8.0（API 26）及以上版本离线运行。应用支持从本机文件夹、ZIP、MCB 或 APK 中解包资源。

v1.8.0 支持简体中文、繁体中文、英语、法语、俄语、西班牙语和韩语。默认跟随系统语言，Android 13 及以上也可以在系统设置中单独设置本应用的语言。

## 手机上使用

1. 在应用里选择「选择文件夹」或「选择文件」。文件夹模式会搜索子文件夹，ZIP 模式会搜索 ZIP 中的全部目录。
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
- 「还原 MCB 为 JSON」和「格式化 JSON / JSONC」默认开启。支持的 MCB 转为 JSON，解出的 `.json` 条目保留原名称，单独选择的 `.mcb` 改为 `.json` 后写入 ZIP。遇到未知 schema、无法读取的数据或目标重名时保留原 MCB。普通 JSON／JSONC 保留原注释、重复键及数字和字符串写法。同时关闭两个开关可保留原始字节。
- 单个归档失败时继续处理其他归档，并在完成页面列出失败项。若整个任务失败或被取消，应用会尝试移除未完成的输出。

解包器依据 [brarchive v0.5.0](https://github.com/bedrock-crustaceans/brarchive/tree/v0.5.0) 的上游格式和目录规则，以 Java 实现。应用逐个暂存归档并按字节范围读取条目，可处理较大的文件。BRArchive 是 Bedrock 的归档格式。MCB 解码使用 Android 和 Windows 共用的内置 schema，已用 `bedrock-server-1.26.70.3` 样本验证。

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

此命令生成并校验 `dist/brarchive解包器-v1.8.0.apk`，使用 `build/debug.p12` 中的本机调试密钥。

Gradle 和离线脚本都从 `version.json` 读取 APK 版本号。文件名为 `brarchive解包器-v主版本.次版本.热修复.apk`。发布热修复时，递增第三段和 Android 的 `versionCode`。

应用界面和 Windows 版共用项目根目录下的 `localization/strings.tsv`。安卓启动器的应用名称保存在各语言的 `res/values*/strings.xml` 中。

解包器的上游版本记录在 `Archive.UPSTREAM_TAG`。验证解包逻辑与新上游格式和目录规则兼容后，更新此处的标签及本文的上游引用。

勾选「仅提取 MCB」可跳过其他资源。关闭「还原 MCB 为 JSON」后可收集原始 MCB。底部「参考项目与许可」可查看项目网址和许可全文。

## 在线规则

1. 在「导入或切换规则」或「使用说明」第 3 条点「按版本下载规则」。按 26.XX 或 27.XX 填写，例如 26.51、27.0、27.10，也可输入完整版本号。默认查找正式版，预览版需主动勾选。
2. Windows 点「打开下载网页」，Android 点「用浏览器打开下载页」。程序先读取 [BDS Docs](https://github.com/bedrock-apis/bds-docs) 的版本信息，核对无误才打开对应分支。版本不符时保留原选择，不用预览版兜底。
3. Windows 直接在内嵌网页右上角点「下载 BDS 原包」，选择 ZIP 保存位置，下载完成后关闭内嵌网页。Android 在 GitHub 点 Code → Download ZIP，在浏览器下载记录中查看位置。手机上若看不到 Code，可切换为桌面版网站。
4. 保留 ZIP 原样，回到同一窗口点「导入已下载的 ZIP」，选择刚才的文件。若已关掉窗口，重新输入版本后可直接点第二个按钮。导入成功后启用并在应用内保留精简的离线规则，可从「已下载」重复使用。下载的原文件不变。

1.26.50 和 1.26.51 共用规则。Android 的 INTERNET 权限用于查询版本信息。每组只缓存一份筛选后的规则 ZIP。

## Android 离线计算库

原生 Activity 使用 wang.harlon.quickjs:wrapper-android:3.2.3。Gradle 通过 Maven Central 获取。PowerShell 方式首次构建会下载并核对依赖哈希，完全离线构建时用 -QuickJsDir 指向包含 wrapper-android.aar 和 wrapper-java.jar 的目录，两个文件均为 3.2.3 版本。
