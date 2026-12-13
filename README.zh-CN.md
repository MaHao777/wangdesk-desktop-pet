# WangDesk

[English](README.md) · [简体中文](README.zh-CN.md)

WangDesk 是一只住在 Windows 系统托盘里的桌宠。CPU 越忙，它跑得越快。点一下就能开始专注计时，右键可以查看电脑状态。

[![WangDesk 宣传片 · 你的 Windows 托盘搭子](docs/wangdesk-cover.png)](https://github.com/MaHao777/wangdesk-desktop-pet/releases/download/v1.2.0/WangDesk.mp4)

[**▶ 下载 32 秒宣传片**](https://github.com/MaHao777/wangdesk-desktop-pet/releases/download/v1.2.0/WangDesk.mp4) · MP4 · 1080p60 · 22.5 MB

## 下载安装

适用于 Windows 10 / 11（x64）。两个版本都自带 .NET 运行时。升级前请先从托盘退出旧版。

- **[安装版](https://github.com/MaHao777/wangdesk-desktop-pet/releases/latest/download/setup.exe)** — 双击 `setup.exe`，按向导安装后从开始菜单启动。
- **[免安装版](https://github.com/MaHao777/wangdesk-desktop-pet/releases/latest/download/WangDesk-win-x64.zip)** — 完整解压 ZIP，再双击 `WangDesk.App.exe`。

启动后不会弹出主窗口。请在任务栏时钟旁找奔跑的泰迪。如果没看到，点开托盘的隐藏图标。

## 托盘操作

![泰迪、柴犬、比格犬、橘猫、三花猫和暹罗猫的奔跑动画](docs/pets.gif)

| 操作 | 功能 |
| --- | --- |
| 左键单击 | 设置专注和休息时长，开始或结束计时，查看今日累计专注时间。 |
| 右键单击 | 查看 CPU、内存、GPU、网络流量和磁盘空间，设置开机自启或退出程序。 |
| 右键 → 更换桌宠 | 从上图六款形象中选择一款，下次启动时保留选择。 |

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
