# null:hour

**Timer, stopwatch and alarm for Windows.** A compact taskbar and system tray utility with a pure-black background, phosphor-green monospace text and subtle glitch effects.

All three tools can run independently in the background while you switch between their pages. The app docks in the bottom-right corner above the taskbar and fits comfortably into a small desktop window.

| Timer | Stopwatch | Alarm |
| :---: | :---: | :---: |
| ![Timer with four editable presets](docs/screenshots/timer.png) | ![Stopwatch with named laps and split times](docs/screenshots/stopwatch.png) | ![Alarm with time-of-day and relative-delay options](docs/screenshots/alarm.png) |

Screenshots are rendered from the application with sample data at its default window size.

## Features

| Tool | Features |
| --- | --- |
| **Timer** | Countdown blocks up to three hours, four editable presets, inline clock editing, drag-to-adjust, double-click to start, pause and reset. |
| **Stopwatch** | Start, stop and resume, named laps, individual lap deletion, split and total times, and plain-text session export. |
| **Alarm** | Set a local clock time or a relative delay, edit the clock inline, view a live countdown and receive a Windows notification when it fires. |
| **Desktop integration** | Single-click tray restore, automatic taskbar docking, multi-monitor positioning, stay-on-top control, live taskbar hover text and optional Windows startup. |
| **Appearance** | Compact black and green interface, adjustable phosphor brightness, optional glow and glitch effects, configurable drag sensitivity and unlocked window resizing. |
| **Persistence** | Local settings, lap records and active clock states save automatically and survive application restarts. |

## Quick start

### Requirements

- 64-bit Windows 10 or Windows 11 with .NET Framework 4.8 and Windows PowerShell.
- The .NET Framework C# compiler and WPF assemblies included in the Windows framework installation.
- Git, if cloning the source repository.

There are no third-party runtime packages or online accounts required. The application uses WPF, Windows Forms for tray integration and standard Windows APIs.

### Build and run

Open the repository folder in PowerShell and run these two commands.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
.\bin\NullHour.exe
```

The build produces a single Windows executable in `bin/NullHour.exe`. The XAML interface, application manifest and icon are embedded during compilation. You can also double-click `Start NullHour.cmd` to build on demand and launch the app.

The first launch enables minimized startup at Windows sign-in. Change **Start minimized with Windows** in the gear settings to control this behavior.

To update an existing copy, choose **Quit** from the tray menu, rebuild and launch the new executable. If you already have a compatible executable built from this repository, you can run it directly. Launching another instance requests a saved-state handoff from the existing instance.

## Using null:hour

Click the mode title or its arrow to switch between Timer, Stopwatch and Alarm. `NULL` appears in the title when the corresponding clock is zero. Every other title shows its current clock value.

- Click a Timer preset to select it, or double-click to start it immediately.
- Click an editable clock to type its time. Drag its number fields up or right to increase their values, and down or left to decrease them.
- Click **LAP** in Stopwatch to record elapsed time and a split. Use the pencil to rename a lap or **×** to delete it.
- In Alarm, choose **AT A TIME** or **IN A WHILE**, then set the clock and press **SET ALARM**.
- Click **LOCK** to keep the window on top. Click the gear beside it for settings. Clicking away otherwise hides the window in the tray.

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
