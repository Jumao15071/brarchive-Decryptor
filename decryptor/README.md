# brarchive-Decryptor

brarchive 解包器 **v1.2.0**，适用于 Android 和 Windows。递归处理 Minecraft Bedrock 的 `.brarchive` 文件，可从文件夹或 ZIP 读取，按原目录结构导出 ZIP，并可格式化 JSON／JSONC。Android 版也可从 APK 提取行为包和资源包。

Both apps work offline and support Simplified Chinese, Traditional Chinese, English, French, Russian, Spanish, and Korean. Binary files, including MCB entries, are preserved during extraction.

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

脚本使用 Windows .NET Framework 4.8 或更新版本自带的 C# 编译器，生成 `windows/dist/brarchive解包器-v1.2.0.exe`。命令行解包用法见 [Windows 说明](windows/README.md)。

两端共用 `localization/strings.tsv`，构建时会把它嵌入产物。上游格式版本为 [brarchive v0.5.0](https://github.com/bedrock-crustaceans/brarchive/tree/v0.5.0)。上游署名和许可证见 [第三方声明](THIRD_PARTY_NOTICES.md)。
