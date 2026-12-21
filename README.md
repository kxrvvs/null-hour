# null:hour

**Timer, stopwatch and alarm for Windows.** A compact taskbar and system tray utility with a pure-black background, selectable phosphor colors and subtle glitch effects.

All three tools can run independently in the background while you switch between their pages. The app docks in the bottom-right corner above the taskbar and fits comfortably into a small desktop window.

| Timer | Stopwatch | Alarm |
| :---: | :---: | :---: |
| ![Timer with four editable presets](docs/screenshots/timer.png) | ![Stopwatch with named laps and split times](docs/screenshots/stopwatch.png) | ![Alarm with time-of-day and relative-delay options](docs/screenshots/alarm.png) |

Screenshots are rendered from the application with sample data at its default window size.

## Features

| Tool | Features |
| --- | --- |
| **Timer** | Countdown blocks up to `60:60:60`, four editable presets, inline clock editing, drag-to-adjust, double-click to start, pause and reset. |
| **Stopwatch** | Start, stop and resume, named laps, individual lap deletion, split and total times, and plain-text session export. |
| **Alarm** | Set multiple local-time or relative-delay alarms, edit their live countdowns and receive Windows notifications when they fire. |
| **Desktop integration** | A themed tray menu, single-click tray restore, automatic taskbar docking, multi-monitor positioning, stay-on-top control, live taskbar hover text and optional Windows startup. |
| **Appearance** | Eight color themes on black, live color and intensity adjustment, optional glow and glitch effects, configurable drag sensitivity and unlocked window resizing. |
| **Persistence** | Local settings, lap records and active clock states save automatically and survive application restarts. |

## Download and install

For x64 Windows 10 or 11, open the [GitHub Releases page](https://github.com/kxrvvs/null-hour/releases/latest) and download `NullHour-Setup-<version>-x64.exe`. Run it to install for your Windows account. The installer creates a Start menu shortcut and offers an optional desktop shortcut.

The app requires .NET Framework 4.8 or later. If Setup reports it is missing, install it from [Microsoft](https://dotnet.microsoft.com/en-us/download/dotnet-framework/net48) and run Setup again.

For a portable copy, download `NullHour-<version>-x64.exe` and run it from a folder of your choice. Both downloads use the same local settings and sessions. Release downloads are available after a release is published.

The release also includes `SHA256SUMS.txt` for verifying the downloads. In PowerShell, run `Get-FileHash .\NullHour-Setup-*.exe -Algorithm SHA256` in the download folder and compare the result with the matching entry. Builds are unsigned and Windows may show a publisher warning.

On first launch, the app enables minimized startup at Windows sign-in. Change **Start minimized with Windows** in the gear settings to control this behavior.

To update, quit the app from its tray menu and run the new installer. To remove the installed app, use **Settings → Apps → Installed apps** in Windows. Uninstalling preserves your saved sessions.

## Build from source

Source builds require x64 Windows, .NET Framework 4.8 and Windows PowerShell. Git is needed to clone the repository. No third-party runtime packages are required.

```powershell
git clone https://github.com/kxrvvs/null-hour.git
cd null-hour
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
.\bin\NullHour.exe
```

The build produces a single Windows executable in `bin/NullHour.exe`. The XAML interface, application manifest and icon are embedded during compilation. You can also double-click `Start NullHour.cmd` to build on demand and launch the app.

To update an existing copy, choose **Quit** from the tray menu, rebuild and launch the new executable. If you already have a compatible executable built from this repository, you can run it directly. Launching another instance requests a saved-state handoff from the existing instance.

To build the installer and portable release files, run the following commands. The first downloads a pinned, SHA-256-verified copy of Inno Setup into the ignored `.tools` folder.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\tools\Get-InnoSetup.ps1
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build-installer.ps1
```

The output is in `dist/`. See the [development guide](docs/development.md#publishing-a-release) for the GitHub release process.

To publish an update from `main`, run these commands after making your changes.

```powershell
.\bump-version.ps1
git add -A
git commit -m "Update"
git push
```

GitHub tests the update and publishes the release automatically when `VERSION` changes. For changes you want to push without publishing, skip the version bump.
If `VERSION` has already been updated for this release, skip the first command.
Run `git status` before `git add -A` to review the files that will be included.

## Using null:hour

Click the mode title or its arrow to switch between Timer, Stopwatch and Alarm. `NULL` appears in the title when the corresponding clock is zero. Every other title shows its current clock value.

- Click a Timer preset to select it, or double-click to start it immediately.
- Click an editable clock to type its time. Drag its number fields up or right to increase their values, and down or left to decrease them.
- Click **LAP** in Stopwatch to record elapsed time and a split. Use the pencil to rename a lap or **×** to delete it.
- In Alarm, choose **AT A TIME** or **IN EXACTLY**, then press **SET ALARM**. Use **+** to add another alarm and select a countdown button to edit it. Hover over the tray icon to see all running alarms.
- Click **LOCK** to keep the window on top. Click the gear beside it for settings. Clicking away otherwise hides the window in the tray.
- Settings apply and save as you change them, with immediate color and intensity feedback.
- Right-click the tray icon for the app menu. The taskbar button uses the Windows context menu.

Read the [user guide](docs/user-guide.md) for all controls, keyboard gestures, settings, session behavior and troubleshooting.

## Data and privacy

The app saves preferences, timers, alarms and stopwatch sessions locally in `%LOCALAPPDATA%\NullHour\state.json`, with the previous save retained as `state.json.bak`. Lap exports are plain UTF-8 text files saved wherever you choose. The application has no cloud account, service or telemetry integration. Windows notifications and system sounds follow the operating system's notification settings.

Running timers and alarms are based on saved deadlines. They can resume or report an overdue completion when the app returns after sleep or a restart. The app must be running to deliver a notification at the scheduled time.

## Development

Run the complete test suite from the repository root with this command.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\test.ps1
```

The suite covers the timing engine, independent sessions, state migration, saved-state round trips, process handoff, dropdown behavior, inline editing, gestures, layout and monitor docking.

| Document | Contents |
| --- | --- |
| [User guide](docs/user-guide.md) | Detailed operation, settings, data, recovery and removal. |
| [Architecture](docs/architecture.md) | Source map, application lifecycle, clock state, persistence schema and Windows integration. |
| [Development and distribution](docs/development.md) | Build, testing, screenshots, updating, repository and release contents. |
| [Contributing](CONTRIBUTING.md) | Local development workflow and regression checklist. |
| [Todo](TODO.md) | Project backlog and completed changes. |

## License

A license has not been selected for this repository. No `LICENSE` file is included at present.
