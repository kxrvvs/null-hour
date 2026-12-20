# Contributing to null:hour

null:hour is a small Windows desktop utility. Its design favors independent clock sessions, a compact black and green interface, local persistence and a single executable built directly from the source.

## Local workflow

1. Clone or open the source repository on Windows with .NET Framework 4.8 and Windows PowerShell.
2. Read the [architecture](docs/architecture.md) and [development guide](docs/development.md) to understand the affected component.
3. Make a focused change. Keep core clock state and validation in `TimerEngine.cs`, UI layout in `MainWindow.xaml`, desktop interaction in `Program.cs`, and native integration and process ownership in their existing modules.
4. Quit an existing app instance if rebuilding, then run the build and test scripts from the repository root.

   ```powershell
   powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
   powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\test.ps1
   ```

5. Update the relevant user or developer documentation when changing observable behavior, settings or persisted data. Regenerate the documented screenshots if the visual design changes.

Keep production code compatible with the .NET Framework compiler used by `build.ps1`. The project has no dependency restore step. Add or adjust focused tests for timing fixes, migration changes and interaction regressions. Use explicit timestamps in engine tests where possible.

For installer and release changes, follow the [packaging guide](docs/development.md#packaging-locally). The GitHub workflow builds the installer and checks installation, upgrade and removal on a disposable Windows runner.

## Regression checklist

Depending on the change, verify the following in a normal Windows desktop session.

- Start a Timer and Stopwatch and set an Alarm. Switch modes, hide the window and restore it from the taskbar or tray. All three running clocks and their deadlines should remain independent.
- Pause and resume the Timer, select and edit presets, double-click a preset, and reset twice to zero. Test the edit and drag boundaries at zero and the maximum duration.
- Add, rename and delete laps while running and stopped. Confirm that remaining lap numbers, elapsed totals and splits stay stable and the next lap's split uses the last recorded mark. Check the `.txt` export.
- Set a time-of-day alarm and a relative alarm, cancel each, and confirm the idle Reset clears only the selected alarm draft. Verify that a zero delay cannot arm, while a midnight clock-time alarm is valid.
- Check the mode selector, tooltip contents with one or several running clocks, the compact layout, bottom-row alignment and unlocked resizing. Test multiple displays or scaling settings when available.
- Confirm notifications under the user's Windows notification settings, startup registration, restore-mode priority, and saved-state handoff when launching a replacement instance.
- Verify settings, active deadlines and retained laps survive a quit and restart. For persistence changes, test older state files as well as fresh state.

## Reporting issues

Include the Windows edition and version, display scaling and monitor layout if relevant, the app mode, exact steps to reproduce, expected and actual behavior, and whether the problem persists after a restart. Attach a screenshot or relevant build/test output when it helps. Use sample lap names and times and remove personal data before attaching a state file or session export.

See [TODO.md](TODO.md) for the current backlog and a record of completed work.
