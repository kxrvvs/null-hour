# Architecture

null:hour is a single Windows desktop process written in C# using .NET Framework and WPF. Windows Forms supplies the notification-area icon and file dialog. Native Win32 APIs supply monitor positioning, taskbar detection and process coordination. The interface is loaded from an embedded XAML resource at runtime. There is no server, database, app package or third-party dependency.

## Source map

| File | Responsibility |
| --- | --- |
| [`Program.cs`](../Program.cs) | Entry point, `Desktop` controller, window and tray lifecycle, event handlers, inline editors, rendering, notifications, settings and file persistence. |
| [`TimerEngine.cs`](../TimerEngine.cs) | `TimerEngine`, `Settings` and `Lap` data contracts. Timing, transitions, validation, parsing, formatting, saved-state migration and startup-page priority. |
| [`ThemeCatalog.cs`](../ThemeCatalog.cs) | Named color palettes and the default theme identifier. |
| [`MainWindow.xaml`](../MainWindow.xaml) | The WPF window, reusable templates, mode selection, three page layouts, shared bottom controls and settings overlay. |
| [`DesktopIntegration.cs`](../DesktopIntegration.cs) | Application identity, local data paths, Windows startup registration, legacy migration and monitor coordinate calculations. |
| [`TaskbarMenuInput.cs`](../TaskbarMenuInput.cs) | Identifies the app's taskbar buttons through accessibility and routes their right-clicks to the custom menu. |
| [`InstanceCoordinator.cs`](../InstanceCoordinator.cs) | Named mutexes and events for replacing a running instance safely. |
| [`app.manifest`](../app.manifest) | Execution privilege, Windows compatibility and DPI-awareness settings. |
| [`assets/null-hour.ico`](../assets/null-hour.ico) | Embedded application icon. |
| [`tools/generate_icon.py`](../tools/generate_icon.py) | Original pixel icon generator using the Python standard library. |
| [`build.ps1`](../build.ps1), [`Start NullHour.cmd`](../Start%20NullHour.cmd) | Compile the executable and optionally build before launching. |
| [`build-installer.ps1`](../build-installer.ps1), [`installer/NullHour.iss`](../installer/NullHour.iss) | Package the versioned executable as a per-user Windows installer and portable download. |
| [`VERSION`](../VERSION), [`.github/workflows/build.yml`](../.github/workflows/build.yml) | Release version and automated Windows build, tests and draft releases. |
| [`test.ps1`](../test.ps1), [`tests/`](../tests/) | Compile and run timing, persistence, instance handoff and WPF interaction tests. |

## Application lifecycle

```mermaid
flowchart TD
  Launch[Launch NullHour.exe] --> Lease[Acquire instance lease]
  Lease --> Existing{Running instance exists?}
  Existing -- Yes --> Handoff[Request shutdown and saved-state handoff]
  Handoff --> State
  Existing -- No --> State[Read and migrate local state]
  State --> Mode[Resolve startup page]
  Mode --> UI[Load embedded XAML and create tray icon]
  UI --> Tick[Dispatcher tick every 200 ms]
  Tick --> Update[Check all clocks and render UI and hover text]
  Update --> Save[Save periodically or after user actions]
  Save --> Tick
  Tick --> Quit[Quit or replacement request]
  Quit --> Finish[Finish edits, save, dispose tray and release lease]
```

`Program.Main` uses a single-threaded apartment (`[STAThread]`). It takes ownership of the instance mutex, migrates local state if needed, removes recognized retired build files in the executable directory when possible, and launches `Desktop.Run`. The controller reads the persisted engine, resolves its preferred mode, creates a WPF `Application`, loads the embedded window via `XamlReader.Load`, wires events and registers the tray icon. `--startup` sets the initial window state to minimized and disables activation on show.

The WPF application uses `ShutdownMode.OnExplicitShutdown`. Hiding or minimizing the window does not end the dispatcher. User actions are handled on the dispatcher thread, and the engine is updated and rendered on that same thread. A 200 ms `DispatcherTimer` checks interprocess commands, evaluates the Timer and Alarm deadlines, updates the displays, saves approximately every 10 seconds, and runs the optional visual effect. User actions that change clock data and settings also save directly.

`TaskbarMenuInput` runs a low-level mouse hook on a dedicated message-loop thread and discovers taskbar button geometry on a separate worker. The classic taskbar uses Microsoft Active Accessibility. The newer taskbar has a UI Automation fallback. Only exact app labels or app labels followed by a window-count suffix qualify. The input callback checks the button's bounds, taskbar root, cache age and Shift state before capturing a right-click. Discovery verifies the target again before posting the menu request to WPF. A changed target replays the original click when the pointer is still in place. Other input passes through. Shift bypasses the replacement for access to the Windows menu. The hook is removed when the app exits.

The taskbar and notification-area menus use the same menu factory, `TaskbarMenuRenderer`, current color resources and live phosphor intensity. Both provide the same actions, mode shortcuts and Reload. Lock is the only checked item. Lock toggles retain either menu, while other commands and ordinary outside clicks dismiss it. The app does not change Windows' appearance settings or Explorer files.

Reload finishes inline edits, saves the engine and launches the same executable. The existing instance coordinator requests a graceful saved-state handoff. A failed launch leaves the original app running. Hidden or minimized windows reload minimized.

`Desktop.SelectPreferredMode` runs on restoration. `TimerEngine.PreferredMode` selects an active Timer (running with a future deadline or partially paused), a Stopwatch with an ongoing or retained session, an armed alarm with a future deadline, or `Settings.StartupMode` in that order. The selected mode controls visibility and the taskbar actions. Each service retains its own independent state.

## Timing engine

The timing engine is a serializable model with no WPF dependency. Its transition methods accept an explicit `DateTime now`, which allows repeatable tests with fixed clock values. The controller supplies UTC times for runtime calculations. Durations and split times are represented in seconds as integers for editable values and doubles for elapsed measurements.

| Service | Main state | Main transitions |
| --- | --- | --- |
| Timer | `Duration`, `Remaining`, `Running`, `Deadline`, `ElapsedBefore`, `ElapsedStartedUtc` | `SetTimerClock`, `SelectPreset`, `EditPreset`, `Toggle`, `ResetTimer`, `Tick` |
| Stopwatch | `StopwatchRunning`, `StopwatchElapsedBefore`, `StopwatchElapsedStartedUtc`, `LastLapSeconds`, `LapSequence`, `Laps` | `ToggleStopwatch`, `AddLap`, `RenameLap`, `DeleteLap`, `ResetStopwatch` |
| Alarm | `AlarmArmed`, `AlarmDeadline`, `AlarmDuration`, `AlarmKind`, editable drafts in `Settings` | `SetAlarm`, `AlarmRemaining`, `TickAlarm`, `CancelAlarm`, `AdjustAlarmClock` |

### Countdown Timer

The Timer supports zero through 10,800 seconds (three hours). A preset stores a whole-minute value between 1 and 180. Selecting a preset or setting a different custom duration resets the countdown to the chosen duration. The Timer runs independently of the selected view.

Starting computes `Deadline = now + Remaining`. Each `Tick(now)` derives remaining seconds from the deadline and stops the Timer when it reaches zero. The transition returns a Boolean completion result once, which the controller turns into a notification. Pausing captures exact remaining and elapsed time. Resuming establishes a new deadline from the remaining time. Zero-length drafts cannot start. A previously completed nonzero block can be started again.

The engine's `ResetTimer()` returns the Timer to its configured duration. The desktop controller handles the additional interaction of a second consecutive Reset, which calls `SetTimerClock(0)`. Selecting a preset, changing modes, interacting elsewhere or beginning an edit starts a new Reset sequence.

`EditPreset` updates a ready block when the edited preset is selected. If that block is in progress, its running state and deadline are retained and the preset is deselected. Explicitly selecting or double-clicking a preset starts a new block at its configured length.

The display rounds remaining time upward to whole seconds and uses `MM:SS` below one hour and `HH:MM:SS` otherwise. The progress bar is 24 text cells, derived from the proportion elapsed relative to the configured duration.

### Stopwatch and lap records

The Stopwatch uses an elapsed-time accumulator plus the time since the most recent start. On Stop, the accumulated elapsed time is captured and the running flag is cleared. Resume begins a new elapsed segment. Lap records can only be added while running.

Recording a lap follows four steps.

1. Calculate the current total elapsed seconds.
2. Increment `LapSequence` to allocate its stable number.
3. Calculate `SplitSeconds` as the difference between the total and `LastLapSeconds`, clamped at zero.
4. Update `LastLapSeconds` to the new mark.

Deleting a lap removes only that record from `Laps`. `LastLapSeconds`, `LapSequence`, elapsed time and other recorded splits are preserved. For example, marks at 10, 24 and 40 seconds have splits of 10, 14 and 16 seconds. Deleting the 40-second record and recording another mark at 55 seconds produces a new lap numbered 4 with a 15-second split and 55-second total. Resetting the Stopwatch clears the entire session, including both sequence counters.

Lap export is a UTF-8 `.txt` file written by `Desktop.SaveSession`, with the local export date, session elapsed time, lap count and each retained record's name, split and total. Default filenames use `NullHour-yyyyMMdd-HHmmss.txt` and the save dialog initially opens the user's Documents folder.

### Alarm

Only one alarm can be armed. Clock-time and delay input drafts are stored independently in `Settings.AlarmClockSeconds` (seconds after local midnight) and `Settings.AlarmDelaySeconds` (relative seconds, up to 365 days).

The controller converts the input to an absolute deadline. For **AT A TIME**, it combines today's local date with the selected time, advances a day when the time has passed and converts the target to UTC. The **IN EXACTLY** option adds its positive delay to the current UTC time. `SetAlarm` records the resulting deadline, initial duration and kind (`clock` or `delay`). A zero-length relative delay cannot arm, while local midnight is valid in clock mode.

`AlarmRemaining` returns the positive time to the deadline, and `TickAlarm` returns true once upon expiry and clears the armed flag. The controller presents the live remaining time, fills a progress bar relative to the original duration, and displays the deadline as a local weekday and AM/PM time. Cancelling leaves the selected input draft available. While idle, Reset clears that draft to zero.

### Behavior across clock changes

The implementation calculates active time from `DateTime` timestamps. This keeps elapsed durations and countdowns meaningful when ticks are delayed, the computer sleeps or the app is restarted. The calculations use system wall-clock timestamps, so changes to the system clock can affect running timers and elapsed measurements. Windows notifications require a running app process.

## Interface and controller

All three pages live in the same `MainWindow.xaml` tree. `Desktop.UpdateModeView` changes panel visibility and selection. There is one shared bottom control region for Timer presets and actions, Stopwatch actions and Alarm choices. The default window is 380 × 510 device-independent units and the minimum is 380 × 390. Window resizing uses `WindowChrome` with an 8-unit resize border when enabled.

The design uses Consolas, black backgrounds (`#000000`), green text and borders, and optional Timer/Stopwatch glow and glitch effects. Most actions share a 36-unit height and a 6-unit gap between cells. The mode selector has a custom ComboBox template whose entire title is clickable, and the selected entry is collapsed in the popup. Each option retains its stable `Tag` (`timer`, `stopwatch`, `alarm`) while its displayed title is updated live.

`Desktop.Wire` binds the named XAML controls to handlers. Clock and preset editors temporarily substitute inline text fields for display labels or buttons. Commit functions validate values and save changes. Invalid inputs either remain available for correction or are discarded when closing the editor. Active sessions in other modes continue independently.

Drag gestures use the initial value and pointer position, with a four-unit movement threshold. Horizontal and vertical displacement contribute to a single signed distance (right and up add, left and down subtract). The global sensitivity scales this distance by `DragSensitivity / 30`, truncating toward zero to obtain integer steps. A change of direction preserves partial steps, and returning to the starting point restores the original value. Timer and Alarm fields use their corresponding time units, and presets adjust in minutes. Double-click actions share the same controls as selection and drag, with completed drags excluded from double-click shortcuts.

`Desktop.Render` refreshes all clock strings, button labels and availability, progress bars, mode titles, and taskbar/tray descriptions. It leaves active inline fields alone. The visible page determines the dynamic tray icon and thumbnail start/pause action. The tooltip text lists every currently running service, regardless of the visible page, or the brand alone when idle. Stopwatch and Timer share a thumbnail start/pause button, and the tray menu also offers a Timer reset.

## Windows integration

### Window placement

`Desktop.DockWindow` gets the actual native window bounds and the selected `Screen.WorkingArea`. `DesktopIntegration.BottomRight` calculates the bottom-right coordinates, clamping to the monitor's top and left edges when necessary. `SetWindowPos` uses native screen coordinates, including negative positions on monitors to the left of or above the primary display.

The restore handlers use the pointer to capture the monitor when the action originated from a taskbar or tray icon. Native taskbar classes `Shell_TrayWnd` and `Shell_SecondaryTrayWnd` distinguish the taskbar from other windows. WPF window deactivation hides an unlocked window except when its source is the taskbar. The manifest declares Windows compatibility, system DPI awareness and `asInvoker` execution. Startup registration and app persistence are per-user operations.

### Windows startup

`DesktopIntegration` manages the value `NullHour` in this registry key.

```text
HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run
```

The value uses a quoted absolute executable path followed by `--startup`. First launch attempts to enable this entry and records `StartupConfigured`. Saving the settings updates the entry according to the user's choice. Migration recognizes previous application names and certain renamed executables in the existing directory.

### Instance handoff

`InstanceCoordinator` uses a launch mutex to serialize concurrent starts, an instance mutex to establish single ownership, and an auto-reset shutdown event to request a graceful handoff. The current controller checks this event on the dispatcher, commits or closes editors, saves its state and releases ownership on exit. The new process waits for that ownership before opening.

The launch mutex wait is up to 30 seconds. When the instance mutex is held, the replacement waits up to five seconds after signalling shutdown. If an older build cannot listen for the handoff event, a compatibility path looks for a uniquely matched WPF window title and a recognized executable filename before attempting process termination. The replacement waits another five seconds if that fallback succeeds. If ownership still cannot be obtained, launching fails with a message asking the user to quit the existing copy. The compatibility path is a best-effort fallback and an older build may lose unsaved changes if terminated.

The code also retains a named show event for compatibility with earlier builds. The old application identity is intentionally referenced by migration and handoff code so that upgrades can locate previous state, startup registration and instances.

## Persistence

`DataContractJsonSerializer` writes the full `TimerEngine` object to JSON in `%LOCALAPPDATA%\NullHour\state.json`. Its data contract currently uses `DataVersion = 4`.

| File | Purpose |
| --- | --- |
| `state.json` | Latest saved app state. |
| `state.json.tmp` | Temporary serialization destination during a save. |
| `state.json.bak` | Previous save from atomic `File.Replace`. |
| `state.json.corrupt-yyyyMMddHHmmss` | Best-effort copy of unreadable state for manual recovery. |

On a save, the controller creates the local directory if necessary and writes the new state to the temporary file. It moves the first save into place or uses `File.Replace` to atomically replace an existing save with a backup. A failure is reflected in the tray status. On load, an absent state file creates fresh defaults, and an unreadable file is preserved if possible before falling back to defaults. The application does not automatically restore the backup.

### Serialized root fields

| Field | Type or meaning |
| --- | --- |
| `DataVersion` | Integer schema version, currently 4. |
| `Settings` | Nested settings object, detailed below. |
| `Mode` | Last selected mode tag. Launch and restore use the priority rules described earlier. |
| `Running` | Whether the Timer is running. |
| `Duration`, `Remaining` | Configured and remaining Timer seconds. |
| `Deadline`, `ElapsedStartedUtc` | Timer UTC deadline and active elapsed-segment start. |
| `ElapsedBefore` | Accumulated Timer elapsed seconds before the current segment. |
| `StopwatchRunning` | Whether the Stopwatch is running. |
| `StopwatchElapsedBefore`, `StopwatchElapsedStartedUtc` | Accumulated Stopwatch seconds and current segment start. |
| `LastLapSeconds`, `LapSequence` | Latest recorded elapsed mark and latest allocated lap number, even after deleting records. |
| `Laps` | Ordered array of lap records with `Number`, `Name`, `TotalSeconds` and `SplitSeconds`. |
| `AlarmArmed` | Whether an alarm is set. |
| `AlarmDeadline`, `AlarmDuration`, `AlarmKind` | UTC deadline, original duration in seconds and `clock` or `delay`. |

Timestamps use the .NET JSON data-contract representation of `DateTime`. The model handles serialization and parsing, so dependent code should avoid relying on a hand-written date format.

### Serialized settings

| Field | Fresh value |
| --- | --- |
| `DurationMinutes` | `0` (rounded-up configured Timer duration in minutes) |
| `Preset1`, `Preset2`, `Preset3`, `Preset4` | `15`, `25`, `45`, `60` |
| `SelectedPreset` | `-1` for no match, or zero-based preset index |
| `Sound`, `Effects` | `true`, `true` |
| `Theme`, `DragSensitivity` | `"phosphor-green"`, `5` |
| `Brightness` | `1` for full phosphor intensity |
| `StartupConfigured` | `false` until startup registration is configured |
| `StartupMode` | `"timer"` |
| `StayOnTop`, `WindowSizeUnlocked` | `false`, `false` |
| `WindowWidth`, `WindowHeight` | `380`, `510` |
| `AlarmClockSeconds`, `AlarmDelaySeconds` | `32400` (09:00), `0` |
| `AlarmEntryMode` | `"clock"` |

`Focus` is a nullable legacy data member used to read old countdown preferences when present.

### Validation and migration

`Settings.Validate` constrains preset, clock, intensity, drag sensitivity and window values to valid ranges, repairs missing or invalid fields and verifies mode and theme tags. Missing intensity defaults to full opacity. `TimerEngine.Normalize` ensures state consistency, clamps the Timer duration and remaining time, repairs elapsed values, and assigns missing lap sequence numbers.

Settings controls apply changes and write state immediately through `ApplyLiveSettings`. Color resources, clock effects and root opacity update while the panel stays open. A loading guard prevents controls from saving defaults while the panel is being populated. Windows startup registration changes only when its checkbox is clicked. Registration failures restore its previous state and leave other settings usable. Save failures appear in the panel and successful saves clear the error.

| Migration | Purpose |
| --- | --- |
| Legacy directory | Copy old state into the current local data folder only when a current save does not already exist. |
| Data version below 2 | Preserve old Stopwatch time and lap marks while reconciling the old countdown mode. |
| Data version below 3 | Map old mode names to the current Timer and Stopwatch names. |
| Data version below 4 | Convert an old one-second relative alarm draft to zero. An already armed alarm retains its deadline. |
| Missing fields | Deserialization defaults and normalization supply newly introduced settings and lap numbers. |

When introducing new saved fields, review how `DataContractJsonSerializer` initializes absent members and add migration coverage for compatible older files. Preserve both the independent service state and the lap sequence history when saving, loading or updating the app.
