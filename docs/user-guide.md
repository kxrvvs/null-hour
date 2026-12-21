# User guide

null:hour combines a block countdown, a stopwatch with laps, and multiple alarms. These three tools have independent state. You can start one, switch to another, and keep them running while the window is hidden.

## The window

The small title bar contains the app name and four controls. **LOCK** toggles stay-on-top, the gear opens or closes settings, **_** minimizes to the taskbar, and **×** hides the application in the system tray. Drag the title bar to move the window. Opening or restoring the app docks it at the bottom right of the applicable monitor's work area.

Click the larger green title or down arrow to switch modes. The dropdown lists only the other two modes. A suffix such as `TIMER://25:00` or `STOPWATCH://00:01:20` reflects that mode's clock, with `NULL` at zero. The choice of page does not affect the other clocks.

The window defaults to 380 × 510 device-independent units, equivalent to pixels at 100% Windows scaling. Resizing is disabled by default. Uncheck **Lock window size** in settings or choose **Unlock window size** from the title bar’s right-click menu to enable resizing. When unlocked, drag the edges or corners to resize. Its minimum size is 380 × 390. Locking and unlocking preserve the current dimensions, which are also restored when the app reopens. Use **Reset size** in settings to return to the default dimensions.

When stay-on-top is off, clicking outside the window hides it in the tray. Clicking the Windows taskbar is an exception. Click the tray icon once to restore the window. Right-click the tray icon to open the themed menu. It contains **Open null:hour**, **Lock on top**, a separator, the three mode buttons, another separator, **Settings**, **Reload null:hour**, a final separator and **Quit**. Reload saves sessions and preferences before handing off to a replacement instance. The tray hover panel shows `null:hour` above the running clocks, each on its own line. When all are idle, it normally shows only `null:hour`. The taskbar description lists the running tools and their times.

The taskbar button uses the standard Windows context menu, including Pin/Unpin when available.

In the tray menu, only **Lock on top** has a checkmark. The mode entries are ordinary buttons. Toggling Lock keeps the menu open so you can choose another command. Clicking outside or pressing Escape closes it normally.

## Timer

![Timer at its default window size](screenshots/timer.png)

The Timer counts down a single block of up to `60:60:60`. It starts at `00:00:00` in a fresh installation. Set a positive duration before starting it.

1. Select one of the four presets, or click the main clock to set a custom time.
2. Press **START** to start the block. You can also double-click a preset to select and start it in one step.
3. Use **PAUSE** to freeze the countdown and **RESUME** to continue it.
4. Press **RESET** once to stop and restore the chosen duration. Press it a second consecutive time to clear the duration to `00:00:00`.

The progress bar fills as the chosen block elapses. Upon completion, the Timer stops at zero and sends a Windows notification, with an optional system sound. It does not schedule another block automatically.

### Presets

Four preset buttons default to 15, 25, 45 and 60 minutes. Each accepts a whole-minute value from 1 to 3,661. Click the pencil inside a preset to edit its value in place. Press Enter or click away to save a valid input, or Escape to cancel. Drag the preset value up/right to increase its minutes and down/left to decrease them.

Editing a preset used by a running or partially paused countdown preserves that countdown's remaining time. To use the new preset immediately, select it. Selecting any preset replaces the current Timer block, and double-clicking starts the replacement.

### Main clock

The main Timer clock always shows hours, minutes and seconds at the same size, with small `H`, `m` and `s` labels beneath each field. All three fields remain visible when stopped or set to a whole-minute duration, and the inline editor uses the same layout. Mode titles and taskbar previews use compact duration text. Custom durations range from `00:00:00` through `60:60:60`. Each field accepts values from 00 to 60.

- Tab moves between fields and Shift+Tab moves backwards.
- Enter advances from hours to minutes to seconds. Enter from seconds saves the edited time.
- Clicking away saves a valid edit, and Escape discards it.
- Drag the displayed number fields up/right to increase their corresponding units, and down/left to decrease them. The value stops at zero or the maximum.

Editing a paused clock to a different time creates a new ready block of that length. An unchanged edit preserves the paused countdown.

Reset is disabled while the displayed Timer is zero.

## Stopwatch

![Stopwatch with named and numbered lap records](screenshots/stopwatch.png)

Press **START** to begin the stopwatch, or double-click the main clock. The stopwatch shows elapsed hours, minutes and seconds, with small `H`, `m` and `s` labels. **STOP** freezes the elapsed time and **RESUME** continues from it. **RESET** clears the stopwatch and all its lap records.

While the stopwatch is running, press **LAP** to record a time mark. Each lap has a stable number, a name, a split (elapsed time since the last recorded lap mark), and its total elapsed time since the run began. The first split measures from the beginning of the stopwatch. Stopped time does not count towards the elapsed time or the splits.

- Click a lap's pencil or name to rename it inline. Names are trimmed and must contain 1–48 characters. Enter or clicking away saves a valid name, and Escape cancels the edit.
- Click **×** on the right of a lap to delete its record. The stopwatch and other laps keep their times and numbers. Later lap numbers continue the original sequence. If you delete the latest lap, the next split is still calculated from that recorded time mark.
- **SAVE .TXT** opens a save dialog for the current session, including its elapsed time and retained laps. It can be used while running or stopped.

An example exported session looks like this.

```text
null:hour STOPWATCH SESSION
Date  2026-01-15 14:30
Elapsed 00:01:20
Laps  2
Warmup | split +00:00:20 | elapsed 00:00:20
First pass | split +00:00:45 | elapsed 00:01:05
```

## Alarm

![Alarm in the time-of-day entry mode](screenshots/alarm.png)

The Alarm page provides two ways to schedule a notification. You can schedule multiple alarms at once.

| Option | Meaning | Example |
| --- | --- | --- |
| **AT A TIME** | A local time of day using a 24-hour entry clock. If that time has already passed today, it schedules for tomorrow. The initial draft is `00:00:00`. | `21:30:15` schedules 9:30:15 PM. |
| **IN EXACTLY** | A relative duration counted from the moment the alarm is set. The initial draft is zero (`00:00:00`). | `00:30:00` schedules an alarm in 30 minutes; `00:00:30` schedules one in 30 seconds. |

Click an option, then click the main clock to edit its hours, minutes and seconds inline. Each field has a small `H`, `m` or `s` label. Tab or Enter advances to the next field, and Shift+Tab moves backwards. Enter from seconds sets an alarm. Click away to retain a valid draft, or use Escape to cancel editing. You can also drag the hours, minutes and seconds up/right or down/left.

- Time-of-day hours range from 00 to 23, and minutes and seconds range from 00 to 59. Dragging wraps across midnight. `00:00:00` is a valid midnight alarm.
- Relative delays support a range from `00:00:00` through `60:60:60`. A zero delay can be saved but cannot arm an alarm. A valid nonzero delay is required to start it. The idle clock always shows hours, minutes and seconds, including zero seconds. Each field accepts values from 00 to 60.

Press **SET ALARM**, double-click the main clock or its inline fields, or double-click the selected option to set the current alarm. When armed, the main clock counts down in hours, minutes and seconds. The line above it shows the remaining hours and minutes, rounded up (for example, `ALARM IN 00:30`). Invalid fields must be corrected before an alarm can be set.

Double-click shortcuts ignore zero drafts in both alarm options. To schedule midnight explicitly, use **SET ALARM** with `00:00` in **AT A TIME**.

Use the wide **+** button below the clock to add another alarm. With multiple alarms, their live countdown buttons appear in rows of two. Select a countdown to edit its time, then press **SAVE ALARM**. Press **CANCEL** to remove the selected alarm. Hover over the tray icon to see every running alarm.

When idle, **RESET** clears the selected option's clock to zero. Resetting one option preserves the value stored for the other.

## Settings

Open the gear icon to change settings. Every change applies and saves immediately while the panel stays open. Use **[ESC]** or Escape to leave the settings screen. Closing the panel keeps your changes.

| Setting | Default | Description |
| --- | --- | --- |
| Start minimized with Windows | On at first launch | Starts null:hour when you sign in, minimized and without taking focus. |
| Default startup page | Timer | The page to show on a launch or restore when none of the tools has a session that takes priority. Choices are Timer, Stopwatch and Alarm. |
| Lock window size | On | Uncheck to resize from the edges and corners. Locking preserves the current dimensions. |
| Timer and alarm sounds | On | Plays Windows system sounds for a completion or an alarm. |
| Glow + subtle glitch | On | Controls clock glow and occasional Timer and Stopwatch glitch effects. |
| Phosphor color | Phosphor Green | Click one of the eight colored squares at the bottom to choose Phosphor Green, Neon Red, Electric Blue, Solar Yellow, Neon Purple, Neon Pink, Plasma Orange or White. Every theme keeps the black background. The interface and tray icon change immediately. The selected square is outlined. Hover over a square to see its name. |
| Phosphor intensity | 100% | Adjusts interface opacity from 35–100% with immediate visual feedback. |
| Drag sensitivity | 5 out of 10 | Controls the change in time for each unit of pointer movement. Higher values require less movement. Applies to editable Timer and Alarm clocks and Timer presets. Both axes work throughout a single drag, so moving up and right combines the increase, and opposing movements offset one another. |

**LOCK / LOCKED** is a separate control in the title bar. Its state is saved automatically.

On launch or restore, the app selects the first applicable page in this order.

1. Running or partially paused Timer.
2. Running or stopped Stopwatch session with elapsed time or laps.
3. Armed alarm with a future deadline.
4. Configured default startup page.

An idle Timer preset or draft alarm does not take priority on its own. Switching pages manually while the app is open lets you work with any tool.

## Notifications and background operation

Keep the app running in the tray for countdown notifications. Timer completion and alarms display Windows notification balloons and play the configured system sounds where permitted. The operating system's notification or focus settings can suppress these alerts.

Clock deadlines are stored as absolute times, so a running countdown can catch up after the computer sleeps or the app reopens. If an alarm or Timer expires while the app is closed, you may receive its completion notification when you reopen the app. null:hour does not wake your computer or deliver notifications while its process is stopped.

## Data, updating and removal

Preferences and sessions are saved under `%LOCALAPPDATA%\NullHour`. The files include `state.json` (current save), `state.json.bak` (previous save) and, when recovery is needed, a copy ending in `.corrupt-<timestamp>`. An interrupted write may also leave `state.json.tmp`. The files are ordinary local JSON and can include lap names, times and other settings.

To back up your saved sessions, quit using the tray menu and copy the data folder to a safe location. To restore a backup, quit the app, preserve the current `state.json`, and replace it with a known-good copy named `state.json`. Reopen the app to load it. The backup file is retained for manual recovery, and unreadable current state falls back to fresh defaults.

To update an installed copy, quit the app from its tray menu and run the new installer. Setup prompts you to quit if a copy is still running. Your local settings and sessions remain available.

For a portable copy, quit the app, replace the executable and open it again. If Windows startup points to an old location after moving the executable, open settings in the new location and toggle **Start minimized with Windows** off and on.

To remove an installed copy, quit from the tray and use **Settings → Apps → Installed apps** in Windows. The uninstaller removes the matching startup entry and keeps saved sessions. To remove a portable copy, disable Windows startup in the app, quit and delete the executable.

The local data directory can be deleted separately to permanently remove settings and saved sessions. Export or back up useful stopwatch sessions first.

## Troubleshooting

| Problem | What to check |
| --- | --- |
| The window disappeared | It may have hidden in the tray. Click the green icon, including in the hidden-icons area, to restore it. Use **LOCK** if you want it to remain visible. |
| Start or Set Alarm is unavailable | The relevant countdown or delay must have a positive duration, and invalid or active clock fields must be resolved. `00:00:00` remains valid for a time-of-day alarm at midnight. |
| A clock cannot be edited | Pause the Timer before editing its clock. Select an alarm countdown to edit an armed alarm. |
| An alarm or Timer did not sound | Check that the app was running when the deadline arrived, sounds are enabled in its settings and Windows permits the notification and system sound. |
| Resizing is unavailable | Uncheck **Lock window size** in settings or choose **Unlock window size** from the title bar’s right-click menu. |
| Another instance could not be closed | Choose **Quit** from the existing instance's tray menu and try opening the new executable again. |
| Build reports access denied to `NullHour.exe` | Quit any running copy before rebuilding, then rerun the build command. |
| Settings disappeared | Look for `state.json.bak` or a preserved `.corrupt-` file in the local data directory before starting a new session. |

For source-level details, see [architecture](architecture.md) and [development](development.md).
