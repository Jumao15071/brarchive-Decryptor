# brarchive 解包器 v1.5.3

Android 8.0+ 和 Windows 10/11 离线解包 Minecraft 基岩版资源。支持文件夹、ZIP、MCPACK、单个 BRArchive 和 MCB，也能识别文件名为 .json 的编译文档。Android 还可从 APK 提取资源包和行为包。两端使用 Java 和 C#，无需安装 Rust 或 Node.js。

[使用说明](使用说明.md) · [参考项目与许可](decryptor/THIRD_PARTY_NOTICES.md)

## Windows 权限与临时文件

Windows v1.5.3 双击启动后先说明权限用途。点击「确定」后，按 Windows 提示批准或输入管理员凭据。点击「取消」退出。已获得管理员权限时直接进入主界面。管理员权限适用于整个程序，请只打开可信的文件。命令行请从管理员终端运行。若无法拖入文件，请用「选择文件」或「选择文件夹」。网址若仍被拒绝，请复制链接到浏览器，并查看提示中的 Win32 错误码。 Android 保持 v1.5.1。ZIP 内单个归档不超过 16 MiB 时在内存处理，较大归档在输出 ZIP 所在目录暂存。

## 快速开始

1. 使用内置六类布局时可直接选游戏文件。需要外部规则时，先打开「导入或切换规则」，导入一个 Schema ZIP 或文件夹，确认版本、文件数和来源。
2. 打开「还原 MCB 为 JSON」。需要保留其他资源时关闭「仅提取 MCB」。普通 JSON / JSONC 的格式化可单独开关。
3. 选择游戏输入和一个新 ZIP 保存位置，查看完成统计。源文件不变。失败的 MCB 保留原始字节，界面最多列出前 30 条问题。
4. 可以在「导入或切换规则」里切换本次会话导入过的来源。重启后恢复内置规则。外部模式不混用内置表，适合独立验证。

## 选择 Schema

| 测试输入 | 外部导出 | 结果 |
| --- | --- | --- |
| 1.26.71.1 | [stable-1.26.70](https://github.com/bedrock-apis/bds-docs/archive/refs/heads/stable-1.26.70.zip) · 1.26.70.3 | 312 / 312 |
| 1.27.0.22 | [preview](https://github.com/bedrock-apis/bds-docs/archive/refs/heads/preview.zip) · 测试时为 1.27.0.22 | 384 / 384 |

Preview 分支会更新。一次只导入一个版本，GitHub 下载的外层目录无需删除。优先扫描 metadata/json_schemas，否则递归查找含 $id 的 JSON。独立目录需要一并提供依赖文件，根文档用 title 标识 MCB 名称，亦支持带 format_version 的封装定义。相同域重复 $id 会导致导入失败。

解码器按 MCB 头中的文档名和版本查找定义，优先精确版本，再选不高于目标的最近数值版本，最后尝试无版本定义。支持本地 $ref、JSON Pointer、x-ordinal-index、x-underlying-type、可选字段、数组、映射、组件和已知 oneOf 策略。只在内存里解析引用，不下载远程定义。

这套实现面向 Bedrock cereal 元数据。普通校验用 JSON Schema 可能缺少二进制信息。尚不支持任意外部 schema-config.json / JSONPath 策略。新增的特殊编码仍可能需要更新程序。单份 Schema 和 MCB 上限均为 4 MiB，导入的 JSON 合计上限为 32 MiB，最多 10000 份定义。Android 导入的 Schema ZIP 上限为 64 MiB。

## Windows 命令行

~~~powershell
& '.\brarchive解包器-v1.5.3.exe' --unpack '.\bedrock-server-1.27.0.22.zip' '.\result.zip' --schema '.\bds-docs-preview.zip' --mcb-only
~~~

省略 --schema 使用内置布局，省略 --mcb-only 导出整个资源树。--raw 保留原始内容。退出码 0 表示成功，2 表示部分失败，1 表示未生成结果。

## 构建和测试

- [Android](decryptor/app/README.md) · [Windows](decryptor/windows/README.md) · [双端测试与复现](decryptor/tests/README.md)
- [上游及第三方许可](decryptor/THIRD_PARTY_NOTICES.md) · [BRArchive 格式](FORMAT.md)

GitHub Actions 运行外部规则合成测试与最新稳定版内置规则测试。仓库不包含游戏文件、完整 BDS 导出、SDK 或签名密钥。APK 离线脚本使用本机调试密钥，正式发布应单独管理签名。
