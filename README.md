# WangDesk

[English](README.md) · [简体中文](README.zh-CN.md)

A Windows tray pet that runs faster as CPU usage rises. Click it to start a Pomodoro session or check how your PC is doing.

![Teddy, Shiba Inu, Beagle, orange tabby, calico and Siamese running](docs/pets.gif)

## Download for Windows 10 and 11 (x64)

Both packages include the .NET runtime. Exit any running copy of WangDesk before upgrading.

- **[Installer](https://github.com/MaHao777/wangdesk-desktop-pet/releases/latest/download/setup.exe)** — Run `setup.exe`, then launch WangDesk from the Start menu.
- **[Portable ZIP](https://github.com/MaHao777/wangdesk-desktop-pet/releases/latest/download/WangDesk-win-x64.zip)** — Extract the entire archive and run `WangDesk.App.exe`.

Look for the teddy next to the clock. If it’s hidden, open the tray overflow menu. WangDesk starts without a main window. The interface is in Chinese.

## Tray controls

| Action | What you can do |
| --- | --- |
| Left-click | Set focus and break durations, start or end a session, and see today’s total focus time. |
| Right-click | Check CPU, memory, GPU, network traffic and disk space. Toggle launch at sign-in or quit WangDesk. |
| Left-click → Settings → 更换桌宠 | Choose from 18 presets or your saved pets. Hover to preview each animation. |

Select a pet and open **打开宠物工坊** to customize its shape, colors, markings, expression, accessories and gait. Save it to **收藏**. Reopen a saved pet in the workshop to update, duplicate or delete it.

**复制分享码** copies the pet's name and appearance as a `WD1-` code. Copy a code and choose **粘贴导入** to preview it before saving. Everything runs locally without asset downloads or an account.

Turning off Windows animations keeps the pet still. Both editions save preferences in `%AppData%\WangDesk\settings.json`.

## Build from source

Use Windows and the .NET 9 SDK. The build generates the pet frames automatically.

```powershell
dotnet build WangDesk.sln -c Release
dotnet run --project src/WangDesk.App -c Release
```

Run `Start-WangDesk.cmd` for a quick launch. To package a build, run `Package-WangDesk.cmd` for the ZIP in `artifacts\packages`, or `Build-Setup.cmd` for both the ZIP and `artifacts\installers\setup.exe` (requires Inno Setup 6).

Run `dotnet run --project tools/Smoke -c Release` to check all 864 animation frames and tray interactions. See the [performance measurements](docs/performance.md) and [UI guidelines](docs/ui.md) in Chinese.
