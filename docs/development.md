# Development and distribution

## Prerequisites

Use a 64-bit Windows 10 or Windows 11 machine with .NET Framework 4.8 and Windows PowerShell. A Git client is useful for source control. Visual Studio, NuGet, the modern .NET SDK, Python, npm and an internet connection are not required for the regular build or test workflow. Python is optional if regenerating the icon.

The build and tests use the framework compiler at `%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe`. The directory name is the .NET Framework 4.x runtime location. Assembly references are resolved from that framework installation, including the WPF assembly directory.

## Repository layout

```text
null-hour/
  Program.cs               Application entry point and WPF controller
  TimerEngine.cs           Independent timing and persisted state
  DesktopIntegration.cs    Windows integration helpers
  InstanceCoordinator.cs   Single-instance handoff
  MainWindow.xaml          WPF UI and styles
  app.manifest             Application manifest
  assets/
    null-hour.ico          Application icon
  tools/
    generate_icon.py       Optional icon generator
  tests/
    TimerTests.cs          Timing and serialization tests
    InstanceTests.cs       Process handoff and migration tests
    ModeSelectorTests.ps1  WPF dropdown tests
    InlineEditorTests.cs   Editing, interaction and layout tests
  docs/                    User and engineering documentation
    screenshots/           Rendered screenshots used in README
  build.ps1                Compiler invocation
  test.ps1                 Test runner
  Start NullHour.cmd       On-demand build and launcher
  README.md                Repository overview
  CONTRIBUTING.md          Contribution workflow
  TODO.md                  Project backlog and change history
  .gitignore               Generated and local development files
```

The actual folder name can differ. `null-hour` is a filesystem-friendly form of the display name.

## Build

Run the build from the repository root.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\build.ps1
```

`build.ps1` creates `bin/`, invokes the installed C# compiler with `/target:winexe` and `/optimize+`, embeds `MainWindow.xaml` as `MainWindow.xaml`, and supplies the icon and Windows manifest. It compiles the four `.cs` files in the repository root using these standard assembly references.

```text
System.dll
System.Core.dll
System.Runtime.Serialization.dll
System.Drawing.dll
System.Windows.Forms.dll
WindowsBase.dll
PresentationCore.dll
PresentationFramework.dll
System.Xaml.dll
```

The output is `bin/NullHour.exe`. The executable uses the installed Windows .NET Framework assemblies and contains its own XAML and icon. A rebuild from an unchanged source tree requires only the source and checked-in assets. The script performs no signing step or installer packaging.

Choose the command for a normal or minimized startup.

```powershell
.\bin\NullHour.exe
.\bin\NullHour.exe --startup
```

The second command is the minimized launch form consumed by Windows startup. Both forms use the instance coordinator to request a handoff from an existing copy. When manually rebuilding, quit the existing app via its tray menu first so the compiler can overwrite the executable. Launching with `Start NullHour.cmd` invokes the build only if the executable is missing.

If the framework compiler cannot be found, confirm the required .NET Framework installation. Build errors stop the script before a success message. Keep the error output when reporting a compilation problem.

## Test suite

Run the complete suite in a signed-in Windows desktop session using this command.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\test.ps1
```

No external test framework is installed. `test.ps1` compiles the C# test harnesses into standalone temporary executables, runs the PowerShell selector checks in an STA process, checks their exit codes and deletes temporary executables in `finally` blocks. The desktop tests load the XAML, exercise controls and native window placement, and use isolated temporary state directories under the repository. The instance tests use unique test mutex and event names and a temporary child process. The test runner does not launch the normal application, replace the user's active instance or modify its saved session.

| Suite | Coverage |
| --- | --- |
| `TimerTests.cs` | Timer transitions, formatting and valid limits, preset changes, concurrent service state, stopwatch elapsed time, lap deletion and numbering, alarms, startup page priority, serialization and legacy migration. |
| `InstanceTests.cs` | Cooperative process shutdown, saved-state handoff, legacy state copy and preservation of existing current state. |
| `ModeSelectorTests.ps1` | Borderless selector template, arrow, whole-title click target, selection labels and hiding the currently selected item. |
| `InlineEditorTests.cs` | WPF clock, preset and lap editing, keyboard and drag gestures, alarm controls, double-click actions, live summaries, preferred-mode selection, window sizing, bottom alignment and monitor docking. |

The suite measures and arranges WPF controls at several window sizes. Native monitor checks use the current desktop's available monitors and taskbars, so an interactive Windows session is best for complete verification. The tests report failures through nonzero exit codes. A passing run's console output includes a count of the timing checks and the WPF editor checks along with the instance and mode-selector summaries.

## UI screenshots

The test runner can also render the interface to PNG using isolated sample data. Specify the optional render directory argument.

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\test.ps1 -RenderDirectory .\bin\screenshots
```

The output includes each mode and inline editor at supported render sizes. Screenshot names such as `mode-0-380.png`, `mode-1-380.png` and `mode-2-380.png` use the mode index followed by the window width. The lap deletion test also renders `lap-delete-380.png` to show the Stopwatch with example lap records. Files in `docs/screenshots/` are selected 380-wide renders from a successful test run and are intentionally included in source control.

When changing the visual design, update these files from a new successful render as needed.

```powershell
Copy-Item -LiteralPath .\bin\screenshots\mode-0-380.png -Destination .\docs\screenshots\timer.png
Copy-Item -LiteralPath .\bin\screenshots\lap-delete-380.png -Destination .\docs\screenshots\stopwatch.png
Copy-Item -LiteralPath .\bin\screenshots\mode-2-380.png -Destination .\docs\screenshots\alarm.png
```

Use test data in documentation screenshots and review each image before sharing. Application state and generated screenshots in `bin/` are excluded from the source repository.

## Icon

The icon already exists under `assets/` and is included in the repository. Its generator is a small Python script using `struct`, `zlib` and `pathlib`. It builds a 32 × 32 pixel design and writes a PNG-backed ICO file. Regenerate it with an installed Python 3 interpreter using this command.

```powershell
python .\tools\generate_icon.py
```

The running tray icon is generated separately by `Desktop.UpdateIcon` from the active clock value. Changing the static icon does not modify that rendering code.

## Sharing the repository

Commit the source files, XAML, manifest, original icon and generator, build and test scripts, tests and documentation. `bin/` is deliberately ignored, as are temporary and local development files. The app's live data is outside the cloned repository. Saved sessions, stopwatch exports and backup files should stay out of source control.

For distribution to someone who only wants to run the application, the release artifact is the built `NullHour.exe`. Include the requirements and usage information from the README in the release notes. The executable itself also needs the compatible Windows .NET Framework runtime. The source repository contains no committed build products, installer or package manager lockfile.

Before sharing a new version, build from a clean source checkout and run the full suite. Check the tray restore behavior, all three independent clocks, notifications, and process handoff in a normal desktop session. If the interface has changed, refresh the documentation screenshots. The executable can be shared separately from the source tree as a release asset.

The repository currently has no selected license or published release location. Those decisions are left to the repository owner.

For a source-level explanation of data contracts, timing behavior and Windows integration, see [architecture](architecture.md).
