# 参考项目与许可

| 项目主页 | 参考版本 | 开源协议 |
| --- | --- | --- |
| [bedrock-crustaceans/brarchive](https://github.com/bedrock-crustaceans/brarchive) | v0.5.0 | [Apache-2.0](localization/brarchive-Apache.txt) |
| [LPaicen/brarchive-extractor](https://github.com/LPaicen/brarchive-extractor) | v0.2.5 | [MIT](localization/brarchive-extractor-MIT.txt) |
| [wisebreeze/brarchive-flutter](https://github.com/wisebreeze/brarchive-flutter) | v2.1.0+12 | [Apache-2.0](localization/flutter-Apache.txt) |

本项目的 Java 和 C# 解码器适配了 brarchive-extractor 的部分配置规则。三份许可全文均随源码、APK 和 EXE 分发。

## 1.6.0 内置规则

内置规则来自 [bedrock-apis/bds-docs](https://github.com/bedrock-apis/bds-docs) 的九个 stable 分支及 preview 分支，当前内置构建号见 [测试记录](../auto.log)。tests/pack-rules.ps1 按版本打包 JSON Schema。MCB 映射、变体及数组规则参照 npm brarchive-extractor 0.2.5 的默认配置。

## 1.7.0

1.26.50 规则改用官方服务端 1.26.50.5 直接导出的元数据。早期版本的字段补充见 tests/pack-rules.ps1，相机根结构为本项目推断。高级页面内置 npm brarchive-extractor 0.2.5 及其浏览器依赖，许可随页面分发，确切版本见 web/package-lock.json。

## Windows 1.7.3

内嵌 [Microsoft.Web.WebView2 1.0.2903.40](https://www.nuget.org/packages/Microsoft.Web.WebView2/1.0.2903.40) 的托管控件和加载器，浏览器运行时由系统提供。参见 [许可](windows/WebView2-LICENSE.txt) 和 [第三方声明](windows/WebView2-NOTICE.txt)。

## 1.8.0

高级解包使用 [QuickJS-NG 0.19.0](https://github.com/quickjs-ng/quickjs/releases/tag/v0.19.0) 和 [QuickJS Wrapper 3.2.3](https://github.com/HarlonWang/quickjs-wrapper/tree/3.2.3)，见 [引擎许可](localization/QuickJS-LICENSE.txt)。离线 brax 代码和依赖见 [许可汇总](localization/brax-LICENSE.txt) 和 web/package-lock.json。WebView2 仅用于 Windows 规则下载页和网页缓存管理。
