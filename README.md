# WangDesk

[English](README.md) · [简体中文](README.zh-CN.md)

A Windows tray pet that runs faster as CPU usage rises. Click it to start a Pomodoro session or check how your PC is doing.

[![WangDesk trailer · Windows tray pets](docs/wangdesk-cover.png)](https://github.com/MaHao777/wangdesk-desktop-pet/releases/download/v1.2.0/WangDesk.mp4)

[**▶ Download the 32-second trailer**](https://github.com/MaHao777/wangdesk-desktop-pet/releases/download/v1.2.0/WangDesk.mp4) · MP4 · 1080p60 · 22.5 MB

## Download for Windows 10 and 11 (x64)

Both packages include the .NET runtime. Exit any running copy of WangDesk before upgrading.

- **[Installer](https://github.com/MaHao777/wangdesk-desktop-pet/releases/latest/download/setup.exe)** — Run `setup.exe`, then launch WangDesk from the Start menu.
- **[Portable ZIP](https://github.com/MaHao777/wangdesk-desktop-pet/releases/latest/download/WangDesk-win-x64.zip)** — Extract the entire archive and run `WangDesk.App.exe`.

Look for the teddy next to the clock. If it’s hidden, open the tray overflow menu. WangDesk starts without a main window. The interface is in Chinese.

## Tray controls

![Teddy, Shiba Inu, Beagle, orange tabby, calico and Siamese running](docs/pets.gif)

| Action | What you can do |
| --- | --- |
| Left-click | Set focus and break durations, start or end a session, and see today’s total focus time. |
| Right-click | Check CPU, memory, GPU, network traffic and disk space. Toggle launch at sign-in or quit WangDesk. |
| Right-click → 更换桌宠 | Pick one of the six pets shown above. WangDesk remembers your choice. |

Turning off Windows animations keeps the pet still. Both editions save preferences in `%AppData%\WangDesk\settings.json`.

## Build from source

Use Windows and the .NET 9 SDK. The build generates the pet frames automatically.

```powershell
dotnet build WangDesk.sln -c Release
dotnet run --project src/WangDesk.App -c Release
```

Run `Start-WangDesk.cmd` for a quick launch. To package a build, run `Package-WangDesk.cmd` for the ZIP in `artifacts\packages`, or `Build-Setup.cmd` for both the ZIP and `artifacts\installers\setup.exe` (requires Inno Setup 6).

Run `dotnet run --project tools/Smoke -c Release` to check all 864 animation frames and tray interactions. See the [performance measurements](docs/performance.md) and [UI guidelines](docs/ui.md) in Chinese.
