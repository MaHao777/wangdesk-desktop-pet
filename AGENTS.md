# WangDesk 界面约定

后续开发沿用深色托盘弹窗风格。修改界面前阅读 [视觉与动效规范](docs/ui.md)，优先复用 Views 下的 PopupTheme 和 PopupMotion。保持泰迪图标、专注与休息的颜色语义，以及 Windows 原生托盘操作。用户明确要求改变设计时以新要求为准。

## 测试交付

每次修改应用后自动生成 Windows x64 单文件测试版，确认发布成功后向用户提供 EXE 链接。若旧版仍在运行，发布到新的测试目录。

`dotnet publish src/WangDesk.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:DebugSymbols=false -o artifacts/glass-test`
