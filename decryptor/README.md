# brarchive 解包器 v1.8.0

详见 [使用说明](../使用说明.md) 和 [逐版本测试](tests/README.md)。两端共用十套独立规则。默认自动匹配，无法确定时手动选择。高级解包使用原生界面。重建离线计算代码时，在 web 目录依次运行 npm ci --ignore-scripts 和 node build.cjs，然后重新构建两个应用。

Windows 和 Android 同步更新至 1.8.0。

## 构建 Android APK

安装 JDK 17 或 21、Gradle 8.9、Android SDK Platform 35 和 SDK Build Tools 34.0.0。将 `ANDROID_HOME` 指向本机 SDK，然后从 decryptor 目录执行：

```sh
cd app
gradle assembleDebug
```

APK 会生成在 `app/build/outputs/apk/debug/`。也可以在 Android Studio 打开 `app/`，或在 Windows 用 `app/build-apk.ps1` 指定本机 SDK、JDK 和 R8 路径进行离线构建。离线脚本首次运行时会生成本机调试密钥，并把 APK 写入 `app/dist/`。正式发布时使用自己的签名密钥。构建选项见 [Android 说明](app/README.md) 和 [Android Gradle Plugin 8.7 兼容性文档](https://developer.android.com/build/releases/agp-8-7-0-release-notes)。

## 构建 Windows EXE

在 Windows 10／11 的 PowerShell 中，从 decryptor 目录执行：

```powershell
./windows/build-exe.ps1
```

首次构建从 NuGet 获取固定版本的 WebView2 SDK 并校验 SHA-256。离线构建可传入 -WebViewPackage 指定本地 nupkg。脚本使用 Windows .NET Framework 4.8 或更新版本自带的 C# 编译器，生成 `windows/dist/brarchive解包器-v1.8.0.exe`。命令行解包用法见 [Windows 说明](windows/README.md)。

两端共用 `localization/strings.tsv`，构建时会把它嵌入产物。上游格式版本为 [brarchive v0.5.0](https://github.com/bedrock-crustaceans/brarchive/tree/v0.5.0)。上游署名和许可证见 [第三方声明](THIRD_PARTY_NOTICES.md)。

勾选「仅提取 MCB」可跳过其他资源。关闭「还原 MCB 为 JSON」后可收集原始 MCB。底部「参考项目与许可」可查看项目网址和许可全文。


## 在线规则

1. 在「导入或切换规则」或「使用说明」第 3 条点「按版本下载规则」。按 26.XX 或 27.XX 填写，例如 26.51、27.0、27.10，也可输入完整版本号。默认查找正式版，预览版需主动勾选。
2. Windows 点「打开下载网页」，Android 点「用浏览器打开下载页」。程序先读取 [BDS Docs](https://github.com/bedrock-apis/bds-docs) 的版本信息，核对无误才打开对应分支。版本不符时保留原选择，不用预览版兜底。
3. Windows 直接在内嵌网页右上角点「下载 BDS 原包」，选择 ZIP 保存位置，下载完成后关闭内嵌网页。Android 在 GitHub 点 Code → Download ZIP，在浏览器下载记录中查看位置。手机上若看不到 Code，可切换为桌面版网站。
4. 保留 ZIP 原样，回到同一窗口点「导入已下载的 ZIP」，选择刚才的文件。若已关掉窗口，重新输入版本后可直接点第二个按钮。导入成功后启用并在应用内保留精简的离线规则，可从「已下载」重复使用。下载的原文件不变。

1.26.50 和 1.26.51 共用规则。Android 的 INTERNET 权限用于查询版本信息。每组只缓存一份筛选后的规则 ZIP。

## 原生计算库构建

请使用 PowerShell 7.3+ 并将 Zig 0.14.1 加入 PATH，或设置 BRAX_ZIG 指向 zig.exe。首次构建从 QuickJS-NG v0.19.0 发布页获取 quickjs-amalgam.zip 并校验 SHA-256。离线时请放入 windows/build/quickjs-0.19.0.zip，同时按上文提供 WebView2 SDK。native.ps1 将 engine.c 分别编译为 x86、x64 和 ARM64 库并压缩进 EXE。

## Android 离线计算库

原生 Activity 使用 wang.harlon.quickjs:wrapper-android:3.2.3。Gradle 通过 Maven Central 获取。PowerShell 方式首次构建会下载并核对依赖哈希，完全离线构建时用 -QuickJsDir 指向包含 wrapper-android.aar 和 wrapper-java.jar 的目录，两个文件均为 3.2.3 版本。
