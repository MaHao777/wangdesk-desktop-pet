# WangDesk

[English](README.md) · [简体中文](README.zh-CN.md)

WangDesk 是一只住在 Windows 系统托盘里的桌宠。CPU 越忙，它跑得越快。点一下就能开始专注计时，右键可以查看电脑状态。

![泰迪、柴犬、比格犬、橘猫、三花猫和暹罗猫的奔跑动画](docs/pets.gif)

## 下载安装

适用于 Windows 10 / 11（x64）。两个版本都自带 .NET 运行时。升级前请先从托盘退出旧版。

- **[安装版](https://github.com/MaHao777/wangdesk-desktop-pet/releases/latest/download/setup.exe)** — 双击 `setup.exe`，按向导安装后从开始菜单启动。
- **[免安装版](https://github.com/MaHao777/wangdesk-desktop-pet/releases/latest/download/WangDesk-win-x64.zip)** — 完整解压 ZIP，再双击 `WangDesk.App.exe`。

启动后不会弹出主窗口。请在任务栏时钟旁找奔跑的泰迪。如果没看到，点开托盘的隐藏图标。

## 托盘操作

| 操作 | 功能 |
| --- | --- |
| 左键单击 | 设置专注和休息时长，开始或结束计时，查看今日累计专注时间。 |
| 右键单击 | 查看 CPU、内存、GPU、网络流量和磁盘空间，设置开机自启或退出程序。 |
| 左键 → 设置 → 更换桌宠 | 从 18 款预设和个人收藏中选择桌宠，悬停可预览动画。 |

选中一只桌宠，点击 **打开宠物工坊**。可以调整体型、耳朵、尾巴、花纹、毛色、神态、配饰和动作。工坊同时显示放大动画和托盘大小的预览。保存后可在 **收藏** 中找到它。选中收藏再进工坊，可以另存、更新或删除。

点击 **复制分享码** 可以分享名字和外观。收到分享码后，复制整段 `WD1-` 开头的文字，在工坊点 **粘贴导入**，预览满意再保存。所有部件都在本地绘制，无需下载资源包或登录。

关闭 Windows 动画效果后，桌宠会保持静止。安装版和免安装版都将设置保存在 `%AppData%\WangDesk\settings.json`。

## 从源码运行

在 Windows 上安装 .NET 9 SDK，然后在仓库根目录运行以下命令。构建时会自动生成桌宠动画帧。

```powershell
dotnet build WangDesk.sln -c Release
dotnet run --project src/WangDesk.App -c Release
```

也可以双击 `Start-WangDesk.cmd` 快速启动。

| 打包脚本 | 生成文件 |
| --- | --- |
| `Package-WangDesk.cmd` | `artifacts\packages\WangDesk-win-x64.zip` |
| `Build-Setup.cmd`（需 Inno Setup 6） | 上述 ZIP 和 `artifacts\installers\setup.exe` |

运行 `dotnet run --project tools/Smoke -c Release` 可检查全部 864 帧动画和托盘交互。更多细节见[性能复测](docs/performance.md)和[视觉与动效规范](docs/ui.md)。
