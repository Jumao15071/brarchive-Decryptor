# 回归测试

在 Windows 的 PowerShell 7 中，从仓库根目录执行以下命令测试启动参数和拖放。脚本构建 EXE，以中文和空格路径模拟 WinForms 文件拖放，不需要游戏文件。

~~~powershell
$work = New-Item -ItemType Directory -Force results
./decryptor/tests/build-probe.ps1 -Work $work.FullName
~~~

## 逐构建回归测试

使用 PowerShell 7。从包含 decryptor 的目录运行。inputs 内准备 official-构建号.zip，预览版放 docs/bedrock-server-1.27.0.22.zip。使用新的输出目录。每个构建号和输入 SHA-256 与发布包 auto.log 核对。无需重新生成内置规则。

~~~powershell
Push-Location decryptor/web
npm ci --ignore-scripts
node build.cjs
Pop-Location
./decryptor/tests/verify-matrix.ps1 -Work results -Jdk $env:JAVA_HOME -Inputs inputs -Compact
node decryptor/tests/compare-brax.mjs inputs results decryptor/localization
node decryptor/web/options-test.cjs cameras.brarchive decryptor/localization
node decryptor/web/camera.cjs client-original.zip client-windows.zip client-java.zip
~~~

相机测试需提供原始 MCB 与双端输出，ZIP 中路径保留 resource_packs/vanilla/cameras/death.json。原始游戏包不随源码分发。构建规则的可选脚本 pack-rules.ps1 接收 -Docs，输入文件名和版本分支见脚本。1.26.50 需使用精确导出 bds-docs-exact-1.26.50.5.zip。

## 原生界面与网页隔离

先按 Windows 说明构建，准备一份 cameras.brarchive。以下命令使用独立的测试目录，输出 ZIP 应使用新文件名。VerifyWeb 只创建应用内 WebView2，测试数据存放在指定输出目录下。

~~~powershell
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework/v4.0.30319/csc.exe'
$exe = (Get-Item decryptor/windows/dist/*1.8.0.exe).FullName
foreach ($test in 'VerifyNative','VerifyWeb'){
  & $compiler /nologo /target:exe /codepage:65001 "/out:results/$test.exe" /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.IO.Compression.dll (Resolve-Path "decryptor/tests/$test.cs").Path
}
./results/VerifyNative.exe $exe cameras.brarchive results/native
./results/VerifyNative.exe $exe cameras.brarchive results/native ui
./results/VerifyWeb.exe $exe results/download.zip
~~~

VerifyNative.java 通过 wrapper-java 3.2.3 和本机 JNI 库执行。编译 NativeEngine.java、VerifyNative.java，以 wrapper-java.jar 为类路径。运行 org.bedrockarchive.mobile.VerifyNative，依次传入本机 JNI 库路径、localization 目录、cameras.brarchive、输出目录、外部规则 ZIP。Android UI 需要另行真机测试。

## Windows 保存

VerifySave.cs 使用相同的写入代码，需在独立的测试目录编译。使用高级引擎输出 full.zip 和仅包含 cameras/death.json 的 changes.zip 作为嵌入资源。普通运行校验 ZIP、新建、替换和取消。--prepare 仅在不存在时创建单独的 protected-test 子目录，授权管理员写入、当前用户读取。--denied 检查普通写入拒绝。--admin 需在用户允许后以管理员方式运行，目标固定为该测试子目录。

## 规则选择与导出

VerifyRules.cs 用发布版 EXE 的实际保存逻辑对十份内置规则做 ZIP 导出及回读。传入 EXE 路径和新的输出目录。第三个参数为 online 时从十个固定提交实际下载并校验版本，preview 时检查说明窗口和文件名推荐。VerifyRules.java 与 BdsRules.java、VerifyMcb 的 JVM 测试依赖一起编译，传入 localization 路径和新的输出目录。版本映射来自 localization/bds.tsv，第三列为提交号，单个减号表示只使用离线规则。

## 在线规则

1. 在「导入或切换规则」或「使用说明」第 3 条点「按版本下载规则」。按 26.XX 或 27.XX 填写，例如 26.51、27.0、27.10，也可输入完整版本号。默认查找正式版，预览版需主动勾选。
2. Windows 点「打开下载网页」，Android 点「用浏览器打开下载页」。程序先读取 [BDS Docs](https://github.com/bedrock-apis/bds-docs) 的版本信息，核对无误才打开对应分支。版本不符时保留原选择，不用预览版兜底。
3. Windows 直接在内嵌网页右上角点「下载 BDS 原包」，选择 ZIP 保存位置，下载完成后关闭内嵌网页。Android 在 GitHub 点 Code → Download ZIP，在浏览器下载记录中查看位置。手机上若看不到 Code，可切换为桌面版网站。
4. 保留 ZIP 原样，回到同一窗口点「导入已下载的 ZIP」，选择刚才的文件。若已关掉窗口，重新输入版本后可直接点第二个按钮。导入成功后启用并在应用内保留精简的离线规则，可从「已下载」重复使用。下载的原文件不变。

1.26.50 和 1.26.51 共用规则。Android 的 INTERNET 权限用于查询版本信息。每组只缓存一份筛选后的规则 ZIP。
