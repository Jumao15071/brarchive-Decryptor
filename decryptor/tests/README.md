# Windows v1.5.3 启动验证

发布 EXE 使用 asInvoker，启动时先验证当前权限，再决定是否显示确认框并通过 runas 请求授权。VerifyStartup.cs 用模拟回调验证确认、取消、UAC 取消、已提权直达、重试保护和命令行权限检查。自动化测试单独编译命令行测试程序，复用解包核心，不启动提权界面。测试让 TEMP 和 TMP 指向不可用路径，覆盖小归档内存读取和 17 MiB 大归档的落盘清理。另用内置规则完整解包 1.27.0.22，成功处理 678 个归档、384 个 MCB，输出 ZIP 完整性校验通过。UAC 交互和默认浏览器启动未实测。

## v1.5.1 解码验证

使用 Windows EXE 和 Android Java 核心（JDK 21，替换 Android 文案加载器）处理原始 ZIP。外部模式关闭内置回退。测试脚本保留临时输出，不启动服务端。

| 服务端 | Schema 导出版本 | Schema 数量 | 归档 | MCB 成功 / 总计 |
| --- | --- | ---: | ---: | ---: |
| 1.26.71.1 | 1.26.70.3 | 2285 | 679 | 312 / 312 |
| 1.27.0.22 | 1.27.0.22 | 2438 | 678 | 384 / 384 |

两个服务端都包含体素形状、物品目录、物品、交易表、兴趣点方块和标签。两端输出路径和解析后的 JSON 内容一致，浮点数按 float32 比较。正式版另以六类内置布局复测通过。

开发时另外用 brarchive-extractor 0.2.5 的 TypeScript 解码核心对照这 696 份文档，均一致。对照程序通过本地适配器加载配置和文档，未运行完整 CLI，未启用这批样本不涉及的特殊数组策略。此项独立核对不包含在下方自动化测试中。双端还分别加载了 1.21.130、1.26.0 至 1.26.70 各十位版本和 Preview 共十份导出。

## 离线复测

Windows 安装 JDK 21、Python 3.12、PowerShell 7.3 或更高版本。以下命令从仓库根目录运行。

~~~powershell
python decryptor/tests/verify-external.py
python decryptor/tests/verify-external.py docs
./decryptor/tests/verify-server.ps1 -ServerZip docs/bedrock-server-1.26.71.1.zip -SchemaZip docs/bds-docs-stable-1.26.70.zip
~~~

第一条命令生成自定义测试文档，覆盖文件夹和 ZIP、版本选择、跨文件引用、指针、字段顺序、可选字段和带标签的联合类型。缺少根、引用缺失、尾部多余字节、数据截断均须保留原始字节。

第二条额外需要 docs 中的 bedrock-server-1.26.71.1.zip、bedrock-server-1.27.0.22.zip、bds-docs-stable-1.26.70.zip 和 bds-docs-preview.zip。另用预览版外部 Schema 还原合成的 particle_effect，包含散列组件、Molang 和贝塞尔曲线。两个服务端都没有真实粒子 MCB，尚未验证客户端粒子全集。

第三条可用于其他组合，检查两端退出码、非空结果、路径、可解析性、根键及版本。省略 SchemaZip 使用内置规则，省略 ServerZip 从官网下载当前稳定版。

APK 已在构建时检查签名和对齐。未进行 Android 真机或图形界面交互测试。
