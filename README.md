# brarchive 解包器 v1.8.0

用于解包 Minecraft 基岩版资源的 Windows 和 Android 工具。支持 BRArchive、ZIP、MCPACK、目录和单独的 MCB 文件。Android 还可从 APK 读取资源。普通解包将结果写入新的 ZIP。

[查看 v1.8.0 更新日志（自 v1.5 以来）](CHANGELOG-v1.8.0.md)

## 使用

- Windows 支持把单个文件或文件夹拖进窗口或拖到 EXE 图标。需要写入受保护目录时，先拖入，再点击「管理员解包」。只有本次任务申请管理员权限。只有规则下载页使用 WebView2 显示网页。Windows 项目链接支持复制网址，不启动桌面浏览器。拖入后显示编号、名称、时间和路径。原生高级解包窗口可单独授权保存 ZIP 或写回更改。
- Android 通过系统文件选择器读取输入并保存结果。
- 两端默认自动识别游戏版本，支持 1.21.130、1.26.0 至 1.26.70 各十位版本和 1.27.0 预览版。不能确定时手动选择。解码失败保留原始文件，不跨版本重试。
- 使用说明第 3 条支持从文件名识别版本、直接使用对应规则、导出规则 ZIP 和下载固定版本的 BDS 原包。
- 详见 [使用说明](使用说明.md) 和 [构建与测试说明](decryptor/README.md)。

## 从源码构建

从仓库根目录执行。Windows 需要 .NET Framework 4.8、PowerShell 7.3+ 和 Zig 0.14.1。Android 需要 JDK 17 或 21、Gradle 8.9、Android SDK Platform 35 和 Build Tools 34.0.0。

~~~powershell
./decryptor/windows/build-exe.ps1
Push-Location decryptor/app
gradle assembleDebug
Pop-Location
~~~

首次构建获取已锁定版本的 QuickJS-NG 源码和 WebView2 SDK，离线参数见 [Windows 构建说明](decryptor/windows/README.md)。Windows 构建输出到 decryptor/windows/dist。Gradle 调试包输出到 decryptor/app/build/outputs/apk/debug。Android 也可使用 [离线打包脚本](decryptor/app/README.md)。发布 APK 时请妥善保管自己的签名密钥，不要提交到仓库。

## 项目结构

| 目录 | 内容 |
| --- | --- |
| [windows](decryptor/windows) | C#、WinForms 和命令行解包 |
| [app](decryptor/app) | Java、Android 资源、Gradle 与离线构建脚本 |
| [localization](decryptor/localization) | 共享语言文件、十套压缩规则和离线计算代码 |
| [web](decryptor/web) | 高级解包源码及 npm 依赖锁定文件 |
| [tests](decryptor/tests) | Windows 拖放、版本匹配、双端解包与规则打包脚本 |

仓库包含已生成的规则和离线计算代码，常规构建无需下载游戏文件。修改高级解包计算逻辑时，使用 Node.js 20 或更高版本在 decryptor/web 目录执行 npm ci --ignore-scripts 和 node build.cjs，然后重新构建应用。auto.log 记录 1.7.1 的逐版本回归输入和结果，游戏文件不随仓库发布。

## 许可与来源

沿用原项目的 [Apache-2.0 许可证](LICENSE)。上游代码、第三方组件与游戏数据的来源见 [第三方声明](decryptor/THIRD_PARTY_NOTICES.md)。第三方材料各自适用原有许可。本项目与 Mojang、Microsoft 无隶属关系。

## 在线规则

1. 在「导入或切换规则」或「使用说明」第 3 条点「按版本下载规则」。按 26.XX 或 27.XX 填写，例如 26.51、27.0、27.10，也可输入完整版本号。默认查找正式版，预览版需主动勾选。
2. Windows 点「打开下载网页」，Android 点「用浏览器打开下载页」。程序先读取 [BDS Docs](https://github.com/bedrock-apis/bds-docs) 的版本信息，核对无误才打开对应分支。版本不符时保留原选择，不用预览版兜底。
3. Windows 直接在内嵌网页右上角点「下载 BDS 原包」，选择 ZIP 保存位置，下载完成后关闭内嵌网页。Android 在 GitHub 点 Code → Download ZIP，在浏览器下载记录中查看位置。手机上若看不到 Code，可切换为桌面版网站。
4. 保留 ZIP 原样，回到同一窗口点「导入已下载的 ZIP」，选择刚才的文件。若已关掉窗口，重新输入版本后可直接点第二个按钮。导入成功后启用并在应用内保留精简的离线规则，可从「已下载」重复使用。下载的原文件不变。

1.26.50 和 1.26.51 共用规则。Android 的 INTERNET 权限用于查询版本信息。每组只缓存一份筛选后的规则 ZIP。

